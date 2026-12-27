using System;
using System.Linq;
using System.IO;
using System.Numerics;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Combat;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Saving;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Game.Ui;
using Meitou.Data.Ui;
using Meitou.Data.World;
using System.Collections.Generic;
namespace FourGates;
sealed partial class Path {
    internal void AuctionFixture(World w,CharacterId id,Disciple d) {
        var c=w.Characters.Cold(id.Slot)!;
        residents[id]=new Resident(d,w.GameHours,c.Faction,c.LastingId);
    }
}
static class Roads56Tests {
    public static void Run(GameDatabase db,Action<bool,string> check) {
        var sect=Order.All[0];
        var fs=new[]{new FactionData{Id=FactionData.PlayerId,Name="Player"},new FactionData{Id="free",Name="Free"},new FactionData{Id=sect.Id,Name=sect.Name},new FactionData{Id="200-gamedata.base",Name="Dust Ridge"}};
        var data=new PopulationData{Db=db,Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs),Sites=[]};
        var ground=new OpenGroundWalkability((_,_)=>150);
        var path=new Path();
        var techniques=CombatDatabase.From(db);
        var race=RaceData.From(db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
        var combat=new CombatSystem(techniques.Techniques,techniques.Constants,GameConstants.FromDatabase(db),BodyOptions.Default,AnimationLengths.Load(Environment.GetCommandLineArgs()[1]));
        using var pop=new PopulationSystem(data);
        using var w=new World(new WorldSettings{PublishSnapshots=false},ground,new ITickSystem[]{new MovementSystem(new PathService(ground,true)),combat,path,pop,new Meitou.Simulation.Production.ProductionSystem(data)});
        w.Player.Faction=0;
        var party=SquadManagement.NewSquad(w,db,new Vector3(1000,150,1000),"Crane");
        CharacterId Make(string name,int faction,float x,Disciple d,float z=1000) {
            var c=new CharacterCold{Name=name,Race=race,Medical=MedicalState.Create(race,40),RecordId=name,Stats=new CharacterStats(),Inventory=new Inventory(),Fighter=new Fighter(null,[]),Faction=faction,IsPlayer=faction==0};
            c.Stats[StatsEnumerated.MeleeAttack]=faction==1?25:80;
            var id=w.Characters.Spawn(new CharacterHot{Position=new(x,150,z),Health=100,MaxSpeed=65,WalkSpeed=30},c,w.Tick);
            if(faction==0) { c.SquadId=party.Id; party.Members.Add(id); party.Leader=id; }
            path.Seed(w,id,d);
            return id;
        }

        var d=new Disciple();
        var jin=Make("Jin",0,1000,d);
        var physician=Make("murim-road-physician",1,1010,new());
        var lin=Make("murim-road-lin",1,1020,new());
        w.TellReady(false); w.RunTicks(3);
        string Ask(CharacterId who,int page)=>path.Speak(w,jin,d,Path.Speech(jin,who,page,w.Tick));
        d.Injury=3; d.PoisonEnd=w.GameHours+1; w.Player.Money=299;
        check(Ask(lin,Path.RoadStory).Contains("Heng"),"household testimony");
        check(Ask(physician,Path.RoadStory).Contains("present") && d.Injury==3,"diagnosis");
        Ask(lin,Path.RoadService); Ask(physician,Path.RoadService);
        check(d.Injury==3 && w.Player.Money==299,"wrong role and insufficient funds");
        w.Player.Money=900;
        Ask(physician,Path.RoadService); Ask(physician,Path.RoadService);
        check(d.Injury==0 && d.PoisonEnd==0 && w.Player.Money==600,"treatment charges once");
        var seller=Make("murim-road-lot",1,1012,new());
        var stock=w.Characters.Cold(seller.Slot)!.Inventory!;
        var item=data.Items.Create("murim-folio-coin-3")!;
        check(stock.Add(item),"auction stock");
        w.GameHours=13;w.Player.Money=20000;
        Ask(seller,78);
        check(w.Player.Money==20000 && stock.All().Contains(item),"reject stale bid");
        Ask(seller,79);Ask(seller,79);
        check(w.Player.Money==4000 && !stock.All().Contains(item) && w.Characters.Cold(jin.Slot)!.Inventory!.All().Contains(item),"one physical lot sold once");
        var fence=Make("murim-road-fence",1,1008,new());
        var illicit=data.Items.Create(Path.MedicineId(5))!;
        var hidden=w.Characters.Cold(fence.Slot)!.Inventory!;
        check(hidden.Add(illicit),"black ledger stock");
        Ask(fence,86);
        check(w.Player.Money==4000 && hidden.All().Contains(illicit),"daylight market closed");
        w.GameHours=20; Ask(fence,86);
        check(w.Player.Money==3150 && !hidden.All().Contains(illicit),"night market sells physical poison");
        d.Fame=40; d.Injury=1; Ask(physician,Path.RoadService);
        check(w.Player.Money==2925 && d.Injury==0,"famous visitor treatment");
        d.Notoriety=40; d.Injury=1; Ask(physician,Path.RoadService);
        check(w.Player.Money==2475 && d.Injury==0,"notoriety outweighs fame");
        var fresh=data.Items.Create("murim-folio-coin-3")!;
        check(stock.Add(fresh),"new auction lot");
        w.GameHours=37; d.Deeds=32; d.Standing=1;
        Ask(seller,88);
        check(d.Deeds==32 && stock.All().Contains(fresh),"stale sponsored bid");
        Ask(seller,89);
        check(d.Deeds==0 && w.Player.Money==2475 && !stock.All().Contains(fresh),"sponsored bid charges merit once");
        var rival=new Disciple{Rank=4,Deeds=52,Standing=2,SectId=sect.Id,Npc=true};
        var competitor=Make("Tan",2,1018,rival);
        path.AuctionFixture(w,competitor,rival);
        var manual=data.Items.Create("murim-folio-coin-3")!;
        check(stock.Add(manual),"rival lot available");
        w.GameHours=39; rival.CensureUntil=40;
        path.CallLot(w,data,seller,w.Characters.Cold(seller.Slot)!);
        check(stock.All().Contains(manual) && rival.Deeds==52,"suspended rival cannot bid");
        w.GameHours=40;
        path.CallLot(w,data,seller,w.Characters.Cold(seller.Slot)!);
        check(!stock.All().Contains(manual) && w.Characters.Cold(competitor.Slot)!.Inventory!.All().Contains(manual)
            && rival.Deeds==32 && w.Player.Money==2475,"idle rival claims a paid copy without touching player funds");
    }
}
