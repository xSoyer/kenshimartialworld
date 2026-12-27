using System;
using System.IO;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Population;
using Meitou.Simulation.Movement;

namespace FourGates;
static class CustomsTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        foreach(var (anchor,key,phrase) in new[]{
            ("64785-Dialogue.mod","text0","Rebirth"),("47988-Dialogue.mod","text0","twelve"),
            ("43144-Dialogue.mod","text1","/FLATSKIN/"),("47753-Dialogue.mod","text14","Shager"),
            ("50297-Dialogue.mod","text0","/BROTHER/"),("49700-Dialogue.mod","text0","numbers"),
            ("49381-rebirth.mod","description","tools"),("48291-Dialogue.mod","description","Bayan"),
            ("48293-Dialogue.mod","description","crest"),("50384-Dialogue.mod","description","Orsin")})
            check(db.Find(anchor)!.GetString(key).Contains(phrase),"border testimony "+anchor);
        foreach(var order in Order.All) {
            int code=FieldDuty.ForSect(order.Id);
            var list=db.Find("fourgates-chapter-register-assignments-"+order.Code)!;
            var unique=list.GetReferences("lines").Where(l=>l.TargetStringId=="fourgates-chapter-register-reply-"+code).Single();
            check(db.Find(unique.TargetStringId)!.GetString("text0")==FieldDuty.Offer(code),"native local assignment "+order.Code);
            var duty=new FieldDuty{Kind=code};
            if(code==FieldDuty.Rescue) { duty.Aid(9); duty.Aid(9); check(duty.Count==1,"same patient once"); duty.Aid(8); }
            if(code==FieldDuty.CircuitRide) {
                duty.Visit("2601-gamedata.base",false); check(duty.Count==0,"cannot skip Heng");
                duty.Visit("1074-gamedata.base",false); duty.Visit("2601-gamedata.base",false);
            }
            if(code==FieldDuty.Scout) {
                duty.Visit(Order.All[0].Seat.town,false);check(duty.Count==0,"reconnaissance requires sneak");
                duty.Visit(Order.All[0].Seat.town,true);duty.Visit("",false);
            }
            if(code==FieldDuty.Shield)duty.Visit("55657-rebirth.mod",false);
            if(code is FieldDuty.Shield or FieldDuty.Scout or FieldDuty.CircuitRide or FieldDuty.Rescue)
                check(duty.Count==FieldDuty.Goal(code),"objectives "+order.Code);
            using var bytes=new MemoryStream();
            duty.Write(new BinaryWriter(bytes)); bytes.Position=0;
            var loaded=new FieldDuty();loaded.Read(new BinaryReader(bytes));
            check(loaded.Merit>0 && loaded.Kind==code && loaded.Count==duty.Count && loaded.Marks.SequenceEqual(duty.Marks),"assignment roundtrip "+order.Code);
        }
        var names=new[]{Path.RoadName(775,"Greenlander",false),Path.RoadName(775,"Shek",false),
            Path.RoadName(775,"Hive Prince",false),Path.RoadName(775,"Skeleton",true)};
        check(names.Distinct().Count()==4 && names[0]==Path.RoadName(775,"Greenlander",false),"stable road names by culture");
        var sun=Order.All[1];
        var iron=Order.All[2];
        var wheel=Order.All[7];
        var orders=Order.All;
        foreach(var order in orders) {
            var officer=db.Find(order.Registrar)!;
            var training=order.Custom;
            check(db.Find("fourgates-chapter-register-welcome-"+order.Code)?.GetString("text0")==training.Invitation,
                "local entry requirement "+order.Code);
            string Node(string part)=>"fourgates-chapter-register-"+part+"-"+order.Code;
            var memory=Path.WarMemory(order);
            foreach(string welcome in new[]{"welcome","member","senior"})
                check(db.Find(Node(welcome))!.GetReferences("lines").Any(link=>link.TargetStringId==Node("history")),
                    "oral history available to "+welcome+" "+order.Code);
            foreach(var (part,next,text) in new[]{("history","account","What have you heard of the War of a Thousand Puppets?"),
                     ("account","question",memory.Account),("question","answer",memory.Question),("answer","leave",memory.Reply)}) {
                var node=db.Find(Node(part))!;
                check(node.GetString("text0")==text && node.GetReferences("effects").Count==0 &&
                    node.GetReferences("conditions").Count==0 && node.GetReferences("lines").Any(link=>link.TargetStringId==
                        (next=="leave"?"fourgates-chapter-register-leave":Node(next))),"optional historical dialogue "+part+" "+order.Code);
            }
            if(Path.LocalMemory(order) is {} local) {
                var ask=db.Find(Node("local-history"))!;
                var reply=db.Find(Node("local-reply"))!;
                check(db.Find(Node("answer"))!.GetReferences("lines").Any(l=>l.TargetStringId==ask.StringId)
                    && ask.GetString("text0")==local.Question && reply.GetString("text0")==local.Reply
                    && ask.GetReferences("lines").Single().TargetStringId==reply.StringId
                    && reply.GetReferences("lines").Single().TargetStringId=="fourgates-chapter-register-leave"
                    && ask.GetReferences("effects").Count+reply.GetReferences("effects").Count==0,"local recollection "+order.Code);
            }
            var assignments=db.Find("fourgates-chapter-register-assignments-"+order.Code)!;
            check(assignments.GetString("text0")==Path.DutyBriefing(order) &&
                assignments.GetReferences("lines").First().TargetStringId=="fourgates-chapter-register-reply-"+training.Mission,
                "registrar prioritizes local duty "+order.Code);
            foreach(bool npc in new[]{false,true}) {
                var candidate=new Disciple{Npc=npc};
                var skills=new CharacterStats();
                skills[training.Skill]=19;
                candidate.StartExam(order,skills);
                check(candidate.SkillTest==0,"no unearned exam credit "+order.Code);
                skills[training.Skill]=20;
                candidate.StartExam(order,skills);
                check(candidate.SkillTest==0,"pending examination preserved "+order.Code);
                candidate.ClearExam();
                candidate.StartExam(order,skills);
                check(candidate.SkillTest==3 && !candidate.Passed(order),"local practical waiver only "+order.Code);
                candidate.ExamBreath();candidate.ExamBreath();candidate.ExamBreath();
                check(candidate.Passed(order),"local qualification "+order.Code);
                candidate.ClearExam();
                candidate.Standing=1; candidate.SectId=order.Id;
                check(candidate.FieldCredit(training.Mission)==0,"no prepayment "+order.Code);
                candidate.Mission=true;
                check(candidate.FieldCredit(training.Mission+1)==0 && candidate.FieldCredit(training.Mission)==3 &&
                    candidate.Contacts==3 && candidate.Experience==0,"local field credit "+order.Code);
            }
            check(officer.GetReferences("dialogue").Any(r=>r.TargetStringId=="fourgates-chapter-register"),"chapter register "+order.Code);
            check(officer.Name.Contains(order.Way.Keeper),"named officer "+order.Code);
            check(db.Find(order.Chapter)!.GetReferences("squad").Any(l=>l.TargetStringId=="murim-"+order.Code+"-courier"),"courier posted "+order.Code);
            foreach(var who in new[]{officer,db.Find("murim-"+order.Code+"-courier")!}) {
                check(who.GetReferences(order.Code=="chain"?"clothing":"weapons").Any(r=>r.TargetStringId==Workshop.Arm(order.Code)),"signature issue "+order.Code);
                check(who.GetReferences("crossbows").Count==0,"chapter staff fight in melee");
            }
            check(Enum.GetValues<CrimeCode>().Any(code=>Path.Forbidden(order.Code,code)),"code of conduct "+order.Code);
        }
        check(orders.Select(Path.DutyBriefing).Distinct().Count()==10,"ten local duty briefings");
        var pupil=new Disciple{Standing=1,SectId=sun.Id,Teacher=4};
        var mentor=new Disciple{Standing=3,SectId=sun.Id};
        check(Path.CourtyardLine(pupil,mentor,4,"Li")?.Contains("Master Li")==true &&
            Path.CourtyardLine(pupil,mentor,5,"Li")==null,"only an actual teacher earns a pupil's greeting");
        pupil.RememberRival(7,"Yu",1);
        check(Path.CourtyardLine(pupil,mentor,7,"Yu")?.Contains("Yu")==true,"rival recognized in person");
        pupil.Vengeance=true;
        check(Path.CourtyardLine(pupil,mentor,7,"Yu")==null,"blood feud excludes friendly rivalry");
        check(orders.Select(s=>s.Way.Oath).Distinct().Count()==10,"unique oaths");
        check(db.Find("51852-Dialogue.mod")!.GetString("text0").Contains("/BROTHER/") &&
            db.Find("58812-Dialogue.mod")!.GetString("text0").Contains("Court gate"),"dialogue retains substitution and contextual terms");
        check(db.Find(Art.Ancient)!.GetString("description").Contains("Lost Scroll") &&
            db.Find("43392-changes_otto.mod")!.Name=="AI Core","technology stays intact");
        check(Culture.Relics.Select(r=>r.id).Distinct().Count()==Culture.Relics.Length,"no duplicate relic overlays");
        foreach(var (relicId,note) in Culture.Relics) {
            var item=db.Find(relicId);
            check(item!=null && (item.Type is FcsRecordType.Item or FcsRecordType.LimbReplacement) &&
                item.GetString("description").EndsWith(note,StringComparison.Ordinal),"original item carries relic history "+relicId);
        }
        check(db.Find("43392-changes_otto.mod")!.GetString("description").Contains("artificial Dantian") &&
            db.Find(Art.Engineering)!.GetString("description").Contains("Robotics") &&
            db.Find("18020-gamedata.base")!.GetString("description").Contains("first aid kit") &&
            db.Find("95748-Newwworld.mod")!.GetString("description").Contains("charity seal"),
            "technology, training tips and native repair instructions coexist");
        var factions=FactionData.LoadAll(db);
        var rel=FactionRelations.Build(factions);
        int At(Order s)=>rel.IndexOf(s.Id);
        check(rel.IsHostile(At(sun),At(iron)) && rel.IsHostile(At(iron),At(sun)),"historic war");
        check(rel.IsAlly(At(orders[5]),At(orders[9])) && rel.IsAlly(At(orders[9]),At(orders[5])),"mutual sanctuary");
        check(rel.Get(At(wheel),At(sun))==-20 && !rel.IsHostile(At(wheel),At(sun)),"old tech suspicion short of war");
        var data=new PopulationData{Db=db,Factions=factions,Sites=[],PlayerFaction=rel.IndexOf("204-gamedata.base"),Relations=rel};
        TestRegister(data,sun,At(sun),check);
        var school=new Path();
        using var pop=new PopulationSystem(data);
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>150),new ITickSystem[]{school,pop});
        var d=new Disciple{Rank=2,SectId=sun.Id,Sect=sun.Name,Standing=1,Deeds=13};
        var body=new CharacterCold{IsPlayer=true,Name="Li",Stats=new CharacterStats(),Fighter=new Fighter(null,[]),Faction=data.PlayerFaction};
        var id=w.Characters.Spawn(default,body,0);
        school.Seed(w,id,d);
        var elder=w.Characters.Spawn(default,new CharacterCold{Name="Registrar",RecordId=sun.Registrar,Faction=At(sun),Stats=new CharacterStats(),Fighter=new Fighter(null,[])},0);
        w.TellReady(false); w.RunTicks(2);
        check(w.Characters.NameOf(elder).Contains(sun.Way.Keeper),"registrar name on loaded character");
        Path.ApplyLesson(w,id,d);
        check(d.Purity==2,"sun lesson");
        var witness=new CrimeEvent(w.Tick,CrimeEventKind.Witnessed,id,CrimeCode.Theft,1,0,elder){VictimFaction=At(iron)};
        school.CrimeNoted(w,witness); school.CrimeNoted(w,witness);
        Path.ApplyLesson(w,id,d);
        check(d.Deeds==8 && d.Purity==2 && d.Censured(w) && d.Standing==1,"one sanction despite duplicate reports");
        using var save=new MemoryStream();
        school.Write(save); save.Position=0; school.Read(save); school.Ready(w,true);
        d=school.Trained(w,id)!;
        check(d.Censured(w),"censure persists");
        w.GameHours+=25;
        check(!d.Censured(w),"sanction expires");
        d.SectId=wheel.Id;
        int purity=d.Purity;
        Path.ApplyLesson(w,id,d);
        check(d.Purity==purity+1,"wheel lesson");
        foreach(bool npc in new[]{false,true}) {
            var disciple=new Disciple{Rank=2,SectId=sun.Id,Sect=sun.Name,Standing=3,Deeds=12,Npc=npc};
            var actor=w.Characters.Spawn(default,new CharacterCold{IsPlayer=!npc,Name="Lin",Stats=new CharacterStats(),Fighter=new Fighter(null,[]),Faction=npc?At(sun):data.PlayerFaction},0);
            school.Seed(w,actor,disciple);
            var theft=witness with {Culprit=actor,VictimFaction=At(sun),Tick=w.Tick+10};
            w.TakeMessages();
            school.CrimeNoted(w,theft);
            school.CrimeNoted(w,theft with {Code=CrimeCode.UniformTheft});
            check(disciple.Standing==3 && disciple.Censured(w) && disciple.Deeds==7 &&
                disciple.LastDiscipline.Contains("Suspended 24h for theft"),"one theft ruling "+npc);
            if(!npc) check(w.TakeMessages().Count(x=>x.Contains("Lin") && x.Contains("Suspended 24h for theft"))==1,"native suspension notice");
            using var record=new MemoryStream();
            school.Write(record); record.Position=0; school.Read(record); school.Ready(w,true);
            disciple=school.Trained(w,actor)!;
            w.GameHours+=25;
            check(!disciple.Censured(w) && disciple.StandingStatus(w).Contains("warning"),"theft record after reload "+npc);
            school.CrimeNoted(w,theft with {Tick=theft.Tick+1});
            check(disciple.Standing==2 && disciple.LastDiscipline.Contains("Demoted to Inner Disciple for repeated theft"),"second theft "+npc);
            school.CrimeNoted(w,theft with {Tick=theft.Tick+2,Code=CrimeCode.Assault});
            check(disciple.Standing==1 && disciple.LastDiscipline.Contains("assaulting"),"assault demotion "+npc);
            school.CrimeNoted(w,theft with {Tick=theft.Tick+3,Code=CrimeCode.Assault});
            check(disciple.Standing==0 && disciple.LastDiscipline.Contains("Expelled") && disciple.Expulsions!=0,"outer expulsion "+npc);
            if(!npc) {
                var messages=w.TakeMessages();
                check(messages.Any(x=>x.Contains("Demoted to Inner Disciple for repeated theft")) &&
                    messages.Any(x=>x.Contains("Expelled for assaulting")),"native demotion and expulsion notices");
            }
            record.SetLength(0); record.Position=0;
            school.Write(record); record.Position=0; school.Read(record); school.Ready(w,true);
            disciple=school.Trained(w,actor)!;
            check(disciple.Standing==0 && disciple.LastDiscipline.Contains("Expelled"),"no automatic re-enrollment after reload "+npc);
            disciple.SectId=iron.Id; disciple.Sect=iron.Name; disciple.Standing=3;
            school.CrimeNoted(w,theft with {Tick=theft.Tick+4,VictimFaction=At(iron),Code=CrimeCode.Murder});
            check(disciple.Standing==0 && disciple.LastDiscipline.Contains("murdering"),"murder expulsion "+npc);
        }
        check(!Path.Forbidden(iron.Code,CrimeCode.Theft) && Path.Forbidden(iron.Code,CrimeCode.Kidnapping),"clan law");
        var junior=new Disciple{Rank=1};
        var master=new Disciple{Rank=3};
        check(Path.GiveWay(junior,master),"bandit recognizes rank");
        master.Concealed=true;
        check(!Path.GiveWay(junior,master),"concealment avoids recognition");
    }

    static void TestRegister(PopulationData data,Order sun,int faction,Action<bool,string> check) {
        var path=new Path();
        using var pop=new PopulationSystem(data);
        var x=new SimulationExtensions();
        x.DialogueConditions[7480]=Path.RegistrarCondition;
        x.DialogueEffects[7480]=Path.RegistrarEffect;
        var dialog=new DialogueSystem(data,null,pop){Extensions=x};
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>150),new ITickSystem[]{dialog,path,pop});
        CharacterId Spawn(bool pc) => w.Characters.Spawn(new CharacterHot{Position=new(pc?1000:1008,150,1000),Health=100},
            new CharacterCold{IsPlayer=pc,Name=pc?"Li":"Registrar",Stats=new CharacterStats(),Fighter=new Fighter(null,[]),
                RecordId=pc?"":sun.Registrar,Faction=pc?data.PlayerFaction:faction},0);
        var student=Spawn(true);
        var registrar=Spawn(false);
        var d=new Disciple();
        path.Seed(w,student,d);
        w.TellReady(false); w.RunTicks(3);
        void Talk() {
            w.Commands.Enqueue(new TalkOrder(student,registrar){Tick=w.Tick});
            w.RunTicks(3);
        }
        void Pick(string part) {
            var v=dialog.PublishConversation();
            int index=v==null?-1:Array.FindIndex(v.Choices.ToArray(),s=>s.Contains(part));
            check(index>=0,"native dialogue choice "+part+" ("+v?.Text+" "+string.Join("/",v?.Choices??[])+")");
            w.Commands.Enqueue(new DialogueChoice(index){Tick=w.Tick}); w.RunTick();
        }
        Talk();
        check(dialog.PublishConversation()?.Text==sun.Custom.Invitation,"local skill preview before applying");
        Pick("War of a Thousand Puppets");
        check(dialog.PublishConversation()?.Text==Path.WarMemory(sun).Account,"visitor hears Sun teaching");
        Pick(Path.WarMemory(sun).Question);
        check(dialog.PublishConversation()?.Text==Path.WarMemory(sun).Reply &&
            d.Standing==0 && d.ApplicantSect=="" && d.Deeds==0,"visitor can ask a follow-up without applying");
        Pick("fit you a new hand");
        check(dialog.PublishConversation()?.Text==Path.LocalMemory(sun)!.Value.Reply &&
            d.Standing==0 && d.ApplicantSect=="" && d.Deeds==0,"prosthetic testimony has no admission effects");
        Pick("Farewell");
        Talk();
        Pick("accept me");
        check(d.ApplicantSect==sun.Id,"native exam entry");
        Pick("supervise my training");
        check(d.BreathTest==0 && d.SkillTest==0 && WorkOrder.Active(w,student,Path.DrillRow),"native training starts without instant credit");
        w.GameHours+=.51; w.RunTick();
        check(d.BreathTest==1 && d.SkillTest==1,"native supervised lesson");
        Talk(); Pick("withdraw");
        var other=Spawn(false);
        Path.RegistrarEffect(new DialogueAct(w,other,student,new(7480,Path.ConfirmWithdrawal)));
        check(d.ApplicantSect==sun.Id && d.WithdrawOfficer==registrar,"another officer cannot confirm pending withdrawal");
        Pick("Yes.");
        check(d.ApplicantSect=="","native exam withdrawal");
        d.Rank=1; Talk(); Pick("accept me");
        var stranger=Spawn(true);
        Path.RegistrarEffect(new DialogueAct(w,registrar,stranger,new(7480,50)));
        check(path.Trained(w,stranger)==null && d.Standing==0,"another player cannot take an outstanding oath");
        Pick("I swear");
        check(d.Standing==1 && d.SectId==sun.Id,"native induction oath");
        foreach(int code in new[]{0,1,10,17,18,19,20,21,22,23,24,25,26,27,28,49})
            check(!Path.ContextSpeech(true,code) && Path.ContextSpeech(false,code),"chapter dialogue only "+code);
        Talk();
        check(dialog.PublishConversation()?.Text.Contains(sun.Custom.Trial)==true,"native trial guidance");
        Pick("earn me promotion");
        check(d.Mission,"native promotion started");
        Talk(); Pick("doing in my promotion trial");
        check(d.Mission && d.Standing==1,"native incomplete promotion");
        Talk(); Pick("take the border watch");
        check(d.Goal==3,"native border watch");
        d.Duty=3;
        int before=d.Deeds;
        Talk(); Pick("report from the border");
        check(d.Goal==0 && d.Deeds==before+3,"native border reward");
        Talk(); Pick("work has the council counted");
        check(d.Deeds==before+3 && d.Field.Kind==0,"consulting the service record gives no rewards");
        Talk(); Pick("sect assignments");
        check(dialog.PublishConversation()?.Text==Path.DutyBriefing(sun) &&
            dialog.PublishConversation()?.Choices.First().Contains("hostile bandits")==true,"sun registrar prioritizes hunt");
        Pick("ten herbs");
        check(d.Field.Kind==FieldDuty.Herbs,"native field duty accepted");
        Talk(); Pick("Abandon my sect");
        check(d.Field.Kind==0 && d.Field.Next>w.GameHours,"native field withdrawal and cooldown");
        w.GameHours+=3;
        Talk(); Pick("sect assignments"); Pick("frontier garrison");
        check(d.Field.Kind==FieldDuty.Shield,"local mission accepted");
        int previous=d.Deeds;
        Talk(); Pick("Check my assignment");check(d.Deeds==previous && d.Field.Kind==FieldDuty.Shield,"no premature reward");
        d.Field.Visit("55657-rebirth.mod",false);
        Talk(); Pick("Check my assignment");
        check(d.Deeds==previous+9 && d.Field.Kind==0,"local mission reported");
        foreach(var order in Order.All) foreach(bool npc in new[]{true,false}) {
            var trainee=new Disciple{Npc=npc,Standing=1,SectId=order.Id,Mission=true};
            var kind=order.Custom.Work;
            Path.LabourCredit(w,trainee,kind==Path.Labour.Care?Path.Labour.Haul:Path.Labour.Care,4);
            Path.LabourCredit(w,trainee,kind,3.99);
            check(trainee.Contacts==0 && trainee.TradeSupport==0 && !trainee.Sponsored,"partial shift "+order.Code);
            check(Path.ServiceReport(trainee,order).Contains("3h 59m") &&
                Path.ServiceReport(trainee,order).Contains(order.Custom.Shift),"relevant work progress "+order.Code);
            int beforeShift=trainee.CouncilMerit;
            Path.LabourCredit(w,trainee,kind,.02);
            check(trainee.Contacts==1 && trainee.Experience==0 && trainee.Deeds==6,"local labour trial "+order.Code);
            check(trainee.TradeSupport==2 && trainee.CouncilMerit==beforeShift+2 && trainee.Sponsored,
                "four relevant hours and service earn a council endorsement "+order.Code);
            Path.LabourCredit(w,trainee,kind,36);
            check(trainee.TradeSupport==12 && trainee.Deeds==6,"bounded trade support, no extra merit "+order.Code);
        }
    }
}
