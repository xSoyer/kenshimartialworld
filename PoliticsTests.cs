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
static class PoliticsTests {
    public static void Run(GameDatabase db,Action<bool,string> check) {
        var sect=Order.All[0];
        var fs=new[]{new FactionData{Id=FactionData.PlayerId,Name="Player"},new FactionData{Id=Order.All[1].Id,Name=Order.All[1].Name},new FactionData{Id=sect.Id,Name=sect.Name},new FactionData{Id="200-gamedata.base",Name="Dust Ridge"}};
        var data=new PopulationData{Db=db,Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs),Sites=[]};
        var ground=new OpenGroundWalkability((_,_)=>150);
        var path=new Path();
        using var pop=new PopulationSystem(data);
        using var w=new World(new WorldSettings(),ground,new ITickSystem[]{path,pop});
        w.Player.Faction=0;
        CharacterId Make(string name,int faction,float x,Disciple d) {
            var c=new CharacterCold{Name=name,RecordId=name,Faction=faction,IsPlayer=faction==0,
                Stats=new CharacterStats(),Fighter=new Fighter(null,[]),Inventory=new Inventory()};
            var id=w.Characters.Spawn(new CharacterHot{Position=new(x,150,1000),Health=100},c,0);
            path.Seed(w,id,d);
            return id;
        }
        var d=new Disciple{Rank=3,Standing=3,SectId=sect.Id,Sect=sect.Name,Deeds=100};
        d.BeginLineage(sect.Signature); d.LearnPage(sect.Signature,3);
        var jin=Make("Jin",0,1000,d);
        var official=Make(Order.All[1].Registrar,1,1010,new());
        var second=Make(Order.All[1].Registrar,1,1014,new());
        w.TellReady(false); w.RunTicks(3);
        string Ask(int page) {
            var reply=path.Speak(w,jin,d,Path.Speech(jin,official,page,w.Tick));
            Console.WriteLine($"Council {page} / {reply}");
            return reply;
        }
        var r=data.Relations;
        var own=Make(sect.Registrar,2,1005,new());
        var rival=new Disciple{Rank=3,Standing=3,Npc=true,Nature=1,SectId=sect.Id,Sect=sect.Name};
        var opponent=Make("Sun",2,1003,rival);
        w.RunTicks(2);
        d.RememberRival(w.Characters.Cold(opponent.Slot)!.LastingId.Value,"Sun",2);
        rival.RememberRival(w.Characters.Cold(jin.Slot)!.LastingId.Value,"Jin",2);
        string Mediate(int page)=>path.Speak(w,jin,d,Path.Speech(jin,own,page,w.Tick));
        d.Vengeance=true;
        Mediate(Path.Mediation); Mediate(Path.Reconcile);
        check(d.Deeds==100 && d.Grudge==2,"no settlement for blood debts");
        d.Vengeance=false;
        var offer=Mediate(Path.Mediation); var answer=Mediate(Path.Reconcile);
        check(d.Deeds==95 && d.Rival==0 && rival.Rival==0,"mediated dispute "+offer+" / "+answer);
        d.Deeds=100;
        check(Ask(Path.RelationsReport).Contains("At peace"),"political relations visible to ordinary disciples");
        Ask(Path.Embassy); Ask(Path.Accord);
        check(d.Deeds==100 && r.Get(2,1)==0,"ordinary disciples cannot sign pacts");
        d.NpcOffice=5;
        Ask(Path.Embassy);
        path.Speak(w,jin,d,Path.Speech(jin,second,Path.Accord,w.Tick));
        check(d.Deeds==100,"cannot move confirmation to another registrar");
        Ask(Path.Accord); Ask(Path.Accord);
        check(r.Get(1,2)==25 && r.Get(2,1)==25 && d.Deeds==85,"joint training bilateral change only once");
        Ask(Path.Embassy); Ask(Path.Accord);
        check(r.IsAlly(1,2) && r.IsAlly(2,1),"bilateral alliance");
        Ask(Path.Ultimatum); Ask(Path.OpenWar);
        check(!r.AtWar(1,2),"elder cannot declare war");
        d.NpcOffice=6;
        Ask(Path.Ultimatum); Ask(Path.OpenWar);
        check(r.AtWar(1,2) && r.AtWar(2,1) && !r.IsHostile(1,0),"leader war only between signatories");
        Ask(Path.PeaceOffer); Ask(Path.RatifyPeace);
        check(!r.IsHostile(1,2) && !r.AtWar(2,1) && d.Deeds==50,"peace after war");
        Ask(Path.Ultimatum); Ask(Path.OpenWar);
        d.Goal=3; d.Duty=1;
        long cash=w.Player.Money;
        Ask(Path.SellWatch); Ask(Path.Betray); Ask(Path.Betray);
        check(d.SectId==Order.All[1].Id && d.Standing==1 && d.NpcOffice==0 && d.Goal==0 &&
              d.Notoriety==20 && w.Player.Money==cash+800 && d.Progress(sect.Signature).pages==3,
              "betrayal resets office and pays once without erasing knowledge");
        d.Notoriety=0; d.SectId=sect.Id; d.Sect=sect.Name;
        Ask(Path.DefectionOffer); d.CouncilUntil=w.Tick; Ask(Path.Defect);
        check(d.SectId==sect.Id,"deferred defection expired");
        Ask(Path.DefectionOffer); Ask(Path.Defect);
        check(d.SectId==Order.All[1].Id && d.Notoriety==5 && w.Player.Money==cash+800,"ordinary defection");
        d.SectId=Disciple.HomeKey(0); d.Standing=4; d.Deeds=30;
        var proposal=Ask(Path.Embassy); var result=Ask(Path.Accord);
        check(d.Deeds==15 && r.Get(1,0)==25 && r.Get(0,1)==25,"founder pact "+proposal+" / "+result);
        d.Standing=3; Ask(Path.Embassy); Ask(Path.Accord);
        check(d.Deeds==15,"ordinary home member cannot spend on treaties");
    }
}
