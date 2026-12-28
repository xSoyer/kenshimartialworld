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
static class LivingTests {
    public static void Run(GameDatabase db,Action<bool,string> check) {
        var sect=Order.All[0];
        check(Order.All.All(o=>Path.IsHallTutor(o.Registrar)) && !Path.IsHallTutor("random-registrar") &&
            !Path.IsHallTutor("murim-scroll-courier"),"only designated hall teachers may spar at their home posts");
        var third=new Disciple{Rank=1};
        var secondRate=new Disciple{Rank=2};
        var firstRate=new Disciple{Rank=3};
        check(Realm.Conditioning(third,secondRate,false,0)==1 && Realm.Conditioning(third,firstRate,false,0)<1,"armed threshold");
        check(Realm.Conditioning(third,secondRate,true,0)<Realm.Conditioning(third,secondRate,true,20) &&
            Realm.Conditioning(third,secondRate,true,40)==1 && Realm.Conditioning(secondRate,third,true,0)==1,"trained strikes overcome conditioning");
        check(Realm.Conditioning(third,firstRate,true,0)>.1f && Realm.Conditioning(third,third,true,0)==1,"no immunity or equal realm penalty");
        secondRate.Policy=3;
        check(Realm.Conditioning(third,secondRate,true,0)==1,"concealed force gives no conditioning");
        secondRate.Policy=0; secondRate.DantianDamage=3;
        check(Realm.Conditioning(third,secondRate,true,0)==1,"destroyed dantian gives no conditioning");
        var fs=new[]{new FactionData{Id=FactionData.PlayerId,Name="Player"},new FactionData{Id="free",Name="Free"},new FactionData{Id=sect.Id,Name=sect.Name},new FactionData{Id="200-gamedata.base",Name="Dust Ridge"}};
        var data=new PopulationData{Db=db,Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs),Sites=[]};
        var ground=new OpenGroundWalkability((_,_)=>150);
        var path=new Path();
        var techniques=CombatDatabase.From(db);
        var race=RaceData.From(db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
        var combat=new CombatSystem(techniques.Techniques,techniques.Constants,GameConstants.FromDatabase(db),BodyOptions.Default,AnimationLengths.Load(Environment.GetCommandLineArgs()[1]));
        var record=db.OfType(Meitou.Data.Fcs.FcsRecordType.Character).First(ch=>{
            var set=data.Dialogue.SetFor(ch.StringId,null,false,false,false);
            return !ch.GetBool("unique") && (set.HasEffect(DialogueActions.JoinSquadWithEdit) || set.HasEffect(DialogueActions.JoinSquadFast));
        });
        using var pop=new PopulationSystem(data);
        using var w=new World(new WorldSettings{PublishSnapshots=false},ground,new ITickSystem[]{new MovementSystem(new PathService(ground,true)),combat,path,pop,new Meitou.Simulation.Production.ProductionSystem(data)});
        w.Player.Faction=0;
        var party=SquadManagement.NewSquad(w,db,new Vector3(1000,150,1000),"Crane");
        CharacterId Make(string name,int faction,float x,Disciple d,float z=1000) {
            var c=new CharacterCold{Name=name,Race=race,Medical=MedicalState.Create(race,40),RecordId=name=="Lin"?record.StringId:"",Stats=new CharacterStats(),Inventory=new Inventory(),Fighter=new Fighter(null,[]),Faction=faction,IsPlayer=faction==0};
            c.Stats[StatsEnumerated.MeleeAttack]=faction==1?25:80;
            var id=w.Characters.Spawn(new CharacterHot{Position=new(x,150,z),Health=100,MaxSpeed=65,WalkSpeed=30},c,w.Tick);
            if(faction==0) { c.SquadId=party.Id; party.Members.Add(id); party.Leader=id; }
            path.Seed(w,id,d);
            return id;
        }
        var head=new Disciple{Rank=3,SectId="player",Sect="Crane",Standing=4,Closed=true};
        head.BeginLineage(new Design("Crane Fist",5,0,1));
        var lead=Make("Shan",0,1000,head);
        var d=new Disciple{Rank=2};
        var visitor=Make("Lin",1,1950,d);
        var cinder=Disciplines.All.First(x=>x.Key=="cinder").Art;
        check(ArtFlash.DyeFor(cinder,0)==0xFFDB52 && ArtFlash.DyeFor(null,123)==123,"school dye and fallback");
        var ember=ArtFlash.Ink(ArtFlash.DyeFor(cinder,0),1);
        check(ember.X>ember.Y && ember.Y>.55f && ember.Y>8*ember.Z && ember.X<=1,"Cinder Boxing renders gold without a white floor");
        check(ArtFlash.KickingSide(2,0,6)==3 && ArtFlash.KickingSide(3,6,0)==2 && ArtFlash.KickingSide(3,1,0)==3,"lifted foot overrides planted leg only on high kicks");
        var kickStyle=Disciplines.All.First(x=>x.Key=="scree").Art;
        path.Flash(w,lead,head,ArtMotion.Strike,2,new EquippedArt(Art.All[1],1,3,4,kickStyle));
        var footCue=path.VisibleFlashes(w).Single();
        check(footCue.Motion==ArtMotion.Kick && footCue.Limb==2 && footCue.Dye==ArtFlash.DyeFor(kickStyle,0),"kick follows striking leg with its own sect colour");
        path.Flash(w,lead,head,ArtMotion.Guard);
        path.Flash(w,visitor,d,ArtMotion.Strike,windup:new EquippedArt(Art.All[1],1,3,4,cinder));
        var preview=path.VisibleFlashes(w).First();
        check(preview.Dye==0xFFDB52 && preview.Strength<.8f && !preview.Finish,"windup uses the selected art and never forecasts a finish");
        path.InterruptPreview(visitor);
        check(path.VisibleFlashes(w).Single().Who==lead,"incoming contact cancels the victim preview only");
        var bladeCue=preview with {Motion=ArtMotion.Strike};
        check((preview with {Motion=ArtMotion.Blunt}).LightPower<bladeCue.LightPower*.5f &&
              (preview with {Motion=ArtMotion.Polearm}).Duration>bladeCue.Duration &&
              (preview with {Motion=ArtMotion.Fist}).Duration>bladeCue.Duration,"restrained blunt glow and longer polearm and fist accents");
        path.Flash(w,visitor,d,ArtMotion.Guard);
        var cues=path.VisibleFlashes(w);
        check(cues[0].Duration is >.3f and <.45f && (cues[0] with {Finish=true}).Duration>cues[0].Duration && preview.Duration>=.65f,"guard and strike readability at 1x with longer finishes");
        check(cues.Length==2 && cues[0].Strength<cues[1].Strength && cues[0].Who==visitor && cues[1].Who==lead,"same visual rules for both sides");
        d.Concealed=true;
        check(path.VisibleFlashes(w).Single().Who==lead,"concealed NPC drops its flash");
        d.Concealed=false;
        var candidate=w.Characters.Cold(visitor.Slot)!;
        candidate.NpcClass=FundamentalType.Adventurer;
        candidate.FactionImportance=.05f;
        w.TellReady(false); w.RunTicks(3);
        path.LivingTick(w,true);
        check(d.Standing==0 && d.ApplicantSect=="","closed door");
        head.Closed=false;
        foreach(var role in new[]{FundamentalType.Military,FundamentalType.LawEnforcement,FundamentalType.Trader,FundamentalType.Diplomat}) {
            candidate.NpcClass=role;
            candidate.FactionImportance=0;
            path.LivingTick(w,true);
            check(d.ApplicantSect=="","recruit dialogue does not poach "+role);
        }
        candidate.NpcClass=FundamentalType.Adventurer;
        candidate.FactionImportance=1;
        path.LivingTick(w,true);
        check(d.ApplicantSect=="","important adventurers remain with their factions");
        candidate.FactionImportance=.05f;
        w.RunTicks(148);
        check(d.ApplicantSect=="player" && d.Standing==0,"local NPC applies before walking");
        for(int i=0;i<1800 && !d.HomeSchool;i++) w.RunTick();
        var c=w.Characters.Cold(visitor.Slot)!;
        check(d.HomeSchool && d.Standing==1 && d.Npc && c.IsPlayer && c.Faction==0 && w.Squads.IsIndependent(c.SquadId),
            $"walk to school and join autonomous faction ({d.ApplicantSect}, {w.Characters.Previous[visitor.Slot].Position}, {c.SquadId})");
        check(party.Members.Count==1 && SquadManagement.LedSquads(w).Count==1,"party stays unchanged");
        check(d.ReceivedRobe && d.Lineage==head.Lineage,"member receives robe and lineage");
        for(int i=0;i<7*48 && (d.Standing<2 || !d.Mission);i++) { w.GameHours+=.51; w.RunTick(); }
        check(d.Standing==2 && d.Mission && d.Npc,"autonomous promotion to Inner "+d.Job+" "+c.Running?.Row+" "+d.Voluntary+" "+d.Contacts+" "+d.Sessions);
        var chapter=w.Squads.Find(c.SquadId)!;
        var platoon=new Meitou.Data.Fcs.FcsRecord();
        AutonomySave.Write(platoon,chapter);
        check(platoon.Strings[AutonomySave.OwnerKey]=="fourgates","saved squad owner matches manifest");
        AutonomySave.Read(platoon,chapter);
        check(SquadAutonomy.DropUnowned(w,owner=>owner=="fourgates")==0 && chapter.Independent,
            "native load keeps active Four Gates disciples autonomous");
        platoon.Strings[AutonomySave.OwnerKey]="fourgates.disciples";
        AutonomySave.Read(platoon,chapter);
        check(SquadAutonomy.DropUnowned(w,owner=>owner=="fourgates")==0 && chapter.Independent &&
            chapter.AutonomyOwner=="fourgates","0.20 chapter autonomy survives native cleanup");
        using var save=new MemoryStream();
        path.Write(save); save.Position=0; path.Read(save); path.Ready(w,true); w.RunTicks(2);
        d=path.Trained(w,visitor)!;
        check(d is {HomeSchool:true,Npc:true,Standing:2} && d.ServiceHours>=24,"AI member survives save");
        for(int i=0;i<21*48 && d.Standing<3;i++) { w.GameHours+=.51; w.RunTick(); }
        check(d.Standing==3 && d.Entitled==3 && d.Npc && d.ServiceHours>=72,"autonomous Core with trained school art "+d.Job+" / "+d.Drills);
        var junior=new Disciple{Rank=1,Teacher=w.LastingIds.GetOrGive(lead).Value,Master="Shan"};
        var second=Make("Xia",1,1005,junior);
        w.RunTicks(3);
        path.LivingTick(w,true);
        check(junior.HomeSchool && w.Characters.Cold(second.Slot)!.SquadId==c.SquadId,"independent pupil joins the existing chapter");
        for(int i=0;i<3400 && junior.Experience==0;i++) w.RunTick();
        check(junior.Experience>0 && !path.InEncounter(second),"loaded disciples complete live point sparring");
        var senior=Make("Sun",2,1800,new Disciple{Rank=4,Standing=3,Sect=sect.Name,SectId=sect.Id});
        var novice=new Disciple{Teacher=w.LastingIds.GetOrGive(senior).Value};
        var guest=Make("Ye",1,1804,novice);
        w.RunTicks(2);
        for(int i=0;i<5;i++) { w.GameHours+=.51; w.RunTick(); path.LivingTick(w,true); }
        check(novice.Standing==1 && novice.SectId==sect.Id && w.Characters.Cold(guest.Slot)!.Faction==2,"NPC faction exam and transfer");
        var applicant=new Disciple{Rank=1};
        var jin=Make("Jin",0,1810,applicant);
        w.Characters.Cold(jin.Slot)!.Stats![StatsEnumerated.MeleeAttack]=10;
        var rival=Make("Shen",2,1815,new Disciple{Rank=4,Standing=3,SectId=sect.Id,Sect=sect.Name});
        w.Characters.Cold(rival.Slot)!.Stats![StatsEnumerated.MeleeAttack]=95;
        w.RunTicks(2);
        string Ask(CharacterId other,int page)=>path.Speak(w,jin,applicant,Path.Speech(jin,other,page,w.Tick));
        check(Ask(visitor,3).Contains("100") && applicant.Teacher==0,"distant master rejected");
        string response=Ask(senior,3);
        check(applicant.Teacher==w.Characters.Cold(senior.Slot)!.LastingId.Value && applicant.Teacher!=0,
            "exact master instead of stronger bystander "+response);
        var local=new Disciple{Rank=2};
        var emerging=new Disciple{Rank=1,Fame=5};
        check(Path.ChallengePriority(emerging,3,local,4)==1,"known fighter attracts a peer before ten victories");
        local.Rank=4;
        check(Path.ChallengePriority(emerging,3,local,4)==0,"unmatched stranger will not seek out a novice");
        emerging.Rival=4; local.Rival=3; emerging.Fame=0;
        check(Path.ChallengePriority(emerging,3,local,4)==3,"personal rematch before public fame");
        local.Concealed=true;
        check(Path.ChallengePriority(emerging,3,local,4)==0,"hidden expert remains discreet");
        applicant.Challenger=w.LastingIds.GetOrGive(rival).Value;
        check(Ask(senior,Path.DeclineRival).Contains("passed") && applicant.Challenger!=0,"decline names the right challenger");
        check(Ask(rival,Path.DeclineRival).Contains("Another day") && applicant.Challenger==0 &&
            !path.InEncounter(jin) && !data.Relations.IsHostile(2,0),"decline is peaceful");
        applicant.Rival=w.LastingIds.GetOrGive(rival).Value;
        var rivalStudent=path.Trained(w,rival)!;
        bool concealed=rivalStudent.Concealed;
        rivalStudent.Concealed=false;
        string leadStory=Ask(senior,Path.RoadNews);
        check(leadStory.Contains("rival Shen"),"teacher reports a loaded rival "+leadStory);
        rivalStudent.Concealed=true;
        check(!Ask(senior,Path.RoadNews).Contains("Shen"),"news respects concealed practitioner");
        rivalStudent.Concealed=concealed;
        applicant.Rival=0;
        Ask(rival,9);
        check(applicant.Teacher!=0,"bystander cannot dismiss master");
        Ask(senior,8);
        check(applicant.MasterGoal>0,"assigned personal training by master");
        check(!Ask(rival,Path.PersonalLesson).StartsWith("Training for") && !WorkOrder.Active(w,jin,Path.DrillRow),"only own master teaches");
        applicant.Stage=3;
        int advice=path.MasterRelief(w,jin,applicant);
        check(advice>0 && applicant.RequirementsWith(advice).Contains($"Success {100-applicant.Risk+advice}%"),"personal master lowers displayed risk "+advice);
        var mentorCold=w.Characters.Cold(senior.Slot)!;
        mentorCold.InCombat=true;
        check(path.MasterRelief(w,jin,applicant)==0,"busy teacher cannot protect a breakthrough");
        mentorCold.InCombat=false;
        applicant.Stage=0;
        var pupil=w.Characters.Cold(jin.Slot)!;
        {
            var newPupil=new CharacterCold{Stats=new CharacterStats()};
            var teacher=new CharacterCold{Stats=new CharacterStats()};
            var learner=new Disciple{Rank=1};
            var master=new Disciple{Rank=3};
            newPupil.Stats[StatsEnumerated.MeleeAttack]=90;
            teacher.Stats[StatsEnumerated.MeleeAttack]=15;
            teacher.Stats[StatsEnumerated.Sabres]=80;
            check(Path.Coach(newPupil,learner,teacher,master).Guidance==0,"rank and unrelated weapon do not qualify a tutor");
            teacher.Stats[StatsEnumerated.MeleeDefence]=60;
            check(Path.Coach(newPupil,learner,teacher,master) is {Skill:StatsEnumerated.MeleeDefence,Guidance:>1},"defence specialist can coach a superior attacker");
            teacher.Stats[StatsEnumerated.MeleeDefence]=0;
            teacher.Stats[StatsEnumerated.Medic]=75;
            check(Path.Coach(newPupil,learner,teacher,master).Guidance==0,"medicine alone cannot teach fighting");
            var sutures=Disciplines.All.First(x=>x.Key=="vale").Art;
            learner.LearnPage(sutures,1);
            learner.ToggleArt(Design.Slot,sutures);
            learner.Experience=learner.DrillLimit-1;
            var forecast=Path.LessonPreview(newPupil,learner,teacher,master);
            check(forecast.Contains("Field Medic") && forecast.Contains("+1 combat XP"),"medical style and one remaining point "+forecast);
            learner.Experience=learner.DrillLimit;
            learner.Purity=100;
            learner.Qi=learner.Capacity;
            learner.Drills=sutures.Goal(1);
            forecast=Path.LessonPreview(newPupil,learner,teacher,master);
            check(forecast.Contains("Practice XP capped") && !forecast.Contains("mastery") && !forecast.Contains("purity") && !forecast.Contains(" Qi"),"preview respects all caps "+forecast);
            teacher.Stats[StatsEnumerated.Medic]=0;
            master.LearnPage(sutures,4);
            master.Drills=sutures.Goal(4);
            learner.LearnPage(sutures,4);
            check(Path.Coach(newPupil,learner,teacher,master) is {Skill:null,Lead:3,Guidance:>0},"known art expertise without unrelated skill");
        }
        var savedRace=mentorCold.Race;
        mentorCold.Race=RaceData.From(db.Find("17946-stick_people.mod")!,db);
        mentorCold.Stats![StatsEnumerated.Robotics]=70;
        float priorMechanics=pupil.Stats!.Stored(StatsEnumerated.Robotics);
        check(Ask(senior,Path.AskTradition).Contains("maintenance slip"),"teacher can be discovered before the archive");
        int initialPractice=applicant.Experience;
        check(Ask(senior,Path.PersonalLesson).StartsWith("Training for") && WorkOrder.Active(w,jin,Path.DrillRow),"master leads a training order");
        w.GameHours+=.25; w.RunTick();
        check(applicant.Experience==initialPractice && w.Characters.Cold(jin.Slot)!.ModTaskBar!=null,"halfway through lesson");
        TaskStart.End(w,jin.Slot,TaskEnd.Stopped);
        w.GameHours+=.3; w.RunTick();
        check(applicant.Experience==initialPractice && applicant.NextDrill==0,"cancelled lesson awards no credit or cooldown");
        check(pupil.Stats.Stored(StatsEnumerated.Robotics)==priorMechanics,"interruption grants no cultural training");
        int startPurity=applicant.Purity;
        int expectedGuidance=Path.Guidance(w,jin,applicant,senior,path.Trained(w,senior)!);
        Ask(senior,Path.PersonalLesson);
        w.GameHours+=.51; w.RunTick();
        check(pupil.Stats.Stored(StatsEnumerated.Robotics)>priorMechanics,"master trains secondary skill at completion");
        mentorCold.Race=savedRace;
        check(applicant.Purity==Math.Min(100,startPurity+(expectedGuidance>=4?expectedGuidance/2:0)),"completed guidance pays projected purity");
        check(applicant.Experience==Math.Min(applicant.DrillLimit,initialPractice+Path.LessonCredit(expectedGuidance)) && applicant.NextDrill>w.GameHours && !WorkOrder.Active(w,jin,Path.DrillRow),"master teaches fundamentals after training");
        foreach(var (form,stat) in new[]{(1,StatsEnumerated.MartialArts),(2,StatsEnumerated.Dodge),(3,StatsEnumerated.Strength)}) {
            float Level()=>w.Characters.Cold(jin.Slot)!.Stats!.Stored(stat);
            float priorSkill=Level();
            path.ExerciseOrder(w,jin,applicant,form);
            w.GameHours+=.08; w.RunTick();
            check(Level()>priorSkill && WorkOrder.Active(w,jin,Path.DrillRow),"immediate physical progress "+stat);
            float first=Level();
            w.GameHours+=.6; w.RunTick();
            check(Level()>first && w.Characters.Cold(jin.Slot)!.ModTaskBar!=null,"continuous physical practice "+stat);
            if(form==1) TaskStart.End(w,jin.Slot,TaskEnd.Stopped);
            else check(path.ExerciseOrder(w,jin,applicant,0).Contains(stat.ToString()),"actual gains "+stat);
            first=Level(); w.GameHours+=.1; w.RunTick();
            check(Level()==first && !WorkOrder.Active(w,jin,Path.DrillRow),"no gains after stop "+stat);
        }
        Ask(senior,9);
        check(applicant.Teacher==0 && applicant.MasterGoal==0,"dismiss exact master");
        check(Ask(senior,2).Contains(sect.Way.Oath),"officer explains oath");
        Ask(senior,0); Ask(rival,0);
        check(applicant.Standing==0,"officer change requires fresh confirmation");
        response=Ask(rival,0);
        check(applicant.Standing==1 && applicant.SectId==sect.Id,"induct through selected officer "+response);
        Ask(senior,1);
        check(applicant.Mission,"mission through officer");
        applicant.Sessions=2; applicant.Contacts=6; w.GameHours+=25;
        Ask(senior,1);
        check(applicant.Standing==2,"officer grants earned promotion");
        var ui=new UiHost();
        Intent? queued=null;
        using var reg=ui.Register(new Journal(new Controls(null!),_=>{},""));
        var target=new CharacterSnapshot(senior,new Meitou.Data.Characters.CharacterAppearance{Race=db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First()},default,0,[]);
        var context=new UiMenuContext(target,[jin],default,()=>false,()=>w.Tick,c=>queued=c as Intent);
        path.Inputs(w,new[]{new Intent(jin,Move.Observe,0){Tick=w.Tick}});
        var j=(JournalView)path.Publish(w)!;
        var actor=new CharacterSnapshot(jin,target.Appearance,default,0,[]);
        var snapshot=new WorldSnapshot(w.Tick,[target,actor]){Extras=[j]};
        // Run the actual server-to-replica codec, including the character-keyed context verbs.
        var codec=new Multiplayer.Codec();
        var frame=new MartialFrame(new(){[1]=new(j,path.RecordFor(w,jin),default,default,[]),
            [2]=new(j with {Who=visitor},null,default,default,[])},new(),null,[]){Flashes=[new(jin,14,ArtMotion.Fist,0xAE1E37,1,true,.25f,1),new(jin,21,ArtMotion.Polearm,0x78A67F,1,false,ShortTrail:true)]};
        using var wire=new MemoryStream();
        codec.Write(new BinaryWriter(wire),frame);
        wire.Position=0;
        var copy=codec.Read(new BinaryReader(wire));
        WorldSnapshot Replica(int seat)=>new(w.Tick,[target,actor]){Extras=[copy],Viewer=new(){SeatId=seat}};
        check(Replica(1).MurimRealm()!.Flashes.SequenceEqual(frame.Flashes) && Replica(2).MurimRealm()!.Flashes.SequenceEqual(frame.Flashes),"shared art flashes survive multiplayer encoding");
        check(Replica(1).MurimJournal()?.Who==jin && Replica(2).MurimJournal()?.Who==visitor &&
            Replica(1).MurimRealm()?.Record?.Who==jin && Replica(2).MurimRealm()?.Record==null &&
            Replica(3).MurimJournal()==null,"two seats see their own martial records");
        check(Replica(1).MurimJournal()?.Audience?.Bouts[senior].Count>0,"networked target verbs");
        Path.AudienceSnapshot(Replica(1));
        var verbs=ui.CharacterMenuVerbs(context);
        check(verbs.Any(x=>x.Caption.StartsWith("Challenge / ") && x.Caption.Contains("XP")) &&
            verbs.Count(x=>x.Caption.Contains("spar / ") && (x.Caption.Contains(" XP") || x.Caption.Contains("skills only")))==2,
            "network menu previews XP for selected fighter before choosing a bout");
        foreach(var (caption,number) in new[]{("Light spar",0),("Hard spar",1),("Challenge",2),("Lethal duel (confirm twice)",5)}) {
            verbs.Single(x=>x.Caption==caption || x.Caption.StartsWith(caption+" /")).Choose();
            check(queued is {Action:Move.Bout} && queued.Page==number && queued.Speaker==senior,"targeted "+caption);
        }
        check(!verbs.Any(x=>x.Caption.Contains("border watch") || x.Caption.Contains("training will earn") || x.Caption.Contains("10 herbs")),"no duplicate work menu");
        check(!verbs.Any(x=>x.Caption.Contains("accept me")),"no second induction");
        var dialogue=new Meitou.Simulation.Dialogue.ConversationView(senior,jin,senior,"Sun","Jin","",[],[],0);
        var replies=ui.DialogueReplies(new UiDialogueContext(dialogue,snapshot,()=>w.Tick,c=>queued=c as Intent));
        replies.Single(x=>x.Text.Contains("10 herbs")).Press();
        check(queued is {Page:18,Action:Move.Speak} && queued.Who==jin && queued.Speaker==senior,"native reply targeted officer");
        Path.AudienceSnapshot(null);
        check(!ui.CharacterMenuVerbs(context).Any(x=>x.Caption.Contains("oath")),"no stale speaker actions");
        check(Ask(visitor,10).Contains("100"),"distant civilian cannot offer contracts");
        int earned=applicant.Deeds;
        check(replies.Any(x=>x.Text.Contains("10 herbs")) && Ask(senior,18).Contains("0/10"),"accept physical herb supply mission");
        var pack=w.Characters.Cold(jin.Slot)!.Inventory!;
        for(int i=0;i<10;i++) pack.Add(data.Items.Create(Path.MedicineId(0))!);
        check(Ask(senior,21).Contains("0/10") && applicant.Deeds==earned,"stockpiling does not prove harvesting");
        check(Ask(senior,19).Contains("0/10"),"reject second order");
        w.Commands.Enqueue(new Intent(jin,Move.Medicine,0){Tick=w.Tick});
        w.RunTicks(180);
        check(w.Characters.Cold(jin.Slot)!.ModTaskBar!=null,"walk to a herb plant  "+w.Characters.Previous[jin.Slot].Position);
        for(int i=0;i<10;i++) { w.GameHours+=.251; path.EconomyTick(w); }
        // A full pack ends gathering automatically. Do not toggle it back on.
        if(WorkOrder.Active(w,jin,WorkOrder.Gather)) path.EconomyAction(w,jin,applicant,0);
        int Herbs()=>pack.All().Where(x=>x.Record==Path.MedicineId(0)||x.Record==Path.MedicineId(1)).Sum(x=>x.Quantity);
        int carried=Herbs();
        check(applicant.Field.Count==10 && carried>=20,"physical harvest credit");
        // Wait for the officer to finish any round before reporting the harvest.
        for(int i=0;i<3600 && path.InEncounter(senior);i++)w.RunTick();
        Ask(senior,21); Ask(senior,21);
        check(applicant.Deeds==earned+6 && Herbs()==carried-10,"exactly ten consumed and paid once");
        Ask(senior,19); check(applicant.Field.Kind==0,"mission cooldown");
        w.GameHours+=7;
        Ask(senior,19);
        var outlaw=Make("Brigand",3,1814,new Disciple());
        path.HuntCredit(w,jin,outlaw);
        check(applicant.Field.Count==0,"peaceful target excluded");
        data.Relations.DeclareWar(3,0);
        path.HuntCredit(w,jin,outlaw); path.HuntCredit(w,jin,outlaw);
        check(applicant.Field.Count==1,"repeat knockout excluded");
        for(int i=0;i<2;i++) {
            var bandit=Make("Outlaw",3,1820+i,new Disciple());
            path.Died(w,new CharacterDeath(w.Tick,bandit,"",3,0,default,DeathSite.Melee,jin,0));
        }
        Ask(senior,21);
        check(applicant.Deeds==earned+16,"hostile bandit mission hand-in");
        w.GameHours+=7;
        check(Ask(senior,23).Contains("0/3"),"accept tonic order");
        // Unload surplus crops from the previous mission before stocking the apothecary.
        pack.Items.RemoveAll(x=>x.Record==Path.MedicineId(0) || x.Record==Path.MedicineId(1));
        for(int i=0;i<3;i++) check(pack.Add(data.Items.Create(Path.MedicineId(2))!),"room for purchased tonics");
        check(Ask(senior,21).Contains("0/3"),"purchases cannot substitute for brewing");
        for(int i=0;i<6;i++) check(pack.Add(data.Items.Create(Path.MedicineId(0))!),"room for tonic ingredients");
        for(int i=0;i<3;i++) {
            var resultBatch=path.EconomyAction(w,jin,applicant,1);
            check(resultBatch.StartsWith("Preparing"),"start mission batch "+i+" "+resultBatch);
            w.GameHours+=2; path.EconomyTick(w);
        }
        Ask(senior,21);
        check(applicant.Formula && applicant.Deeds==earned+24 && pack.All().Where(x=>x.Record==Path.MedicineId(2)).Sum(x=>x.Quantity)==3,
            "brew three tonics, deliver three, unlock sect formula");
        var aide=new Disciple{Rank=1,Standing=1,SectId=sect.Id,Sect=sect.Name};
        var helper=Make("Fen",2,2100,aide);
        w.RunTicks(2);
        var worker=w.Characters.Cold(helper.Slot)!;
        var visit=new Path.BenchVisit("townwork:test","murim-hall-nursery",w.Characters.Previous[helper.Slot].Position,1,"bench");
        int initial=worker.Inventory!.Items.Count;
        check(Path.PracticeAtBench(w,helper,aide,visit,.2) && aide.HerbalLevel==0,"no xp for interrupted shift");
        var nearbyStudent=Make("Lian",2,1811,new Disciple{Rank=1,Standing=1,SectId=sect.Id,Sect=sect.Name});
        w.RunTicks(2);
        var student=path.Trained(w,nearbyStudent)!;
        check(!Path.PracticeAtBench(w,nearbyStudent,student,visit with {Position=w.Characters.Previous[jin.Slot].Position},.5)
            && student.HerbalLevel==0,"nearby squad prevents bench training credit");
        check(!Path.PracticeAtBench(w,helper,aide,visit with {Position=visit.Position+System.Numerics.Vector3.UnitX*30},.5)
            && aide.HerbalLevel==0,"travel cannot complete a bench lesson");
        check(Path.PracticeAtBench(w,helper,aide,visit,.5) && aide.HerbalLevel>0,"herbal practice");
        check(Path.PracticeAtBench(w,helper,aide,visit with {Lesson=2},.5) && aide.BrewLevel>0 &&
            worker.Inventory.Items.Count==initial && worker.OperateSite==null && aide.Field.Kind==0,"free bench, no inventory or mission changes");
        using var recordState=new MemoryStream();
        new Disciple{GovernedSeat=3,ReviewAt=127,RegisteredMeet=5}.WriteAudience(new BinaryWriter(recordState));
        recordState.Position=0;
        var restored=new Disciple();
        restored.ReadAudience(new BinaryReader(recordState));
        check(restored is {GovernedSeat:3,ReviewAt:127,RegisteredMeet:5},"governor and tournament registration persist");
        var key=c.LastingId;
        var hours=d.ServiceHours;
        var mastery=d.Drills;
        var merit=d.Deeds;
        check(chapter.Members.Remove(visitor) && w.Characters.Remove(visitor),"unload autonomous Core disciple");
        w.GameHours+=96;
        w.RunTicks(2);
        using var archived=new MemoryStream();
        path.Write(archived); archived.Position=0; path.Read(archived); path.Ready(w,true);
        w.GameHours+=96;
        w.RunTicks(2);
        visitor=w.Characters.Spawn(new CharacterHot{Position=new(1000,150,1000),Health=100,MaxSpeed=65,WalkSpeed=30},c,w.Tick);
        chapter.Members.Add(visitor);
        chapter.Leader=visitor;
        w.RunTicks(3);
        d=path.Trained(w,visitor)!;
        check(c.LastingId==key && d is {Standing:3,Npc:true,HomeSchool:true} && d.Drills==mastery && d.Deeds==merit &&
            d.ServiceHours-hours>=0 && d.ServiceHours-hours<.01,"eight unloaded days give no automatic service, mastery or merit");
        w.GameHours+=.51;
        w.RunTick();
        check(d.ServiceHours-hours>=.5 && d.ServiceHours-hours<.53,"autonomous Core resumes service on return");
        check(SquadAutonomy.DropUnowned(w,_=>false)==1 && !chapter.Independent,
            "disabling Four Gates still returns disciples to player control");
        CheckFormMoves(combat,race,check);
        AtHall(db,race,check);
        // A second clan is independent of the original founder even at the same coordinates.
        data.Relations.PlayerFaction=0;
        int clanIndex=data.Relations.AddClan("four-test-east","East Wind");
        var players=w.Players;
        var add=HarmonyLib.AccessTools.Method(players.GetType(),"AddFaction",[typeof(int)]);
        var clan=(Meitou.Simulation.Player.PlayerFaction)add.Invoke(players,[clanIndex])!;
        var seat=(Meitou.Simulation.Player.PlayerSeat)HarmonyLib.AccessTools.Method(players.GetType(),"AddSeat",[clan.GetType()]).Invoke(players,[clan])!;
        var east=new Disciple{Rank=2};
        CharacterId EastMember(string name,Disciple profile) {
            var actor=new CharacterCold{Faction=clanIndex,IsPlayer=true,Name=name,Stats=new CharacterStats(),Inventory=new Inventory(),Race=race};
            var who=w.Characters.Spawn(new CharacterHot{Position=new(1000,150,1000),Health=100},actor,w.Tick);
            path.Seed(w,who,profile);
            return who;
        }
        var boss=EastMember("Kai",east);
        var other=new Disciple{Rank=1};
        var studentEast=EastMember("Chen",other);
        var west=path.Trained(w,lead)!;
        west.Closed=false;
        path.Society(w,boss,east,new Intent(boss,Move.Found,0){Tick=w.Tick,Seat=seat.Id,Cloth=0x123abc,Trim=0x345def});
        check(east.HomeSchool && east.Standing==4 && east.Sect=="East Wind" && east.SectId!=west.SectId &&
            path.HomeHead(east)==east && path.HomeHead(west)==west,"two clan founders isolated");
        path.Society(w,studentEast,other,new Intent(studentEast,Move.Home,0){Tick=w.Tick,Seat=seat.Id});
        check(other.HomeSchool && other.SectId==east.SectId && other.Standing==1,"nearby founders enroll only their clan");
        var westDye=path.SchoolDye(west);
        var eastDye=path.SchoolDye(east);
        check(westDye!=eastDye,"independent robe colours");
        other.WatchHours=2.25;
        using var clans=new MemoryStream();
        path.Write(clans); clans.Position=0;
        check(new BinaryReader(clans).ReadInt32() is 27 or 37,"extended service save for additional clans");
        clans.Position=0;
        var restorePath=new Path();
        restorePath.Read(clans);
        var restoredEast=restorePath.Trained(w,boss)!;
        check(restorePath.Trained(w,studentEast)!.WatchHours==2.25,"clan watch time survived reload");
        check(restorePath.HomeHead(restorePath.Trained(w,studentEast)!)==restoredEast &&
            restorePath.SchoolDye(restoredEast)==eastDye && restorePath.SchoolDye(restorePath.Trained(w,lead)!)==westDye,
            "two clans preserve founder and colour bindings on reload");
        var retained=east.Knowledge;
        w.Characters.Cold(boss.Slot)!.Faction=0;
        path.CheckClan(w,boss);
        check(east.Standing==0 && east.Knowledge==retained && other.Standing==4 && west.Standing==4,
            "changing native clans passes the old school to its own member and keeps knowledge");
    }
    static void AtHall(GameDatabase db,RaceData race,Action<bool,string> check) {
        var o=Order.All[0];
        var place=new Vector3(1000,150,1000);
        var hall=new TownBuilding("chapter","3384-TwoStorey.mod","Hall",place,0,false,false,[]){ResidentsTemplate=o.Chapter};
        var town=new TownData{Id=o.Seat.town,Name=o.Seat.city,Type=TownType.Town,IsPublic=true,TownRadiusMult=1};
        FactionData[] fs=[new(){Id=FactionData.PlayerId,Name="Player"},new(){Id=o.Id,Name=o.Name},new(){Id=Order.All[1].Id,Name="Sun"},new(){Id=Order.All[2].Id,Name="Iron"}];
        var data=new PopulationData{Db=db,Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs),
            Sites=[new TownSite(0,town,place,default){Buildings=[hall]},
                new TownSite(1,town with {Id=Order.All[1].Seat.town,Name="Test route A"},new Vector3(6500,150,1000),default),
                new TownSite(2,town with {Id=Order.All[2].Seat.town,Name="Test route B"},new Vector3(12000,150,1000),default)],SiteFactions=[1,2,3]};
        data.Relations.PlayerFaction=0;
        var school=new Path();
        using var pop=new PopulationSystem(data);
        using var w=new World(new WorldSettings{PublishSnapshots=false},new OpenGroundWalkability((_,_)=>150),[school,pop]);
        CharacterId Add(Disciple person,int faction,string name,float gap) {
            var c=new CharacterCold{Name=name,Race=race,Medical=MedicalState.Create(race,40),
                Stats=new CharacterStats(),Fighter=new Fighter(null,[]),Faction=faction,IsPlayer=faction==0,RecordId=faction==1?o.Registrar:""};
            var id=w.Characters.Spawn(new CharacterHot{Position=place+new Vector3(gap,0,0),Health=100},c,w.Tick);
            school.Seed(w,id,person); return id;
        }
        var leader=new Disciple{Standing=4,SectId="player",Sect="Nine",Deeds=25};
        var junior=new Disciple{Standing=1,SectId="player",Sect="Nine"};
        var head=Add(leader,0,"Wei",6);
        var aide=Add(junior,0,"Fu",9);
        var emissary=Add(new Disciple(),1,"Li",14);
        var other=Add(new Disciple(),1,"Ming",12);
        var fighter=new Disciple();
        var contender=Add(fighter,0,"Hao",55);
        string Act(CharacterId other,int page)=>school.Speak(w,head,leader,Path.Speech(head,other,page,w.Tick));
        w.GameHours=5*24;
        string Enter()=>school.Speak(w,contender,fighter,Path.Speech(contender,emissary,4,w.Tick));
        var registration=Enter();
        check(fighter.RegisteredMeet==0 && registration.Contains("Registered"),"host city registration "+registration);
        check(Enter().Contains("withdrawn") && fighter.RegisteredMeet<0,"withdraw before approaching the ring");
        Act(aide,7);
        check(junior.GovernedSeat<0,"governorship requires captured seat");
        Act(emissary,10);
        check(leader.Focus==1 && leader.ContractOfficer==emissary,"work offered for another capital");
        var stale=Path.Speech(head,emissary,13,w.Tick,leader.Focus);
        Act(emissary,11);
        school.Speak(w,head,leader,stale);
        school.Speak(w,head,leader,Path.Speech(head,other,13,w.Tick,leader.Focus));
        check(leader.Focus==2 && leader.AssignmentKind==0,"stale route and different officer rejected");
        var offer=school.Speak(w,head,leader,Path.Speech(head,emissary,13,w.Tick,leader.Focus));
        check(leader.AssignmentKind==2 && leader.Destination==2 && leader.Origin==0,"accepted intelligence route "+offer);
        Act(emissary,15);
        check(leader.AssignmentKind==2,"unfinished contract cannot pay out");
        leader.Delivered=true;
        check(Act(emissary,15).Contains("Contract complete") && leader.AssignmentKind==0,"reported to issuer");
        leader.Deeds=25;
        Act(emissary,5); Act(other,5);
        check(!data.Relations.AtWar(1,0),"changing emissary resets war confirmation");
        var result=Act(other,5);
        check(data.Relations.AtWar(1,0),"confirmed war through same emissary "+result);
        school.Influence(0,Order.All.Length,30);
        result=Act(other,6);
        check(!data.Relations.AtWar(1,0) && leader.Deeds==5,"truce takes merit and influence "+result);
        data.SetReplacement(0,town with {Id="murim-seat-court-10-"+o.Seat.town,Faction=FactionData.PlayerId});
        result=Act(aide,7);
        check(junior.GovernedSeat==0,"appointed at captured hall "+result);
        w.GameHours+=25;
        school.ReviewOffice(w,data,aide,junior); school.ReviewOffice(w,data,aide,junior);
        check(junior.Deeds==1,"governor receives one daily service credit");
        Act(aide,7);
        check(junior.GovernedSeat<0,"governor relieved by leader");
    }
    static void CheckFormMoves(CombatSystem combat,RaceData race,Action<bool,string> check) {
        var body=new CharacterCold{Fighter=new Fighter(null,[]),Stats=new CharacterStats(),Medical=MedicalState.Create(race,40)};
        body.Stats[StatsEnumerated.MartialArts]=60;
        CombatMove? At(int exercise,double t,int slot=0)=>Path.FormMove(combat,body,exercise,t,slot);
        check(At(1,.3) is {Technique:{IsDodge:false,IsBlock:false}},"fist practice uses a native attack");
        check(At(2,.3) is {Technique:{IsDodge:true}},"footwork uses a native evasion");
        check(At(3,.3) is {Technique:{IsDodge:true}} && At(3,2.1) is {Technique:{IsDodge:false}},"conditioning alternates movement and strikes");
        check(At(0,3.4) is {Technique:{IsDodge:true}},"supervised forms include defence");
        check(At(1,.3)?.Progress!=At(1,.3,1)?.Progress && At(1,.3)?.Progress==At(1,.3)?.Progress,"pupils have stable individual rhythms");
        body.InCombat=true;
        check(At(1,.3)==null,"practice yields to combat");
    }
}
