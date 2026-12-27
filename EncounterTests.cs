using System;
using Meitou.Simulation.Movement;
using Meitou.Game.Ui;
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
static class EncounterTests {
    static void Solo(GameDatabase db,Action<bool,string> check,bool spar) {
        var sect=Order.All[1];
        var data=CombatDatabase.From(db);
        var race=RaceData.From(db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
        var floor=new OpenGroundWalkability((_,_)=>150);
        var fs=new[]{new FactionData{Id="player",Name="Player"},new FactionData{Id=sect.Id,Name=sect.Name}};
        var map=new PopulationData{Db=db,Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs),Sites=[]};
        using var pop=new PopulationSystem(map);
        var combat=new CombatSystem(data.Techniques,data.Constants,GameConstants.FromDatabase(db),BodyOptions.Default,AnimationLengths.Load(Environment.GetCommandLineArgs()[1]));
        var path=new Path();
        using var w=new World(new WorldSettings{PublishSnapshots=false},floor,new ITickSystem[]{new MovementSystem(new PathService(floor,true)),combat,path,pop});
        CharacterId Spawn(string record,int x,bool pc,int skill) {
            var stats=new CharacterStats();
            foreach(var stat in Realm.CombatStats) stats[stat]=skill;
            var cold=new CharacterCold{RecordId=record,Name=record,IsPlayer=pc,Faction=pc?0:1,Stats=stats,
                NpcClass=FundamentalType.Adventurer,Inventory=new Meitou.Simulation.Items.Inventory(),
                Fighter=new Fighter(null,[]),Race=race,Medical=MedicalState.Create(race,skill)};
            return w.Characters.Spawn(new CharacterHot{Position=new(x,150,1000),Health=100,MaxSpeed=65,WalkSpeed=30},cold,w.Tick);
        }
        var me=Spawn("Solo",1000,true,5);
        var registrar=Spawn(sect.Registrar,1008,false,65);
        var junior=spar?Spawn(sect.Junior,1050,false,32):CharacterId.None;
        var student=new Disciple();
        path.Seed(w,me,student);
        w.TellReady(false); w.RunTicks(3);
        var ui=new UiHost();
        using var reg=ui.Register(new Journal(new Controls(null!),_=>{},""));
        var talk=new Meitou.Simulation.Dialogue.ConversationView(registrar,me,registrar,"Registrar","Solo","",[],[],0);
        string Choose(string label) {
            var snapshot=new WorldSnapshot(w.Tick,[]){Extras=[path.Publish(w)!]};
            Intent? cmd=null;
            var replies=ui.DialogueReplies(new UiDialogueContext(talk,snapshot,()=>w.Tick,c=>cmd=c as Intent));
            var action=replies.SingleOrDefault(r=>r.Text.Contains(label));
            check(action!=null,"solo registrar option "+label+" / "+string.Join(",",replies.Select(r=>r.Text)));
            action!.Press();
            w.Commands.Enqueue(cmd!); w.RunTick();
            return ((JournalView)path.Publish(w)!).Feedback;
        }
        path.Inputs(w,[new Intent(me,Move.Observe,0){Tick=w.Tick}]);
        Choose("accept me");
        check(student.ApplicantSect==sect.Id,"solo application");
        var reply=Choose("examination spar");
        if(spar) {
            check(path.InEncounter(junior) && !path.InEncounter(registrar),"junior called "+reply);
            bool Exchange()=>path.Pose(w,me,w.Tick)!=null || path.Pose(w,junior,w.Tick)!=null;
            for(int i=0;i<1200 && path.InEncounter(me) && !Exchange();i++) w.RunTick();
            check(path.InEncounter(me) && Exchange() && !path.CanSit(w,me),"exam exchange begins "+w.Tick+" "+string.Join("/",w.TakeMessages()));
            path.EncounterAction(w,me,student,4);
            check(student.SkillTest==0 && !path.InEncounter(junior),"interrupted exam gives no credit");
            w.RunTicks(35); // allow both approach steps to settle after cancelling
            Choose("examination spar");
            for(int i=0;i<3000 && path.InEncounter(me);i++) w.RunTick();
            check(!path.InEncounter(me) && student.SkillTest==3 && student.BreathTest==0 &&
                w.Characters.Previous[me.Slot].Health==100 && w.Characters.Previous[junior.Slot].Health==100 &&
                !w.Characters.Cold(me.Slot)!.InCombat && !map.Relations.IsHostile(1,0),"nonlethal practical "+w.Tick+" "+w.Characters.Previous[junior.Slot].Position+" "+string.Join("/",w.TakeMessages()));
        } else check(reply.Contains("supervised training") && student.SkillTest==0,"no junior fallback "+reply);
        Choose("supervised training");
        check(Choose("supervised training").Contains("half an hour") && student.BreathTest==0,"no click farming");
        w.GameHours+=.51; w.RunTick();
        check(student.BreathTest==1 && student.SkillTest==(spar?3:1),"supervised exam progress");
        for(int lesson=1;lesson<3 && !student.Passed(sect);lesson++) {
            Choose("supervised training"); w.GameHours+=.51; w.RunTick();
        }
        check(student.Passed(sect),"solo qualification");
        Choose("accept me"); Choose("I swear");
        check(student.Standing==1 && student.SectId==sect.Id,"solo admission");
    }
    public static void Run(GameDatabase db,Action<bool,string> check) {
        Solo(db,check,true); Solo(db,check,false);
        foreach(bool isNpcCase in new[]{false,true}) {
            var novice=new Disciple {Npc=isNpcCase,Experience=3};
            check(Disciple.ChallengeCredit(0,14,0,35)==2 && Disciple.ChallengeCredit(0,14,4,35)>2 &&
                Disciple.ChallengeCredit(12,13,2,35)==18 && Disciple.ChallengeCredit(13,12,0,16)==30 &&
                Disciple.ChallengeCredit(12,11,0,8)==25 && Disciple.ChallengeCredit(12,11,0,-1)==0,"earned challenge credit");
            var underdog=new Disciple();
            underdog.LearnFromBout(7,0,true,false,18);
            underdog.LearnFromBout(8,1,true,false,30);
            check(underdog.CombatProgress==2.4f && underdog.ChallengeQuarters(8,1)==2,"fractional win crosses two points");
            check(novice.BoutTip(2,false,42,0).Contains("weaker") && novice.BoutTip(1,false,42,0)=="skills only" &&
                novice.BoutTip(2,true,42,0)=="up to 1 XP","preview no unearned XP");
            check(novice.LearnFromBout(42,0,false,false)==0 && !novice.HasRematches,"weak target awards nothing");
            check(novice.LearnFromBout(42,1,true,false)==4 && novice.LearnFromBout(42,2,true,false)==2 &&
                novice.CombatProgress==4.5f && novice.ProgressText=="4.5","first completion and rematch");
            check(novice.BoutTip(2,true,42,3)=="up to 0.25 XP rematch" && novice.CombatProgress==4.5f,"preview rematch without mutation");
            using var buffer=new System.IO.MemoryStream();
            novice.WriteRematches(new System.IO.BinaryWriter(buffer));
            buffer.Position=0;
            var reloaded=new Disciple {Npc=isNpcCase,Experience=novice.Experience};
            reloaded.ReadRematches(new System.IO.BinaryReader(buffer));
            check(reloaded.CombatProgress==4.5f && reloaded.LearnFromBout(42,3,true,false)==1 &&
                reloaded.LearnFromBout(42,4,true,false)==1 && reloaded.LearnFromBout(42,24.99,true,false)==0 &&
                reloaded.ChallengeQuarters(42,25)==4,"24h history survives reload, dry rematches never extend it");
            check(reloaded.LearnFromBout(43,5,true,false)==4 && reloaded.CombatProgress==6,"a new partner lets a novice finish");
            reloaded.Qi=reloaded.Capacity;
            check(reloaded.Advance().StartsWith("Breakthrough") && reloaded.Rank==1 && reloaded.CombatProgress==0 &&
                reloaded.ChallengeQuarters(42,6)==0,"advancement clears fractions, not rival history");
        }
        var data=CombatDatabase.From(db);
        var block=data.Techniques.First(t=>t.IsBlock && !t.IsDodge && t.AttackDirection1==(int)Gate.Left);
        check(HitOutcomes.Decide(block,.7f,(int)Gate.Right)==BlowOutcome.Hit &&
              HitOutcomes.Decide(block,.7f,(int)Gate.Left)==BlowOutcome.Blocked,"wrong-direction block awards a point");
        check(HitOutcomes.Decide(data.Techniques.First(t=>t.IsDodge),.5f,(int)Gate.Left)==BlowOutcome.Dodged,"dodge can defend any direction");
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
        var b=Spawn("Song",1011,true);
        var c=Spawn("Han",1014,false);
        w.TellReady(false); w.RunTicks(2);
        var d=school.Trained(w,a)!;
        long purse=w.Player.Money;
        string Act(int kind)=>school.EncounterAction(w,a,d,kind);
        var extra=Spawn("Closer",1004,true);
        school.Inputs(w,[new Intent(a,Move.Bout,0){Page=0,Speaker=b,Tick=w.Tick}]);
        check(school.InEncounter(b) && !school.InEncounter(extra),"right-click uses selected partner over nearest");
        var fourth=Spawn("Fourth",1009,true);
        var third=school.Trained(w,extra)!;
        school.EncounterAction(w,extra,third,0,b);
        check(!school.InEncounter(extra) && school.InEncounter(a),"cannot steal another pair's partner");
        school.EncounterAction(w,extra,third,1,fourth);
        check(school.InEncounter(fourth) && school.InEncounter(b) &&
              school.EncounterView(w,extra,third)[0].Contains("Fourth") &&
              school.EncounterView(w,a,d)[0].Contains("Song"),"simultaneous pairs show separate opponents");
        Act(4);
        check(!school.InEncounter(b) && school.InEncounter(fourth),"cancelling a pair leaves the other running");
        w.Characters.Remove(fourth);
        w.RunTick();
        check(!school.InEncounter(extra) && third.Experience==0,"unloading one partner drops only their pair without credit");
        w.Characters.Remove(extra);
        school.Inputs(w,[new Intent(a,Move.Bout,0){Page=1,Speaker=extra,Tick=w.Tick}]);
        check(!school.InEncounter(a),"stale spar target cannot redirect");
        var outside=Spawn("Out of reach",1105,true);
        w.Commands.Enqueue(new Intent(a,Move.Bout,0){Page=0,Speaker=outside,Tick=w.Tick});
        w.RunTick();
        check(!school.InEncounter(a) && w.Characters.Cold(a.Slot)!.Running==null,"no approach beyond the invitation radius");
        w.Characters.Remove(outside);
        foreach(int kind in new[]{0,1,2}) {
            var walker=Spawn("Walker",4000+kind*300,true);
            var walkTarget=Spawn("Partner",4080+kind*300,kind<2);
            w.RunTicks(2);
            var walkStudent=school.Trained(w,walker)!;
            w.Commands.Enqueue(new Intent(walker,Move.Bout,0){Page=kind,Speaker=walkTarget,Tick=w.Tick});
            w.RunTick();
            check(school.InEncounter(walker) && school.Pose(w,walker,w.Tick)==null,"walk into range before a bout "+kind);
            for(int tick=0;tick<500 && school.InEncounter(walker) && school.Pose(w,walker,w.Tick)==null;tick++) w.RunTick();
            check(school.InEncounter(walker) && school.Pose(w,walker,w.Tick)!=null &&
                Vector3.Distance(w.Characters.Previous[walker.Slot].Position,w.Characters.Previous[walkTarget.Slot].Position)<=20,
                $"walk into reach {kind} tick={w.Tick} in={school.InEncounter(walker)} pos={w.Characters.Previous[walker.Slot].Position} target={w.Characters.Previous[walkTarget.Slot].Position} running={w.Characters.Cold(walker.Slot)!.Running} task={w.Characters.Previous[walker.Slot].Task}");
            school.EncounterAction(w,walker,walkStudent,4);
            w.Characters.Remove(walker);w.Characters.Remove(walkTarget);
        }
        string msg=Act(0);
        check(school.InEncounter(b) && !school.InEncounter(c),"friendly point pair "+msg);
        float Base(CharacterId id,StatsEnumerated stat)=>w.Characters.Cold(id.Slot)!.Stats!.Stored(stat);
        float Together(StatsEnumerated stat)=>Base(a,stat)+Base(b,stat);
        var tracked=new[]{StatsEnumerated.MartialArts,StatsEnumerated.Dodge,StatsEnumerated.Dexterity,StatsEnumerated.Toughness,StatsEnumerated.Strength};
        // Native unarmed Strength training requires carrying weight.
        foreach(var id in new[]{a,b}) w.Characters.Cold(id.Slot)!.Fighter!.EncumbranceFactor=.7f;
        var initial=tracked.Select(Together).ToArray();
        var pairA=Spawn("Deng",1500,true);
        var pairB=Spawn("Hu",1510,true);
        var second=school.Trained(w,pairA)!;
        school.EncounterAction(w,pairA,second,0,pairB);
        check(school.InEncounter(a) && school.InEncounter(pairA),"two active light spars");
        bool animated=false,secondAnimated=false;
        for(int t=0;t<2400 && (school.InEncounter(a) || school.InEncounter(pairA));t++) {
            w.RunTick();
            secondAnimated|=school.Pose(w,pairA,w.Tick)!=null || school.Pose(w,pairB,w.Tick)!=null;
            animated|=school.Pose(w,a,w.Tick)!=null || school.Pose(w,b,w.Tick)!=null;
        }
        check(secondAnimated && !school.InEncounter(pairB) && second.Experience==1 && school.Trained(w,pairB)!.Experience==1,"parallel pair completes independently");
        w.Characters.Remove(pairA);w.Characters.Remove(pairB);
        check(animated && !school.InEncounter(a) && d.Experience==1 && school.Trained(w,b)!.Experience==1,"animated nonlethal practice");
        check(!w.Characters.Cold(a.Slot)!.InCombat && !w.Characters.Cold(b.Slot)!.InCombat && w.Characters.Previous[b.Slot].Health==100,"no real aggression");
        foreach(var stat in tracked) {
            var start=initial[Array.IndexOf(tracked,stat)];
            Console.WriteLine($"Unarmed spar combined {stat}: {start} -> {Together(stat)}");
            check(Together(stat)>start,"actual unarmed XP "+stat);
        }
        w.RunTicks(30); // Let the last native footwork step settle.
        Act(1); Act(4);
        check(!school.InEncounter(b) && d.Experience==1,"stop without rewards");
        check(w.TakeMessages().Contains("Bout interrupted."),"player sees interrupted spar");
        // A school drill interrupted by a player request should be silent.
        using(var drillWorld=new World(new WorldSettings{Seed=43,PublishSnapshots=false},arena,new ITickSystem[]{new Path()})) {
            var drills=drillWorld.SystemOf<Path>()!;
            var field=HarmonyLib.AccessTools.Field(typeof(Path),"match");
            var spar=Activator.CreateInstance(field.FieldType,new object[]{a,b,0,2,0L});
            HarmonyLib.AccessTools.Method(typeof(Path),"StartPair").Invoke(drills,new object[]{spar!});
            HarmonyLib.AccessTools.Method(typeof(Path),"EndMatch").Invoke(drills,new object[]{drillWorld,spar!,true});
            check(!drillWorld.TakeMessages().Contains("Bout interrupted."),"unrelated drill cancellation is silent");
        }
        // Restore the fixture for the independent close-range consent tests.
        var positions=(CharacterHot[])HarmonyLib.AccessTools.Field(typeof(CharacterTable),"_previous").GetValue(w.Characters)!;
        positions[a.Slot].Position=new(1000,150,1000);positions[b.Slot].Position=new(1011,150,1000);positions[c.Slot].Position=new(1014,150,1000);
        string challengeStart=Act(2);
        check(school.InEncounter(c),"challenge chooses non-squad martial artist "+challengeStart+" "+w.Characters.Previous[a.Slot].Position+" "+w.Characters.Previous[c.Slot].Position);
        school.Inputs(w,new[]{new Intent(a,Move.Toggle,0){Tick=w.Tick},new Intent(a,Move.Draw,0){Tick=w.Tick}});
        check(school.Markers(w)?.PointBout==true,"direct mode suppresses real attacks");
        Act(4);
        check(d.Experience==1,"cancelled challenge awards no practice");
        check(Act(5).Contains("Han"),"lethal confirmation identifies exact opponent");
        w.Characters.Remove(c);
        var other=Spawn("Replacement",1014,false);
        check(Act(5).Contains("Replacement") && !w.Characters.Cold(other.Slot)!.InCombat,"new generation requires new consent");
        school.Inputs(w,new[]{new Intent(a,Move.Toggle,0){Tick=w.Tick}});
        w.Characters.Remove(other);
        var watch=Spawn("Watch",963,false);
        var patrol=Spawn("Patrol",950,false);
        w.Characters.Cold(watch.Slot)!.NpcClass=FundamentalType.LawEnforcement;
        w.Characters.Cold(patrol.Slot)!.NpcClass=FundamentalType.Military;
        var distant=Spawn("Walker",1100,false);
        w.GameHours=5*24; w.RunTicks(3);
        w.Commands.Enqueue(new Intent(a,Move.Enter,0){Tick=w.Tick}); w.RunTick();
        string info=((JournalView)school.Publish(w)!).Feedback;
        check(!school.InEncounter(watch) && !school.InEncounter(patrol),"idle watch and patrol must not be recruited as tournament opponents");
        check(school.InEncounter(distant),"tournament staging "+info);
        for(int i=0;i<400 && school.Pose(w,a,w.Tick)==null;i++) w.RunTick();
        check(school.Pose(w,a,w.Tick)!=null && school.InEncounter(distant) && Vector3.Distance(w.Characters.Previous[a.Slot].Position,w.Characters.Previous[distant.Slot].Position)<20,
            "tournament approach "+w.Characters.Previous[distant.Slot].Position);
        check(school.Ground is {Mats.Length:2,Banners.Length:4},"marked tournament grounds");
        // A passing crowd nudged a stationary finalist just over 20 units away.
        var previous=(CharacterHot[])HarmonyLib.AccessTools.Field(typeof(CharacterTable),"_previous").GetValue(w.Characters)!;
        previous[distant.Slot].Position=previous[a.Slot].Position+new Vector3(22,0,0);
        w.RunTick();
        check(school.InEncounter(distant) && d.Round==0,"crowd displacement is not a forfeit");
        for(int i=0;i<250 && school.InEncounter(distant) &&
            ((school.Pose(w,a,w.Tick)==null && school.Pose(w,distant,w.Tick)==null) || Vector3.Distance(w.Characters.Previous[a.Slot].Position,w.Characters.Previous[distant.Slot].Position)>=20);i++) w.RunTick();
        check(school.InEncounter(a) && Vector3.Distance(w.Characters.Previous[a.Slot].Position,w.Characters.Previous[distant.Slot].Position)<20,
            "displaced entrant walks back into range "+w.Characters.Previous[a.Slot].Position+" "+w.Characters.Previous[distant.Slot].Position+" "+string.Join("/",w.TakeMessages().TakeLast(5)));
        Act(4);
        check(!school.InEncounter(a) && d.Round==-1 && w.Player.Money==purse,"withdraw during play forfeits");
        w.GameHours=7*24; w.RunTicks(31);
        check(school.Ground==null,"grounds cleared after tournament");
        check(!w.Characters.Cold(watch.Slot)!.InCombat && !w.Characters.Cold(patrol.Slot)!.InCombat,"no town aggression after forfeit");
        w.Characters.Remove(watch); w.Characters.Remove(patrol);
        w.Characters.Remove(distant);
        w.GameHours=15*24;
        int beforeFame=d.Fame;
        foreach(var s in Realm.CombatStats) w.Characters.Cold(a.Slot)!.Stats![s]=100;
        for(int round=1;round<=3;round++) {
            var challenger=Spawn("Visitor "+round,1011+round,false);
            foreach(var s in Realm.CombatStats) w.Characters.Cold(challenger.Slot)!.Stats![s]=1;
            w.RunTicks(2);
            var notice=Act(3);
            check(school.InEncounter(challenger),"distinct opponent "+round+" / "+notice);
            for(int tick=0;tick<3200 && school.InEncounter(a);tick++) w.RunTick();
            check(d.Round==round,"completed tournament round "+round+" / "+d.Round);
        }
        var again=school.EncounterAction(w,b,school.Trained(w,b)!,3);check(again.Contains("crowned"),"open rounds cannot crown a second champion "+again);
        check(d.Medals==1 && Act(3).Contains("Already"),"medal and no repeat entry");
        check(w.Player.Money==purse+10000 && d.Fame>=beforeFame+21,"champion purse plus individual fame and wins");
        check(Path.SettleRound(w,a,d,true)=="" && w.Player.Money==purse+10000,"no duplicate gold");
        foreach(var (round,cats,fame,terminal) in new[]{(0,0,0,-1),(1,2500,4,-3),(2,5000,8,-2)}) {
            d.Round=round;
            long balance=w.Player.Money;
            int reputation=d.Fame;
            var result=Path.SettleRound(w,a,d,false);
            check(d.Round==terminal && w.Player.Money==balance+cats && d.Fame==reputation+fame,"placement after loss "+round);
            check((cats==0?result=="":result.Contains(cats.ToString())) && Act(3).Contains("Already"),"placement notice and lockout");
            check(Path.SettleRound(w,a,d,false)=="" && w.Player.Money==balance+cats,"no duplicate payout");
        }
        var npc=Spawn("Champion",1013,false);
        var n=school.Trained(w,npc)!;
        foreach(int number in new[]{0,1,3,4,5}) {
            n.Event=number; n.Round=0; n.Qi=7;
            for(int j=0;j<3;j++) Path.SettleRound(w,npc,n,true);
            check(n.Qi==7,"tournament victories and medals grant no Qi");
            check(n.HasTitle(2)==(number==5),"three consecutive NPC championships, skipped meet resets");
        }
        check(n.Fame==75 && n.Medals==5 && w.Player.Money==purse+17500,"NPC earns fame without crediting player");
        using var saved=new System.IO.MemoryStream();
        school.Write(saved); saved.Position=0; school.Read(saved); school.Ready(w,true);
        d=school.Trained(w,a)!;
        check(d.Round==-2 && d.Medals==1 && d.Silver==1 && d.Bronze==1 && w.Player.Money==purse+17500,"podium history survives reload");
        check(Act(3).Contains("Already") && w.Player.Money==purse+17500,"reload cannot repeat prize");
        d.BoutWins=10; d.Fame=100; w.Player.Selection.Add(a);
        w.GameHours=25*24; w.RunTicks(95);
        check(d.Invited==2 && d.Challenger!=0 && !school.InEncounter(a),"veteran challenge and invitation require player acceptance");
        school.JianghuAction(w,a,d,8);
        check(school.InEncounter(a) && d.Challenger==0,"accepted veteran challenge");
        Act(4);
        var pupil=Spawn("Pupil",1060,false);
        w.RunTicks(3);
        var pupilMessage=school.AcceptPupil(w,a,d);
        check(pupilMessage.Contains("accepts"),"hero recruits independent pupil "+pupilMessage);
        check(school.TournamentSite(w,out _),"NPC venue");
        school.LocalContest(w,school.Ground!);
        var contenders=new System.Collections.Generic.List<Disciple>();
        for(int i=0;i<w.Characters.HighWater;i++) {
            if(!w.Characters.Previous[i].Alive) continue;
            var contender=w.Characters.IdOf(i);
            if(school.InEncounter(contender)) {
                foreach(var skill in Realm.CombatStats) w.Characters.Cold(i)!.Stats![skill]=contenders.Count==0?100:20;
                contenders.Add(school.Trained(w,contender)!);
            }
        }
        check(contenders.Count==2 && contenders.All(x=>x.Npc),"pair of loaded NPCs enters the ring");
        w.RunTicks(2300);
        check(contenders.Count(x=>x.Round==1)==1 && contenders.Count(x=>x.Round==-1)==1 &&
              w.Player.Money==purse+17500,$"NPC win and elimination use shared tournament rules {contenders[0].Round} {contenders[1].Round} {w.Player.Money}");
        var speaker=school.Trained(w,pupil)!;
        speaker.NpcOffice=6; speaker.Standing=3; speaker.SectId=Order.All[0].Id;
        w.RunTicks(91);
        check(d.Audiences==1,"legend recognized by nearby leader");
        var hunted=Spawn("Outlaw",5000,true);
        var outlaw=school.Trained(w,hunted)!;
        outlaw.Notoriety=16;
        var hunter=Spawn("Renamed pursuer",5018,false);
        w.Characters.Cold(hunter.Slot)!.RecordId="14506-gamedata.base";
        w.RunTicks(92);
        check(outlaw.NextPursuit>w.GameHours,"loaded bounty hunter responds to Red Notice outside town");

        w.GameHours=35*24;
        var guard=Spawn("Watch",967,false);
        w.Characters.Cold(guard.Slot)!.NpcClass=FundamentalType.LawEnforcement;
        w.RunTicks(35);
        var maker=data.Manufacturers.First(m=>m.Models.Any(x=>x.Level==50));
        var steel=data.WeaponMaterial(maker.Models.First(x=>x.Level==50).ModelStringId)!;
        w.Characters.Cold(a.Slot)!.Fighter=new Fighter(WeaponInstance.Create(.5f,data.Weapon("476-gamedata.base")!,maker,steel,data.Constants),[]);
        void OrderFight(Move move,Gate side=0) {
            Vector3? aim=null;
            if(school.InEncounter(a)) {
                var rival=Enumerable.Range(0,w.Characters.HighWater).First(i=>i!=a.Slot && school.InEncounter(w.Characters.IdOf(i)));
                aim=Vector3.Normalize(w.Characters.Previous[rival].Position-w.Characters.Previous[a.Slot].Position);
            }
            w.Commands.Enqueue(new Intent(a,move,side){Tick=w.Tick,Field=aim});
        }
        OrderFight(Move.Toggle); OrderFight(Move.Draw); OrderFight(Move.Enter);
        w.RunTick();
        check(school.InEncounter(a) && school.Markers(w)?.PointBout==true,"directional entry");
        bool swing=false,blockSeen=false;
        for(int tick=0; tick<3200 && school.InEncounter(a);tick++) {
            if(school.Markers(w) is {} marker) {
                swing|=marker.Strike!=Gate.None;
                blockSeen|=marker.Block>0;
                if(marker.Incoming.Length>0) OrderFight(Move.Guard,marker.Incoming[0].Required);
                else if(blockSeen && tick%6==0) OrderFight(Move.Strike,Gate.Left);
                if(!blockSeen && swing) throw new Exception("auto attack before player input");
            }
            if(school.InEncounter(guard) || w.Characters.Cold(guard.Slot)!.InCombat ||
               w.Characters.Cold(a.Slot)!.InCombat || w.Characters.Previous[a.Slot].Health!=100)
                throw new Exception("direct tournament caused real combat, guard intervention or injury");
            w.RunTick();
        }
        check(swing && blockSeen && d.Round==1 && !school.InEncounter(a),$"directional tournament swing {swing}, block {blockSeen}, round {d.Round} "+string.Join("/",w.TakeMessages().TakeLast(10)));
        OrderFight(Move.Release);
        w.RunTick();
        var duelist=Spawn("Armed student",8000,true);
        var peer=Spawn("Rival",8010,false);
        var bystander=Spawn("Guard",7990,false);
        w.Characters.Cold(bystander.Slot)!.NpcClass=FundamentalType.LawEnforcement;
        var blade=WeaponInstance.Create(.5f,data.Weapon("476-gamedata.base")!,maker,steel,data.Constants);
        foreach(var who in new[]{duelist,peer}) w.Characters.Cold(who.Slot)!.Fighter=new Fighter(blade,[]);
        {
            var testPupil=new Disciple{Rank=1};
            var expert=new Disciple{Rank=7};
            var teacherStats=w.Characters.Cold(peer.Slot)!.Stats!;
            var learner=w.Characters.Cold(duelist.Slot)!;
            var armed=learner.Fighter;
            teacherStats[blade.Skill]=100;
            int sword=Path.Guidance(w,duelist,testPupil,peer,expert);
            learner.Fighter=null;
            int fists=Path.Guidance(w,duelist,testPupil,peer,expert);
            learner.Fighter=armed;
            teacherStats[blade.Skill]=40;
            var juniorTeacher=new Disciple{Rank=2};
            check(sword==11 && fists==0 && Path.Guidance(w,duelist,testPupil,peer,juniorTeacher)==0,
                "weapon lead qualifies, unrelated weapon and realm alone do not "+sword+"/"+fists);
            teacherStats[blade.Skill]=41;
            check(Path.Guidance(w,duelist,testPupil,peer,juniorTeacher)==2 &&
                  Path.Guidance(w,duelist,testPupil,peer,expert)==7,"realm scales guidance once the teacher has relevant expertise");
            teacherStats[blade.Skill]=40;
        }
        w.RunTicks(15);
        var trainee=school.Trained(w,duelist)!;
        var rel=population.Relations.Get(0,1);
        var peerStudent=school.Trained(w,peer)!;
        trainee.Qi=peerStudent.Qi=0;
        string challenge=school.EncounterAction(w,duelist,trainee,2,peer);
        check(school.InEncounter(peer),"armed challenge "+challenge);
        void Input(Move move,Gate side=0)=>w.Commands.Enqueue(new Intent(duelist,move,side){Tick=w.Tick,Field=-Vector3.UnitX});
        Input(Move.Toggle); Input(Move.Draw);
        var before=Base(duelist,StatsEnumerated.MeleeAttack);
        bool missed=false;
        for(int tick=0;tick<170 && school.InEncounter(peer);tick++) {
            if(tick==65) Input(Move.Strike,Gate.Left);
            w.RunTick();
            if(school.Markers(w)?.Contact=="MISS") {missed=true;break;}
        }
        check(missed && Base(duelist,StatsEnumerated.MeleeAttack)==before &&
              Base(bystander,StatsEnumerated.Toughness)==40,"swing aimed away misses, cannot train on bystander");
        Input(Move.Release);
        for(int tick=0;tick<3600 && school.InEncounter(peer);tick++) {
            w.RunTick();
            foreach(var who in new[]{duelist,peer,bystander})
                if(w.Characters.Cold(who.Slot)!.InCombat || combat.StateOf(who).Fighting || w.Characters.Previous[who.Slot].Health!=100)
                    throw new Exception("friendly challenge leaked a target or injury");
        }
        check(trainee.Qi==0 && peerStudent.Qi==0,"neither challenge participant gets free Qi");
        check(!school.InEncounter(peer) && population.Relations.Get(0,1)==rel &&
            trainee.BoutWins+school.Trained(w,peer)!.BoutWins==1,"challenge complete without hostility");
        foreach(var stat in new[]{StatsEnumerated.MeleeAttack,StatsEnumerated.MeleeDefence,blade.Skill,StatsEnumerated.Toughness,StatsEnumerated.Dexterity}) {
            Console.WriteLine($"Challenge {stat}: player 40 -> {Base(duelist,stat)}, NPC 40 -> {Base(peer,stat)}");
            check(Base(duelist,stat)>40 && Base(peer,stat)>40 && Base(bystander,stat)==40,"armed XP only for participants "+stat);
        }
        {
            var stronger=Spawn("Veteran",8400,true);
            var weaker=Spawn("Junior",8410,false);
            var strong=school.Trained(w,stronger)!;
            var weak=school.Trained(w,weaker)!;
            var actor=w.Characters.Cold(stronger.Slot)!;
            check(Path.CombatLevel(actor,strong)==48,"realm is counted once");
            actor.Fighter=new Fighter(blade,[]);
            check(Path.CombatLevel(actor,strong)==48,"weapon swaps cannot change the eligibility level");
            strong.Rank=2; strong.Policy=3;
            check(Path.CombatLevel(w.Characters.Cold(stronger.Slot),strong)>Path.CombatLevel(w.Characters.Cold(weaker.Slot),weak),"suppression cannot fake a low level");
            void Strike(CharacterId actor,CharacterId target)=>school.HitResolved(w,new CombatHit{
                Intended=true,Attacker=actor,Victim=target,VictimWasAlive=true,Source=CombatHitSource.Melee});
            Strike(stronger,weaker); Strike(weaker,stronger);
            check(strong.CombatProgress==.1f && weak.CombatProgress==1.25f,"weaker contacts give a tenth, eight points stronger gives a quarter bonus");
            foreach(var skill in Realm.CombatStats)w.Characters.Cold(weaker.Slot)!.Stats![skill]=80;
            Strike(stronger,weaker);
            check(strong.CombatProgress==1.6f,"highly skilled lower realm earns the maximum opponent bonus");
            w.Characters.Remove(stronger); w.Characters.Remove(weaker);
        }
        var boxer=Spawn("Boxer",9000,true);
        var partner=Spawn("Practice partner",9009,true);
        w.RunTicks(10);
        var startBoxing=school.EncounterAction(w,boxer,school.Trained(w,boxer)!,0,partner);
        check(school.InEncounter(partner),"squad practice "+startBoxing);
        void Punch(Move move,Gate side=0)=>w.Commands.Enqueue(new Intent(boxer,move,side){Tick=w.Tick,Field=Vector3.UnitX});
        Punch(Move.Toggle); Punch(Move.Draw);
        w.RunTicks(60);
        check(Base(boxer,StatsEnumerated.MartialArts)==40,"no unarmed auto-swing in V");
        for(int t=0;t<900 && school.InEncounter(boxer);t++) {
            if(t%5==0) Punch(Move.Strike,Gate.Left);
            w.RunTick();
        }
        check(!school.InEncounter(boxer) && Base(boxer,StatsEnumerated.MartialArts)>40 &&
              Base(partner,StatsEnumerated.Toughness)>40 && w.Characters.Previous[partner.Slot].Health==100,
              "direct unarmed hits train both squadmates without injuries");
        Punch(Move.Release); w.RunTick();
        for(int i=0;i<24;i++) {
            var x=Spawn("Novice",9700+100*i,true);
            var y=Spawn("Senior",9709+100*i,true);
            var xc=w.Characters.Cold(x.Slot)!;
            var yc=w.Characters.Cold(y.Slot)!;
            if(i%3!=0) foreach(var stat in Realm.CombatStats) xc.Stats![stat]=1;
            if(i%3==2) (i<12?xc:yc).Orders|=Meitou.Simulation.Player.CharacterOrders.Block;
            if(i>=12) xc.Fighter=new Fighter(blade,[]);
            if(i%12>=6) yc.Fighter=new Fighter(blade,[]);
            foreach(var stat in Realm.CombatStats) yc.Stats![stat]=90;
            w.RunTicks(5);
            var xOrders=xc.Orders; var yOrders=yc.Orders;
            var notice=school.EncounterAction(w,x,school.Trained(w,x)!,i/3%2,y);
            check(school.InEncounter(x),notice); int l=0,r=0;
            for(int t=0;t<1800 && school.InEncounter(x);t++){
                var swings=school.SparSwings;
                l=swings.Item1;r=swings.Item2;
                w.RunTick();
            }
            check(l>0 && r>0 && !school.InEncounter(x),$"spar {i} both attack and finish {l}:{r}");
            check(xc.Orders==xOrders && yc.Orders==yOrders && !xc.InCombat && !yc.InCombat &&
                  w.Characters.Previous[x.Slot].Health==100 && w.Characters.Previous[y.Slot].Health==100,
                  $"spar {i} preserves squad orders and health");
        }
        foreach(bool challengeOnly in new[]{false,true})
        for(int weapon=0;weapon<2;weapon++)
        foreach(int skill in new[]{1,40,80})
        for(int kind=challengeOnly?2:0;kind<(challengeOnly?3:2);kind++) {
            var times=new System.Collections.Generic.List<float>(); float high=0;
            for(int trial=0;trial<20;trial++){
                var x=Spawn("Test A",14000,true);
                var y=Spawn("Test B",14009,kind!=2);
                foreach(var f in new[]{x,y}) {
                    var actor=w.Characters.Cold(f.Slot)!;
                    foreach(var stat in Realm.CombatStats)actor.Stats![stat]=skill;
                    if(weapon==1)actor.Fighter=new Fighter(blade,[]);
                }
                w.RunTicks(3);
                var dx=school.Trained(w,x)!;
                long begin=w.Tick;
                school.EncounterAction(w,x,dx,kind,y);
                for(int tick=0;tick<3800 && school.InEncounter(x);tick++) w.RunTick();
                foreach(var f in new[]{x,y}) high=Math.Max(high,Realm.CombatStats.Where(stat=>stat!=StatsEnumerated.Athletics).Sum(stat=>Math.Max(0,Base(f,stat)-skill)));
                if(dx.CombatProgress>0)times.Add((w.Tick-begin)*w.TickSeconds);
                w.Characters.Remove(x);w.Characters.Remove(y);
            }
            check(times.Count==20 && times.Min()>=(kind==0?18:kind==1?36:42),"all timed bouts finish after the bell");
            check(high<=(kind==0?.0501f:kind==1?.1501f:.3001f),"combined contact skill cap for each participant");
            times.Sort();
            Console.WriteLine($"PACE armed={weapon} level={skill} kind={kind} n={times.Count} high={high:F6} median={(times[9]+times[10])/2:F2} mean={times.Average():F2} range={times.First():F2}-{times.Last():F2}");
        }
        // Repeated practice with the same sect peer, no supplied Qi between bouts.
        foreach(int kind in new[]{0,1}) {
            var x=Spawn("Practice A",13000+100*kind,true);
            var y=Spawn("Practice B",13009+100*kind,true);
            w.RunTicks(3);
            var dx=school.Trained(w,x)!;var dy=school.Trained(w,y)!;
            dx.Standing=dy.Standing=1;
            dx.SectId=dy.SectId=Order.All[0].Id;
            dx.Qi=dy.Qi=36;
            float Skills()=>tracked.Sum(stat=>Base(x,stat)+Base(y,stat));
            float startSkills=Skills();
            int completed=0;
            for(int attempt=0;attempt<10;attempt++) {
                string result=school.EncounterAction(w,x,dx,kind,y);
                if(!school.InEncounter(x)) {
                    check(result.Contains("Qi"),"exhaustion explains the missing Qi");
                    break;
                }
                for(int tick=0;tick<1800 && school.InEncounter(x);tick++) w.RunTick();
                check(!school.InEncounter(x),"repeat practice finishes");
                completed++;
                w.RunTicks(24);
                if(completed==1)Console.WriteLine($"Practice {kind} first: delta={Skills()-startSkills:F4} Qi={dx.Qi}/{dy.Qi} XP={dx.Experience}");
            }
            Console.WriteLine($"Practice {kind} completed={completed} delta={Skills()-startSkills:F4} Qi={dx.Qi}/{dy.Qi} XP={dx.Experience}");
            int cost=kind==0?6:12;
            check(completed==36/cost && dx.Qi==0 && dy.Qi==0,"each participant funds every bout exactly once");
            check(dx.Experience==Math.Min(6,dx.DrillLimit) && dy.Experience==Math.Min(6,dy.DrillLimit),"same sect has no extra live XP");
            check(Skills()>startSkills && Skills()-startSkills<2,"native combat practice is reduced");
            dx.Qi=12;dy.Qi=11;
            check(school.EncounterAction(w,x,dx,1,y).Contains("Qi") && !school.InEncounter(x) &&
                dx.Qi==12 && dy.Qi==11,"no hard to light fallback or partial charge");
            dy.Qi=12;
            school.EncounterAction(w,x,dx,kind,y);
            school.EncounterAction(w,x,dx,4);
            check(dx.Qi==12 && dy.Qi==12,"no charge before contact");
            school.EncounterAction(w,x,dx,kind,y);
            for(int tick=0;tick<900 && dx.Qi==12;tick++) w.RunTick();
            check(school.InEncounter(x) && dx.Qi==12-cost && dy.Qi==12-cost,"pay on first contact");
            school.EncounterAction(w,x,dx,4);
            check(dx.Qi==12-cost && dy.Qi==12-cost,"cancelling after contact never refunds Qi");
            w.Characters.Remove(x);w.Characters.Remove(y);
        }
        // Separate human clans can request a bout but only the recipient can confirm.
        w.Player.Faction=0;
        var roster=w.Players;
        roster.Mode=Meitou.Simulation.Player.PlayerMode.FreeClans;
        var clan=(Meitou.Simulation.Player.PlayerFaction)HarmonyLib.AccessTools.Method(roster.GetType(),"AddFaction").Invoke(roster,[1])!;
        var guest=(Meitou.Simulation.Player.PlayerSeat)HarmonyLib.AccessTools.Method(roster.GetType(),"AddSeat",[clan.GetType()]).Invoke(roster,[clan])!;
        var red=Spawn("Red",12000,true);
        var blue=Spawn("Blue",12008,true);
        w.Characters.Cold(blue.Slot)!.Faction=1;
        w.RunTicks(3);
        var initiator=school.Trained(w,red)!;
        var recipient=school.Trained(w,blue)!;
        school.EncounterAction(w,red,initiator,0,blue);
        check(!school.InEncounter(blue),"direct clan spar cannot skip consent");
        var ask=Path.SocialVerb(red,blue,10,w.Tick);
        var sent=school.Social(w,red,initiator,ask);
        check(sent.Contains("sent") && !school.InEncounter(blue),"invitation before exchange "+sent);
        var accept=Path.SocialVerb(blue,red,24,w.Tick) with {Seat=guest.Id};
        school.Social(w,blue,recipient,accept with {Destination=99});
        check(!school.InEncounter(red),"stale acceptance ignored");
        int beforeConsent=initiator.Qi;
        check(beforeConsent==20 && recipient.Qi==20,"unaccepted invitation costs nothing");
        string answer=school.Social(w,blue,recipient,accept);
        check(school.InEncounter(red) && school.InEncounter(blue),"mutual cross-clan spar "+answer);
        school.EncounterAction(w,blue,recipient,4);
        school.Social(w,blue,recipient,accept);
        check(!school.InEncounter(red),"accepted invitation consumed");
        w.Characters.Cold(blue.Slot)!.Stats![StatsEnumerated.MeleeAttack]=80;
        var mentor=school.Social(w,red,initiator,ask with {Page=3});
        check(mentor.Contains("sent") && initiator.Teacher==0,"no cross-clan master until accepted "+mentor);
        var reply=school.Social(w,blue,recipient,accept with {Destination=3});
        check(initiator.Teacher!=0 && initiator.Teacher==w.Characters.Cold(blue.Slot)!.LastingId.Value,"accepted human master "+reply);
        long prior=w.Player.Money;
        var purseBlue=clan.Money;
        recipient.Round=2;
        Path.SettleRound(w,blue,recipient,true);
        check(clan.Money==purseBlue+10000 && w.Player.Money==prior,"champion receives own clan prize");
    }
}


sealed partial class Path {
    internal (int,int) SparSwings=>(bouts.FirstOrDefault()?.One.AttackSeq??0,bouts.FirstOrDefault()?.Two.AttackSeq??0);
}
