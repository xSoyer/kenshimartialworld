using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using HarmonyLib;
using Row=Meitou.Data.Gameplay.Ai.TaskType;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Population;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.FirstAid;

namespace FourGates;
static class NpcTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        check(Path.StudyTime(CharacterTask.Rest,AiBehaviour.Sit) && Path.StudyTime(CharacterTask.Rest,AiBehaviour.Relax),"seated breathing and study");
        check(!Path.StudyTime(CharacterTask.Rest,AiBehaviour.Sleep) && !Path.StudyTime(CharacterTask.Rest,null) &&
            !Path.StudyTime(CharacterTask.GoTo,AiBehaviour.Relax),"no study while asleep, on rest orders or travelling");
        check(new double[]{5.99,6,9.99,10,15.99,16,19.99,20,30,40}.Select(Path.ChapterPeriod)
            .SequenceEqual(new[]{0,1,1,2,2,0,0,0,1,0}),"chapter hours follow local clock across days");
        check(Path.WatchOrder(1,0)==Path.WatchOrder(1,5.99) && Path.WatchOrder(1,6)!=Path.WatchOrder(1,5.99),"watch relief rotates every six hours");
        check(Path.TutorShift(2,3.99) && !Path.TutorShift(2,4) && Path.TutorShift(3,4) &&
            Path.TutorShift(2,24),"tutors alternate across four-hour watches");
        check(Enumerable.Range(0,3).Select(i=>Path.ExerciseFor(7,2*i)).OrderBy(x=>x).SequenceEqual(new[]{10,11,12}),
            "solo downtime covers weapon, footwork and conditioning");
        var homePupil=new Disciple{Npc=true,Standing=1};
        check(Path.StudentBreak(homePupil,Meitou.Data.Gameplay.Ai.TaskType.StayInHome) &&
              Path.StudentBreak(homePupil,Meitou.Data.Gameplay.Ai.TaskType.WanderTown) &&
              !Path.StudentBreak(homePupil,Meitou.Data.Gameplay.Ai.TaskType.MoveCusOrdered) &&
              !Path.StudentBreak(homePupil,Meitou.Data.Gameplay.Ai.TaskType.UseTrainingDummy),"resident leisure yields to training without interrupting orders or work");
        homePupil.NpcOffice=5;
        check(Path.StudentBreak(homePupil,Meitou.Data.Gameplay.Ai.TaskType.StayInHome) &&
              !Path.StudentBreak(homePupil,Row.StandAtGuardNodeHomebuilding),"officers may use leisure but not guard shifts");
        var counts=new int[4];
        for(ulong i=0;i<10000;i++) counts[Path.PriorStanding(i)]++;
        check(counts[1]>5200 && counts[2]>2500 && counts[3]>900 && counts[0]==0,"starting ranks exclude political appointments");
        var apprentice=new Disciple{Npc=true,Standing=1,Rank=1,ServiceHours=78,Mission=true,Sessions=2,Contacts=3,NextDrill=80};
        apprentice.Experience=apprentice.DrillLimit;
        check(!Path.WantsForms(apprentice) && Path.WantsPartner(apprentice),"study cap requires a real partner while lesson cools");
        apprentice.ServiceHours=80;
        check(Path.WantsForms(apprentice) && apprentice.Contacts==3,"scheduling a lesson grants no credit");
        apprentice.Contacts=6; apprentice.NextSpar=86;
        check(!Path.WantsForms(apprentice) && !Path.WantsPartner(apprentice),"promotion reporting cannot bypass spar cooldown");
        apprentice.Standing=2; apprentice.Contacts=15; apprentice.Stage=1; apprentice.Experience=0;
        check(Path.WantsForms(apprentice) && !Path.WantsPartner(apprentice),"new stage restarts practice with the mission quota full");
        apprentice.Experience=apprentice.DrillLimit;
        check(!Path.WantsForms(apprentice) && !Path.WantsPartner(apprentice),"full quota and drill cap respect partner cooldown");
        apprentice.ServiceHours=86;
        check(Path.WantsPartner(apprentice),"real spar still required after full quota");
        var fighterA=new Disciple{Rank=1,Npc=true,ServiceHours=8};
        var fighterB=new Disciple{Rank=1,Npc=true,ServiceHours=90};
        Path.RestPair(fighterA,fighterB,true);
        foreach(var actor in new[]{fighterA,fighterB}) {
            check(actor.NextSpar-actor.ServiceHours is >=24 and <=36 && !Path.ReadyForScore(actor) && actor.Experience==0,"a challenge reserves both calendars without granting XP");
            actor.ServiceHours=actor.NextSpar;
            check(Path.ReadyForScore(actor),"cooldown ends independently of local time");
        }
        var seniorPeer=new Disciple{Rank=2,SectId="hall",Standing=2};
        var capped=new Disciple{Rank=1,Standing=1,Npc=true,SectId="hall"};
        capped.Qi=capped.Capacity;
        capped.Experience=capped.DrillLimit;
        foreach(int hour in new[]{0,7,13,17,23}) {
            capped.ServiceHours=hour;
            check(Path.ScorePair(capped,seniorPeer,1,2) && !capped.NeedsPractice,"overlap at any hour without extra breathing "+hour);
        }
        seniorPeer.NextSpar=24;
        check(!Path.ScorePair(capped,seniorPeer,1,2),"partner cooldown applies to both sides");
        seniorPeer.NextSpar=0;
        capped.Today=capped.PracticeBudget;
        check(!Path.ScorePair(capped,seniorPeer,1,2),"no bouts after spending daily downtime");
        capped.Today=0; capped.Injury=1;
        check(capped.NeedsPractice && !Path.ScorePair(capped,seniorPeer,1,2),"injuries take priority over scored bouts");
        capped.Injury=0; capped.Experience=0;
        check(!Path.ScorePair(capped,seniorPeer,1,2),"two beginners practise first");
        var juniorPeer=new Disciple{Rank=1,SectId="hall",Standing=1};
        check(!Path.FriendlyRival(juniorPeer,seniorPeer,2),"new pupils practise before competing");
        juniorPeer.Rival=2;
        check(Path.FriendlyRival(juniorPeer,seniorPeer,2),"existing rivals seek a rematch");
        check(Path.ChallengePriority(juniorPeer,seniorPeer,1,2,false)==0 &&
            Path.ChallengePriority(juniorPeer,seniorPeer,1,3,true)<Path.ChallengePriority(juniorPeer,seniorPeer,1,3,false),
            "rivals and tense sects precede strangers");
        juniorPeer.Teacher=2;
        check(!Path.FriendlyRival(juniorPeer,seniorPeer,2),"seek guidance instead of challenging the teacher");
        juniorPeer.Teacher=0;
        juniorPeer.Vengeance=true;
        check(!Path.FriendlyRival(juniorPeer,seniorPeer,2),"friendly bouts never displace vengeance");
        juniorPeer.Vengeance=false; seniorPeer.Injury=1;
        check(!Path.FriendlyRival(juniorPeer,seniorPeer,2),"injured rivals left to recover");
        seniorPeer.Injury=0; seniorPeer.Rank=3;
        check(!Path.FriendlyRival(juniorPeer,seniorPeer,2),"rival selection respects realm gaps");
        var s=Order.All[0];
        var fs=new[]{new FactionData{Id="player",Name="Player"},new FactionData{Id=s.Id,Name=s.Name},new FactionData{Id="outsiders",Name="Other"}};
        var data=new PopulationData{Db=db,Sites=[],Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs)};
        data.Relations.Set(2,1,-100);
        {
            var aid=new FirstAidSystem(GameConstants.FromDatabase(db),BodyOptions.Default,data.Items);
            var school=new Path();
            using var sim=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{school,aid});
            var race=RaceData.From(db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
            CharacterCold MakeMedic()=>new(){Race=race,Stats=new CharacterStats(),Medical=MedicalState.Create(race,40),Inventory=new Inventory()};
            var doctor=MakeMedic();
            var injured=MakeMedic();
            var medicId=sim.Characters.Spawn(default,doctor,0);
            var patient=sim.Characters.Spawn(default,injured,0);
            var practitioner=new Disciple{Npc=true,Standing=1};
            school.Seed(sim,medicId,practitioner);
            injured.Medical!.Parts[0].Flesh-=30;
            doctor.Inventory!.Add(data.Items.Create("209-gamedata.base")!);
            void StartCare(TaskSource source)=>TaskStart.Start(sim,medicId.Slot,new TaskRequest(CharacterTask.Treat,Row.JobMedic,source){Target=patient});
            StartCare(TaskSource.Npc);
            school.CheckCare(sim);
            check(doctor.TreatTarget==patient && practitioner.CareHours==0,"assignment is not aid");
            sim.GameHours+=.45;
            var treat=new Effect{Kind=FirstAidSystem.EffectTreat,Source=medicId.Slot,Target=patient.Slot};
            aid.Apply(sim,treat);
            check(injured.Medical.Parts[0].Bandage>0 && practitioner.CareHours>0,"actual bandaging advances work");
            double earned=practitioner.CareHours;
            sim.GameHours+=.4;
            school.CheckCare(sim);
            check(doctor.TreatTarget==patient,"effective aid resets stall clock");
            sim.GameHours+=.11;
            school.CheckCare(sim);
            check(doctor.TreatTarget.IsNone && practitioner.CareHours==earned,"no progress releases NPC without phantom credit");
            var need=AccessTools.Method(typeof(FirstAidSystem),"Need");
            float Score()=>(float)need.Invoke(aid,new object[]{sim,medicId.Slot,patient.Slot,true,false})!;
            check(Score()==0,"stalled pair paused");
            sim.GameHours+=.17;
            check(Score()>0,"patient eligible again");
            StartCare(TaskSource.Order);
            school.CheckCare(sim);
            sim.GameHours+=1;
            school.CheckCare(sim);
            check(doctor.TreatTarget==patient,"orders left alone");
            TaskStart.End(sim,medicId.Slot,TaskEnd.Done);
            var builder=new ConstructionSystem(data);
            var bill=new MaterialSlot("209-gamedata.base",2);
            var site=new BuildSite{Id="wall",Record="murim-cultivation-seat",Owner=0,Position=default,Materials=[bill],Target=2,Rate=.1f};
            doctor.Inventory!.Add(data.Items.Create(bill.Item)!);
            void Build(string step,float seconds)=>AccessTools.Method(typeof(ConstructionSystem),step)
                .Invoke(builder,[sim,medicId.Slot,doctor,site,seconds]);
            Build("DeliverStep",.01f);
            check(practitioner.HaulHours==0,"unfinished delivery earns nothing");
            Build("DeliverStep",10);
            check(bill.Delivered>0 && practitioner.HaulHours>0,"materials actually handed over");
            Build("BuildStep",.1f);
            check(site.Progress>0 && practitioner.CraftHours>0,"actual construction progress");
            double craft=practitioner.CraftHours;
            site.Progress=site.Target;site.Complete=true;
            Build("BuildStep",1);
            check(practitioner.CraftHours==craft,"no credit at finished site");
            var walk=new TaskRequest(CharacterTask.GoTo,Row.Patrol,TaskSource.Goal){Goal=new Vector2(300,0)};
            var guard=new Path.WorkTrace();
            for(int j=0;j<=100;j++){
                bool stale=guard.Sample(new(j*10,0),new(5000,0),j*.1,true,out bool walked);
                check(!stale && (j==0 || walked),"long patrol remains productive");
            }
            var loop=new Path.WorkTrace();
            bool broke=false;
            for(int j=0;j<30;j++)broke|=loop.Sample(new(j%2*20,0),new(500,0),j*.1,true,out _);
            check(broke,"circling one unreachable destination stops");
            var jam=new Path.WorkTrace{Row=Row.AutoLabouringMines,Site="mine"};
            jam.Sample(default,default,0,false,out _);
            check(!jam.Sample(default,default,.49,false,out _) && jam.Sample(default,default,.51,false,out _),"stationary grace period");
            check(jam.FailAt(new(10,10),1)==1,"first failure leaves the native replan alone");
            jam.Block(1);
            jam.Goal=new(200,400);
            check(jam.FailAt(new(14,10),1.6)==2,"same obstruction remembered across different goals");
            check(jam.FailAt(new(65,10),2)==1 && jam.FailAt(new(65,10),4.1)==1,"movement and timeout forget a jam");
            check(jam.Reject(jam.Row,jam.Target,"mine",default,1.1) && !jam.Reject(jam.Row,jam.Target,"forge",default,1.1) &&
                !jam.Reject(jam.Row,jam.Target,"mine",default,1.17),"only failed workplace is on cooldown");
            // A fresh NPC without a martial profile must also be able to recover.
            var walkerId=sim.Characters.Spawn(new CharacterHot{Task=(byte)CharacterTask.GoTo,Goal=new(300,0)},MakeMedic(),0);
            var agent=sim.Characters.Cold(walkerId.Slot)!;
            TaskStart.Start(sim,walkerId.Slot,walk);
            school.ObserveLabour(sim,walkerId,agent,.01,true);
            sim.GameHours+=.51;
            school.ObserveLabour(sim,walkerId,agent,.01,true);
            check(agent.Running==null && TaskStart.Start(sim,walkerId.Slot,walk)==StartResult.Inaccessible,"blocked NPC replans without immediate retry");
            check(TaskStart.Start(sim,walkerId.Slot,walk with {Goal=new Vector2(600,0)})==StartResult.Started,"new waypoint allowed");
            check(TaskStart.Start(sim,walkerId.Slot,walk with {Source=TaskSource.Order})==StartResult.Started,"explicit orders bypass hold");
        }
        var path=new Path();
        using var pop=new PopulationSystem(data);
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{path,pop});
        check(Path.StationaryDuty(Row.StandAtShopkeeperNode) && Path.StationaryDuty(Row.StandAtGeneralNode) &&
            Path.StationaryDuty(Row.StandAtGuardNodeHomebuilding) && !Path.StationaryDuty(Row.PatrolTown) &&
            !Path.StationaryDuty(Row.Bodyguard) && !Path.StationaryDuty(Row.UseTrainingDummy),"station breaks leave active workers alone");
        check(!Path.DuePause(0,1.99,-1,10) && Path.DuePause(0,2,-1,10) && !Path.DuePause(59,2,-1,10) &&
            !Path.DuePause(0,5,1,11.99) && Path.DuePause(0,5,1,12),"staggered station breaks share the watch rotation");
        check(Path.PauseInterrupted(9900,true,false,false,false) && Path.PauseInterrupted(2500,false,false,true,false) &&
            Path.PauseInterrupted(9000,false,false,true,true) && Path.PauseInterrupted(9900,false,true,false,false) &&
            !Path.PauseInterrupted(9000,false,false,true,false) && !Path.PauseInterrupted(100,false,false,false,false),
            "players, customers, nearby danger and hostiles interrupt but quiet coworkers do not");
        var watchA=new Disciple{Npc=true,Standing=2,SectId="hall",Rank=1};
        var watchB=new Disciple{Npc=true,Standing=3,SectId="hall",Rank=2};
        watchA.Qi=watchA.Capacity; watchB.Qi=watchB.Capacity;
        check(Path.WatchPair(watchA,watchB,1,2) && watchA.CombatProgress==0,"guards may seek a real challenge without free practice points");
        watchB.Injury=1;
        check(!Path.WatchPair(watchA,watchB,1,2),"injured partner cannot take watch challenge");
        watchB.Injury=0; watchB.SectId="different";
        check(!Path.WatchPair(watchA,watchB,1,2),"no enlisting strangers to contest a post");
        watchB.SectId="hall"; watchB.Today=watchB.PracticeBudget;
        check(!Path.WatchPair(watchA,watchB,1,2),"both need time to train");
        watchB.Today=0;
        Path.RestPair(watchA,watchB,true);
        check(!Path.WatchPair(watchA,watchB,1,2) && watchA.CombatProgress==0 && watchB.CombatProgress==0,
            "booking a covered match grants no XP and uses normal cooldowns");
        foreach(bool npc in new[]{true,false}) {
            var guard=new Disciple{Npc=npc,Standing=3,Rank=2,MasterGoal=9,Learned=1,Equipped=0};
            guard.Experience=guard.DrillLimit;
            check(Path.NeedsPostForms(guard),"eligible art still benefits after the combat XP cap");
            guard.PracticeEquipped(1000,true);
            check(!Path.NeedsPostForms(guard) && guard.MasterGoal==9 && guard.Experience==guard.DrillLimit,
                "forms cannot finish a personal trial or exceed the practice limit");
            guard.ExperienceOf(false,false,-1);
            check(guard.MasterGoal==8 && guard.CombatProgress==guard.DrillLimit+.1f,
                "real melee with a weaker attacker counts for the trial and a tenth of XP");
            guard.ExperienceOf(true,false,0);
            check(guard.MasterGoal==7 && guard.Experience==guard.DrillLimit+1,
                "an eligible defence advances the trial and combat XP together");
        }
        foreach(bool npc in new[]{true,false}) {
            var fighter=new Disciple{Npc=npc,Rank=2};
            fighter.ExperienceOf(false,false,null);
            check(fighter.CombatProgress==0,"no credit for a missing or self target");
            for(int i=0;i<9;i++) fighter.ExperienceOf(i%2==0,false,-1);
            check(fighter.ProgressText=="0.9" && fighter.Qi==0,"nine weaker contacts give 0.9 without Qi");
            using var fractions=new System.IO.MemoryStream();
            fighter.WriteRematches(new System.IO.BinaryWriter(fractions),36);
            fractions.Position=0;
            var saved=new Disciple{Npc=npc,Rank=2};
            saved.ReadRematches(new System.IO.BinaryReader(fractions),36);
            saved.ExperienceOf(true,false,-1);
            check(saved.Experience==1 && saved.CombatProgress==1,"ten weak contacts across reload give exactly one XP");
            saved.LearnFromBout(7,1,true,false); saved.LearnFromBout(7,2,true,false);
            fractions.SetLength(0);
            saved.WriteRematches(new System.IO.BinaryWriter(fractions),35);
            fractions.Position=0;
            var legacyQuarter=new Disciple{Npc=npc,Rank=2};
            legacyQuarter.ReadRematches(new System.IO.BinaryReader(fractions),35);
            legacyQuarter.ExperienceOf(false,false,-1);
            legacyQuarter.LearnFromBout(7,3,true,false);
            check(legacyQuarter.ProgressText=="0.85","legacy half point plus a tenth and a quarter rematch");
        }
        foreach(bool npc in new[]{false,true}) {
            foreach(var (gap,xp) in new[]{(-1,.1f),(0,1f),(7,1f),(8,1.25f),(15,1.25f),(16,1.5f),(100,1.5f)}) {
                var trainee=new Disciple{Npc=npc,Rank=2};
                trainee.ExperienceOf(false,false,gap);
                trainee.ExperienceOf(true,true,gap);
                check(trainee.CombatProgress==2*xp && trainee.Qi==0,"real attack and defence XP at gap "+gap);
            }
            var mixed=new Disciple{Npc=npc,Rank=2};
            mixed.ExperienceOf(false,false,8);
            mixed.ExperienceOf(true,false,16);
            mixed.ExperienceOf(true,false,-1);
            using var progress=new System.IO.MemoryStream();
            mixed.WriteRematches(new System.IO.BinaryWriter(progress),36);
            progress.Position=0;
            var resumed=new Disciple{Npc=npc,Rank=2,Experience=mixed.Experience};
            resumed.ReadRematches(new System.IO.BinaryReader(progress),36);
            resumed.ExperienceOf(true,false,8);
            check(resumed.ProgressText=="4.1","mixed melee XP carries through save and reload");
        }
        var temperaments=Enumerable.Range(1,100).Select(n=>new Disciple{Nature=(ulong)n}).GroupBy(x=>x.Ambition).ToArray();
        check(temperaments.Length==3,"all ambition bands occur");
        foreach(var band in temperaments){
            var trainee=band.First();
            trainee.NewDay(10);
            check(trainee.UseTime(1,true)==1 && trainee.UseTime(20)==2*band.Key-1 && !trainee.HasTime,"practice and breathing share the daily budget");
            trainee.NewDay(23.9);
            check(trainee.UseTime(1)==0,"no extra time before midnight");
            trainee.NewDay(120);
            check(trainee.UseTime(99)==2*band.Key && trainee.BreathTime==1,"no banking missed days");
        }
        check(!Path.RestRow(Row.StandAtGuardNodeHomebuilding) && !Path.RestRow(Row.StandAtShopkeeperNode)
            && Path.RestRow(Row.StayInHome),"a stationary post is still a job");
        check(Path.WorkKind(CharacterTask.Idle,Row.StandAtShopkeeperNode,false)==Path.Labour.Counter &&
              Path.WorkKind(CharacterTask.GoTo,Row.PatrolTown,true)==Path.Labour.Patrol &&
              Path.WorkKind(CharacterTask.Haul,Row.None,true)==Path.Labour.Haul &&
              Path.WorkKind(CharacterTask.Operate,Row.None,false)==Path.Labour.None &&
              Path.WorkKind(CharacterTask.Treat,Row.None,false)==Path.Labour.None &&
              Path.WorkKind(CharacterTask.Idle,Row.PatrolTown,false)==Path.Labour.None,"credit only active job types");
        foreach(bool npc in new[]{true,false}){
            var worker=new Disciple{Standing=1,Npc=npc,Nature=77,CensureUntil=w.GameHours+3};
            check(!Path.LabourCredit(w,worker,Path.Labour.Care,4) && worker.CareHours==0,"suspension prevents work credit");
            worker.CensureUntil=0;
            check(!Path.LabourCredit(w,worker,Path.Labour.Counter,3.5) && Path.LabourCredit(w,worker,Path.Labour.Care,.5)
                && !Path.LabourCredit(w,worker,Path.Labour.Haul,4) && worker.NextLabour==w.GameHours+24 &&
                worker.Deeds==6 && worker.TermMerit==6 && worker.WorkHours==0,"one service award per cooldown across jobs");
            worker.NewDay(33);worker.UseTime(.5,true);
            using var record=new MemoryStream();
            worker.WriteRoutine(new BinaryWriter(record));
            record.Position=0;
            var savedWorker=new Disciple{Nature=worker.Nature};
            savedWorker.ReadRoutine(new BinaryReader(record));
            check(savedWorker.Ambition==worker.Ambition && savedWorker.Today==.5 && savedWorker.BreathTime==.5 &&
                savedWorker.HaulHours==4 && savedWorker.CounterHours==3.5 && savedWorker.WorkShifts==1 &&
                savedWorker.NextLabour==worker.NextLabour,"practice and work persist together");
            savedWorker.ClearMuster();
            check(savedWorker.WorkShifts==0 && savedWorker.CounterHours==0 && savedWorker.Today==.5,"changing sect clears service only");
        }
        CharacterCold Make(string name,int skill,int faction=1) {
            var c=new CharacterCold{Name=name,RecordId=name is "Sun" or "Moon"?s.Senior:"",Faction=faction,Stats=new CharacterStats(),Fighter=new Fighter(null,[]),Inventory=new Inventory()};
            c.Stats[StatsEnumerated.MeleeAttack]=skill;
            c.Stats[StatsEnumerated.Toughness]=c.Stats[StatsEnumerated.MeleeDefence]=Math.Max(35,skill);
            return c;
        }
        var boy=Make("Wei",20);
        var pupil=w.Characters.Spawn(default,boy,0);
        var elder=w.Characters.Spawn(default,Make("Sun",80),0);
        var enemy=w.Characters.Spawn(default,Make("Rival",40,2),0);
        w.TellReady(false);
        void Step(double h=.5) { w.GameHours+=h; w.RunTick(); }
        Step(0); Step(0);
        var d=path.Trained(w,pupil)!;
        TaskStart.Start(w,pupil.Slot,new TaskRequest(CharacterTask.Idle,Path.DrillRow,TaskSource.Goal));
        check(Path.ReleaseIdleTraining(w,pupil) && boy.Running==null,"finished idle drill releases the resident to the native chooser");
        foreach(var oldGoal in new[]{MeditationJob.Type,WorkOrder.Study}) {
            TaskStart.Start(w,pupil.Slot,new TaskRequest(CharacterTask.Idle,oldGoal,TaskSource.Goal));
            check(Path.ReleaseIdleTraining(w,pupil) && boy.Running==null,"return to work after abandoned training "+oldGoal);
        }
        TaskStart.Start(w,pupil.Slot,new TaskRequest(CharacterTask.Idle,Row.StandAtGuardNodeHomebuilding,TaskSource.Goal));
        check(!Path.ReleaseIdleTraining(w,pupil) && boy.Running?.Row==Row.StandAtGuardNodeHomebuilding,"native post survives drill cleanup");
        TaskStart.End(w,pupil.Slot,TaskEnd.Done);
        check(d is {Npc:true,Standing:1,Rank:1,Entitled:1},"loaded NPC enrolled");
        d.Qi=0; // Ensure the guided session starts below capacity.
        Step();
        check(d.Mission && d.Goal==3 && d.Teacher!=0 && d.Sessions==1 && d.Qi>=12,"officer, assignment and guided meditation "+d.Status+" sessions "+d.Sessions);
        boy.InCombat=true;
        Step();
        check(d.Sessions==1,"combat interrupts sitting");
        boy.InCombat=false;
        Step();
        for(int i=0;i<6;i++) path.Defended(w,new CombatDefence(w.Tick,enemy,pupil,1,0,CombatDefenceKind.Blocked,false,true));
        check(d.Contacts==6 && d.Sessions==2 && d.Duty==3,"real contacts and meditation");
        Step();
        check(d.Standing==1 && d.Deeds==3,"commission paid, service time still required");
        var hours=d.ServiceHours;
        var energy=d.Qi;
        var key=boy.LastingId;
        check(w.Characters.Remove(pupil),"unload NPC");
        var replacement=w.Characters.Spawn(default,Make("Wei",20),w.Tick);
        Step(240);
        check(replacement.Slot==pupil.Slot && path.Trained(w,replacement)!=d && d.ServiceHours==hours && d.Qi==energy,"slot reuse cannot transfer or advance training");
        using var save=new MemoryStream();
        path.Write(save); save.Position=0; path.Read(save);
        check(path.Trained(w,elder)?.BackgroundSet==true,"resident background marker survives before reattachment");
        path.Ready(w,true);
        Step(240);
        boy.Stats![StatsEnumerated.MeleeAttack]=90;
        pupil=w.Characters.Spawn(default,boy,w.Tick);
        Step(0); Step(0);
        d=path.Trained(w,pupil)!;
        check(boy.LastingId==key && d.Contacts==6 && d.Sessions==2 && d.Deeds==3 &&
            d.Qi==energy && Math.Abs(d.ServiceHours-hours)<.01 && path.Tag(w,pupil).Office=="Outer Disciple","save while away and return unchanged despite high stats");
        w.Characters.Remove(elder);
        Step(25);
        check(d.Standing==1,"cannot report to self");
        elder=w.Characters.Spawn(default,Make("Moon",80),w.Tick);
        Step(0); Step();
        check(d.Entitled==2 && d.Standing==2 && d.Deeds==23 && path.Tag(w,pupil).Office=="Inner Disciple","earned Inner after reporting");
        Step();
        check(d.Mission && d.Contacts==0,"new mission resets contacts");
        // The returning student's melee skill is now 90. The old rival still counts for
        // service and skill practice, but no longer teaches breakthrough experience.
        float priorCombat=d.CombatProgress;
        path.Defended(w,new CombatDefence(w.Tick,enemy,pupil,1,0,CombatDefenceKind.Blocked,false,true));
        check(Math.Abs(d.CombatProgress-priorCombat-.1f)<.0001f && d.Contacts==1,"weak defence counts for service and a tenth of XP");
        enemy=w.Characters.Spawn(default,Make("Veteran rival",80,2),w.Tick);
        for(int i=0;i<15;i++) path.Defended(w,new CombatDefence(w.Tick,enemy,pupil,1,0,CombatDefenceKind.Blocked,false,true));
        for(int i=0;i<60 && (d.Stage==0 || d.Sessions<6);i++) Step();
        check(d.Stage==1 && d.Rank==1 && d.Attempts==1 && d.Sessions==6,"real stage breakthrough and sessions "+d.Status+" attempts "+d.Attempts+" sessions "+d.Sessions+" study "+d.Study);
        Step(49);
        check(d.Standing==2,"Core requires Second-rate");
        for(int round=0;round<8 && d.Rank==1;round++) {
            for(int i=0;i<28;i++) path.Defended(w,new CombatDefence(w.Tick,enemy,pupil,1,0,CombatDefenceKind.Blocked,false,true));
            for(int i=0;i<48 && d.Rank==1 && d.Experience>=d.Required;i++) Step();
        }
        check(d.Rank==2 && d.Opened>=3 && d.Attempts>=4,"Second-rate through meditation, meridians and live contact "+d.Status+" opened "+d.Opened);
        Step();
        check(d.Standing==2,"unmastered art blocks Core");
        for(int i=0;i<12;i++) path.HitResolved(w,new CombatHit{Source=CombatHitSource.Melee,Attacker=pupil,Victim=enemy,Intended=true,VictimWasAlive=true});
        for(int i=0;i<60 && d.Standing==2;i++) Step();
        check(d.Entitled==3 && d.Standing==3 && d.Deeds>=53,"earned Core "+d.Status+" "+d.Job+" time "+d.HasTime+" art "+d.Knowledge);
        check(d.Lineage==s.Signature && Folios.Has(boy.Inventory,s.Signature,3),"NPC carries Core manual");
        var expert=Make("Shen",110);
        var tutor=w.Characters.Spawn(default,expert,w.Tick);
        Step(0); Step(); Step();
        check(d.PersonalTask && d.MasterGoal==9 && d.Teacher==expert.LastingId.Value,"NPC accepts a page four trial");
        for(int i=0;i<8;i++) path.Defended(w,new CombatDefence(w.Tick,enemy,pupil,1,0,CombatDefenceKind.Blocked,false,true));
        check(d.Entitled==3 && d.MasterGoal==1,"NPC must report to master");
        Step();
        check(d.Personal && d.Entitled==4 && path.Tag(w,pupil).Office=="Personal Disciple","NPC personal transmission");
        w.Characters.Remove(tutor); Step();
        var dummy=new Fixture{Building="school",Id="school@training",Kind=FixtureKind.Training,Owner=1,RecordId="898-gamedata.base"};
        AccessTools.Method(typeof(FixtureRegistry),"IndexBuilding").Invoke(w.Fixtures,new object[]{"school",new List<Fixture>{dummy}});
        for(int i=0;i<58;i++) Step();
        var other=path.Trained(w,replacement)!;
        check(other.Experience==other.Required/2 && other.Rank==1 && other.Standing<=2 && other.Duty==0,"supervised drills allow Inner but cannot replace combat experience or border watch");
        check(d.Knowledge>=2,"studies a new art when realm knowledge falls short");
        var leader=Make("Head",80); leader.FactionImportance=100; leader.RecordId="51751-Dialogue.mod";
        var head=w.Characters.Spawn(default,leader,w.Tick);
        Step(0); Step(0);
        w.Characters.Remove(head); Step();
        check(path.Trained(w,elder)!.NpcGrade==5,"unload does not open succession");
        head=w.Characters.Spawn(default,leader,w.Tick);
        Step(0); Step(0);
        path.Died(w,new CharacterDeath(w.Tick,head,"",1,0,default,default,CharacterId.None,-1));
        w.Characters.Remove(head); Step();
        check(path.Tag(w,elder).Office=="Sect Leader","loaded elder succeeds dead leader");
        using var promoted=new MemoryStream();
        path.Write(promoted); promoted.Position=0; path.Read(promoted); path.Ready(w,true);
        var restored=path.Trained(w,pupil)!;
        check(restored.Personal && restored.Entitled==4 && restored.Lineage==s.Signature && restored.NpcGrade==3 && restored.Rank==2 && restored.Opened==d.Opened && restored.Knowledge==d.Knowledge &&
            restored.Uses.SequenceEqual(d.Uses) && restored.Teacher==d.Teacher && restored.Deeds==d.Deeds &&
            path.Tag(w,elder).Office=="Sect Leader","earned ranks, martial training and succession survive save");
        // The pre-refinement formats cannot store the extra capacity from
        // repeated channel levels. Build the old save with its actual limit.
        var old=new Disciple{Rank=d.Rank,Opened=d.Opened,Nature=d.Nature,Stage=d.Stage};
        int oldQi=Math.Min(d.Qi,old.Capacity);
        using var previous=new MemoryStream();
        using(var b=new BinaryWriter(previous,System.Text.Encoding.UTF8,true)) {
            b.Write(9); b.Write(RobeColours.Default.Cloth); b.Write(RobeColours.Default.Trim); b.Write(1);
            b.Write(key.Value); b.Write(d.Rank); b.Write(6); b.Write(oldQi);
            b.Write(d.Page); b.Write(d.Learned); b.Write(d.Equipped);
            d.SaveSchool(b); d.SaveMartial(b);
            b.Write(0); b.Write(0); b.Write(d.Joined); b.Write(""); d.WriteChapter(b);
            d.WriteNpc(b); b.Write(false); b.Write(false); b.Write(0); b.Write(0);
        }
        previous.Position=0; path.Read(previous); path.Ready(w,true);
        var migrated=path.Trained(w,pupil)!;
        check(migrated.Qi==oldQi && migrated.Signature==s.Signature && migrated.Pages==3 && !migrated.Personal &&
            migrated.Drills==0 && migrated.Learned==d.Learned && migrated.Uses.SequenceEqual(d.Uses),"v9 grants rank pages and preserves existing training");
        using var legacy=new MemoryStream();
        using(var b=new BinaryWriter(legacy,System.Text.Encoding.UTF8,true)) {
            b.Write(6); b.Write(1); b.Write(key.Value); b.Write(d.Rank); b.Write(6); b.Write(oldQi);
            b.Write(d.Page); b.Write(d.Learned); b.Write(d.Equipped);
            old.SaveSchool(b); old.SaveMartial(b);
            b.Write(0); b.Write(0); b.Write(0d); b.Write(""); old.WriteChapter(b);
        }
        legacy.Position=0; path.Read(legacy); path.Ready(w,true);
        check(path.Trained(w,pupil) is {Rank:2,Npc:true,NpcGrade:1},"version 6 skill alone does not grant office");

        var traveller=Make("Ning",20,2);
        var lost=Afterfall.Tales.Where(x=>x.Lost!=null && x.Page==2).Select(x=>x.Art).ToArray();
        var satchel=traveller.Inventory!;
        var original=data.Items.Create(Folios.Record(lost[0],2))!;
        var substitute=data.Items.Create(Folios.Record(lost[1],2))!;
        satchel.Add(original);
        var reader=w.Characters.Spawn(default,traveller,w.Tick);
        Step(0); Step(0);
        var student=path.Trained(w,reader)!;
        check(student is {Rank:1,Knowledge:0,Standing:0} && student.NextManuscript(satchel)==(lost[0],2),"wandering NPC finds a real lost teaching");
        Step();
        check(student.Study==Art.All.Length+2 && student.Knowledge==0,"study takes time");
        satchel.RemoveOne(original); satchel.Add(substitute);
        Step();
        check(student.Knowledge==0 && student.Study==Art.All.Length+2,"same-page swap restarts study");
        traveller.InCombat=true; Step(); traveller.InCombat=false;
        check(student.Study<0 && student.Knowledge==0,"combat interrupts lost manuscript study");
        Step();
        satchel.RemoveOne(substitute); Step();
        check(student.Study<0 && student.Knowledge==0,"lost manuscript required at completion");
        satchel.Add(data.Items.Create(Folios.Record(lost[1],2))!);
        Step(); Step();
        check(student.Progress(lost[1]).pages==2 && student.HasArt(Design.Slot,lost[1]) &&
            student.Lineage==null && student.Standing==0,"independent pupil learns and equips without joining a sect");
        satchel.Add(data.Items.Create(Folios.Record(lost[0],2))!);
        check(student.NextManuscript(satchel).art==null,"realm cap blocks a second art");
        satchel.Add(data.Items.Create(Folios.Record(lost[1],3))!);
        check(student.NextManuscript(satchel)==(lost[1],3),"full pupil may upgrade the known art");
    }
}
