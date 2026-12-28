using System;
using System.Collections.Generic;
using System.IO;
using Meitou.Data.World;
using Meitou.Data.Fcs;
using System.Linq;
using System.Numerics;
using Meitou.Simulation.Dialogue;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace FourGates;

sealed record AudienceReply(CharacterId Player,Dictionary<CharacterId,List<(int page,string line)>> Replies,bool Working,int Destination) {
    public bool Chapters;
    public string? ExamId;
    public TownLayoutBuilding[] Benches=[];
    public Dictionary<string,UiBuildingRow> Facilities=new();
    public Dictionary<string,MachineSnapshot> HallMachines=new();
    public Dictionary<string,CraftOptionView[]> HallOptions=new();
    public Dictionary<string,(int index,string name,string cost)[]> Crafts=new();
    public Dictionary<CharacterId,List<(int action,string text)>> Bouts=new();
}

sealed partial class Disciple {
    internal int GovernedSeat=-1,RegisteredMeet=-1;
    internal double ReviewAt;
    internal CharacterId ContractOfficer=CharacterId.None,OfferOfficer=CharacterId.None,WarOfficer=CharacterId.None;
    internal void WriteAudience(BinaryWriter b) {
        b.Write(GovernedSeat); b.Write(RegisteredMeet); b.Write(ReviewAt);
    }
    internal void ReadAudience(BinaryReader b) {
        GovernedSeat=b.ReadInt32(); RegisteredMeet=b.ReadInt32(); ReviewAt=b.ReadDouble();
        if(GovernedSeat< -1 || GovernedSeat>=Order.All.Length || RegisteredMeet< -1 || !double.IsFinite(ReviewAt) || ReviewAt<0)
            throw new InvalidDataException("Invalid audience state.");
    }
    internal void HashAudience(ref StateHasher h) {
        h.Add(CouncilRival); h.Add(CouncilWho); h.Add(CouncilPage); h.Add(CouncilUntil); h.Add(CouncilFrom.Length); foreach(char c in CouncilFrom) h.Add((int)c);
        h.Add(GovernedSeat); h.Add(RegisteredMeet); h.Add(ReviewAt); h.Add(ContractOfficer); h.Add(OfferOfficer); h.Add(WarOfficer);
    }
}

sealed partial class Path {
    const int RegistrarCode=7480, Swear=50, ReportPromotion=53, ReportWatch=54,ServiceRecord=55;
    const string RegistrarId="fourgates-chapter-register";
    static readonly HashSet<string> DutyLines=Order.All.Select(DutyBriefing).ToHashSet();
    internal static string DutyBriefing(Order o) {
        string need=o.Code switch {
            "court"=>"Guard the caravans. Every sack of grain we tax should reach the market.",
            "sun"=>"Hunt the bandits on the pass. A lamp on the wall does little for a traveller beyond it.",
            "iron"=>"Bandits have taken to hunting porters. Hunt them in return.",
            "scroll"=>"Our copies travel with the caravans. See the traders safely through.",
            "shadow"=>"A dead bandit tells the Court nothing about our routes. Find their raiders.",
            "reed"=>"The refugees need fresh dressings. Bring herbs for the poultices.",
            "chain"=>"Slavers follow the caravans. Walk beside the stragglers.",
            "wheel"=>"Even the best smith burns a hand now and then. Brew Reedleaf tonic for the workshop.",
            "mist"=>"Brew Reedleaf tonic. A stretcher can spend all night coming through the fog.",
            _=>"The Hub has plenty of wounded and precious little medicine. Bring us herbs."
        };
        return need+" Report back for merit. During a promotion trial, "+o.Custom.Duty+" earns 3 trial points.";
    }
    internal static string ServiceReport(Disciple d,Order order) {
        var duty=order.Custom;
        double hours=duty.Work switch {
            Labour.Counter=>d.CounterHours,Labour.Haul=>d.HaulHours,Labour.Craft=>d.CraftHours,
            Labour.Care=>d.CareHours,Labour.Patrol=>d.PatrolHours,_=>0
        };
        int minutes=(int)Math.Floor(hours%4*60);
        string note=d.Mission && d.Standing is 1 or 2?" Each full shift during your trial earns 1 trial point.":"";
        return $"You have {minutes/60}h {minutes%60}m toward your next 4h of {duty.Shift}. Council support from this work is {d.TradeSupport}/12. You earned {d.TermMerit} merit this term."+note;
    }
    // Conditions only. No new network command or player action.
    const int GuestGate=120,MemberGate=140,SeniorGate=160;
    internal const int ClaimKit=56;
    internal static bool KitDue(Disciple d) {
        if(d.HomeSchool || d.Standing is <1 or >3) return false;
        // Only the signature is issued automatically. Other library courses cost merit.
        int mask=Disciple.PantsIssued | 8 | ((1<<d.Standing)-1);
        return (d.Issued&mask)!=mask || (d.Lineage is {} a && d.Due(a)!=0);
    }
    // The register offers local oral histories to outsiders as well as members.
    // Read-only native dialogue. No quest, item, character state or custom command.
    internal static (string Account,string Question,string Reply) WarMemory(Order sect)=>sect.Code switch {
        "court"=>("The Murim Alliance sent twelve elders to the Heavenly Puppet Sect. One came back. He put the seal of the Alliance in our founder's hands.",
            "Is that the seal the Court uses today?",
            "Of course. The Lost Scroll scholars will tell you it melted in the siege. Ask them who stamped their charter."),
        "sun"=>("The Heavenly Puppet Sect promised a dying master an immortal body. They fed his soul and Qi into a puppet. It woke up screaming for a name.",
            "What became of the master?",
            "Dead. Every one of those iron bodies is a grave. The artificers still open them and call it medicine."),
        "iron"=>("At the first pass our warriors smashed a giant puppet's knee. It took three days. That night they heard another one climb over it.",
            "How do you stop something that big?",
            "Take out the road. We buried half the pass with our own hands. Go to Obedience if you want to see the size of the other half of that fight."),
        "scroll"=>("We have eleven letters from the elders who went to the Heavenly Puppet Sect. The twelfth man's name survives on a list of bodies sent to the furnaces.",
            "The Court says he came home with the seal.",
            "So it does. The seal on its first charter has a nick in the rim. The last order the Murim Alliance sent to the front has none."),
        "shadow"=>("Our oldest form starts with a thumb over a keyhole. The Heavenly Puppet Sect kept its prisoners below the workshops. A lamp shone through every lock.",
            "Why cover the hole?",
            "So the man on the other side would stoop to look. Our founders were paid by the artificer's head. Nobody paid for getting the prisoners out."),
        "reed"=>("When the colossal puppets crossed the river, our ferrymen cut the ropes. Two hundred refugees got away on the current. The Alliance called it desertion.",
            "Who steered the boats?",
            "Skeletons. They walked along the bottom with the towlines over their shoulders. We still leave a loop low on the bow."),
        "chain"=>("The Heavenly Puppet Sect bought prisoners by the cartload. When the prisons ran empty, whole villages vanished. Our first oath was sworn in one of those carts.",
            "Who broke the lock?",
            "The puppet driving it. When the Alliance came to claim it as spoils, the prisoners broke the lock a second time."),
        "wheel"=>("Our founders cut the command wires on the great puppets. Blazing Sun says our maker's mark on the joints proves we built them. We did.",
            "Did cutting the wires stop them?",
            "Some knelt. Some kept fighting. One walked away. If you ever meet a Skeleton who remembers Obedience, ask who gave the order to bury them."),
        "mist"=>("Our first surgeons served at the siege. They stitched the wounded by the light from Venge. By dawn every patient facing the window had gone blind.",
            "Is that why you teach the pulse in the dark?",
            "Yes. We lost the senior physicians with the rest of the Alliance at the mountain. Their apprentices carried the lesson home in their fingers."),
        "eclipse"=>("Three days after the last masters fell, a courier brought our founder a page from the Heavenly Puppet Sect. She hid it inside a funeral register.",
            "What was on the page?",
            "A list of questions to ask the awakened puppet. The last one was in a different hand. 'If that is my son, why is he afraid of me?'"),
        _=>throw new InvalidOperationException(sect.Code)
    };
    internal static (string Question,string Reply)? LocalMemory(Order sect)=>sect.Code switch {
        "court"=>("What was in the crates at Bast?",
            "Pump governors. The seal on the brass is the same one the old puppets wore. My uncle paid duty on six. The Sun sent us back six empty boxes."),
        "sun"=>("Would you let a surgeon fit you a new hand?",
            "I let him fit my son one. The examiner asked him to open it. Then he asked the hand to open without my son. We waited a long time in that room."),
        "iron"=>("Why do the Chosen curse the Stone Golem?",
            "Bayan said we had twelve fighters left at the pass. Esata brought them back to train our young. My brother held the ridge for them. His boy won't sit in their hall."),
        "reed"=>("Do you still teach the Sun salute?",
            "Both hands open at dawn. My mother taught it to all of us. The warden only let my brothers through the gate. Here the girls take the first watch."),
        "eclipse"=>("Why keep quarry numbers here in the Hub?",
            "A mother came looking for her son from Bast. She knew his name. Our deserters knew him by the number on his hammer. Took us a year to put the two together."),
        _=>null
    };
    static readonly HashSet<string> WarLines=Order.All.SelectMany(o=>new[]{WarMemory(o).Account,WarMemory(o).Reply})
        .Concat(Order.All.Select(LocalMemory).OfType<(string Question,string Reply)>().Select(x=>x.Reply)).ToHashSet();
    static readonly HashSet<string> WelcomeLines=Order.All.SelectMany(o=>new[]{o.Custom.Invitation,MemberWelcome(o),SeniorWelcome(o)}).ToHashSet();
    static string SeniorWelcome(Order o)=>o.Way.Relic+" "+o.Way.Law;
    static string MemberWelcome(Order o)=>o.Way.Oath+" "+o.Custom.Trial;
    const string NextLine="Each half-hour lesson counts toward both tests. Or finish one examination spar, win or lose, and meditate on your own. Come back when both tests are complete.";
    const string OathLine="You have passed. We give you the first manual now, but you must reach Third-rate to study it. Will you swear to uphold our law?";
    const string WithdrawLine="If you withdraw, you must take both tests again. Shall I strike your name from the roll?";
    internal static void RegistrarData(ModDataContext context) {
        var root=context.Add(RegistrarId,FcsRecordType.Dialogue,"Chapter register");
        root.Ints["score bonus"]=100;
        root.Bools["monologue"]=true;
        var act=context.Add(RegistrarId+"-act",FcsRecordType.DialogAction,"Registrar decision");
        act.Ints["action name"]=RegistrarCode;
        FcsRecord Line(string suffix,string text,bool player=false) {
            var line=context.Add(RegistrarId+"-"+suffix,FcsRecordType.DialogueLine,text);
            line.Ints["speaker"]=player?1:0;
            line.Strings["text0"]=text;
            return line;
        }
        void Link(FcsRecord from,FcsRecord to) {
            if(!from.References.ContainsKey("lines")) from.References["lines"]=new();
            from.References["lines"].Add(new(to.StringId,0,0,0));
        }
        FcsRecord Choice(int page,string text) {
            var option=Line("reply-"+page,text,true);
            var gate=context.Add(RegistrarId+"-gate-"+page,FcsRecordType.DialogAction,"Check chapter register");
            gate.Ints["condition name"]=RegistrarCode;
            gate.Ints["who"]=1;
            gate.Ints["tag"]=page;
            option.References["conditions"]=new(){new(gate.StringId,1,0,0)};
            option.References["effects"]=new(){new(act.StringId,page,0,0)};
            return option;
        }
        void Local(FcsRecord line,int tag) {
            var gate=context.Add(RegistrarId+"-local-"+tag,FcsRecordType.DialogAction,"Local register");
            gate.Ints["condition name"]=RegistrarCode;
            gate.Ints["who"]=1;
            gate.Ints["tag"]=tag;
            line.References["conditions"]=new(){new(gate.StringId,1,0,0)};
        }
        var apply=Choice(0,"Will you accept me as a disciple?");
        var oath=Choice(Swear,"I swear to uphold the law of your sect.");
        var review=Choice(ReviewExam,"Where did I apply? How much of the exam have I passed?");
        var lesson=Choice(ExamLesson,"Will you supervise my training for half an hour? (Both tests)");
        var spar=Choice(ExamSparring,"May I take the practical test against an Outer Disciple? (Nonlethal spar)");
        var withdraw=Choice(RequestWithdrawal,"I wish to withdraw my application.");
        var confirm=Choice(ConfirmWithdrawal,"Yes. Withdraw my application.");
        var leave=Line("leave","Farewell.",true);
        var work=Choice(52,"What sect assignments are available?");
        work.References.Remove("effects");
        var duties=new (int kind,FcsRecord reply)[]{
            (FieldDuty.Herbs,Choice(FieldDuty.Herbs,"Harvest ten herbs and deliver ten Reedleaf or Red mountain roots. (+6 merit)")),
            (FieldDuty.Hunt,Choice(FieldDuty.Hunt,"Defeat three different hostile bandits. (+10 merit)")),
            (FieldDuty.Tonic,Choice(FieldDuty.Tonic,"Brew and deliver three Reedleaf tonics. (+8 merit)")),
            (FieldDuty.Escort,Choice(FieldDuty.Escort,"Escort all three caravan members to their destination. (+15 merit)"))};
        var service=Choice(ServiceRecord,"How much of my work has the council counted?");
        var forms=Choice(SchoolLesson,"Supervise my forms.");
        var replies=new[]{apply,oath,review,lesson,spar,withdraw,confirm,
            Choice(ClaimKit,"I haven't received all of my disciple equipment."),
            Choice(1,"What training will earn me promotion?"),
            Choice(ReportPromotion,"How am I doing in my promotion trial?"),
            Choice(17,"May I take the border watch for merit?"),
            Choice(ReportWatch,"I have a report from the border watch."),
            Choice(2,"What oath do your disciples swear?"),work,service,
            Choice(FieldDuty.Report,"Check my assignment or report completion."),
            Choice(FieldDuty.Cancel,"Abandon my sect mission."),
            Choice(4,"Enter me in the city tournament."),Choice(51,"Withdraw my tournament entry."),leave};
        var council=CouncilLines.Select(o=>Choice(o.Item1,o.Item2)).ToArray();
        for(int i=0;i<Order.All.Length;i++) {
            var sect=Order.All[i];
            var memory=WarMemory(sect);
            var history=Line("history-"+sect.Code,"What have you heard of the War of a Thousand Puppets?",true);
            var account=Line("account-"+sect.Code,memory.Account);
            var question=Line("question-"+sect.Code,memory.Question,true);
            var answer=Line("answer-"+sect.Code,memory.Reply);
            Link(history,account);
            Link(account,question);
            Link(account,leave);
            Link(question,answer);
            if(LocalMemory(sect) is {} localHistory) {
                var ask=Line("local-history-"+sect.Code,localHistory.Question,true);
                var reply=Line("local-reply-"+sect.Code,localHistory.Reply);
                Link(answer,ask);
                Link(ask,reply);
                Link(reply,leave);
            }
            Link(answer,leave);
            var assignments=Line("work-"+sect.Code,work.Strings["text0"],true);
            assignments.References["conditions"]=work.References["conditions"];
            var jobs=Line("assignments-"+sect.Code,DutyBriefing(sect));
            Link(assignments,jobs);
            foreach(var duty in duties.OrderByDescending(x=>x.kind==sect.Custom.Mission)) Link(jobs,duty.reply);
            int special=FieldDuty.ForSect(sect.Id);
            Link(jobs,Choice(special,FieldDuty.Offer(special)));
            Link(jobs,leave);
            var local=Line("forms-"+sect.Code,"Supervise my forms. (30m / "+sect.Way.Lesson+")",true);
            local.References["effects"]=forms.References["effects"];
            local.References["conditions"]=forms.References["conditions"];
            foreach(var (key,gate,text) in new[]{
                ("welcome-",GuestGate,sect.Custom.Invitation),
                ("member-",MemberGate,MemberWelcome(sect)),
                ("senior-",SeniorGate,SeniorWelcome(sect))}) {
                var opening=Line(key+sect.Code,text);
                Local(opening,gate+i);
                Link(root,opening);
                foreach(var option in replies) {
                    if(option==withdraw) Link(opening,local);
                    Link(opening,option==work?assignments:option);
                }
                foreach(var option in council) Link(opening,option);
                Link(opening,history);
            }
        }
        var warning=Line("warning",WithdrawLine);
        Link(withdraw,warning);
        Link(warning,confirm);
        Link(warning,Line("keep","No. Keep my name on the roll.",true));
        var passed=Line("passed",OathLine);
        passed.References["conditions"]=oath.References["conditions"];
        Link(apply,passed);
        Link(passed,oath);
        Link(passed,leave);
        var training=Line("training",NextLine);
        training.References["conditions"]=lesson.References["conditions"];
        Link(apply,training);
        foreach(var option in new[]{review,lesson,spar,withdraw,leave}) Link(training,option);
    }
    internal static void RegistrarHandlers(ModContext context) {
        context.AddDialogueCondition(RegistrarCode,RegistrarCondition);
        context.AddDialogueEffect(RegistrarCode,RegistrarEffect);
    }
    internal static bool RegistrarCondition(DialogueCheck check) =>
        check.Matches(check.World.SystemOf<Path>()?.RegistrarOption(check.World,check.Subject,check.Speaker,check.Condition.Tag)==true);
    bool RegistrarOption(World w,CharacterId id,CharacterId who,int page) {
        if(!Player(w,id) || !w.Characters.IsAlive(who) || Places(w) is not {} map ||
           w.Characters.Cold(who.Slot) is not {IsPlayer:false} c || ((uint)c.Faction>=map.Factions.Count && !map.Relations.IsClan(c.Faction)) ||
           Order.Find(map.Db,map.FactionId(c.Faction)??"") is not {} sect || sect.Registrar!=c.RecordId) return false;
        var d=Trained(w,id);
        if(page>=GuestGate) {
            int gate=d is not {Standing:>0} || d.SectId!=sect.Id ? GuestGate : d.Standing>=3 ? SeniorGate : MemberGate;
            return page==gate+Array.IndexOf(Order.All,sect);
        }
        if(page>=DefectionOffer) return d!=null && CouncilOption(w,map,d,who,sect,page);
        if(page==2) return true;
        if(page is 1 or ReportPromotion) return d is {Standing:1 or 2} && d.SectId==sect.Id &&
            !d.Censured(w) && d.Mission==(page==ReportPromotion);
        if(page is 17 or ReportWatch) return d is {Standing:>=1 and <=3} && d.SectId==sect.Id &&
            !d.Censured(w) && (page==ReportWatch ? d.Goal>0 : d.Goal==0 && d.NextDuty<=w.GameHours);
        if(page is 4 or 51) {
            var m=Meet(w);
            return m.open && m.site>=0 && map.TownAt(At(w,who))==m.site && map.TownAt(At(w,id))==m.site &&
                (map.FactionOfSite(m.site)==c.Faction || map.Sites[m.site].Record.Id==sect.Seat.town) &&
                completedMeet!=m.number && !(d?.Event==m.number && d.Round is <0 or 3) &&
                (page==51)==(d?.RegisteredMeet==m.number);
        }
        if(d==null) return page==0;
        if(page==ClaimKit) return d.SectId==sect.Id && !d.Censured(w) && KitDue(d);
        if(page==ServiceRecord) return d.Standing>0 && d.SectId==sect.Id && !d.Censured(w);
        if(FieldDuty.Special(page) || page is 52 or >=FieldDuty.Herbs and <=FieldDuty.Tonic)
            return d.SectId==sect.Id && FieldOptions(w,id,d,map).Any(x=>x.page==(page==52?FieldDuty.Herbs:page));
        if(page==SchoolLesson) return d.Standing!=0 && d.SectId==sect.Id;
        if(page==PersonalLesson) return d.Teacher!=0 && d.Teacher==c.LastingId.Value;
        if(d.Standing!=0) return false;
        bool pending=d.ApplicantSect!="";
        bool promised=d.OfferOfficer==who && Promised(w,id,sect.Id);
        bool confirm=d.WithdrawOfficer==who && w.Tick<d.WithdrawUntil;
        return page switch {
            0=>!promised && (!pending || d.ApplicantSect==sect.Id && d.Passed(sect)),
            Swear=>promised && d.Passed(sect) && (!pending || d.ApplicantSect==sect.Id),
            ReviewExam=>pending,
            RequestWithdrawal=>pending && !confirm,
            ConfirmWithdrawal=>pending && confirm,
            ExamSparring or ExamLesson=>d.ApplicantSect==sect.Id && !d.Passed(sect) && (page==ExamLesson || d.SkillTest<3),
            _=>false
        };
    }
    internal static void RegistrarEffect(DialogueAct act) {
        var w=act.World;
        var id=act.Target;
        var page=act.Effect.Value;
        if(w.SystemOf<Path>() is not {} path || !path.RegistrarOption(w,id,act.Speaker,page)) {
            w.Notify(id,"The register has changed. Please ask again.");
            return;
        }
        var key=w.LastingIds.GetOrGive(id);
        if(key.IsNone) return;
        if(!path.students.TryGetValue(key.Value,out var d)) path.students[key.Value]=d=Create(w,id);
        var cmd=Speech(id,act.Speaker,page switch {Swear=>0,51=>4,ReportPromotion=>1,ReportWatch=>17,_=>page},w.Tick,examId:d.ApplicantSect);
        string result;
        // The native conversation has already established contact. A stair
        // between the two feet can fail the navmesh walking ray mid-reply.
        var prior=path.talkingPair;
        path.talkingPair=(id,act.Speaker);
        try { result=path.Speak(w,id,d,cmd); }
        finally { path.talkingPair=prior; }
        if(page==0 && path.Promised(w,id)) return;
        if(page==RequestWithdrawal && d.WithdrawOfficer==act.Speaker) return;
        w.Feedback(id,result);
    }
    (CharacterId player,CharacterId officer)? talkingPair;
    bool InSpeakingRange(World w,CharacterId player,CharacterId officer) =>
        talkingPair==(player,officer) || w.Walkability.LineOfSight(At(w,player),At(w,officer));
    internal const int ReviewExam=24,RequestWithdrawal=25,ConfirmWithdrawal=26,ExamSparring=27,ExamLesson=28,PersonalLesson=48,SchoolLesson=49,RoadNews=60,DeclineRival=61,OfferTeaching=62;
    string? HouseholdName(Disciple d)=>Disciple.IsHome(d.ApplicantSect)?HomeHead(d)?.Sect:null;
    internal string Speak(World w,CharacterId id,Disciple d,Intent cmd) {
        var result=AudienceAction(w,id,d,cmd,out bool addressed);
        if(addressed) {
            string line=cmd.Page switch {
                0 when Promised(w,id)=>"You passed. Will you swear to uphold our law?",
                0 when d.Standing==1 && result.StartsWith("Outer")=>d.Rank==0?"Welcome, disciple. Reach Third-rate before studying your first page.":"Welcome, disciple. Study the first page well.",
                3 when d.Teacher!=0 && d.Teacher==w.Characters.Cold(cmd.Speaker.Slot)!.LastingId.Value=>"Then bow, disciple. Ask me when you're ready for your first lesson.",
                4 when result.StartsWith("Registered")=>"Your name is on the list. Meet us at the banners.",
                4 when result.Contains("withdrawn")=>"I'll strike your name from the list.",
                5 when result.StartsWith("Confirm")=>"War? Speak plainly. All your people will answer for this.",
                5 when result.StartsWith("War declared")=>"Then the next time we meet, draw your blade.",
                6 when result.StartsWith("Truce with")=>"Agreed. I'll give the order to stand down.",
                15 when result.StartsWith("Contract complete")=>"Well done. You've earned your pay.",
                _=>result
            };
            if(cmd.Page is AskTradition or ServiceRecord && w.SystemOf<DialogueSystem>() is {} voice) {
                voice.Say(w,cmd.Speaker,line,10f);
                return ""; // The speaker delivers the whole account. Avoid a duplicate HUD banner.
            }
            if(line!=result) w.SystemOf<DialogueSystem>()?.Say(w,cmd.Speaker,line,5f);
        }
        return result;
    }
    string AudienceAction(World w,CharacterId id,Disciple d,Intent cmd,out bool addressed) {
        addressed=false;
        var who=cmd.Speaker;
        int page=cmd.Page;
        if((uint)page>AskTradition || !Player(w,id) || cmd.Who!=id || cmd.Action!=Move.Speak || id==who ||
            !w.Characters.IsAlive(who) || Places(w) is not {} map ||
            w.Characters.Cold(id.Slot) is not {IsImprisoned:false} actor || !Quiet(w,id) || Owner==id ||
            w.Characters.Cold(who.Slot) is not {Stats:not null,Animal:null,Departed:false,IsImprisoned:false,InCombat:false} c ||
            c.SlaveState==1 || !c.CarriedBy.IsNone || c.Medical is {Dead:true} or {Incapacitated:true} ||
            ((uint)c.Faction>=map.Factions.Count && !map.Relations.IsClan(c.Faction)) ||
            Range(At(w,id),At(w,who))>10000 || !InSpeakingRange(w,id,who))
            return "Speak face to face within 100 units, outside combat.";
        if(InEncounter(who) || InEncounter(id))return "Wait for the bout to finish before speaking.";
        bool hostile=map.Relations.IsHostile(c.Faction,actor.Faction) || map.Relations.IsHostile(actor.Faction,c.Faction);
        if(page!=6 && hostile)
            return "This fighter is hostile.";
        addressed=true;
        if(page is >=RoadStory and <=RoadReport or >=FirstSale and <=LastSale) return RoadTalk(w,map,id,d,c,cmd);
        if(page==OfferTeaching) return AcceptPupil(w,id,d,who);
        if(page==DeclineRival) {
            if(c.IsPlayer || d.Challenger==0 || d.Challenger!=c.LastingId.Value) return "That challenge has passed.";
            d.Challenger=0;
            return "Another day, then. No hard feelings.";
        }
        if(page==AskTradition) {
            if(Trained(w,who)?.Concealed==true && (d.Teacher==0 || d.Teacher!=c.LastingId.Value))
                return "I keep my own counsel.";
            return TraditionTalk(actor,c);
        }
        if(page==RoadNews) return RoadSpeaker(w,who,d,c)?NewsFromRoad(w,id,d,who):"Ask a Drifter, an independent practitioner or your master.";
        if(page<10) d.ContractOfficer=CharacterId.None;
        if(page==7 && Player(w,who) && !NetworkCommands.Controls(w,cmd.Seat,who)) return "Choose a disciple you control.";
        if(page==7) return AppointGovernor(w,map,id,d,who,c);
        if(page==3) return Seek(w,id,d,false,[who.Slot],exact:true,seat:cmd.Seat);
        if(page==PersonalLesson) return BeginInstruction(w,id,d,who,true);
        if(page is 8 or 9) {
            if(d.Teacher==0 || c.LastingId.Value!=d.Teacher) return "Speak directly to your master.";
            return ActSchool(w,id,d,cmd with {Action=page==8?Move.Task:Move.ReleaseMaster});
        }
        if(c.IsPlayer || Order.Find(map.Db,map.FactionId(c.Faction)??"") is not {} order ||
           !NearOfficer(w,id,c.Faction,out _,[who.Slot])) return "Ask a chapter registrar, senior disciple or elder.";
        if(page>=DefectionOffer) return Council(w,map,id,d,who,order,page);
        if(page==ClaimKit) return RegistrarOption(w,id,who,page)
            ? Issue(w,id,d) : "Ask your registrar about equipment still owed to you.";
        if(page==ServiceRecord) return d.Standing>0 && d.SectId==order.Id && !d.Censured(w)
            ? ServiceReport(d,order) : "I can only show a member in good standing their own record.";
        if(page==SchoolLesson && d.Standing>0 && d.SectId==order.Id) return BeginInstruction(w,id,d,who);
        if(page is >=ReviewExam and <=ExamLesson) {
            if(d.Standing!=0 || d.ApplicantSect=="") return "No active entrance exam.";
            if(cmd.ExamId!=d.ApplicantSect) return "Your application changed. Ask again.";
            string? household=HouseholdName(d);
            if(page==ReviewExam) return d.ExamDetails(household);
            if(page is ExamSparring or ExamLesson) {
                if(order.Id!=d.ApplicantSect) return "Return to "+d.ExamName(household)+" for training.";
                if(d.Passed(order)) return "You passed. Request admission and take the oath.";
                if(d.DantianDamage>=3) return Disciple.ShatteredNotice;
                if(d.Injury>0) return "Recover from your internal injuries first.";
                if(lessons.ContainsKey(id) || gathering.ContainsKey(id) ||
                   actor.OperateSite!=null) return "Finish your current training or work first.";
                if(page==ExamLesson) return BeginInstruction(w,id,d,who);
                if(d.SkillTest>=3) return "Practical exam complete. Finish meditation or ask for supervised training.";
                if(onJob.Contains(id)) EndJob(w,id);
                FinishMeditation(w,id); practice.Remove(id);
                return ExaminationSpar(w,id,d,who,c.Faction);
            }
            string name=d.ExamName(household);
            if(page==RequestWithdrawal) {
                d.WithdrawOfficer=who;
                d.WithdrawUntil=w.Tick+(long)Math.Ceiling(30/w.TickSeconds);
                return $"Withdraw from {name}? You lose this exam's progress. Speak to me again within 30 seconds to confirm.";
            }
            if(d.WithdrawOfficer!=who || w.Tick>=d.WithdrawUntil) return "Ask me to withdraw your application first.";
            offers.Remove(id);
            d.OfferOfficer=CharacterId.None;
            d.ClearExam();
            return $"Application to {name} withdrawn. You can apply again.";
        }
        switch(page) {
            case >=10 and <=16: {
                int city=DistrictAt(map,At(w,id));
                if(city<0 || city!=DistrictAt(map,At(w,who)) || !Commissioner(map,c,city))
                    return "Speak to a sect officer in this town.";
                if(page==15) return FrontierAction(w,id,d,3);
                if(page==16) { d.ContractOfficer=CharacterId.None; return "Very well. What else is on your mind?"; }
                if(d.AssignmentKind!=0) return Guidance(w,id,d,map);
                if(d.NextWork>w.GameHours) return "Let the dust settle. Come back later.";
                if(page!=10 && d.ContractOfficer!=who) return "Ask me about work first.";
                if(page<=11) {
                    int next=Route(map,city,d.Focus,page==11);
                    if(next<0) return "I have no work along these roads.";
                    d.Focus=next; d.ContractOfficer=who; d.ConfirmWar=0;
                    return "I have work in "+CityOf(next)+". Do you know the road?";
                }
                if(cmd.Destination!=d.Focus || d.Focus==city) return "The route has changed. Ask me again.";
                var job=FrontierAction(w,id,d,page-12);
                if(d.AssignmentKind!=0) d.ContractOfficer=CharacterId.None;
                return job;
            }
            case 0:
                if(d.OfferOfficer!=who) offers.Remove(id);
                d.OfferOfficer=who;
                return Society(w,id,d,cmd with {Action=Move.Join},c.Faction);
            case >=FieldDuty.CircuitRide and <=FieldDuty.Contraband:
            case >=FieldDuty.Herbs and <=FieldDuty.Tonic:
                return d.SectId==order.Id?FieldAction(w,id,d,page):"Report to your own school.";
            case 17: return d.SectId==order.Id?Commission(w,id,d):"Report to your own school.";
            case 1: return d.SectId==order.Id?Report(w,id,d):"Report to your own school.";
            case 2: return order.Way.Oath+" "+order.Way.Law+" "+order.Way.Relic;
            case 4: {
                var m=Meet(w);
                if(!m.open || m.site<0 || map.TownAt(At(w,who))!=m.site || map.TownAt(At(w,id))!=m.site ||
                   map.FactionOfSite(m.site)!=c.Faction && map.Sites[m.site].Record.Id!=order.Seat.town)
                    return "Register with a host city officer. "+m.text;
                if(completedMeet==m.number || d.Event==m.number && d.Round is <0 or 3) return "Already concluded.";
                if(!TournamentSite(w,out var centre)) return "The tournament ground is not ready.";
                if(d.RegisteredMeet!=m.number && Range(At(w,id),centre)<=625) return EncounterAction(w,id,d,3);
                d.RegisteredMeet=d.RegisteredMeet==m.number?-1:m.number;
                return d.RegisteredMeet<0?"Registration withdrawn.":"Registered. Stand at the banners to enter automatically. "+Bearing(centre-At(w,id));
            }
            case 5: case 6:
                if(!d.HomeSchool || d.Standing!=4 || actor.Faction!=HomeFaction(w,d)) return "Only a sect leader can negotiate.";
                if(d.WarOfficer!=who || d.Focus!=District(order.Id)) d.ConfirmWar=0;
                d.Focus=District(order.Id); d.WarOfficer=who;
                return FrontierAction(w,id,d,page+1);
        }
        return "No business here.";
    }
    string AppointGovernor(World w,PopulationData map,CharacterId id,Disciple d,CharacterId who,CharacterCold c) {
        if(!d.HomeSchool || d.Standing!=4 || !c.IsPlayer || c.Faction!=HomeFaction(w,d) ||
           w.Characters.Cold(id.Slot)!.Faction!=c.Faction || Trained(w,who) is not {HomeSchool:true,Standing:>=1 and <=3} pupil)
            return "Your leader must address a disciple of your own school.";
        int city=DistrictAt(map,At(w,id));
        if(city<0 || !CapturedHall(w,map,city,id,who)) return "Stand together at a captured chapter hall.";
        if(pupil.GovernedSeat==city) {
            pupil.GovernedSeat=-1;
            return c.Name+" relieved of office in "+CityOf(city)+".";
        }
        if(pupil.SectId!=d.SectId || d.Captive) return "Only your own leader can assign a branch.";
        foreach(var member in students.Values) {
            if(member.GovernedSeat==city) member.GovernedSeat=-1;
            if(member.BranchSeat>=0 && Branches[member.BranchSeat].Town==Order.All[city].Seat.town) member.BranchSeat=-1;
        }
        pupil.GovernedSeat=city; pupil.ReviewAt=w.GameHours+24;
        return c.Name+" governs "+CityOf(city)+". Daily local service reduces rival influence.";
    }
    void AudienceTick(World w,PopulationData map) {
        foreach(var squad in w.Squads.All) {
            if(squad.Dead || !map.IsPlayerFaction(w,squad.Faction)) continue;
            foreach(var id in squad.Members) {
                if(!w.Characters.IsAlive(id) || Trained(w,id) is not {} d) continue;
                if(d.GovernedSeat>=0) ReviewOffice(w,map,id,d);
                if(d.RegisteredMeet<0 || !Player(w,id)) continue;
                var m=Meet(w);
                if(m.number!=d.RegisteredMeet || !m.open || completedMeet==m.number || d.Event==m.number ||
                   InEncounter(id)) { d.RegisteredMeet=-1; continue; }
                if(!w.Players.Seats.Any(s=>!s.Away && s.Selection.Contains(id)) || Owner==id || match!=null || lessons.ContainsKey(id) ||
                   !Quiet(w,id) || map.TownAt(At(w,id))!=m.site || !TournamentSite(w,out var centre) || Range(centre,At(w,id))>625) continue;
                d.RegisteredMeet=-1;
                w.Notify(id,EncounterAction(w,id,d,3));
            }
        }
    }
    internal void ReviewOffice(World w,PopulationData map,CharacterId id,Disciple d) {
        int city=d.GovernedSeat;
        if(city<0) return;
        if(!d.HomeSchool || d.Standing==4 || SeatOf(map,city) is not {} site ||
            map.FactionOfSite(site.Index)!=Clan(w,id) || w.Characters.Cold(id.Slot) is not {IsPlayer:true,Departed:false} official ||
            official.Medical?.Dead==true) { d.GovernedSeat=-1; return; }
        if(w.GameHours<d.ReviewAt || !Quiet(w,id) || official.IsImprisoned || map.TownAt(At(w,id))!=site.Index) return;
        d.ReviewAt=w.GameHours+24;
        d.Deeds+=1;
        Influence(city,Beneficiary(d),5,Beneficiary(d));
    }
}


sealed partial class Path {
    // The view carries only nearby choices. Validation and effects stay in AudienceAction.
    static bool Commissioner(PopulationData p,CharacterCold c,int city) =>
        c.Faction==SeatFaction(p,city) || (SeatOf(p,city) is {} site && p.FactionOfSite(site.Index)==c.Faction);
    static int Route(PopulationData p,int city,int focus,bool cycle) {
        int n=Order.All.Length;
        for(int j=cycle?1:0;j<=n;j++) {
            int route=(focus+j)%n;
            if(route!=city && SeatFaction(p,route)>=0 && SeatOf(p,route)!=null) return route;
        }
        return -1;
    }
    // TownMachineOf also requires a powered town grid. Read the real work piece
    // directly so a hand-powered bench works in a ruined or unpowered town.
    static readonly System.Reflection.MethodInfo HallSnapshot=HarmonyLib.AccessTools.Method(typeof(MachineSnapshot),"Of");
    // Describe the inspected hall without publishing its queues to outsiders.
    void FacilityView(World w,PopulationData map,CharacterId id,Disciple d,AudienceReply reply) {
        if(w.Sight.BuildingOf(id.Slot) is not {Length:>0} room) {
            var here=At(w,id);
            int sun=Array.FindIndex(Order.All,o=>o.Code=="sun");
            if(sun>=0 && SeatOf(map,sun) is {} home)
                foreach(var plot in home.Buildings)
                    if(Vector3.DistanceSquared(plot.Position,here)<450*450 && ChapterPlot(plot.Key,plot.BuildingId)) {
                        int faction=map.FactionIndex(Order.All[sun].Id);
                        bool access=w.Fixtures.OwnerNow(map,plot,map.FactionOfSite(home.Index))==faction && Member(w,id,faction) && !d.Censured(w);
                        reply.Facilities[plot.Key]=reply.Facilities[plot.InstanceId]=new(access?"Authorized":"Restricted",access?1:0,"",
                            access?"Fresh herbs go into your pack if there is room. Stored crops belong to the sect.":"For Blazing Sun disciples in good standing.");
                    }
            foreach(var spot in w.Fixtures.TrainingSpots) {
                if(Vector3.DistanceSquared(spot.Position,here)>450*450 || w.Fixtures.Find(spot.Id) is not {} post ||
                   !post.Building.Contains("-yard-forms-")) continue;
                bool ok=TrainingAllowed(w,id,post);
                var row=new UiBuildingRow(ok?"Authorized":"Restricted",ok?1:0,"",ok?"You can practise here.":"For local disciples in good standing.");
                reply.Facilities[post.Id]=reply.Facilities[post.Building]=row;
                reply.Facilities[post.Building.Substring(post.Building.IndexOf(':')+1)]=row;
            }
            return;
        }
        int owner=w.Fixtures.OwnerOf(room);
        var campus=SunProperty(w,room,owner);
        if(campus==null) owner=HallOwner(w,room);
        if((uint)owner>=map.Factions.Count || Order.Find(map.Db,map.Factions[owner].Id) is not {} order) return;
        var building=SeatOf(map,Array.IndexOf(Order.All,order))?.Buildings.FirstOrDefault(x=>x.Key==room);
        if(building==null || campus==null && w.Fixtures.ResidentsTemplate(building)!=order.Chapter) return;
        bool member=d.Standing>0 && d.SectId==order.Id;
        UiBuildingRow Status(bool allowed,int tier=1) {
            if(!member) return new("Members only",0,"","Join "+order.Name+" through the registrar.");
            if(d.Censured(w)) return new("Suspended",0,"","Your sect has suspended access. See ARTS / Sect.");
            if(allowed) return new("Authorized",1,"",order.Name+" permits this disciple to use this facility.");
            if(d.Standing<tier) return new(tier==3?"Core required":"Inner required",0,"",
                tier==3?"Reach Core Disciple to train here.":"Reach Inner Disciple or train under a qualified sect master.");
            return new("Restricted",0,"","Check your standing with the registrar.");
        }
        foreach(var f in w.Fixtures.OfBuilding(room)) {
            int tier=Tier(f);
            if(tier==0 && f.RecordId!="murim-bath" && f.Kind!=Meitou.Simulation.Locks.FixtureKind.Bed) continue;
            var row=tier>0?Status(TrainingAllowed(w,id,f),tier):
                Status(f.RecordId=="murim-bath"?BathAllowed(w,id,d,f):Dorm(w,id,f));
            reply.Facilities[f.Id]=row;
            var piece=building.LayoutBuildings.Where(p=>p.RecordId==f.RecordId).MinBy(p=>Vector3.DistanceSquared(f.Position,p.Position));
            if(piece!=null) reply.Facilities[piece.Id]=row;
        }
        foreach(var p in building.LayoutBuildings)
            if(Workshop.SeatBonus(p.RecordId)>0)
                reply.Facilities[p.Id]=Status(Entry(w,id,room,owner) && Workshop.HallBonus(p.RecordId,d)>0);
            else if(Stations.ContainsKey(p.RecordId) || Scribe.Hall(p.RecordId) || YardForge(p.Id,p.RecordId))
                reply.Facilities[p.Id]=(YardForge(p.Id,p.RecordId)?Entry(w,id,room,owner):reply.Benches.Contains(p))
                    ?new("Authorized",1,"","Keep pack space free for new work. Taking existing supplies can count as theft.")
                    :Status(false);
    }
    AudienceReply? AudienceView(World w,CharacterId id,Disciple d,int seatId=0) {
        if(Places(w) is not {} map || w.Characters.Cold(id.Slot) is not {} actor) return null;
        var reply=new AudienceReply(id,new(),d.AssignmentKind!=0,d.Focus){Chapters=Campaign(map)};
        string? examName=null;
        if(d.Standing==0 && d.ApplicantSect!="") {
            reply.ExamId=d.ApplicantSect;
            examName=d.ExamName(HouseholdName(d));
        }
        if(ChapterRoom(w,id,d,true) is {} room) {
            reply.Benches=room.LayoutBuildings.Where(p=>Stations.ContainsKey(p.RecordId) || Scribe.Hall(p.RecordId)).ToArray();
            if(w.SystemOf<ProductionSystem>() is {} production)
                foreach(var piece in reply.Benches) {
                    string site="townwork:"+piece.Id;
                    if(w.Machines.Find(site) is not {Craft:not null} m || !CanOperateHall(w,id,m)) continue;
                    reply.HallMachines[site]=(MachineSnapshot)HallSnapshot.Invoke(null,[m,map.Items,false,null,null,null])!;
                    if(!Stations.TryGetValue(piece.RecordId,out var products)) continue;
                    reply.HallOptions[site]=production.CraftOptions(w,site)
                        .Where(o=>products.Any(i=>MedicineId(i)==o.Product?.Record || MedicineId(i)==o.Key))
                        .Select(o=>{
                            int i=products.First(k=>MedicineId(k)==o.Product?.Record || MedicineId(k)==o.Key);
                            string? need=Pharmacy.Block(i,Pharmacy.Trade(i).Level(actor.Stats!),d);
                            // The original skin has narrow rows. Keep the requirement visible first.
                            string label=i==12 && !d.Formula?"Formula":(Pharmacy.Trade(i)==Pharmacy.Herbs?"Herb ":"Alch ")+Pharmacy.Need(i);
                            return o with {Listed=true,Unlocked=need==null,Name=need==null?o.Name:$"[{label}] {o.Name}"};
                        }).ToArray();
                }
            foreach(var piece in reply.Benches.Where(p=>Scribe.Hall(p.RecordId)))
                reply.Crafts[piece.Id]=ScribeOptions(w,id,d,piece.RecordId).ToArray();
        }
        FacilityView(w,map,id,d,reply);
        if(PairOf(id) is {} match) {
            reply.Bouts[id]=new(){(4,"End practice")};
            reply.Bouts[match!.A==id?match.B:match.A]=reply.Bouts[id];
        }
        if(d.Field.Kind!=0) reply.Replies[id]=new(){(0,FieldDirections(w,id,d))};
        if(d.HomeSchool && d.Standing is >=1 and <=3 && AtSchool(w,id,d)) {
            if(!reply.Replies.ContainsKey(id)) reply.Replies[id]=new();
            reply.Replies[id].AddRange(FieldOptions(w,id,d,map));
        }
        var pos=At(w,id);
        var nearby=new List<int>();
        w.Grid.Query(pos.X,pos.Z,InvitationRadius,ref nearby,static(int slot,ref List<int> ids)=>ids.Add(slot));
        int city=DistrictAt(map,pos);
        var meet=Meet(w);
        foreach(int slot in nearby) {
            if(slot==id.Slot || !w.Characters.Previous[slot].Alive ||
               w.Characters.Cold(slot) is not {Stats:not null,Animal:null,Departed:false,IsImprisoned:false,InCombat:false} c ||
               c.SlaveState==1 || !c.CarriedBy.IsNone || c.Medical is {Dead:true} or {Incapacitated:true} ||
               ((uint)c.Faction>=map.Factions.Count && !map.Relations.IsClan(c.Faction))) continue;
            var who=w.Characters.IdOf(slot);
            if(Range(pos,At(w,who))>InvitationRadius*InvitationRadius || InEncounter(who)) continue;
            void Add(int page,string line) {
                if(!reply.Replies.TryGetValue(who,out var list)) reply.Replies[who]=list=new();
                list.Add((page,line));
            }
            bool hostile=map.Relations.IsHostile(c.Faction,actor.Faction) || map.Relations.IsHostile(actor.Faction,c.Faction);
            bool controlled=!Player(w,who) || NetworkCommands.Controls(w,seatId,who);
            if(!hostile && !InEncounter(id) && c.Fighter is {IsAnimal:false}) {
                var actions=new List<(int,string)>();
                var other=Trained(w,who);
                bool worthy=CombatLevel(c,other)>=CombatLevel(actor,d);
                string Yield(int kind)=>d.BoutTip(kind,worthy,c.LastingId.Value,w.GameHours,CombatLevel(c,other)-CombatLevel(actor,d));
                if(CrossClan(w,id,who)) SocialMenu(w,id,who,d,actions,worthy);
                else if(controlled && (Player(w,who) || (d.Standing>0 && other is {Standing:>0} && d.SectId==other.SectId && !c.Guarding))) {
                    actions.Add((0,$"Light spar / {Yield(0)} / {LightCost} Qi"));
                    actions.Add((1,$"Hard spar / {Yield(1)} / {HardCost} Qi"));
                }
                if(!Player(w,who) && other is {Rank:>0}) {
                    string verb=d.Challenger!=0 && d.Challenger==c.LastingId.Value?"Accept challenge":"Challenge";
                    actions.Add((2,$"{verb} / {Yield(2)}"));
                    actions.Add((5,"Lethal duel (confirm twice)"));
                }
                if(actions.Count>0) reply.Bouts[who]=actions;
            }
            if(!hostile && controlled && c.IsPlayer && d.HomeSchool && d.Standing==4 &&
               Trained(w,who) is {HomeSchool:true,Standing:>=1 and <=3} pupil && pupil.SectId==d.SectId &&
               city>=0 && CapturedHall(w,map,city,id,who))
                Add(7,pupil.GovernedSeat==city?"Your watch is over.":"Govern this hall in my name.");
            if(!c.IsPlayer && !c.RecordId.StartsWith(Convoy,StringComparison.Ordinal) && Order.Find(map.Db,map.FactionId(c.Faction)??"") is {} sect &&
               (c.RecordId==sect.Registrar || (Trained(w,who) is {Npc:true} n?n.NpcGrade>=3:SectDress.Grade(sect,c)>=3))) {
                if(!hostile) {
                    if(c.RecordId!=sect.Registrar) foreach(var (key,text) in CouncilLines)
                        if(CouncilOption(w,map,d,who,sect,key)) Add(key,text);
                    if(examName!=null) {
                        Add(ReviewExam,$"{examName} exam / {d.ExamProgress}");
                        if(d.ApplicantSect==sect.Id && !d.Passed(sect)) {
                            if(d.SkillTest<3) Add(ExamSparring,"Request an examination spar with an Outer Disciple (nonlethal).");
                            Add(ExamLesson,"Request supervised training (30m / both tests / "+PracticePreview(d,1)+").");
                        }
                        if(d.WithdrawOfficer==who && w.Tick<d.WithdrawUntil)
                            Add(ConfirmWithdrawal,$"Confirm withdrawal from {examName} and lose exam progress.");
                        else Add(RequestWithdrawal,$"Withdraw my application to {examName}.");
                    }
                    if(examName==null && city>=0 && DistrictAt(map,At(w,who))==city && Commissioner(map,c,city) && Campaign(map)) {
                        if(d.AssignmentKind!=0) {
                            if(city==(d.AssignmentKind==1?d.Destination:d.Origin)) Add(15,"I've come to report on the job.");
                        } else if(d.ContractOfficer==who && d.Focus!=city && SeatFaction(map,d.Focus)>=0) {
                            string name=CityOf(d.Focus);
                            int target=SeatFaction(map,d.Focus),issuer=SeatFaction(map,city);
                            if(map.Relations.IsHostile(target,actor.Faction)) Add(14,"I'll kill your target in "+name+".");
                            else if(issuer>=0 && !map.Relations.IsHostile(target,issuer) && !map.Relations.IsHostile(issuer,target))
                                Add(12,"I'll escort your courier to "+name+".");
                            Add(13,"I'll scout "+name+" for you.");
                            if(Route(map,city,d.Focus,true)!=d.Focus) Add(11,"What other routes do you have?");
                            Add(16,"Let's talk about something else.");
                            continue;
                        } else if(d.NextWork<=w.GameHours) Add(10,"Have you any work for a traveller?");
                    }
                    if(d.Standing==0) Add(0,d.OfferOfficer==who && Promised(w,id,sect.Id)?
                        "I swear to uphold the law of your sect.":d.ApplicantSect==sect.Id && d.Passed(sect)?"I have passed. Will you accept me as a disciple?":"Will you accept me as a disciple?");
                    else if(d.SectId==sect.Id && d.Standing<=3) {
                        foreach(var job in FieldOptions(w,id,d,map)) Add(job.page,job.line);
                        Add(SchoolLesson,"Supervise my forms. (30m / "+PracticePreview(d,1)+" / "+sect.Way.Lesson+")");
                        if(d.Standing<3) Add(1,d.Mission?"How am I doing in my promotion trial?":"What training will earn me promotion?");
                        if(d.Goal>0 || d.NextDuty<=w.GameHours) Add(17,d.Goal>0?"I have a report from the border watch.":"May I take the border watch for merit?");
                    }
                    Add(2,"What oath do your disciples swear?");
                    if(meet.open && meet.site>=0 && map.TownAt(At(w,who))==meet.site &&
                       (map.FactionOfSite(meet.site)==c.Faction || map.Sites[meet.site].Record.Id==sect.Seat.town))
                        Add(4,d.RegisteredMeet==meet.number?"Take my name off the list.":"Enter me in the tournament.");
                }
                if(d.HomeSchool && d.Standing==4) {
                    if(!hostile) Add(5,d.WarOfficer==who && d.ConfirmWar>w.GameHours?"Yes. Our sects are at war.":"I bring a declaration of war.");
                    if(map.Relations.AtWar(c.Faction,actor.Faction)) Add(6,"Let us put an end to this war.");
                }
            }
            if(hostile) continue;
            if(!c.IsPlayer && d.Challenger!=0 && d.Challenger==c.LastingId.Value)
                Add(DeclineRival,"Decline challenge");
            if(d.Honoured && !c.IsPlayer && !ProtectedStaff(c) &&
               Trained(w,who) is {Standing:0,Teacher:0,Wanted:false} candidate && candidate.Rank<=d.Rank && Coach(c,candidate,actor,d).Guidance>0 &&
               c.LastingId.Value!=d.Teacher) Add(OfferTeaching,"Would you train as my disciple?");
            if(!c.IsPlayer && TraditionOf(c) is {} tradition &&
               (Trained(w,who)?.Concealed!=true || d.Teacher!=0 && d.Teacher==c.LastingId.Value) &&
               (Keeper(c,tradition) || d.Teacher!=0 && d.Teacher==c.LastingId.Value || c.RecordId.StartsWith("murim-road-",StringComparison.Ordinal)))
                Add(AskTradition,Keeper(c,tradition)?"Ask about "+tradition.Form:tradition.Question);
            RoadOptions(w,map,id,d,c,Add);
            if(RoadSpeaker(w,who,d,c)) Add(RoadNews,"Any news from the roads?");
            if(d.Teacher!=0 && d.Teacher==c.LastingId.Value) {
                if(Trained(w,who) is {} mentor) {
                    Add(PersonalLesson,TeacherObstacle(w,id,d,personal:true) is {} reason?
                        "Ask about instruction / "+reason:"Master, will you teach me? ("+LessonPreview(actor,d,c,mentor)+")");
                }
                Add(8,d.MasterGoal>0?"Master, how have I done?":"Master, what should I practise?");
                Add(9,"Master, I must go my own way.");
            } else if(controlled && d.Teacher==0) {
                var tutor=Trained(w,who);
                if((tutor?.Rank??Mastery(c))>=d.Rank && tutor?.Teacher!=actor.LastingId.Value &&
                   Coach(actor,d,c,tutor) is {Guidance:>0} plan)Add(3,"Would you teach me your style? ("+plan.Subject+")");
            }
        }
        return reply;
    }
    internal static bool ContextSpeech(bool chapters,int page) =>
        !chapters || page>=DefectionOffer || page is 3 or 5 or 6 or 7 or 8 or 9 or PersonalLesson or RoadNews or DeclineRival or OfferTeaching or RoadStory or RoadService or RoadRoute or RoadReport;
    static AudienceReply? menu;
    internal static void AudienceSnapshot(WorldSnapshot? s)=>menu=s?.MurimJournal()?.Audience;
    internal static void AudienceFrame(ModFrame f)=>AudienceSnapshot(f.TitleOpen?null:f.Snapshot);
    internal static Intent Speech(CharacterId actor,CharacterId who,int page,long tick,int destination=-1,string? examId=null)=>
        new(actor,Move.Speak,0){Speaker=who,Page=page,Tick=tick,Destination=destination,ExamId=examId};
    internal static void Conversation(UiRegistration r) {
        r.AddDialogueReplies(ctx=>{
            var x=ctx.Conversation;
            if(ctx.Snapshot.MurimJournal()?.Audience is not {} a || a.Player!=x.Player ||
               !a.Replies.TryGetValue(x.Npc,out var options)) return Array.Empty<UiDialogueReply>();
            // Only offer supplemental lines where the native tree does not author them.
            if(x.Text is NextLine or OathLine or WithdrawLine || DutyLines.Contains(x.Text) || WarLines.Contains(x.Text)) return Array.Empty<UiDialogueReply>();
            if(WelcomeLines.Contains(x.Text)) options=options.Where(o=>o.page is >2 and <17 and not 4 or PersonalLesson).ToList();
            return options.OrderByDescending(o=>o.page>=FieldDuty.Herbs).Select(o=>new UiDialogueReply(o.line,()=>{
                ctx.Leave();
                ctx.Enqueue(Speech(x.Player,x.Npc,o.page,ctx.Tick,a.Destination,a.ExamId));
            })).ToArray();
        });
        r.AddCharacterMenuVerbs(ctx=>{
            var npc=ctx.Target;
            if(ctx.Selected.Count!=1 || menu is not {} a || a.Player!=ctx.Selected[0]) return Array.Empty<UiMenuVerb>();
            var verbs=new List<UiMenuVerb>();
            if(a.Bouts.TryGetValue(npc.Id,out var actions)) foreach(var action in actions)
                verbs.Add(new(action.text,()=>ctx.Enqueue(action.action>=10?SocialVerb(a.Player,npc.Id,action.action,ctx.Tick):
                    action.action==4?new Intent(a.Player,Move.Encounter,0){Page=4,Tick=ctx.Tick}:
                    new Intent(a.Player,Move.Bout,0){Page=action.action,Speaker=npc.Id,Tick=ctx.Tick})));
            if(npc.Id==a.Player) {
                if(a.Replies.TryGetValue(npc.Id,out var tasks)) foreach(var task in tasks)
                    verbs.Add(new(task.line,()=>ctx.Enqueue(new Intent(a.Player,Move.FieldDuty,0){Page=task.page,Tick=ctx.Tick})));
                if(!a.Working) return verbs;
                UiMenuVerb Field(string text,int page)=>new(text,()=>ctx.Enqueue(new Intent(a.Player,Move.Frontier,0){Page=page,Tick=ctx.Tick}));
                verbs.Add(Field("Contract orders / mark target",8));
                verbs.Add(Field("Abandon contract",4));
                return verbs;
            }
            // Stock Talk To walks to the officer and opens the dialogue tree.
            // Keep direct interaction for mentors without Talk and for core-only saves.
            if(a.Replies.TryGetValue(npc.Id,out var options))
                verbs.AddRange(options.Where(o=>ContextSpeech(a.Chapters,o.page)).Select(o=>new UiMenuVerb(o.line,()=>ctx.Enqueue(Speech(a.Player,npc.Id,o.page,ctx.Tick,a.Destination,a.ExamId)))));
            return verbs;
        });
    }
}
