using System;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Factions;
using System.Numerics;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
namespace FourGates;
static class CircuitTests {
    public static void Invite(GameDatabase db,Action<bool,string> check) {
        var site=new TownSite(0,new TownData{Id="heft",Name="Heft",Type=TownType.Town,IsPublic=true},new(1000,150,1000),default);
        var factions=new[]{new FactionData{Id="player",Name="Player"},new FactionData{Id="school",Name="School"}};
        var map=new PopulationData{Db=db,Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions),
            Sites=[site],SiteFactions=[1]};
        using var pop=new PopulationSystem(map);
        var school=new Path();
        using var w=new World(new WorldSettings{Seed=43,PublishSnapshots=false},new OpenGroundWalkability((_,_)=>150),[school,pop]);
        var id=w.Characters.Spawn(new CharacterHot{Position=site.Position,Health=100},new CharacterCold{IsPlayer=true,Faction=0},0);
        school.Ground=new TournamentGround(0,site.Position,[],[]);
        school.FestivalGuests(w,0,0,true);
        check(!w.Platoons.All.Any(),"no offscreen tournament invites");
        w.Player.Selection.Add(id);
        school.FestivalGuests(w,0,0,true);
        school.FestivalGuests(w,0,0,true);
        check(w.Platoons.All.Count()==7 && w.Platoons.All.All(p=>p.HoldOwner=="fourgates" &&
            p.Size==1 && p.Faction==1 && p.ModSpawned && p.ModTag=="fourgates-circuit-0"),"one held field of seven native visitors");
    }
    public static void Run(GameDatabase db,Action<bool,string> check,bool coop=false) {
        var data=CombatDatabase.From(db);
        var race=RaceData.From(db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
        var arena=new OpenGroundWalkability((_,_)=>150);
        var factions=new[]{new FactionData{Id="player",Name="Player"},new FactionData{Id="school",Name="School"}};
        var town=new TownData{Id="heft",Name="Heft",Type=TownType.Town,IsPublic=true};
        var population=new PopulationData{Db=db,Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions),
            Sites=new[]{new TownSite(0,town,new Vector3(1000,150,1000),default)},SiteFactions=new[]{1}};
        using var pop=new PopulationSystem(population);
        var combat=new CombatSystem(data.Techniques,data.Constants,GameConstants.FromDatabase(db),BodyOptions.Default,AnimationLengths.Load(Environment.GetCommandLineArgs()[1]));
        var school=new Path();
        using var w=new World(new WorldSettings{Seed=43,PublishSnapshots=false},arena,new ITickSystem[]{new MovementSystem(new PathService(arena,true)),combat,school,pop});
        CharacterId Spawn(string name,float x,bool player) {
            var stats=new CharacterStats();
            foreach(var s in Realm.CombatStats) stats[s]=40;
            var cold=new CharacterCold{Name=name,Faction=player?0:1,Stats=stats,IsPlayer=player,Race=race,Medical=MedicalState.Create(race,40),Fighter=new Fighter(null,[])};
            var id=w.Characters.Spawn(new CharacterHot{Position=new(x,150,1000),Health=100,MaxSpeed=65,WalkSpeed=30},cold,w.Tick);
            school.Seed(w,id,new Disciple{Rank=1,Qi=20});
            return id;
        }
        var a=Spawn("Lin",1000,true);
        var roster=Enumerable.Range(1,12).Select(i=>Spawn("Guest"+i,1004+i*9,false)).ToArray();
        foreach(var skill in Realm.CombatStats) w.Characters.Cold(a.Slot)!.Stats![skill]=100;
        var watch=Spawn("Watch",948,false);
        w.Characters.Cold(watch.Slot)!.NpcClass=FundamentalType.LawEnforcement;
        var patrol=Spawn("Militia",966,false);
        w.Characters.Cold(patrol.Slot)!.NpcClass=FundamentalType.Military;
        var envoy=Spawn("Envoy",997,false);
        w.Characters.Cold(envoy.Slot)!.NpcClass=FundamentalType.Diplomat;
        var trader=Spawn("Trader",996,false);
        w.Characters.Cold(trader.Slot)!.NpcClass=FundamentalType.Trader;
        var everyone=roster.Append(a).Append(watch).Append(patrol).Append(envoy).Append(trader).ToArray();
        void PeacefulTick() {
            w.RunTick();
            if(school.InEncounter(watch) || school.InEncounter(patrol) || school.InEncounter(envoy) ||
               school.InEncounter(trader) || everyone.Count(school.InEncounter)>2 ||
               everyone.Any(id=>w.Characters.Cold(id.Slot)!.InCombat || w.Characters.Previous[id.Slot].Health!=100))
                throw new Exception("Bracket caused overlapping fights, guard participation, aggression or injury.");
        }
        w.Player.Selection.Add(a);
        w.GameHours=5*24; w.TellReady(false); w.RunTicks(3);
        int peer=coop?NetCommandTests.SharedSeat(w,a):0;
        void Enter() {
            var entry=new Intent(a,Move.Enter,0){Tick=w.Tick};
            if(coop) {
                w.Commands.Enqueue(NetCommandTests.Receive(w,peer,entry));
                w.Commands.Enqueue(NetCommandTests.Receive(w,0,entry));
            } else w.Commands.Enqueue(entry);
            w.RunTick();
        }
        Enter();
        check(school.CircuitRunning(w) && school.InEncounter(a),"eight person draw "+school.CircuitReport(w,a));
        var bracket=HarmonyLib.AccessTools.Field(typeof(Path),"draw").GetValue(school)!;
        var gallery=(ulong[])HarmonyLib.AccessTools.Field(bracket.GetType(),"Gallery").GetValue(bracket)!;
        check(!gallery.Contains(w.Characters.Cold(watch.Slot)!.LastingId.Value) &&
            !gallery.Contains(w.Characters.Cold(patrol.Slot)!.LastingId.Value),"no guard or militia assigned to gallery");
        check(school.CircuitReport(w,a).Contains("Guest1"),"nearest practitioner seeded first");
        var novice=school.Trained(w,a)!;
        var opponent=school.Trained(w,roster[0])!;
        novice.Experience=novice.Required/2;
        opponent.Experience=opponent.Required/2;
        int contacts=novice.Contacts;
        bool poseSeen=false;
        for(int t=0;t<2500 && school.InEncounter(a);t++) {
            PeacefulTick();
            if(school.RingPose(w,a.Slot)) poseSeen=true;
            if(school.RingPose(w,watch.Slot) || school.RingPose(w,roster[7].Slot))
                throw new Exception("Tournament affected nonparticipant movement");
        }
        check(novice.Experience==novice.Required/2 && opponent.Experience==opponent.Required/2+1 && novice.Contacts==contacts,"stronger tournament fighter gains no breakthrough XP, no mission credits");
        check(poseSeen && !school.RingPose(w,a.Slot),"ring footing only during tournament animation");
        check(school.CircuitReport(w,a).Contains("Quarterfinal 2"),"next scheduled quarterfinal "+school.CircuitReport(w,a));
        check(w.Characters.Previous[roster[7].Slot].Position.Z>1020,"marshal travels to sideline");
        using var s=new System.IO.MemoryStream();
        school.Write(s); s.Position=0; school.Read(s); school.Ready(w,true);
        check(school.CircuitReport(w,a).Contains("Quarterfinal 2"),"saved bracket resumes at same pairing");
        int bouts=1;
        bool previous=false;
        for(int t=0;t<17000 && school.CircuitRunning(w);t++) {
            if(t%30==0 && school.CircuitReport(w,a).Contains("Ctrl+T") && !school.InEncounter(a)) Enter();
            PeacefulTick();
            int active=roster.Append(a).Count(school.InEncounter);
            if(active>2) throw new Exception("Overlapping matches.");
            if(!previous && active==2) bouts++;
            previous=active==2;
        }
        var entrants=roster.Append(a).Select(id=>school.Trained(w,id)!).ToArray();
        check(bouts==7 && !school.CircuitRunning(w),"physical knockouts "+bouts+" "+school.CircuitReport(w,a));
        check(entrants.Sum(x=>x.Medals)==1 && entrants.Sum(x=>x.Silver)==1 && entrants.Sum(x=>x.Bronze)==2,"one champion, one runner-up, two semifinalists");
        check(school.CircuitReport(w,a).Contains(" 6"),"city ranking credits championship");
        var winner=roster.Append(a).Single(id=>school.Trained(w,id)!.Medals==1);
        check(school.RegionalPlace(w,winner)==1 && school.CircuitReport(w,a).Contains("1 gold"),"champion leads local roll");
        var late=Spawn("Late entrant",1000,true);
        check(school.EncounterAction(w,late,school.Trained(w,late)!,3).Contains("crowned") &&
            !school.InEncounter(late),"no second bracket at the same meet");
        check(roster.All(id=>!w.Characters.Cold(id.Slot)!.InCombat),"spectators and fighters peaceful");
        w.GameHours=7*24;
        var tutor=Spawn("Master",1200,false);
        school.Trained(w,tutor)!.Rank=5;
        foreach(var skill in Realm.CombatStats) w.Characters.Cold(a.Slot)!.Stats![skill]=5;
        w.RunTicks(680);
        check(Vector3.Distance(w.Characters.Previous[tutor.Slot].Position,w.Characters.Previous[a.Slot].Position)<100,"local teacher travels into instruction range");
        w.GameHours=15*24;
        var local=Spawn("Local",1007,false);
        w.RunTicks(35);
        check(school.Ground!=null && school.TryNpcDraw(w,school.Ground),"loaded NPC-only draw");
        w.RunTicks(70);
        check(!school.InEncounter(a) && roster.Append(local).Append(tutor).Count(school.InEncounter)==2,"NPC-only bracket excludes manually controlled entrants");
        w.GameHours=17*24;
        w.RunTicks(35);
        check(!school.CircuitRunning(w) && roster.All(id=>!school.InEncounter(id)),"festival closure releases draw");
    }
}


