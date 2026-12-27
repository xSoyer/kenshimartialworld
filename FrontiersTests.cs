using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data;
using Meitou.Data.World;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Factions;
namespace FourGates;
static class FrontiersTests {
    static void Escort(GameDatabase db,Action<bool,string> check) {
        var order=Order.All[0];
        var factions=new[]{new FactionData{Id=FactionData.PlayerId,Name="Player"},new FactionData{Id=order.Id,Name="Court"},new FactionData{Id=Order.All[1].Id,Name="Sun"}};
        TownSite At(int i,float x)=>new(i,new TownData{Id=Order.All[i].Seat.town,Name=Order.All[i].Seat.city,
            Type=TownType.Town,IsPublic=true,TownRadiusMult=.04f},new(x,150,1000),default);
        var map=new PopulationData{Db=db,Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions),
            Sites=[At(0,1000),At(1,1300)],SiteFactions=[1,2]};
        using var pop=new PopulationSystem(map);
        var path=new Path();
        var nav=new OpenGroundWalkability((_,_)=>150);
        using var w=new World(new WorldSettings{PublishSnapshots=false},nav,[new MovementSystem(new PathService(nav,true)),path,pop]);
        CharacterId Spawn(float x,bool pc=false) {
            var c=new CharacterCold{Stats=new CharacterStats(),IsPlayer=pc,Faction=pc?0:1,RecordId=x==1008?order.Registrar:pc?"":"fourgates-supply-caravan-porter"};
            return w.Characters.Spawn(new CharacterHot{Position=new(x,150,1000),Health=100,MaxSpeed=65,WalkSpeed=30},c,w.Tick);
        }
        var id=Spawn(1000,true); Spawn(1008);
        var d=new Disciple{Standing=1,SectId=order.Id,Sect=order.Name};
        path.Seed(w,id,d);
        w.RunTicks(2);
        string Act(int n)=>path.FieldAction(w,id,d,n);
        Act(FieldDuty.Shield);
        check(d.Field.Kind==0,"Court cannot claim Sun service");
        Act(FieldDuty.CircuitRide);
        check(d.Field.Kind==FieldDuty.CircuitRide,"Court gets road inspection");
        Act(FieldDuty.Cancel); w.GameHours+=3;
        var note=Act(20);
        check(d.Field.Kind==20 && d.Field.City==1,"escort offered "+note);
        var p=w.Platoons.All.Single(x=>x.HoldOwner=="fourgates");
        check(p.Size==3,"three travellers");
        var squad=new Squad{Id=480,TemplateId=p.TemplateId,Faction=1};
        w.Squads.Add(squad); p.SquadId=squad.Id;
        for(int j=0;j<3;j++) squad.Members.Add(Spawn(1010+j));
        squad.Leader=squad.Members[0];
        void Walk(float x) {
            w.Commands.Enqueue(new MoveOrder([id],new Vector3(x,150,1000)){Tick=w.Tick}); w.RunTicks(540);
        }
        void Reload() {
            using var stream=new MemoryStream();
            path.Write(stream); stream.Position=0; path.Read(stream); path.Ready(w,true);
            d=path.Trained(w,id)!;
        }
        Reload();
        Act(21); check(d.Deeds==0 && !d.Field.Delivered,"no early caravan payout");
        w.RunTicks(35);
        check(squad.Members.All(m=>w.Characters.Cold(m.Slot) is {Guarding:false} porter &&
            porter.FollowOrder==id && w.Characters.Previous[m.Slot].Task==(byte)CharacterTask.Follow),
            "porters use native following without bodyguard orders");
        Walk(1300);
        check(d.Field.Delivered && !p.Held && squad.Members.All(m=>w.Characters.Previous[m.Slot].Position.X>1200),"all porters physically arrive");
        check(squad.Members.All(m=>w.Characters.Cold(m.Slot)!.FollowOrder.IsNone),"delivery clears follow targets");
        Reload();
        Act(21); check(d.Deeds==0,"no remote reward");
        Walk(1000); Act(21); Act(21);
        check(d.Deeds==15 && d.Field.Kind==0,"caravan rewarded once at home");
        w.GameHours+=7;
        Act(20); Act(22);
        check(d.Deeds==15 && !w.Platoons.All.Any(x=>x.Held),"abandon releases caravan");
    }
    internal static void Run(GameDatabase db,Action<bool,string> check,bool coop=false) {
        Escort(db,check);
        var race=RaceData.From(db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
        FactionData[] factions=[new(){Id=FactionData.PlayerId,Name="Player"},new(){Id=Order.All[0].Id,Name="Court"},new(){Id=Order.All[1].Id,Name="Sun"}];
        TownSite Seat(int i,float x)=>new(i,new TownData{Id=Order.All[i].Seat.town,Name=Order.All[i].Seat.city,
            Type=TownType.Town,IsPublic=true,TownRadiusMult=.04f},new(x,150,1000),default);
        var house=new TownBuilding("home","3384-TwoStorey.mod","Liu's house",new Vector3(1310,150,1040),0,false,false,[]){
            RuntimeKey="home",OwnerFactionId=FactionData.PlayerId};
        TownBuilding Chapter(int i,float x)=>new TownBuilding("hall"+i,"3384-TwoStorey.mod","Chapter",new(x,150,1000),0,false,false,[]){
            RuntimeKey="hall"+i,ResidentsTemplate=Order.All[i].Chapter};
        var p=new PopulationData{Db=db,Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions),
            Sites=[Seat(0,1000) with { Buildings=[Chapter(0,1000)] },Seat(1,1300) with { Buildings=[house,Chapter(1,1300)] }],SiteFactions=[1,2]};
        p.Relations.PlayerFaction=0;
        using var pop=new PopulationSystem(p);
        var path=new Path();
        var nav=new OpenGroundWalkability((_,_)=>150);
        using var w=new World(new WorldSettings{PublishSnapshots=false},nav,[new MovementSystem(new PathService(nav,true)),path,pop]);
        CharacterId Spawn(string name,int faction,float x,Disciple d) {
            var c=new CharacterCold{Name=name,Race=race,Medical=MedicalState.Create(race,40),Stats=new CharacterStats(),
                Fighter=new Fighter(null,[]),Faction=faction,IsPlayer=faction==0};
            var id=w.Characters.Spawn(new CharacterHot{Position=new(x,150,1000),Health=100,MaxSpeed=65,WalkSpeed=30},c,w.Tick);
            path.Seed(w,id,d); return id;
        }
        var d=new Disciple{Rank=2,Standing=4,SectId="player",Sect="Crane",Closed=true,Deeds=30};
        d.BeginLineage(new Design("Crane Fist",5,0,1));
        var me=Spawn("Liu",0,1000,d);
        var escort=Spawn("Courier",1,1010,new Disciple{Rank=1});
        var foe=Spawn("Rival",2,1310,new Disciple{Rank=1});
        w.TellReady(false); w.RunTicks(3);
        string Act(int a)=>path.FrontierAction(w,me,d,a);
        void Walk(float x) {
            w.Commands.Enqueue(new MoveOrder([me],new Vector3(x,150,1000)){Tick=w.Tick}); w.RunTicks(480);
        }
        void Reload() {
            using var stream=new MemoryStream();
            path.Write(stream); stream.Position=0; path.Read(stream); path.Ready(w,true);
            d=path.Trained(w,me)!;
        }
        long before=w.Player.Money;
        Act(5); var escortNote=Act(0);
        check(d.Subject==w.Characters.Cold(escort.Slot)!.LastingId.Value && d.Subject!=0,"escort names one person "+escortNote);
        Reload();
        Walk(1300);
        check(d.Delivered && w.Characters.Previous[escort.Slot].Position.X>1200,"physical escort "+
            w.Characters.Previous[me.Slot].Position+" "+w.Characters.Previous[escort.Slot].Position);
        Act(3); Act(3);
        check(w.Player.Money==before+3500 && d.AssignmentKind==0,"single payout");
        Walk(1000); w.GameHours+=13;
        Act(1); w.RunTicks(160);
        check(!d.Delivered,"no remote scouting");
        Walk(1300); check(d.Delivered,"local surveillance");
        Walk(1000); Act(3); check(w.Player.Money==before+5300,"scout report");
        w.GameHours+=13;
        Act(2); check(d.AssignmentKind==0,"no friendly assassination");
        Act(6); check(!p.Relations.AtWar(2,0),"confirmation first");
        Act(6); check(p.Relations.AtWar(2,0) && p.Relations.IsHostile(2,0),"native war");
        Act(2); Walk(1300); var note=Act(8);
        check(d.Subject==w.Characters.Cold(foe.Slot)!.LastingId.Value,"mark real rival "+note);
        Reload();
        var unrelated=Spawn("Unrelated",2,1330,new Disciple{Rank=1});
        path.Died(w,new CharacterDeath(w.Tick,unrelated,"",2,0,default,DeathSite.Melee,me,0));
        check(!d.Delivered,"another victim cannot complete an assassination");
        path.Died(w,new CharacterDeath(w.Tick,foe,"",2,0,default,DeathSite.Melee,me,0));
        check(d.Delivered,"exact killer and victim");
        Walk(1000); Act(3); Reload();
        check(path.FrontierView(w,me,d)[1].Contains("patron"),"persisted regional influence");
        Act(7); check(!p.Relations.AtWar(2,0) && !p.Relations.IsHostile(2,0),"earned truce");
        path.FrontierSuccession(w,Order.All[1].Id,foe);
        check(path.FrontierView(w,me,d)[2].Contains("Rival"),"leader announcement");
        w.GameHours+=13;
        Act(1); w.GameHours+=241; w.RunTicks(32);
        check(d.AssignmentKind==0 && !d.Delivered,"late scout job expires without payment");
        Act(1); Act(4); Reload();
        check(d.AssignmentKind==0 && w.Player.Money==before+10800,"cancelled contract stays closed");
        using(var legacy=new MemoryStream()) {
            using var writer=new BinaryWriter(legacy);
            foreach(var order in Order.All) {
                writer.Write(10); writer.Write(100); writer.Write(1); writer.Write("Elder");
            }
            writer.Write(1776); legacy.Position=0;
            using var reader=new BinaryReader(legacy);
            var old=new Path();
            old.ReadCampaign(reader,16);
            check(reader.ReadInt32()==1776 && old.FrontierView(w,me,d)[1].Contains("100 patron"),
                "v16 influence survives without fabricating a pending petition");
        }
        if(db.Find("murim-seat-sun-10-"+Order.All[1].Seat.town)==null) return;
        foreach(var o in Order.All) {
            var record=db.Find(o.Seat.town)!;
            foreach(var id in record.GetReferences("override town").Select(x=>x.TargetStringId).Prepend(o.Seat.town)) {
                if(db.Find(id)==null) continue;
                var version=db.Find("murim-seat-"+o.Code+"-10-"+id);
                check(version!=null && TownData.From(version).Faction==FactionData.PlayerId,"town variant "+id);
            }
        }
        Walk(1300);
        var overrideId=db.Find(Order.All[1].Seat.town)!.GetReferences("override town").First().TargetStringId;
        w.Fixtures.RegisterSite(w,p,1);
        check(w.Fixtures.PropertyOwner(house.Key)==0,"preexisting player home registered");
        p.SetReplacement(1,TownData.From(db.Find(overrideId)!) with {Faction=Order.All[1].Id});
        pop.HoldTown(1,true);
        path.Influence(1,10,100);
        p.Relations.DeclareWar(2,0);
        w.RunTicks(360);
        check(p.FactionOfSite(1)==2,"influence and presence alone never capture a seat");
        CharacterId Registrar(int city,int faction,float x) {
            var id=Spawn("Registrar",faction,x,new Disciple{Rank=1,Standing=1,Npc=true,
                Sect=Order.All[city].Name,SectId=Order.All[city].Id});
            w.Characters.Cold(id.Slot)!.RecordId=Order.All[city].Registrar;
            return id;
        }
        void KnockOut(CharacterId target,CharacterId attacker) {
            var c=w.Characters.Cold(target.Slot)!;
            typeof(MedicalState).GetProperty(nameof(MedicalState.Unconscious))!.SetValue(c.Medical,true);
            path.FrontierHit(w,new CombatHit(w.Tick,CombatHitSource.Melee,attacker,target,0,1,0,
                new HitDamage(0,100,0),default,default,default,0,0,false,true,true,false));
        }
        var local=Registrar(1,2,1311);
        var second=Registrar(1,2,1312);
        var civilian=w.Characters.Cold(foe.Slot)!;
        civilian.NpcClass=FundamentalType.Trader;
        var priorOrders=civilian.Orders;
        var guard=Spawn("Guard",2,1350,new Disciple{Rank=1,Npc=true});
        var sentry=w.Characters.Cold(guard.Slot)!;
        sentry.NpcClass=FundamentalType.LawEnforcement;
        w.RunTicks(2);
        int remote=coop?NetCommandTests.SharedSeat(w,me):0;
        KnockOut(local,me);
        w.RunTicks(351);
        check(p.FactionOfSite(1)==2 && path.ConquestStatus(w,1).Contains("Commanders"),"every local commander must fall");
        KnockOut(second,me);
        w.RunTicks(360);
        check(p.FactionOfSite(1)==2 && path.ConquestStatus(w,1).Contains("Guards"),"active garrison prevents takeover "+path.ConquestStatus(w,1));
        KnockOut(guard,me);
        w.RunTicks(100);
        check(p.FactionOfSite(1)==2 && path.ConquestStatus(w,1).Contains("Occupying") && path.ConquestStatus(w,1).Contains("/5s"),"hall requires continuous patron occupation "+path.ConquestStatus(w,1));
        Walk(1000);
        check(p.FactionOfSite(1)==2 && path.ConquestStatus(w,1).Contains("Bring leader"),"departure interrupts occupation");
        w.Commands.Enqueue(new MoveOrder([me],new Vector3(1300,150,1000)){Tick=w.Tick,Seat=remote});
        for(int tick=0;tick<480 && !path.ConquestStatus(w,1).Contains("Occupying");tick++) w.RunTick();
        w.RunTicks(115);
        Reload();
        w.RunTicks(260);
        check(p.FactionOfSite(1)==0 && p.Sites[1].Town.Faction==FactionData.PlayerId &&
            p.Sites[1].Replacement?.Id=="murim-seat-sun-10-"+overrideId,"native takeover with occupier still present "+path.ConquestStatus(w,1));
        check(w.Characters.IsAlive(foe) && civilian.Faction==2 && civilian.NpcClass==FundamentalType.Trader &&
              civilian.Orders==priorOrders,"civilian identity and behavior retained");
        check(path.CapturedHall(w,p,1,me,foe),"new government recognized at the occupied hall");
        check(sentry.NpcClass==FundamentalType.Civilian && sentry.Faction==2 &&
            sentry.Orders.HasFlag(Meitou.Simulation.Player.CharacterOrders.Passive),"guard surrenders without changing faction");
        check(w.Fixtures.PropertyOwner(house.Key)==0,"player property retained after transfer");
        var untracked=w.Characters.Spawn(new CharacterHot{Position=new(1320,150,1000),Health=100},
            new CharacterCold{Name="Old patrol",Faction=2,NpcClass=FundamentalType.LawEnforcement},w.Tick);
        var migrated=new Path();
        migrated.FrontierReady(w);
        check(w.Characters.Cold(untracked.Slot)!.NpcClass==FundamentalType.Civilian,
            "native v17 capture strips police powers even outside martial roster");
        p.Relations.Set(1,2,-100);
        var general=Spawn("General",2,1000,new Disciple{Rank=4,Standing=3,Npc=true,NpcOffice=5,
            Sect=Order.All[1].Name,SectId=Order.All[1].Id});
        var defender=Registrar(0,1,1010);
        w.RunTicks(3);
        KnockOut(defender,general);
        w.RunTicks(360);
        check(p.FactionOfSite(0)==2 && p.Sites[0].Town.Faction==Order.All[1].Id,"native NPC conquest "+path.ConquestStatus(w,0));
        Reload();
        w.RunTicks(360);
        check(p.FactionOfSite(0)==2 && p.Sites[0].Town.Faction==Order.All[1].Id &&
            p.FactionOfSite(1)==0 && p.Sites[1].Town.Faction==FactionData.PlayerId &&
            path.CapturedHall(w,p,1,me,foe),"player and NPC captures coexist after mod reload");
        check(sentry.NpcClass==FundamentalType.Civilian && civilian.NpcClass==FundamentalType.Trader &&
            civilian.Orders==priorOrders && w.Fixtures.PropertyOwner(house.Key)==0,
            "reload retains surrendered guards, trade and private property");
    }
}
