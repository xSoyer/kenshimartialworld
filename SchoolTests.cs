using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Game.Ui;
using Meitou.Data.Ui;
using FourGates;

static class SchoolTests
{
    public static void Run(GameDatabase db,Action<bool,string> check)
    {
        {
            var squad=new FourGates.Path();
            using var testWorld=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{squad});
            var members=new[]{"Yan","Mu"}.Select(name=>testWorld.Characters.Spawn(default,
                new CharacterCold{Stats=new CharacterStats(),Name=name,IsPlayer=true,Inventory=new Inventory(),Faction=0},0)).ToArray();
            testWorld.TakeMessages();
            squad.Inputs(testWorld,members.SelectMany(who=>new[]{
                new Intent(who,Move.Policy,0){Page=1,Tick=testWorld.Tick},
                new Intent(who,Move.Job,0){Page=1,Tick=testWorld.Tick}}).ToArray());
            var replies=testWorld.TakeMessages();
            check(replies.Count==1 && replies[0].Contains("2 selected") && replies[0].Contains("Qi use") &&
                replies[0].Contains("Meditation assigned") && members.All(who=>testWorld.Characters.Cold(who.Slot)!.Jobs.Count==1),
                "group order reports once and applies to both fighters "+string.Join("/",replies));
        }
        {
            var early=new Disciple { Rank=1, Opened=1, Qi=34 };
            early.Refine(0,1);
            check(early.Qi==34 && early.ChannelLevel(0)==1,"insufficient qi");
            early.Qi=35; early.Injury=1; early.Refine(0,1);
            check(early.Qi==35 && early.ChannelLevel(0)==1,"injury prevents refinement");
            early.Injury=0; early.Refine(0,1);
            check(early.Qi==0 && early.ChannelLevel(0)==2 && early.SoundChannels<early.ChannelGoal,"refining cannot replace opening");
            var cultivator=new Disciple { Opened=20 };
            for(int rank=0;rank<=8;rank++) {
                cultivator.Rank=rank;
                for(int i=0;i<20;i++) {
                    int cap=cultivator.Capacity;
                    cultivator.Qi=cap;
                    if(rank>0) {
                        cultivator.RefineAtRest();
                        check(cultivator.ChannelLevel(i)==rank+1 && cultivator.Capacity==cap+1 &&
                            cultivator.Qi==cap-Disciple.ChannelCosts[rank],"affordable NPC refinement "+rank+"/"+i);
                    }
                    cultivator.Qi=cultivator.Capacity;
                    cultivator.Refine(i,rank+1);
                    check(cultivator.Qi==cultivator.Capacity && cultivator.ChannelLevel(i)==rank+1,"realm limit "+rank+"/"+i);
                }
            }
            int beforeScar=cultivator.Capacity;
            cultivator.Severed=1;
            check(cultivator.Capacity==beforeScar-10 && cultivator.Refinements==152,"severing removes all levels");
            cultivator.Severed=0;
            check(cultivator.Capacity==beforeScar && cultivator.Refinements==160,"repair restores all levels");
            cultivator.Qi=0;
            cultivator.Meditate(false,false);
            check(Math.Abs(cultivator.VisibleQi-35.84)<1e-6,"rested refinement recovery with automatic River Breath");
        }
        var partialStudent=new Disciple();
        var uninterrupted=new Disciple();
        partialStudent.Breathe(.01,false,false);
        check(partialStudent.VisibleQi>0 && partialStudent.PracticeCount==0,"first minute counts");
        using(var partialSave=new MemoryStream()) {
            partialStudent.SaveBreath(new BinaryWriter(partialSave));
            partialSave.Position=0;
            partialStudent=new Disciple();
            partialStudent.ReadBreath(new BinaryReader(partialSave));
        }
        for(int i=1;i<50;i++) partialStudent.Breathe(.01,false,false);
        uninterrupted.Meditate(false,false);
        check(partialStudent.VisibleQi==uninterrupted.VisibleQi &&
            partialStudent.PracticeCount==1,"partial sessions and reload equal continuous meditation");
        partialStudent.Breathe(12,true,false);
        check(partialStudent.VisibleQi==partialStudent.Capacity,"no overflow after long practice");
        var factions=new[]{new FactionData{Id="player",Name="Four Gates Sect"},new FactionData{Id="jade",Name="Jade Sect"}};
        var town=new TownData{Id="heft",Name="Heft",Type=TownType.Town,IsPublic=true};
        var data=new PopulationData{Db=db,Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions),
            Sites=new[]{new TownSite(0,town,Vector3.Zero,default)},SiteFactions=new[]{1}};
        var school=new FourGates.Path();
        using var population=new PopulationSystem(data);
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{school,population});
        var stats=new CharacterStats();
        foreach(var art in Art.All) stats[art.Stat]=50;
        var bag=new Inventory();
        var hero=new CharacterCold{Stats=stats,Name="Lin",IsPlayer=true,Inventory=bag,Faction=0};
        var id=w.Characters.Spawn(default,hero,0);
        var elder=new CharacterCold{Stats=new CharacterStats(),Name="Bo",Faction=1};
        elder.Stats[StatsEnumerated.MeleeAttack]=85;
        elder.Stats[StatsEnumerated.MeleeDefence]=85; elder.Stats[StatsEnumerated.Toughness]=85;
        var master=w.Characters.Spawn(default,elder,0);
        void Send(Move move,Gate side=0)=>school.Inputs(w,new[]{new Intent(id,move,side){Tick=w.Tick}});
        JournalView View()=>(JournalView)school.Publish(w)!;
        Send(Move.Read);
        check(View().Sect=="Wanderer","independent");
        Send(Move.Meditate);
        Send(Move.Observe);
        check(View().Sitting && !View().JobAssigned,"manual meditation on HUD");
        check(WorkOrder.Active(w,id,MeditationJob.Type) && hero.OrderQueue.Count==1 && !school.CanSit(w,id),
            "one-off meditation owns a native order and cannot also run as a job");
        hero.ModTaskBar=new TaskBar("Other activity",.3f);
        check(school.BreathingAt(w) is [{Item1:var sitter}] && sitter==id,"meditation marks only the practitioner for breath trails");
        Send(Move.Meditate);
        check(!View().Sitting && school.BreathingAt(w).Length==0,"ending meditation removes trails");
        check(!WorkOrder.Active(w,id,MeditationJob.Type) && hero.ModTaskBar?.Text=="Other activity","cancel releases only our task and bar");
        hero.ModTaskBar=null;
        for(int k=0;k<16;k++) {
            float phase=k*MathF.PI/8;
            var a=Mod.BreathPoint(Vector3.Zero,phase,0);
            var b=Mod.BreathPoint(Vector3.Zero,phase,1);
            check(MathF.Abs(a.Y)<3 && MathF.Abs(b.Y)<3 && Vector3.Distance(a,b)>10 &&
                Vector3.Distance(a,Mod.BreathPoint(Vector3.Zero,phase+2*MathF.PI,0))<.001f,"breath trails loop around torso "+k);
        }
        Send(Move.Seek);
        check(View().Mentor.Contains("Ready to instruct"),"independent master "+View().Feedback);
        Send(Move.Meditate);
        w.GameHours+=.51;
        school.SlowWorld(w);
        var seated=school.Trained(w,id)!;
        int sky=w.GameHours%24 is >=20 or <6?10:0;
        int bonus=sky+5*FourGates.Path.Guidance(w,id,seated,master,school.Trained(w,master)!)+(seated.Constitution switch {"Frail"=>15,"Reed Pulse"=>35,_=>0});
        check(Math.Abs(seated.VisibleQi-12*.51*2*(1+bonus/100.0))<1e-5,"guided practice "+View().Status);
        check(hero.ModTaskBar==null && View().Sitting && View().Retreat.Contains("+"+bonus+"% Qi"),
            "guided meditation retains progress in details without an overhead label");
        hero.InCombat=true; school.SlowWorld(w); hero.InCombat=false;
        check(hero.ModTaskBar==null,"combat clears meditation bar");
        check(!View().Sitting,"combat interruption");
        check(!school.BreathingAt(w).Any(p=>p.Item1==id),"interruption clears breath effect");
        Send(Move.Join);
        check(View().Sect.Contains("Outer Disciple") && View().Sect.Contains("Jade Sect"),"pledge "+View().Feedback);
        Send(Move.Mission);
        Send(Move.Meditate);
        void Practice(int count) { for(int i=0;i<count;i++) {w.GameHours+=.501;school.SlowWorld(w);} }
        Practice(2);
        Send(Move.Mission);
        check(View().Sect.Contains("Outer"),"mission requirements");
        void Fight(int count) {
            Send(Move.Toggle); Send(Move.Draw);
            for(int i=0;i<count;i++) school.HitResolved(w,new Meitou.Simulation.Combat.CombatHit{
                Attacker=id,Victim=master,Intended=true,Source=Meitou.Simulation.Combat.CombatHitSource.Melee,VictimWasAlive=true,Sequence=i});
            Send(Move.Release);
        }
        Fight(6);Send(Move.Mission);
        check(View().Sect.Contains("Inner"),"first promotion "+View().Job);
        Send(Move.Breakthrough);
        Send(Move.Mission);
        if(!View().Sitting) Send(Move.Meditate);
        Practice(6);Fight(15);Send(Move.Mission);
        check(View().Sect.Contains("Inner"),"requires art");
        bag.Items.Add(new ItemInstance{Record=Art.Book,Quantity=1});
        Send(Move.Study);
        check(bag.Items.Count==1 && View().Cost!="Learned","insufficient resources");
        bag.Items.Clear();
        foreach(var art in Art.All) {
            bag.Items.Add(new ItemInstance{Record=Manuals.Record(Array.IndexOf(Art.All,art)),Quantity=1});
            Send(Move.Study); Practice(2);
            check(bag.Items.Single().Quantity==1,"retain manual "+art.Name);
            Send(Move.Equip);
            check(Math.Abs(stats[art.Stat]-(58+.41f*art.Primary(0)))<.001,"percent "+art.Name+" "+stats[art.Stat]);
            check(Art.All.Where(a=>a!=art).All(a=>stats[a.Stat]==58),"no stacking");
            if(art!=Art.All.Last()) {
                bag.Items.Add(new ItemInstance{Record=Art.All[1].Resource,Quantity=9});
                Send(Move.NextArt); Send(Move.Study);
                check(View().Feedback.Contains("Forget an art") && bag.Items.Last().Quantity==9,"full art slots block purchases");
                school.Inputs(w,new[]{new Intent(id,Move.ForgetArt,0){Tick=w.Tick,Page=Array.IndexOf(Art.All,art)}});
            } else Send(Move.NextArt);
            bag.Items.Clear();
        }
        Send(Move.Mission);
        check(View().Sect.Contains("Core"),"core disciple "+View().Feedback);
        Send(Move.Leave);
        for(int i=0;i<6 && !View().Realm.StartsWith("Second-rate");i++) {
            if(!View().Sitting) Send(Move.Meditate);
            Practice(24);
            Send(Move.Open);
            Practice(16);
            Fight(75);
            var founder=school.Trained(w,id)!;
            for(int j=0;j<32 && founder.Qi<founder.Capacity;j++) founder.Meditate(false,false);
            school.SlowWorld(w);
            var trainee=school.Trained(w,id)!;
            check(Math.Abs(stats.Strength-(50+Realm.Points(trainee)+.41f*Art.All[5].Primary(trainee.Level(5))))<.001,
                "mastery refresh during combat");
            Send(Move.Breakthrough);
        }
        Send(Move.Found);
        check(View().Sect.Contains("Sect Leader"),"founder "+View().Status+" "+View().Feedback);
        var student=w.Characters.Spawn(default,new CharacterCold{Stats=new(),IsPlayer=true},0);
        school.Inputs(w,new[]{new Intent(student,Move.Home,0){Tick=w.Tick}});
        var applicant=school.Trained(w,student)!;
        check(applicant.ApplicantSect=="player" && applicant.Standing==0,"home school uses entrance exam");
        for(int i=0;i<3;i++) applicant.Meditate(false,false);
        applicant.ExamSpar(); applicant.Qi=0;
        school.Inputs(w,new[]{new Intent(student,Move.Home,0){Tick=w.Tick}});
        check(View().Sect.Contains("Outer Disciple"),"join player sect");
        check(View().Signature==Design.Default,"new disciple learns school design");
        w.GameHours=4*24;
        Send(Move.Read); check(View().Match[2].Contains("in 1 days"),"closed event");
        w.GameHours=5*24;
        Send(Move.Read); check(View().Match[2].Contains("now open"),"meet underway");
        w.GameHours=15*24; Send(Move.Read);
        check(View().Match[3].Contains("Three rounds"),"fresh meet");
        using var save=new MemoryStream();
        float equippedStrength=stats.Strength;
        school.Write(save); save.Position=0;
        school.Read(save); school.Ready(w,true); Send(Move.Read);
        check(View().Signature==Design.Default,"signature persists on leader");
        check(View().Sect.Contains("Sect Leader") && View().Mentor.Contains("Bo") && View().Equipped.Contains("Iron Bridge"),"v3 reload");
        check(Math.Abs(stats.Strength-equippedStrength)<.001,"reapply once");
        for(int i=0;i<5;i++) Send(Move.NextArt);
        Send(Move.Equip);
        check(stats.Strength==66 && stats.Stored(StatsEnumerated.Strength)==50,"unequip restores base");
        check(Controls.Direction(0,0,1)==-Vector3.UnitZ && Controls.Direction(0,1,0)==Vector3.UnitX,"camera movement");
        check(Math.Abs(Controls.Direction(2,1,-1).Length()-1)<.001,"diagonal");
        bag.Items.Add(new ItemInstance{Record=Art.Book,Quantity=1});
        w.Buildings.Add(new Meitou.Simulation.Construction.BuildSite{Id="desk",Record="murim-study-desk",Owner=0,Materials=[],Complete=true,Position=w.Characters.Previous[id.Slot].Position});
        Send(Move.Write);
        check(WorkOrder.Active(w,id,WorkOrder.Copy),"native writing order "+View().Feedback);
        w.GameHours+=1.1; school.SlowWorld(w);
        check(bag.Items.Any(x=>x.Record==Manuals.Record(5)),"write manual "+View().Feedback);
        var scroll=bag.Items.Single(x=>x.Record==Manuals.Record(5));
        bag.Remove(scroll);
        var pupil=w.Characters.Cold(student.Slot)!;
        pupil.Inventory=new Inventory();
        check(pupil.Inventory.Add(scroll),"manually transfer");
        void Student(Move action)=>school.Inputs(w,new[]{new Intent(student,action,0){Tick=w.Tick}});
        for(int i=0;i<5;i++) Student(Move.NextArt);
        school.Trained(w,student)!.Rank=1;
        Student(Move.Lesson);
        w.GameHours+=.5; school.SlowWorld(w);
        check(WorkOrder.Active(w,student,WorkOrder.Study) && pupil.ModTaskBar is {Progress:>.49f and <.51f},"study uses native order and progress bar");
        school.Inputs(w,[new StopCommand([student]){Tick=w.Tick}]);
        w.GameHours+=.6; school.SlowWorld(w);
        check(!WorkOrder.Active(w,student,WorkOrder.Study) && pupil.ModTaskBar==null && View().Cost!="Learned","Stop cancels study before awarding knowledge");
        Student(Move.Lesson);
        w.GameHours+=1.1; school.SlowWorld(w);
        check(View().Cost=="Learned","lesson "+View().Feedback);
        pupil.Inventory.Remove(scroll); Student(Move.Equip);
        check(View().Equipped.Contains("Iron Bridge"),"knowledge persists without manual");
        var beforeSpar=View().Conditions;
        Student(Move.Hard);
        w.GameHours+=.51; school.SlowWorld(w);
        check(View().Conditions==beforeSpar && View().Feedback=="Combat is unavailable.","no timed spar credit without combat");
        Send(Move.Read);
        Send(Move.Job);
        check(hero.Jobs.Count==1 && View().JobAssigned,"meditation on job list");
        school.Inputs(w,[new Intent(id,Move.Job,0){Page=1,Tick=w.Tick}]);
        check(hero.Jobs.Count==1 && (hero.Orders&Meitou.Simulation.Player.CharacterOrders.Jobs)!=0,"Shift assignment enables Jobs and preserves one entry");
        var job=new MeditationJob();
        job.Start(w,id.Slot,0);
        check(View().Sitting && school.Pose(w,id,w.Tick)!=null,"assigned seated meditation");
        Send(Move.Job);
        check(hero.Jobs.Count==0 && !View().Sitting,"remove job");
        Send(Move.Diagnose);
        check(View().Profile.Contains("Talent"),"diagnosis");
        Send(Move.Meditate);
        Practice(8);
        Send(Move.Meditate);
        Send(Move.Transfer);
        check(View().Feedback.Contains("Shared"),"qi transfer "+View().Feedback);
        var capped=school.Trained(w,id)!;
        capped.ClearExam();
        capped.Qi=capped.Capacity-1;
        capped.Sessions=6;
        if(!View().Sitting) Send(Move.Meditate);
        check(View().Sitting,"last Qi point can be trained");
        Practice(1);
        check(!View().Sitting && capped.VisibleQi==capped.Capacity,"manual meditation stops at cap");
        foreach(bool npc in new[]{false,true}) {
            int[] totals=new int[3];
            for(int i=0;i<3;i++) {
                var samplePupil=new Disciple{Nature=(ulong)(2*i)<<40,Npc=npc};
                totals[i]=samplePupil.Required;
                for(int rank=1;rank<=3;rank++)
                    for(int stage=0;stage<(rank==3?3:4);stage++) {
                        samplePupil.Rank=rank;samplePupil.Stage=stage;
                        totals[i]+=samplePupil.Required;
                    }
                samplePupil.Rank=4;samplePupil.Stage=0;
                check(samplePupil.Required>42,"Peak surpasses old practice target");
            }
            check(totals.SequenceEqual(new[]{337,240,145}),"career requirements by aptitude for both sides");
            var low=new Disciple{Npc=npc,Rank=1,Nature=2UL<<40};
            var high=new Disciple{Npc=npc,Rank=1,Nature=low.Nature};
            low.Settle(.5,.5,true,false,"hall",false,false,2);
            high.Settle(.5,.5,true,false,"hall",false,false,12);
            check(high.Qi>low.Qi && FourGates.Path.LessonCredit(12)==4 && FourGates.Path.LessonCredit(2)==1,"personal guidance differential");
        }
        foreach(int opened in new[]{0,6,20}) {
            var fighter=new Disciple{Opened=opened,Qi=4};
            for(int i=0;i<6;i++) fighter.ExperienceOf(i%2==1,i%3==0);
            check(fighter.Qi==4 && fighter.Experience==6 && fighter.Required==6 &&
                  fighter.Advance().Contains("Meditate"),"combat earns full XP without filling Qi, even with open channels");
        }
        var practiceGuide=new Disciple();
        check(practiceGuide.PracticeTip.Contains("3/6"),"drill limit before first breakthrough");
        check(practiceGuide.Advance().Contains("Meditate"),"first missing requirement gets first instruction");
        practiceGuide.Train(1000);
        check(practiceGuide.NextStep.Contains("forms") && practiceGuide.Advance().Contains("forms"),"before drill cap");
        practiceGuide.Experience=3;
        check(practiceGuide.PracticeTip.Contains("3 more") && practiceGuide.Advance().Contains("Challenge gives +1"),"drill limit explains live practice");
        check(practiceGuide.NextStep.Contains("Challenge"),"after drill cap");
        practiceGuide.Qi=0;
        practiceGuide.Experience=6;
        check(practiceGuide.PracticeTip=="" && !practiceGuide.Advance().Contains("Challenge"),"hide practice hints once earned");
        practiceGuide.Rank=1; practiceGuide.Stage=1; practiceGuide.Experience=0;
        check(practiceGuide.PracticeTip.Contains("10/20"),"low aptitude changes the stage and drill cap");
        var progress=new Disciple{Nature=11};
        progress.Train(1000);
        check(progress.Advance().Contains("Combat XP 0/6"),"qi alone is insufficient");
        int steps=0;
        while(!progress.Complete && steps<40) {
            progress.Train(1000);
            progress.Experience=progress.Required+300;
            check(progress.Advance().Contains("Breakthrough"),"stage "+steps);
            steps++;
        }
        check(steps==32 && progress.Knowledge==0 && progress.Opened==0 && progress.Realm=="Life and Death / Peak","full progression");
        var unlucky=new Disciple{Rank=7,Stage=3,Learned=63,Opened=20};
        unlucky.Train(999); unlucky.Experience=unlucky.Required;
        while(Meitou.Simulation.Rng.Mix(unlucky.Nature+1)%100>=(ulong)unlucky.Risk) { unlucky.Nature++; unlucky.Experience=unlucky.Required; }
        var advised=new Disciple{Rank=7,Stage=3,Learned=63,Opened=20};
        advised.Train(999); advised.Experience=advised.Required;
        while((int)(Meitou.Simulation.Rng.Mix(advised.Nature+1)%100)!=advised.Risk-1) { advised.Nature++; advised.Experience=advised.Required; }
        check(advised.Advance(2).Contains("Breakthrough") && advised.Rank==8,"guidance saves a narrow miss");
        check(unlucky.Advance().Contains("deviation") && unlucky.Injury>0,"breakthrough backlash");
        while(unlucky.Injury>0) unlucky.Meditate(false,false);
        check(unlucky.Qi==0,"injury healed before training");
        using var prior=new MemoryStream();
        var legacy=new Disciple{Rank=2,Standing=2,Sect="Old school",SectId="jade",Deeds=17,Mission=true,Contacts=4,Sessions=1};
        using(var writer=new BinaryWriter(prior,System.Text.Encoding.UTF8,true)) {
            writer.Write(5);writer.Write(1);writer.Write(hero.LastingId.Value);
            foreach(var field in new[]{legacy.Rank,0,0,0,0,-1}) writer.Write(field);
            legacy.SaveSchool(writer);legacy.SaveMartial(writer);
            writer.Write(11);writer.Write(0);writer.Write(10d);writer.Write("");
        }
        prior.Position=0;
        school.Read(prior);Send(Move.Read);
        check(school.Trained(w,id) is {Standing:2,Deeds:17,Mission:true,Contacts:4,Sessions:1,Issued:11,Goal:0,Heir:false},"version 5 enrollment migration");
        using var old=new MemoryStream();
        using(var writer=new BinaryWriter(old,System.Text.Encoding.UTF8,true)) {
            writer.Write(1); writer.Write(1); writer.Write(hero.LastingId.Value);
            writer.Write(2); writer.Write(15); writer.Write(25);
        }
        old.Position=0;
        school.Read(old); Send(Move.Read);
        check(View().Realm=="Second-rate / Early" && View().Status.Contains("Qi 25/"),"legacy save migration");
        using var v7=new MemoryStream();
        using(var b=new BinaryWriter(v7,System.Text.Encoding.UTF8,true)) {
            var leader=new Disciple{Rank=2,Standing=4,SectId="player",Sect="Earlier school"};
            b.Write(7); b.Write(1); b.Write(hero.LastingId.Value);
            foreach(int value in new[]{2,0,0,0,0,-1}) b.Write(value);
            leader.SaveSchool(b); leader.SaveMartial(b);
            b.Write(0); b.Write(0); b.Write(0d); b.Write(""); leader.WriteChapter(b); leader.WriteNpc(b); b.Write(0);
        }
        v7.Position=0; school.Read(v7); Send(Move.Read);
        check(View().Home && View().Colours==RobeColours.Default && !school.Trained(w,id)!.ReceivedRobe,"version 7 school awaits first issue");
        old.Position=0; school.Read(old); Send(Move.Read);
        var ui=new UiHost();
        var sent=new System.Collections.Generic.List<Intent>();
        check(WindowPlacement.Decode("[-90,50.5]")==new System.Numerics.Vector2(-90,50.5f),"logical window offsets");
        check(WindowPlacement.Decode("[0,1e999]")==null && WindowPlacement.Decode("{")==null &&
              WindowPlacement.Decode("[1]")==null,"ignore invalid window preferences");
        check(WindowPlacement.FitArts(new(700,-800),1280,800)==new System.Numerics.Vector2(100,-106),"keep Arts in a smaller viewport");
        var dockJournal=new Journal(new Controls(null!),sent.Add,"");
        HarmonyLib.AccessTools.Field(typeof(Journal),"journalBlocked").SetValue(dockJournal,true);
        dockJournal.Meditate(false);
        check(sent.Count==0,"dock requires a selected fighter");
        HarmonyLib.AccessTools.Field(typeof(Journal),"lead").SetValue(dockJournal,id);
        dockJournal.Toggle(); dockJournal.Meditate(false); dockJournal.Meditate(true);
        check(!dockJournal.Open && sent.Count==2 && sent[0].Who==id && sent[0].Action==Move.Meditate &&
              sent[1].Who==id && sent[1].Action==Move.Job && sent[1].Page==1,"focused text input allows dock meditation and Shift job without opening Arts");
        HarmonyLib.AccessTools.Field(typeof(Journal),"journalBlocked").SetValue(dockJournal,false);
        dockJournal.Toggle();
        check(dockJournal.Open && sent.Count==3 && sent[2].Action==Move.Read && sent[2].Who==id,"Arts opens for the selected fighter");
        dockJournal.Toggle();
        check(!dockJournal.Open && sent.Count==3,"closing Arts sends no extra commands");
        {
            var focus=new Journal(new Controls(null!),sent.Add,"");
            var overlay=new UiHost();
            using var registration=overlay.Register(focus);
            var tabField=HarmonyLib.AccessTools.Field(typeof(Journal),"tab");
            var viewField=HarmonyLib.AccessTools.Field(typeof(Journal),"view");
            focus.SelectFighter(1,id,false);
            focus.Toggle();
            tabField.SetValue(focus,5);
            viewField.SetValue(focus,View());
            var otherId=new CharacterId(43,9);
            focus.SelectFighter(1,otherId,true);
            check(focus.Open && (int)tabField.GetValue(focus)! ==5 && viewField.GetValue(focus)==null &&
                sent[^1].Who==otherId && sent[^1].Action==Move.Observe,"ARTS tracks portrait, retains tab and clears stale actions");
            focus.SelectFighter(2,id,false);
            check(!focus.Open,"ARTS closes across worlds");
            focus.Toggle();
            tabField.SetValue(focus,9);
            focus.SelectFighter(2,otherId,false);
            check(!focus.Open,"robe editor never silently retargets");
            var nativeRows=new System.Collections.Generic.List<UiControl>();
            void NativeRow(string name,int x,int y)=>nativeRows.Add(new UiControl(name,"Button",new(x,y,80,18),
                name,"test","",true,new System.Collections.Generic.Dictionary<string,string>(),default));
            NativeRow("ShortcutInventoryButton",900,560);
            NativeRow("ShortcutSquadButton",900,640);
            NativeRow("ShortcutHelpButton",900,660);
            NativeRow("OrdersBlockButton",990,560);
            NativeRow("OrdersSneakButton",990,680);
            focus.ClassicArts=Dock.ReserveRow(nativeRows,"ShortcutInventoryButton","ShortcutHelpButton",true);
            focus.ClassicMeditate=Dock.ReserveRow(nativeRows,"OrdersBlockButton","OrdersSneakButton",false);
            check(nativeRows[1].Bounds.Y+nativeRows[1].Bounds.Height<=focus.ClassicArts.Y &&
                focus.ClassicArts.Y+focus.ClassicArts.Height<=nativeRows[2].Bounds.Y &&
                nativeRows[4].Bounds.Y+nativeRows[4].Bounds.Height<=focus.ClassicMeditate.Y,"Faithful reserves two nonoverlapping rows");
            HarmonyLib.AccessTools.Field(typeof(Journal),"classicWelcome").SetValue(focus,true);
            var faithful=overlay.Arrange(UiMode.Faithful,1280,720,new UiBindings(),
                new System.Collections.Generic.Dictionary<string,UiRect>{{UiSlots.Overlay,new(0,0,1280,720)}});
            bool DockAt(string caption,UiRect at)=>faithful.Any(c=>c.Caption==caption && c.Bounds.Contains(at.X+at.Width/2,at.Y+at.Height/2));
            check(DockAt("ARTS",focus.ClassicArts) && DockAt("MEDITATE",focus.ClassicMeditate) &&
                faithful.Any(c=>c.Caption=="Open guide"),"Faithful dock and welcome");
            sent.RemoveRange(3,sent.Count-3);
        }
        var selected=(System.Collections.Generic.List<CharacterId>)HarmonyLib.AccessTools.Field(typeof(Journal),"group").GetValue(dockJournal)!;
        selected.Add(id);selected.Add(new CharacterId(42,1));
        dockJournal.Meditate(false);
        check(sent.Count==5 && sent.Skip(3).All(c=>c.Action==Move.Job && c.Page==1) &&
            sent.Skip(3).Select(c=>c.Who).SequenceEqual(selected),"group assigns one recurring job per fighter");
        dockJournal.ApplyGroup(0,0,0);
        check(sent.Count==5,"unchanged squad settings do not cycle individual choices");
        dockJournal.ApplyGroup(7,2,2);
        check(sent.Count==11 && selected.All(member=>sent.Skip(5).Where(c=>c.Who==member)
            .Select(c=>(c.Action,c.Page)).SequenceEqual(new[]{(Move.Policy,7),(Move.Policy,2),(Move.Job,2)})),
            "selected fighters each receive priority, Qi reserve and remove-only job orders");
        var saberPreview=new Shelf(new Design("Test blade",8,1,0),1,0,0,0,false);
        check(Journal.WeaponFit(saberPreview,StatsEnumerated.Sabres)=="Sabres ready" &&
            Journal.WeaponFit(saberPreview,StatsEnumerated.Katanas)=="Needs sabres" &&
            Journal.WeaponFit(saberPreview with {Art=new Design("Test palm",5,1,1)},StatsEnumerated.Sabres)=="Fight unarmed" &&
            Journal.WeaponFit(saberPreview with {Common=0},null)=="Any weapon","weapon requirements visible before equip");
        var book=new Journal(new Controls(null!),cmd=>school.Inputs(w,new[]{cmd with {Tick=w.Tick}}),"");
        using var reg=ui.Register(book);
        HarmonyLib.AccessTools.Field(typeof(Journal),"lead").SetValue(book,id);
        HarmonyLib.AccessTools.Field(typeof(Journal),"open").SetValue(book,true);
        HarmonyLib.AccessTools.Field(typeof(Journal),"view").SetValue(book,View());
        HarmonyLib.AccessTools.Field(typeof(Journal),"martial").SetValue(book,school.RecordFor(w,id));
        var expected=new System.Collections.Generic.Dictionary<int,string>{
            [0]="MARTIAL TRAINING",[2]="Trace rival",[3]=View().Standing==0?"Entrance exam":View().Standing==4?"School status":"Mission and training details",[4]="Cycle title",[1]="Martial Arts",[11]=View().Standing>0?View().Sect:"SECT LIBRARY",[5]="Open channel",[6]="First steps",
            [8]="CHAPTER DIRECTORY",[15]="INTERNAL METHODS",[22]="Martial Record",[18]="ROADS OF THE OLD EMPIRE",
            [21]="SECT ROSTER",[20]="No disciplinary record", [19]="SECT TRADITIONS",[9]="FOUND A SECT",[10]="ART CREATOR"};
        foreach(var (width,height) in new[]{(1280,720),(1920,1080),(2560,1440)}) {
            foreach(var mode in new[]{UiMode.Meitou,UiMode.Faithful}) foreach(int tab in expected.Keys) {
                HarmonyLib.AccessTools.Field(typeof(Journal),"tab").SetValue(book,tab);
                var lines=ui.Arrange(mode,width,height,new UiBindings(),new System.Collections.Generic.Dictionary<string,UiRect>{{UiSlots.Overlay,new(0,0,width,height)}});
                bool personal=tab is 0 or 1 or 2 or 3 or 4 or 5 or 6 or 15 or 22;
                if(width==1280) {
                    var native=((Func<UiNode>)HarmonyLib.AccessTools.Field(typeof(Journal),"content").GetValue(book)!)();
                    if(tab==5) {
                        var layers=native.Children.Where(n=>n.Kind==UiNodeKind.Image).ToArray();
                        check(layers.Length>=23 && layers.All(n=>n.Image!=null && n.Image.StartsWith("channels/") &&
                            System.IO.File.Exists(System.IO.Path.Combine("mod/Kenshi Martial World",n.Image))),
                            "Meitou meridian images use packaged mod-relative paths");
                    }
                    check(native.Children.All(n=>n.Text!="Close") && native.Children.Any(n=>n.Kind==UiNodeKind.Button),
                        "native chrome owns close on page "+tab);
                    check(native.Children.All(n=>n.Placement.Top.Pixels>=(personal?0:50) &&
                        n.Placement.Left.Pixels>=0 && n.Placement.Left.Pixels+n.Placement.Width.Pixels<=(personal?1080:606) &&
                        n.Placement.Top.Pixels+n.Placement.Height.Pixels<=550),"native content bounds "+tab);
                }
                check(lines.Any(x=>x.Caption=="Meditate")== (tab is 1 or 5 or 6 or 15 or 22) && lines.Any(x=>x.Caption.StartsWith(expected[tab])),"record page "+tab);
                check(!lines.Any(x=>x.Caption.StartsWith("Manuals") && !(tab==6 && x.Argument=="guide/4" && x.Caption=="Manuals and arts")),"no parallel inventory tab");
                check(!lines.Any(x=>x.Caption is "BASE ATTRIBUTES" or "TRAINED SKILLS" or "Skills") && new[]{"Martial Record","Jianghu","Sect","Titles"}.All(title=>lines.Any(x=>x.Caption==title && x.Argument.StartsWith("tab"))==personal),"native stats own the skill list");
                check(!lines.Any(x=>x.Argument is "True" or "False"),"no highlight flags dispatched as actions");
                if(tab==6) foreach(var (page,i) in Journal.GuidePages.Select((page,i)=>(page,i)))
                    check(lines.Any(x=>x.Argument=="guide/"+i && x.Caption==page.Title) && page.Lines.Length==6,"guide topic "+page.Title);
                var labels=lines.Where(x=>!string.IsNullOrEmpty(x.Caption)).ToArray();
                foreach(var a in labels) {
                    var b=a.Bounds;
                    check(b.X>=0 && b.Y>=50 && b.X+b.Width<=width && b.Y+b.Height<=height,"record bounds "+a.Caption);
                    foreach(var other in labels.Where(x=>x!=a)) {
                        var o=other.Bounds;
                        if(Math.Min(b.X+b.Width,o.X+o.Width)>Math.Max(b.X,o.X)+1 &&
                           Math.Min(b.Y+b.Height,o.Y+o.Height)>Math.Max(b.Y,o.Y)+1)
                            throw new Exception("record overlap "+a.Caption+" / "+other.Caption);
                    }
                }
            }
        }
        void Click(string prefix) {
            var lines=ui.Arrange(UiMode.Meitou,2560,1440,new UiBindings(),new System.Collections.Generic.Dictionary<string,UiRect>{{UiSlots.Overlay,new(0,0,2560,1440)}});
            var button=lines.Single(x=>x.Caption.StartsWith(prefix) && x.Action.Length>0);
            var b=button.Bounds;
            var p=new Vector2(b.X+b.Width/2,b.Y+b.Height/2);
            check(MyGuiPresentation.HitTest(lines,p.X,p.Y)==button,"pointer hits "+prefix);
            check(ui.Press(button,p) && ui.PointerUp(p),"press and release "+prefix);
            HarmonyLib.AccessTools.Field(typeof(Journal),"view").SetValue(book,View());
        }
        Click("Cancel"); Click("Cancel");
        book.OpenPalette(id);
        UiControl[] Picker()=>ui.Arrange(UiMode.Meitou,1920,1080,new UiBindings(),new System.Collections.Generic.Dictionary<string,UiRect>{{UiSlots.Overlay,new(0,0,1920,1080)}}).ToArray();
        void TypeHex(string arg,string hex) {
            var field=Picker().Single(x=>x.Argument==arg);
            check(field.Type=="EditBox" && ui.DispatchText(new MyGuiEvent(MyGuiScreenHost.OverlayScreen,field.Name,"text",hex)) &&
                Picker().Single(x=>x.Argument==arg).Caption==hex,"edit "+arg);
        }
        check(RobeColours.Parse("#000000",out int black) && black==0 &&
            RobeColours.Parse("FFFFFF",out int white) && white==0xffffff &&
            !RobeColours.Parse("ffffff0",out _) && !RobeColours.Parse("123",out _),"RGB endpoints and length");
        Click("Snow");
        TypeHex("cloth","#XYZ123");
        check(!Picker().Any(x=>x.Argument=="saveDye"),"invalid colour cannot found");
        TypeHex("cloth","#001aF0"); TypeHex("trim","abcdef");
        void ByArg(string arg) {
            var control=Picker().First(x=>x.Argument==arg);
            var b=control.Bounds;
            var p=new Vector2(b.X+b.Width/2,b.Y+b.Height/2);
            check(MyGuiPresentation.HitTest(Picker(),p.X,p.Y)?.Name==control.Name && ui.Press(control,p) && ui.PointerUp(p),"use "+arg);
            HarmonyLib.AccessTools.Field(typeof(Journal),"view").SetValue(book,View());
        }
        Click("Art Creator");
        TypeHex("artName","Stone Crane");
        ByArg("nextFocus"); ByArg("power4"); ByArg("nextForm");
        Click("Use at founding");
        Click("Confirm founding");
        check(View().Signature==new Design("Stone Crane",1,4,1),"custom art at founding");
        book.Toggle(); Click("Equip");
        var author=school.Trained(w,id)!;
        check(author.Form==1 && author.Equipped==Design.Slot && author.ActiveArt.Stat==StatsEnumerated.MeleeDefence,"equip custom form");
        check(Techniques.Candidate(author,Gate.Thrust,true,w.Tick)==1 && Techniques.Candidate(author,0,true,w.Tick)==1,"manual and automatic custom attack selection");
        for(int stat=0;stat<Design.Labels.Length;stat++) {
            int priorGoal=0, priorBonus=0;
            for(int tier=0;tier<5;tier++) {
                var a=new Design("Test",stat,tier,0);
                check(a.Goal(4)>priorGoal && a.Percent(4)>priorBonus && a.Percent(4)==a.Cap,"benefit and difficulty "+stat+" "+tier);
                priorGoal=a.Goal(4); priorBonus=a.Percent(4);
                for(int i=1;i<=4;i++) check(a.Percent(i)>a.Percent(i-1) && a.Goal(i)>a.Goal(i-1),"mastery increases at every level");
            }
        }
        check(Order.All.Select(s=>s.Signature.Name).Distinct().Count()==10 &&
            Order.All.Select(s=>(s.Signature.Focus,s.Signature.EffectiveForm)).Distinct().Count()==10,"distinct sect disciplines");
        foreach(var order in Order.All) {
            var spec=order.Signature;
            check(spec.Valid && spec.Build().WeaponArt && spec.EffectiveForm==spec.Form,"valid lineage "+order.Code);
            foreach(bool npc in new[]{false,true}) {
                var studentCase=new Disciple{Npc=npc,Standing=1,Rank=2,Equipped=Design.Slot,Qi=100};
                studentCase.BeginLineage(spec); studentCase.LearnPage(spec,1); studentCase.Equipped=Design.Slot;
                for(int page=1;page<=4;page++) {
                    studentCase.Pages=page;
                    studentCase.PracticeEquipped(9999);
                    check(studentCase.Drills==spec.Goal(page) && studentCase.Level(Design.Slot)==page &&
                        studentCase.CanTrigger(100)==(page>=2),"page ceiling "+order.Code+" "+page);
                    if(spec.Form is 0 or 1 or 5) {
                        Gate gate=spec.Form switch {0=>Gate.Left,1=>Gate.Thrust,_=>Gate.Overhead};
                        foreach(var input in new[]{Gate.None,gate})
                            check(Techniques.Candidate(studentCase,input,spec.Focus==5,100)==(page==1?-1:spec.Form),"page technique "+order.Code);
                    }
                }
            }
        }
        int[] expectedCaps={10,18,50,50,18,24,50,46,46,46,50,50,50,32,50};
        for(int focus=0;focus<expectedCaps.Length;focus++)
            check(new Design("Test",focus,4,0).Percent(4)==expectedCaps[focus],"custom focus ceiling "+focus);
        var heroStats=hero.Stats!;
        heroStats[StatsEnumerated.MeleeDefence]=50;
        Art.Apply(w,id,author);
        author.PracticeEquipped(9999,true);
        check(author.Level(6)==2 && author.Drills==138,"scaled sparring cap");
        author.PracticeEquipped(9999);
        Art.Apply(w,id,author);
        check(author.Level(6)==4 && author.Drills==750 &&
            Math.Abs(heroStats[StatsEnumerated.MeleeDefence]-(50+Realm.Points(author)+41*.18f))<.001,"max custom defence applies soft cap and realm");
        using var designSave=new MemoryStream();
        school.Write(designSave); designSave.Position=0; school.Read(designSave); school.Ready(w,true); Send(Move.Read);
        author=school.Trained(w,id)!;
        check(View().UsingSchool && View().Signature?.Name=="Stone Crane" && View().Drills==750 && author.Form==1,"equipped design save round trip");
        Click("Remove");
        check(View().Home && View().Colours==new RobeColours(0x001af0,0xabcdef),"custom founding colours");
        book.OpenPalette(id); Click("Plum"); Click("Cancel");
        check(View().Colours.Cloth==0x001af0,"cancel preserves colours");
        book.OpenPalette(id); Click("Ink"); Click("Apply colours");
        check(View().Colours==new RobeColours(0x202331,0xaf374d),"leader changes colours");
        w.Player.FactionColour=Meitou.Data.Gameplay.ItemColours.CustomId(0x102030,0xbbaacc);
        book.Command(id,Move.SetColours,1);
        check(View().Colours==new RobeColours(0x102030,0xbbaacc),"native faction colours copied to robes");
        book.OpenCreator(id); ByArg("power1"); Click("Teach school");
        check(author.Drills==750,"redesign waits for confirmation");
        Click("Confirm replacement"); check(author.Drills==750 && author.Lineage!.Power==1 && author.Knowledge==2,"redesign preserves prior mastery");
        book.Toggle();
        var rows=Picker().Where(x=>x.Argument.StartsWith("pick/")).ToArray();
        check(rows.Length==2 && Picker().Count(x=>x.Argument.StartsWith("use/"))==2,"known arts and actions share one table");
        ByArg(rows[1].Argument);
        check(Picker().Any(x=>x.Caption.Contains("750 pts")),"browse original school art");
        Click("Forget art");
        check(author.Knowledge==2,"forget waits for confirmation");
        Click("Confirm forget");
        check(author.Knowledge==1 && author.Forgotten.Values.Contains(750),"confirmed forget frees one slot");
        Click("Meridians");
        check((int)HarmonyLib.AccessTools.Field(typeof(Journal),"tab").GetValue(book)! ==5,"meridian view");
        for(int marker=0;marker<20;marker++) {
            var n=Picker().Single(x=>x.Name.EndsWith("node"+marker));
            var center=new Vector2(n.Bounds.X+n.Bounds.Width/2,n.Bounds.Y+n.Bounds.Height/2);
            check(MyGuiPresentation.HitTest(Picker(),center.X,center.Y)?.Name==n.Name &&
                ui.Press(n,center) && ui.PointerUp(center),"meridian node "+marker);
            check(Picker().Any(x=>x.Caption==Meridian.Benefits[marker]),"meridian benefit "+marker);
            check(Picker().Any(x=>x.Caption==Meridian.All[marker].Course),"meridian detail "+marker);
        }
        check(author.Opened==0 && author.Qi==25 && !Picker().Any(x=>x.Argument=="openPoint"),"inspection never spends qi");
        var choice=new Disciple{Rank=1,Qi=40};
        choice.Open(5);
        choice.Open(13);
        check(choice.Opened==1 && choice.Qi==25 && choice.Sound(5) && !choice.Sound(0),"choose primary before extraordinary");
        choice.Open(3);
        choice.Qi=choice.Capacity;
        choice.Refine(5,1);
        choice.Severed=1;
        check(choice.FocusLevel(5)==2 && !choice.Sound(3) && choice.Refinements==1,"sever most recent choice");
        check(Art.Combined(20,20)==20 && Art.Combined(100,20)<32,"overlap taper independent of order");
        Click("Next  /  Lung");
        Click("Open channel");
        check(author.Opened==1 && author.Qi==10 && !Picker().Any(x=>x.Argument=="openPoint"),"one opening and low qi");
        author.Qi=30;
        school.Inputs(w,new[]{new Intent(id,Move.Open,0){Tick=w.Tick,Page=1}});
        check(author.Qi==30 && author.Opened==1,"stale queued opening cannot spend twice");
        author.Qi=author.Capacity;
        int fullQi=author.Qi;
        ByArg("point0");
        Click("Refine to L2");
        check(author.Qi==fullQi-35 && author.Opened==1 && author.ChannelLevel(0)==2,"refine via diagram");
        author.Qi=author.Capacity;
        school.Inputs(w,new[]{new Intent(id,Move.Open,0){Tick=w.Tick,Page=21}});
        check(author.Qi==author.Capacity && author.ChannelLevel(0)==2,"stale refinement ignored");
        using(var levelsSave=new MemoryStream()) {
            author.LearnCommon(2,2);
            author.Uses[2]=55;
            ByArg("point5");
            Click("Open channel");
            check(author.Sound(5) && !author.Sound(1),"open chosen channel via diagram");
            author.Qi=author.Capacity;
            school.Write(levelsSave); levelsSave.Position=0;
            school.Read(levelsSave); school.Ready(w,true); Send(Move.Read);
            author=school.Trained(w,id)!;
            check(author.CommonPages(2)==2 && author.Uses[2]==55,"partial general manual and mastery saved");
            check(author.ChannelLevel(0)==2 && author.Qi==fullQi+3 && author.Sound(5) && !author.Sound(1),"refinement and expanded reserve saved");
        }
        Click("Arts");
        Click("Jianghu"); Click("Titles"); Click("Sect");
        Click("Martial Record"); Click("Arts");
        Click("Examine");
        check(!View().Constitution.StartsWith("Unknown"),"diagnosis visible");
        Click("Arts");
        var previous=View().Flow;
        Click("Qi policy");
        check(View().Flow!=previous,"new qi policy");
        Click("Breakthrough");
        check(View().Feedback.Contains(View().Need) && View().Need.Length>0,"specific breakthrough deficit");
        check(!author.NeedsPractice,"full Qi ends ordinary meditation without a second meter");
        author.Qi-=10;
        Click("Meditate");
        check(View().Sitting,"clicked meditate");
        Click("End meditation");
        check(!View().Sitting,"clicked stop");
        Click("Assign meditation job");
        check(View().JobAssigned,"clicked assign job");
        Click("Remove meditation job");
        check(!View().JobAssigned,"clicked remove job");
        Click("Assign meditation job");
        job.Start(w,id.Slot,0);
        HarmonyLib.AccessTools.Field(typeof(Journal),"view").SetValue(book,View());
        Click("Stop meditation job");
        check(!View().Sitting && !View().JobAssigned,"stop on duty");
        foreach(float scale in new[]{.8f,1f,1.5f,2f}) {
            float h=(204-40)*scale/7;
            var arts=Dock.Arts(6*scale,8*scale+6*(h+4*scale),46*scale,h,4*scale);
            float pitch=(204-16-25)*scale/8;
            var meditate=Dock.Meditate(8*scale,8*scale+7*pitch,100*scale,pitch-3*scale);
            check(Math.Abs(arts.Y+2*arts.Height+4*scale-196*scale)<.01f,"Wiki follows ARTS");
            check(meditate.Y>146*scale && meditate.Y+meditate.Height<171*scale,"meditate between sneak and run");
        }
        school.Inputs(w,new[]{new Intent(id,Move.SelectArt,0){Page=4,Tick=w.Tick}});
        check(View().Page==4 && View().Art.Contains("Mountain Root"),"direct selection");
        school.Inputs(w,new[]{new Intent(id,Move.SelectArt,0){Page=-1,Tick=w.Tick}});
        check(View().Page==4,"invalid selection ignored");
        var ctx=new UiMenuTargetContext(new UiMenuTarget(UiMenuTargetKind.Character,"Student",default){
            Character=new CharacterSnapshot(id,null,default,0,[])
        },new[]{id},default,()=>false,()=>w.Tick,_=>{});
        check(!ui.MenuVerbs(ctx).Any(v=>v.Caption is "Field medicine" or "Chapter duties" or "Reputation and challenges"),"retired popup routes");
        book.Command(id,Move.Jianghu,7);
        book.Command(id,Move.Jianghu);
        check(View().Feedback.Contains("realm",StringComparison.OrdinalIgnoreCase),"native Jianghu action feedback");
        Click("Methods"); Click("Defensive");
        check(author.TechniqueMode==4,"defensive order");
        Click("Balanced"); Click("Cycle primary");
        check(author.TechniqueMode==1,"method action routed");
        check(!Picker().Any(x=>x.Caption is "World" or "Sect Hall" or "Claim seat" or "Medicine") && Picker().Any(x=>x.Caption=="Jianghu"),"martial navigation on Methods");
    }
}
