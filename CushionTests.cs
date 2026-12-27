using Meitou.Simulation.Player;
using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Gameplay.Combat;
using Meitou.Data.Gameplay.Economy;
using Meitou.Simulation.Construction;
using Meitou.Simulation;
using Meitou.Simulation.Production;
using Meitou.Simulation.Population;
using Meitou.Simulation.Bodies;
using System.Numerics;
using Meitou.Game.Ui;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
namespace FourGates;
static class CushionTests {
    sealed class Orders : ITickSystem {
        public Action? Next;
        public void Schedule(World world) { Next?.Invoke(); Next=null; }
    }
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var factions=new[]{new FactionData{Id="player",Name="School"}};
        var map=new PopulationData{Db=db,Sites=[],Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions)};
        var path=new Path();
        var job=new MeditationJob();
        var orders=new Orders();
        var floor=new OpenGroundWalkability((_,_)=>150);
        using var pop=new PopulationSystem(map);
        using var w=new World(new WorldSettings(),floor,new ITickSystem[]{orders,new MovementSystem(new PathService(floor,true)),pop,path});
        CharacterId Add(float x) {
            var actor=new CharacterCold{IsPlayer=true,Faction=0,Stats=new CharacterStats(),Orders=CharacterOrders.Jobs};
            actor.Jobs.Add(PermaJob.Untargeted(MeditationJob.Type));
            var who=w.Characters.Spawn(new CharacterHot{Position=new(x,150,1000),Health=100,WalkSpeed=30,MaxSpeed=65},actor,0);
            path.Seed(w,who,new Disciple{Rank=1});
            return who;
        }
        var a=Add(1000); var b=Add(1050);
        var seat=new BuildSite{Id="seat",Record="murim-cultivation-seat",Owner=0,Materials=[],Position=new(1025,150,1000),Complete=true};
        w.Buildings.Add(seat);
        w.TellReady(false); w.RunTicks(2);
        orders.Next=()=>{ job.Start(w,a.Slot,0); job.Start(w,b.Slot,0); }; w.RunTick();
        check(w.Characters.Cold(a.Slot)!.Running is {Site:"seat",Task:CharacterTask.GoTo},"walk to meditation seat");
        check(w.Characters.Cold(b.Slot)!.Running is {Site:null,Task:CharacterTask.Idle},"second practitioner uses ground");
        var profile=path.Trained(w,a)!;
        double enRoute=profile.VisibleQi;
        for(int k=0;k<200;k++) {
            w.RunTick();
            if((CharacterTask)w.Characters.Previous[a.Slot].Task==CharacterTask.Idle && w.Characters.Previous[a.Slot].Position.X>1019) break;
        }
        w.RunTicks(3);
        check(profile.VisibleQi==enRoute,"no practice while walking to seat");
        orders.Next=()=>{ if(job.CanRun(w,a.Slot,0) is {Can:true,Running:false}) job.Start(w,a.Slot,0); }; w.RunTick();
        check(w.Characters.Cold(a.Slot)!.Running is {Site:"seat",Task:CharacterTask.Idle},"sit at cushion "+w.Characters.Previous[a.Slot].Position+" "+w.Characters.Cold(a.Slot)!.Running);
        var d=path.Trained(w,a)!;
        double before=d.VisibleQi;
        w.GameHours+=.2; w.RunTicks(1);
        check(d.VisibleQi>before,"cultivate at seat");
        orders.Next=()=>job.Stop(w,a.Slot,0); w.RunTicks(2);
        before=d.VisibleQi;
        w.GameHours+=.2; w.RunTicks(1);
        check(d.VisibleQi==before,"stop seat practice");
        foreach(var (record,bonus) in new[]{(Workshop.Cushion,15),("murim-platform",25),("murim-refined-platform",35),("murim-qi-platform",50),("murim-ancient-chamber",75)}) {
            check(Workshop.SeatBonus(record)==bonus,"seat bonus "+record);
            foreach(var npc in new[]{true,false}) {
                var trainee=new Disciple{Rank=2,Npc=npc,Nature=127};
                trainee.Settle(.1,.1,false,false,"room",true,false,seatBonus:Workshop.SeatBonus(record));
                check(trainee.RetreatSummary.Contains("+"+(bonus+10)+"%"),"single seat plus shelter "+record+npc);
            }
        }
        var chamber=new BuildSite{Id="best",Record="murim-ancient-chamber",Owner=0,Materials=[],Position=new(1038,150,1000),Complete=true};
        w.Buildings.Add(chamber);
        orders.Next=()=>job.Start(w,a.Slot,0); w.RunTick();
        check(w.Characters.Cold(a.Slot)!.Running is {Site:"best",Task:CharacterTask.GoTo},"best seat before nearest");
    }
}




