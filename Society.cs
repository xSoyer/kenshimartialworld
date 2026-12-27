using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Player;

namespace FourGates;

sealed partial class Disciple
{
    public string Sect="",SectId="",Master="";
    public ulong Teacher;
    public int Standing,Contacts,Sessions,Event=-1,Round,Medals;
    public int Silver,Bronze;
    public bool Mission,Counter;
    public string Title=>Standing switch {1=>"Outer Disciple",2=>"Inner Disciple",3=>Personal?"Personal Disciple":"Core Disciple",4=>"Sect Leader",_=>"Wanderer"};
    public string Job=>Standing switch {
        1 or 2 when !Mission=>"Ask the registrar about promotion to begin your trial.",
        1=>$"Outer trial   {Contacts}/6 points   Meditation {Sessions*30}/60 min",
        2=>$"Inner trial   {Contacts}/15 points   Meditation {Sessions*30}/180 min   Art mastery {(HasMastery(1)?"met":"needed")}",
        3 when NpcOffice>=5 && !HomeSchool=>Branch+" branch / Council score "+CouncilMerit+(Rival!=0?" / Rival "+RivalName:""),
        3 when PersonalTask=>MasterGoal==1?"Page 4   /   Speak to your master.":$"Page 4   /   {9-MasterGoal}/8 melee hits, blocks or dodges.",
        3 when Lineage!=null && !Personal=>"Page 4   /   Ask your personal master in this sect for a task.",
        3=>"Sect teachings complete.",
        4=>"Squad members may now join your school.",
        _=>"Speak to a Sect Hall registrar to join."
    };
    public void Contact() { if(Mission) Contacts=Math.Min(Standing==1?6:15,Contacts+1); }
    public string MissionAction()
    {
        if(Standing is not (1 or 2)) return Job;
        if(!Mission) { Mission=true; Contacts=Sessions=0; return Job; }
        if(Standing==1 ? Contacts<6 || Sessions<2 : Contacts<15 || Sessions<6 || Equipped<0) return Job;
        Standing++; EarnFame(3); Deeds+=Standing*10; Mission=false; Train(10*Standing);
        return "Promoted to "+Title;
    }
    public void SaveSchool(BinaryWriter b)
    {
        b.Write(Sect); b.Write(SectId); b.Write(Master); b.Write(Teacher); b.Write(Standing);
        b.Write(Contacts); b.Write(Sessions); b.Write(Event); b.Write(Round); b.Write(Medals);
        b.Write(Mission); b.Write(Counter);
    }
    public void ReadSchool(BinaryReader b)
    {
        Sect=b.ReadString(); SectId=b.ReadString(); Master=b.ReadString(); Teacher=b.ReadUInt64();
        Standing=b.ReadInt32(); Contacts=b.ReadInt32(); Sessions=b.ReadInt32(); Event=b.ReadInt32();
        Round=b.ReadInt32(); Medals=b.ReadInt32(); Mission=b.ReadBoolean(); Counter=b.ReadBoolean();
        if(Standing is <0 or >4 || Round is <-3 or >3 || Sessions is <0 or >6 || Contacts is <0 or >15 ||
            Event < -1 || Medals<0 || (Mission && Standing is not (1 or 2))) throw new InvalidDataException();
    }
    public void HashSchool(ref StateHasher h)
    {
        h.Add(Instructor);h.Add(Heir);h.Add(Duty);h.Add(Goal);h.Add(NextDuty);
        foreach(var s in new[]{Sect,SectId,Master,Drill,Headquarters}) { h.Add(s.Length); foreach(char c in s) h.Add((int)c); }
        h.Add(Issued); h.Add(MasterGoal); h.Add(Joined); h.Add(Teacher); h.Add(Standing); h.Add(Contacts); h.Add(Sessions); h.Add(Event); h.Add(Round);
        h.Add(Medals); h.Add(Silver); h.Add(Bronze); h.Add(Mission); h.Add(Counter);
    }
}

sealed record JournalView(CharacterId Who,string Status,string Sect,string Job,string Mentor,string Art,
    string Cost,string Equipped,string Feedback,bool Sitting,string Realm,string Conditions,string Profile,string Constitution,
    string Channel,string Energy,string Mastery,float Fill,string[] Arts,string Technique,string Bonus,string ArtBonuses,string Hall,
    string Name,int Page,double Qi,int Capacity,float Experience,int Required,int Opened,bool JobAssigned,string Flow,string Need,Feedback? Cues,string Service,string Office,bool Home,int Standing,string Requirements,bool Campaign,RobeColours Colours,Design? Signature,int Drills,int Pages,Shelf[] Books,int Slots,int Limit,bool UsingSchool,string SectArt,int Injury,int Purity,int PurityGain,string Exam,string[] Medicine,string[] Community,string[] Match,string[] Legends,string[] Living,string[] Depth,string[] Heritage,HeritageScene? Yard,SwordCuts? Cuts,int SoundChannels,int DantianDamage,string[] Frontiers,string[] Tales,CharacterId TeacherId,AudienceReply? Audience,string PracticeTip,string Discipline,string LastDiscipline,string FieldOrder,int[] ChannelLevels,int ChannelCap,int Refinements) { public int[] OrderOfOpening {get;init;}=Enumerable.Range(0,20).ToArray(); public bool Artificial {get;init;} public bool LibraryOpen {get;init;} public string LibrarySect {get;init;}=""; public int Merit {get;init;} public int Edition {get;init;} public bool Suspended {get;init;} public string NextStep {get;init;}=""; public int FieldTarget {get;init;}=-1; public bool AtTrainingHall {get;init;} public int Exercise {get;init;} public string Retreat {get;init;}=""; public string Health {get;init;}=""; public string NatureEffect {get;init;}=""; public SchoolDesk? Desk {get;init;} public Meitou.Data.Gameplay.Bodies.StatsEnumerated? HeldSkill {get;init;} public ArtPlan[] Plans {get;init;}=[]; public bool FieldMission {get;init;} public HerbPatch[] Patches {get;init;}=[]; }

sealed partial class Path : ISnapshotSource
{
    CharacterId reader=CharacterId.None;
    readonly Dictionary<CharacterId,string> notes=new();
    string feedback { get=>notes.GetValueOrDefault(reader,""); set=>Note(reader,value); }
    void Note(CharacterId who,string text) { if(text=="") notes.Remove(who); else notes[who]=text; }
    readonly Dictionary<CharacterId,double> practice=new();
    int announced=-1;
    int[]? cities;
    static readonly string[] Capitals={"Heft","Heng","Stoat","Sho-Battai","Squin","Admag","Blister Hill","Stack","Bad Teeth","World's End","Mongrel","The Hub","Clownsteady","Catun"};
    static PopulationData? Places(World w)=>w.SystemOf<PopulationSystem>()?.Data;
    static Vector3 At(World w,CharacterId id)=>w.Characters.Previous[id.Slot].Position;
    static bool Quiet(World w,CharacterId id)
    {
        var c=w.Characters.Cold(id.Slot)!;
        return !c.InCombat && c.Medical?.Incapacitated!=true && c.CarriedBy.IsNone &&
            w.Characters.Previous[id.Slot].Velocity.LengthSquared()<.1f;
    }
    internal static int Skill(CharacterCold c)=>c.Stats is not {} s ? 0 :
        (int)Math.Max(s.Stored(StatsEnumerated.MeleeAttack),s.Stored(StatsEnumerated.MartialArts));
    static int Mastery(CharacterCold c)=>Math.Clamp(Skill(c)/20,0,4);

    string Seek(World w,CharacterId id,Disciple d,bool sectOnly=false,List<int>? local=null,bool exact=false,bool accepted=false,int seat=0,bool briefing=false)
    {
        var self=w.Characters.Cold(id.Slot)!;
        var data=Places(w);
        if(d.Teacher!=0) return "Release your current master first.";
        Coaching best=default;
        bool rostered=false;
        bool refused=false;
        CharacterId found=CharacterId.None;
        for(int j=0;j<(local?.Count??w.Characters.HighWater);j++) {
            int i=local?[j]??j;
            ref readonly var hot=ref w.Characters.Previous[i];
            if(!hot.Alive || hot.Dormant || i==id.Slot || Vector3.DistanceSquared(hot.Position,At(w,id))>200*200) continue;
            var c=w.Characters.Cold(i);
            if(c==null || c.Animal!=null || c.InCombat || c.Medical?.Incapacitated==true || c.Stats==null ||
                c.Name.Length==0 || c.Departed || (data?.Relations.IsHostile(c.Faction,self.Faction)==true)) continue;
            var other=students.GetValueOrDefault(c.LastingId.Value);
            if(d.Npc && !c.IsPlayer && (other?.Censured(w)==true || !InstructorFree(w,w.Characters.IdOf(i),c) && !(briefing && CanBrief(w,id,w.Characters.IdOf(i),c)))) continue;
            if(!accepted && Player(w,id) && Player(w,w.Characters.IdOf(i)) && (CrossClan(w,id,w.Characters.IdOf(i)) || !NetworkCommands.Controls(w,seat,w.Characters.IdOf(i)))) continue;
            if(!exact && local!=null && (c.IsPlayer ? !(d.HomeSchool && other?.SectId==d.SectId) : !residents.ContainsKey(w.Characters.IdOf(i)))) continue;
            if(sectOnly && (d.Standing==0 || (d.HomeSchool?other?.SectId!=d.SectId:
                c.IsPlayer || data==null || data.FactionId(c.Faction)!=d.SectId))) continue;
            string school=other?.SectId??"";
            if(!d.Welcome(school) && other?.Wanted!=true) { refused=true; continue; }
            if(Vector3.DistanceSquared(hot.Position,At(w,id))>(d.Respected(school)?40000:10000)) continue;
            if(other?.Teacher==self.LastingId.Value || (other?.Rank??Mastery(c))<d.Rank) continue;
            bool duty=d.Npc && other is {NpcGrade:>=4} && TutorShift(c.LastingId.Value,w.GameHours);
            var plan=Coach(self,d,c,other);
            if(plan.Guidance==0 || rostered && !duty || rostered==duty && (plan.Guidance<best.Guidance ||
               plan.Guidance==best.Guidance && plan.Gap<=best.Gap)) continue;
            found=w.Characters.IdOf(i); best=plan; rostered=duty;
        }
        if(found.IsNone) return refused?"Masters refuse your Red Notice. Seek Shadow Hand or Eclipsed Sun.":$"No eligible teacher for your style within {(d.Fame>=15 || d.Wanted?200:100)} units.";
        d.Teacher=w.LastingIds.GetOrGive(found).Value;
        if(!students.ContainsKey(d.Teacher)) {
            var teacher=Create(w,found);
            students[d.Teacher]=teacher;
            RestoreFighter(w,found,teacher);
        }
        d.Master=w.Characters.NameOf(found);
        if(d.Npc && Player(w,found)) w.Notify(found,$"{self.Name} has sought out {d.Master} as a teacher.");
        return $"Accepted by {d.Master} ({best.Subject}). Ask for a lesson.";
    }
    // Guidance is checked again on the authoritative tick. It is never banked.
    internal int MasterRelief(World w,CharacterId id,Disciple d) {
        if(d.Teacher==0 || d.Risk<=0 || !Quiet(w,id) || InEncounter(id) || !Guided(w,id,d)) return 0;
        var teacher=w.LastingIds.Find(new LastingId(d.Teacher));
        if(Trained(w,teacher) is not {} mentor || mentor.Rank<=d.Rank || mentor.DantianDamage>=3 ||
           mentor.Injury>0 || mentor.Censured(w) || !InstructorFree(w,teacher,w.Characters.Cold(teacher.Slot)!)) return 0;
        return Math.Min(d.Risk,Guidance(w,id,d,teacher,mentor));
    }
    bool Guided(World w,CharacterId id,Disciple d,bool briefing=false)=>TeacherObstacle(w,id,d,briefing)==null;
    // Spoken coaching leaves the native counter job, position and trade UI alone.
    // No passive training, instruction for other students or guard relief at work.
    bool CounterCoach(World w,CharacterId pupil,CharacterId teacher,CharacterCold c) =>
        !c.IsPlayer && c.Running is {Row:Meitou.Data.Gameplay.Ai.TaskType.StandAtShopkeeperNode} &&
        !c.Guarding && !c.Fleeing && !c.IsImprisoned && c.SlaveState!=1 && !c.Departed &&
        c.Carrying.IsNone && c.OperateSite==null && c.ActionWork==null && Quiet(w,teacher) &&
        c.Medical is not ({Hunger:<1.5f} or {Bleeding:>0} or {Prone:true}) &&
        Vector3.DistanceSquared(At(w,pupil),At(w,teacher))<=30*30 &&
        w.Walkability.LineOfSight(At(w,pupil),At(w,teacher));
    string? TeacherObstacle(World w,CharacterId id,Disciple d,bool briefing=false,bool personal=false) {
        if(d.Teacher==0) return "No master";
        var teacher=w.LastingIds.Find(new LastingId(d.Teacher));
        if(!w.Characters.IsAlive(teacher) || w.Characters.Previous[teacher.Slot].Dormant ||
           w.Characters.Cold(teacher.Slot) is not {} c || c.Departed) return "Away";
        var mentor=Trained(w,teacher);
        if(mentor==null) return "Unavailable";
        if(c.InCombat || c.Fleeing || InEncounter(teacher)) return "In combat";
        if(c.Ai?.Behaviour==Meitou.Simulation.Ai.AiBehaviour.Sleep) return "Sleeping";
        if(c.IsImprisoned || c.SlaveState==1 || !c.CarriedBy.IsNone) return "Unavailable";
        if(c.Medical is {Incapacitated:true} or {Prone:true} or {Bleeding:>0} or {Hunger:<1.5f} ||
           mentor.Injury!=0 || mentor.DantianDamage>=3) return "Needs recovery";
        if(mentor.Censured(w) || !d.Welcome(mentor.SectId) && !mentor.Wanted ||
           Places(w)?.Relations.IsHostile(c.Faction,w.Characters.Cold(id.Slot)!.Faction)==true) return "Refuses instruction";
        if(Vector3.DistanceSquared(At(w,id),At(w,teacher))>(d.Respected(mentor.SectId)?40000:10000)) return "Move closer";
        if(Coach(w.Characters.Cold(id.Slot)!,d,c,mentor).Guidance<=0) return "No skill advantage";
        if(InstructorFree(w,teacher,c) || briefing && CanBrief(w,id,teacher,c)) return null;
        if(c.Running?.Row==Meitou.Data.Gameplay.Ai.TaskType.StandAtShopkeeperNode) {
            if(!personal) return "Tending shop";
            if(!CounterCoach(w,id,teacher,c)) return "Busy at counter. Stand nearby in sight";
            if(instruction.Any(p=>p.Key!=id && p.Value.Teacher==teacher)) return "Teaching another pupil";
            return null;
        }
        return c.Guarding?"On guard duty":"On duty";
    }
    internal string Society(World w,CharacterId id,Disciple d,Intent cmd,int speaker=-1)
    {
        var action=cmd.Action;
        if(action==Move.Leave) {
            if(d.Standing==4) return "Name an heir and retire before leaving.";
            if(d.Standing==0) return "You have no sect.";
            if(d.Drill!="") HallJob(w,id,d);
            if(d.NpcOffice==6) vacancies.Add(d.SectId);
            if(d.Field.Kind!=0) EndField(w,w.Characters.Cold(id.Slot)!.LastingId.Value,d,0);
            Resign(d);
            Recognize(w,id);
            return "Left the sect. Cultivation and teacher retained.";
        }
        if(d.Standing!=0) return "Already pledged to "+d.Sect;
        if(d.DantianDamage==3) return Disciple.ShatteredNotice;
        var schoolKey=SchoolKey(w,id);
        var founder=HeadFor(schoolKey);
        if(action==Move.Found) {
            if(!CanFound(w,id)) return "Stand at your completed Sect Hall to found a school.";
            if(founder!=null) return "Your squad already has a sect.";
            if(d.Rank<2) return "Reach Second-rate to found a sect.";
            if(cmd.Design is {Valid:false}) return "Invalid school art.";
            if(cmd.Design is {} customArt && (Disciplines.Find(customArt)!=null || Afterfall.Tales.Any(t=>t.Lost==customArt) ||
                Order.All.Any(o=>o.Signature==customArt))) return "Choose an original school art.";
            if(cmd.Cloth==-1 && cmd.Trim==-1) SetPalette(schoolKey,RobeColours.Default);
            else if(RobeColours.Valid(cmd.Cloth) && RobeColours.Valid(cmd.Trim)) SetPalette(schoolKey,new(cmd.Cloth,cmd.Trim));
            else return "Enter two six-digit hex colours.";
            d.ClearExam(); d.BeginLineage(cmd.Design??Design.Default);
            if(d.CanLearn(d.Lineage!)) d.LearnPage(d.Lineage!,4);
            Art.Apply(w,id,d);
            var clanName=w.Players.Of(Clan(w,id))?.FactionName??
                (schoolKey=="player"?w.Player.FactionName:Places(w)?.FactionRecord(Clan(w,id)).Name);
            d.Sect=clanName is {Length:>0} custom && custom!="Nameless" ? custom : "Four Gates Sect"; d.SectId=schoolKey; d.Standing=4;
            w.Defer(new RenameFactionCommand(d.Sect){Seat=cmd.Seat,Tick=w.Tick+1});
        } else if(action==Move.Home) {
            if(founder==null) return "No player sect founded yet.";
            if(!NearHead(w,id,out _)) return "Stand near your sect leader to enroll.";
            if(!AcceptsStudent(schoolKey,d)) return "Admission requires "+Charter.Gates[charters[schoolKey].Gate]+".";
            if(founder.Closed) return "Your sect is closed to applicants.";
            d.Diagnosed=true;
            string exam=d.Entrance(HomeFor(schoolKey),founder.Sect);
            if(exam!="") return exam;
            d.ClearExam(); d.BeginLineage(founder.Lineage??Design.Default);
            Art.Apply(w,id,d);
            d.Sect=founder.Sect; d.SectId=schoolKey; d.Standing=1; d.Joined=w.GameHours;
        } else {
            var data=Places(w);
            int town=data?.TownAt(At(w,id))??-1;
            int faction=town<0 ? -1 : data!.FactionOfSite(town);
            if(data!=null && Campaign(data)) faction=speaker>=0?speaker:Sponsor(w,id,data);
            if(data==null || faction<0 || faction>=data.Factions.Count || data.IsPlayerFaction(w,faction) ||
                data.Factions[faction].Name.Length==0)
                return "Visit a town controlled by a sect.";
            if(data.Relations.IsHostile(faction,w.Characters.Cold(id.Slot)!.Faction)) return "This sect is hostile.";
            if(Campaign(data)) {
                if(Order.Find(data.Db,data.Factions[faction].Id) is not {} s) return "This faction is independent.";
                if(!NearOfficer(w,id,faction,out _)) return $"Find a {s.Name} registrar or senior fighter within 100 units.";
                d.Diagnosed=true;
                string exam=d.Entrance(s,founder?.Sect,w.Characters.Cold(id.Slot)?.Stats);
                if(exam!="") return exam;
                if(!Promised(w,id,s.Id)) {
                    offers[id]=(s.Id,w.Tick+(long)Math.Ceiling(30/w.TickSeconds));
                    return $"{s.Name} / {(d.Legend?d.Epithet:d.Wanted?"Red Notice welcomed":s.Signature.Name)} / Press again to accept sect law.";
                }
                offers.Remove(id); d.ClearExam();
                d.SectId=s.Id; d.Sect=s.Name; d.Standing=1; d.Joined=w.GameHours;
                d.BeginLineage(s.Signature);
                Art.Apply(w,id,d);
                IssuePages(w,w.Characters.Cold(id.Slot)?.Inventory,d);
                Recognize(w,id);
                return "Outer Disciple / "+s.Signature.Name+" page 1. "+Issue(w,id,d);
            }
            d.SectId=data.Factions[faction].Id; d.Sect=data.Factions[faction].Name; d.Standing=1;
        }
        IssuePages(w,w.Characters.Cold(id.Slot)?.Inventory,d);
        return d.Title+" of "+d.Sect+(d.HomeSchool?". "+DressMember(w,id,d):"");
    }

    // A two-day meet every ten days. Everyone sees the same venue for the same world and date.
    // The third date of each circuit is reserved for a rotating sect seat.
    internal static Order? InternalHost(PopulationData data,int number,ulong seed,out int site) {
        site=-1;
        if(number<2 || number%3!=2 || !Campaign(data)) return null;
        int start=(int)(seed%(ulong)Order.All.Length)+number/3;
        for(int i=0;i<Order.All.Length;i++) {
            var order=Order.All[(start+i)%Order.All.Length];
            if(data.Sites.FirstOrDefault(t=>t.Record.Id==order.Seat.town) is not {} town) continue;
            if(data.Relations.IndexOf(order.Id) is int faction && faction>=0 && data.FactionOfSite(town.Index)==faction) {
                site=town.Index; return order;
            }
        }
        return null;
    }
    internal static bool MayCompete(World w,Disciple? d,Order? host)=>host==null ||
        d is {Standing:>0,DantianDamage:<3} && d.SectId==host.Id && !d.Censured(w);
    Order? InternalHost(World w,int number)=>Places(w) is {} data?InternalHost(data,number,w.Seed,out _):null;
    (int number,int site,bool open,int days,string text) Meet(World w)
    {
        var data=Places(w);
        if(data==null) return (-1,-1,false,0,"No city circuit in this world.");
        cities??=data.Sites.Where(s=>Capitals.Contains(s.Record.Name)).OrderBy(s=>s.Index).Select(s=>s.Index).ToArray();
        if(cities.Length==0) return (-1,-1,false,0,"No host cities available.");
        int day=(int)Math.Floor(w.GameHours/24);
        int number=(day+3)/10;

        var host=InternalHost(data,number,w.Seed,out int site);
        if(host==null) site=cities[(number-number/3+(int)(w.Seed%(ulong)cities.Length))%cities.Length];
        int days=number*10+5-day;
        string name=(host==null?"":host.Name+" members / ")+data.Sites[site].Town.Name;
        return (number,site,days<=0,days,days>0?$"{name} in {days} days":$"{name} now open - {2+days} day(s) left");
    }
    string ActSchool(World w,CharacterId id,Disciple d,Intent cmd)
    {
        if(cmd.Design==null && cmd.Destination>=0 && cmd.Action is Move.EquipSignature or Move.StudyPage or Move.CopyPage) {
            if((uint)cmd.Destination>=Art.All.Length || cmd.Page is <1 or >4) return "Select a manual.";
            d.Page=cmd.Destination;
            if(cmd.Action==Move.EquipSignature)
                return d.CommonPages(d.Page)==0?"Study the manual first.":Art.Handle(w,id,d,Move.Equip);
            return Training(w,id,d,cmd.Action==Move.StudyPage?Move.Lesson:Move.Write,cmd.Page);
        }
        if(cmd.Action==Move.Bout) return cmd.Page is 0 or 1 or 2 or 4 or 5?EncounterAction(w,id,d,cmd.Page,cmd.Speaker,cmd.Seat):"Unknown bout.";
        if(cmd.Action==Move.HallBatch && cmd.Page<0) return OrderScribe(w,id,d,-cmd.Page,cmd.Bench,cmd.Seat);
        if(cmd.Action==Move.HallBatch) return OrderStation(w,id,d,cmd.Page,cmd.Bench,cmd);
        if(cmd.Action==Move.FieldDuty) return cmd.Page==0?FieldDirections(w,id,d):FieldAction(w,id,d,cmd.Page);
        if(cmd.Action==Move.Circuit) return CircuitReport(w,id);
        if(cmd.Action==Move.Depth && cmd.Page==3) return DepthAction(w,id,d,3);
        if(cmd.Action==Move.Encounter && cmd.Page==4) return EncounterAction(w,id,d,4);
        if(cmd.Action==Move.Exercise) return ExerciseOrder(w,id,d,cmd.Page);
        if(InEncounter(id) || lessons.ContainsKey(id)) return "Finish training first.";
        if(cmd.Action==Move.Medicine && cmd.Page==0) return StartGather(w,id,cmd.Field);
        if(cmd.Action==Move.Meditate && onJob.Contains(id)) return ToggleJob(w,id);
        if(cmd.Action==Move.Meditate && practice.ContainsKey(id)) {
            bool report=meditationLog.ContainsKey(id);
            StopPractice(w,id);
            return report?"":"Meditation ended.";
        }
        if(cmd.Action==Move.Meditate && d.DantianDamage==3) return Disciple.ShatteredNotice;
        if(!Quiet(w,id)) return "Stand still outside combat first.";
        switch(cmd.Action) {
            case Move.Govern: return Govern(w,id,d,cmd);
            case Move.Medicine:
                if(cmd.Page is >=1 and <=5 && ChapterRoom(w,id,d)!=null)
                    return "Select the hall workstation to order a batch.";
                return EconomyAction(w,id,d,cmd.Page);
            case Move.Living: return LivingAction(w,id,d,cmd.Page);
            case Move.Depth: return DepthAction(w,id,d,cmd.Page,cmd.Bench);
            case Move.Heritage: return HeritageAction(w,id,d,cmd.Page);
            case Move.Frontier: return FrontierAction(w,id,d,cmd.Page);
            case Move.Afterfall: return AfterfallAction(w,id,d,cmd.Page);
            case Move.Speak: return Speak(w,id,d,cmd);
            case Move.Jianghu: return JianghuAction(w,id,d,cmd.Page,cmd.Seat);
            case Move.Encounter: return EncounterAction(w,id,d,cmd.Page,seat:cmd.Seat);
            case Move.WithdrawExam: d.ClearExam(); return "Entrance exam withdrawn.";
            case Move.Meditate:
                if(!d.NeedsPractice && !CanPurify(w,id,d))
                    return d.Purity<100?"Full reserves. "+RetreatHint(w,id,d):"Qi and purity are full.";
                if(id==Owner || gathering.ContainsKey(id) || !WorkOrder.Begin(w,id,MeditationJob.Type))
                    return "Finish the current task before meditating.";
                practice[id]=w.GameHours;
                return "Meditating. Qi builds continuously.";
            case Move.ForgetArt: case Move.ForgetSignature: return Forget(w,id,d,cmd);
            case Move.ClaimPages: case Move.CopyPage: case Move.StudyPage: return ManualAction(w,id,d,cmd);
            case Move.TeachSignature: case Move.EquipSignature: return SchoolArt(w,id,d,cmd);
            case Move.SetColours: return ChooseColours(w,d,cmd);
            case Move.WearRobes: return DressMember(w,id,d,true);
            case Move.Seek: return Seek(w,id,d,seat:cmd.Seat);
            case Move.SectMaster: return Seek(w,id,d,true,seat:cmd.Seat);
            case Move.Visit: return Visit(w,id,cmd.Page);
            case Move.Directory: return DirectoryEntry(w,id,d);
            case Move.Commission: return Commission(w,id,d);
            case Move.Headquarters: case Move.Appoint: case Move.Heir: case Move.Retire: return OfficeAction(w,id,d,cmd.Action,cmd.ExamId);
            case Move.Mission: return Report(w,id,d);
            case Move.Collect: return Issue(w,id,d);
            case Move.Replace: return Issue(w,id,d,true);
            case Move.HallJob: return HallJob(w,id,d);
            case Move.Locate: return HallGuide(w,id,d);
            case Move.Task: return Assignment(w,id,d);
            case Move.ReleaseMaster:
                d.Teacher=0; d.Master="";d.MasterGoal=0; d.PersonalTask=false;
                return "Left your master. Earned pages and sect rank retained.";
            case Move.Library:
                if(School(w,d) is not {} sect || Places(w) is not {} p) return "Join a sect with a chapter library first.";
                if(d.Standing<1) return "Join the sect before buying manuals.";
                if(d.Censured(w)) return "Library access is suspended until your suspension ends.";
                int librarian=p.Relations.IndexOf(sect.Id);
                if(!Member(w,id,librarian)) return $"Check your standing with {sect.Name}.";
                int slot=cmd.Destination;
                if((uint)slot>=Art.All.Length || cmd.Design!=null || cmd.Page>d.Entitled || cmd.Page is <1 or >4)
                    return "Select a current edition in the Sect Library.";
                if(d.CommonPages(slot)>=cmd.Page) return "Already learned. No merit spent.";
                if(Manuals.Highest(w.Characters.Cold(id.Slot)?.Inventory,slot)>=cmd.Page) return "Already in your pack. No merit spent.";
                int cost=Manuals.Price(slot,cmd.Page,d.CommonPages(slot));
                if(cmd.MeritQuote!=cost) return "The price changed. Check the library again.";
                if(d.Deeds<cost) return $"This edition costs {cost} merit. You have {d.Deeds}.";
                if(ChapterRoom(w,id,d)==null && !NearOfficer(w,id,librarian,out _))
                    return $"Enter the {sect.Name} Hall or approach a visible sect officer.";
                return Library(w,id,d,slot,cmd.Page)?$"Issued {Art.All[slot].Name} page {cmd.Page} for {cost} merit. {d.Deeds} left.":"Make space for a manual.";
            case Move.Enter: case Move.Answer: return "Walk to the tournament grounds and press Ctrl+T.";
            default: return Society(w,id,d,cmd);
        }
    }
    internal static bool Library(World w,CharacterId id,Disciple d,int slot,int page) {
        if((uint)slot>=Art.All.Length || page is <1 or >4 || page>d.Entitled ||
           Art.All[slot].GradeIndex>=5 || d.Standing<1 || d.Censured(w)) return false;
        int cost=Manuals.Price(slot,page,d.CommonPages(slot));
        if(cost<=0 || d.Deeds<cost ||
           w.Characters.Cold(id.Slot)?.Inventory is not {} bag || d.CommonPages(slot)>=page ||
           Manuals.Highest(bag,slot)>=page || Places(w)?.Items.Create(Manuals.Record(slot,page)) is not {} scroll ||
           !bag.Add(scroll)) return false;
        d.SpendMerit(cost);
        return true;
    }
    void SchoolTick(World w)
    {
        // Materialize shared stations on the simulation thread, before snapshots.
        foreach(var seat in w.Players.Seats)
            if(!seat.Away && seat.Selection.Count>0 && seat.Selection[0] is var selected &&
                NetworkCommands.Controls(w,seat.Id,selected) && Trained(w,selected) is {} member)
                EnsureHallMachines(w,selected,member);
        TrainingTick(w);
        LessonsTick(w);
        if(w.Tick%30==0) {
            var meet=Meet(w);
            if(meet.site>=0 && meet.days<=2) {
                int notice=meet.number*2+(meet.open?1:0);
                if(announced!=notice) { announced=notice; w.Announce("Martial tournament: "+meet.text); }
            }
        }
        if(practice.Count==0) return;
        foreach(var (id,since) in practice.ToArray()) {
            if(!Player(w,id) || !Quiet(w,id) || id==Owner ||
               (!onJob.Contains(id) && !WorkOrder.Active(w,id,MeditationJob.Type))) { StopPractice(w,id); continue; }
            if(w.GameHours<=since) continue;
            var d=students[w.Characters.Cold(id.Slot)!.LastingId.Value];
            practice[id]=w.GameHours;
            var body=w.Characters.Cold(id.Slot)!.Medical;
            if(!meditationLog.ContainsKey(id)) meditationLog[id]=new(w,id,d);
            Cultivate(w,id,d,w.GameHours-since,Guided(w,id,d),body is {Hunger:<1.5f} or {Bleeding:>0});
            if(d.NeedsPractice || CanPurify(w,id,d)) {
                if(d.Injury>0) ShowWork(w,id,"Recovering",d.BreathProgress);
                else HideWork(w,id);
            }
            else {
                StopPractice(w,id);
                Note(id,$"Meditation complete. Qi is full. Purity {d.Purity}%.");
            }
        }
    }
    public object? Publish(World w) => Multiplayer.On(w) ? null : JournalFor(w,reader.IsNone && w.Player.Selection.Count==1?w.Player.Selection[0]:reader);
    bool AtLibrary(World w,CharacterId id,Disciple d) {
        if(d.Standing<1 || d.HomeSchool || d.Censured(w) || Places(w) is not {} map) return false;
        if(ChapterRoom(w,id,d)!=null) return true;
        int faction=map.Relations.IndexOf(d.SectId);
        if(!Member(w,id,faction)) return false;
        var at=At(w,id);
        var close=new List<int>();
        w.Grid.Query(at.X,at.Z,100,ref close,static (int i,ref List<int> list)=>list.Add(i));
        return NearOfficer(w,id,faction,out _,close);
    }
    internal JournalView? JournalFor(World w,CharacterId reader,int seatId=0)
    {
        string feedback=notes.GetValueOrDefault(reader,"");
        if(reader.IsNone || !Player(w,reader) || !students.TryGetValue(w.Characters.Cold(reader.Slot)!.LastingId.Value,out var d)) return null;
        bool artificial=w.Characters.Cold(reader.Slot)?.Race?.IsRobot==true;
        var art=Art.All[d.Page];
        string preview=art.Details(d.Level(d.Page),w.Characters.Cold(reader.Slot)?.Stats);
        var cost=(d.Learned&(1<<d.Page))==0 ? art.Cost : "Learned";
        return new JournalView(reader,d.Status,(d.Captain(w)?"Watch Captain / ":"")+(d.NpcOffice>0 || d.Appointment!=""?d.Office:d.Title)+(d.Standing==3 && !d.HomeSchool?" / "+d.Branch:"")+(d.Standing>0?"  /  "+d.Sect+"  /  "+d.MeritSummary:""),d.Job,
            d.Teacher==0?"No master":d.Master+"  /  "+(TeacherObstacle(w,reader,d,personal:true)??"Ready to instruct"),
            art.Effect,cost,Art.Equipped(d),feedback,practice.ContainsKey(reader),
            d.Realm,d.RequirementsWith(MasterRelief(w,reader,d)),d.Profile,d.Diagnosed?(artificial?"Frame / ":"")+d.Constitution+" / affinity: "+Art.All[d.Favoured].Name:artificial?"Unknown frame": "Unknown constitution",
            d.Channel,$"Purity {d.Purity}%    Injury {d.Injury}    Qi policy: {d.Flow}",
            d.Mastery(d.Page),(float)(d.VisibleQi/Math.Max(1,d.Capacity)),Art.All.Select((a,i)=>a.Name+"   /   "+a.Grade+"   /   "+
            ((d.Learned&(1<<i))==0?"Unknown":d.Mastery(i))+(d.HasArt(i)?"    *":"")).ToArray(),
            Techniques.Names[d.Page]+" / "+Techniques.Hints[d.Page],
            $"Realm +{Realm.Points(d)} to combat stats    /    Last move: "+(d.LastMove==""?"-":d.LastMove),
            preview,RoomStatus(w,reader),w.Characters.NameOf(reader),d.Page,d.VisibleQi,d.Capacity,d.CombatProgress,d.Required,d.Opened,
            w.Characters.Cold(reader.Slot)!.Jobs.Any(j=>j.Type==MeditationJob.Type),d.Flow,d.Need,Markers(w),d.MusterText(w)+"\n"+(d.Goal==0 && d.NextDuty>w.GameHours?$"Next commission in {Math.Ceiling(d.NextDuty-w.GameHours)} hours":d.Service),
            OfficeText(w,d),d.HomeSchool,d.Standing,d.Standing==3 && !d.HomeSchool?CareerStatus(w,d):Promotion(w,d),Places(w) is {} p && Campaign(p),Palette(d),d.Lineage??d.Signature,d.Drills,d.Pages,Books(w,reader,d),d.Knowledge,d.Rank,d.Equipped==Design.Slot,
            d.HomeSchool?d.Lineage?.Name??"":School(w,d) is {} s?s.Signature.Name:"",
            d.Injury,d.Purity,Math.Min(100-d.Purity,d.Trait(4)),d.ExamStatus,EconomyView(w,reader,d),JianghuView(w,reader,d),EncounterView(w,reader,d),LegendView(w,d),LivingView(w,reader,d),DepthView(w,reader,d),HeritageView(w,reader,d),SurveyYard(w,reader,d),TowerCuts(w,reader,d),d.SoundChannels,d.DantianDamage,FrontierView(w,reader,d),AfterfallView(w,reader,d),d.Teacher==0?CharacterId.None:w.LastingIds.Find(new LastingId(d.Teacher)),AudienceView(w,reader,d,seatId),d.PracticeTip,MealStatus(w,reader,d),d.LastDiscipline,
            d.Field.Kind==0?"No field assignment. Ask your registrar for work.":FieldDirections(w,reader,d)+" / "+d.Field.Merit+" merit",
            Enumerable.Range(0,20).Select(d.ChannelLevel).ToArray(),d.Rank+1,d.Refinements){OrderOfOpening=Enumerable.Range(0,20).Select(d.ChannelAt).ToArray(),Artificial=artificial,Patches=NearbyHerbs(w,reader),LibraryOpen=AtLibrary(w,reader,d),LibrarySect=d.SectId,Merit=d.Deeds,Edition=d.Entitled,Suspended=d.Censured(w),
                NextStep=d.Injury>0 && artificial && d.DantianDamage<3?"Meditate or repair|Robotics 25+":d.NextStep, HeldSkill=d.HeldSkill, Plans=d.ArtPlans(), Desk=DeskFor(w,reader,d), Retreat=RetreatHint(w,reader,d), Health=d.ClinicalStatus(w.GameHours),
                NatureEffect=d.Diagnosed?d.NatureEffect:artificial?"Examine the frame to identify its construction.":"Examine to identify your constitution.",
                Exercise=instruction.TryGetValue(reader,out var session)?session.Exercise:0,
                AtTrainingHall=d.Standing>0 && w.Sight.BuildingOf(reader.Slot) is {Length:>0} room &&
                    (d.HomeSchool ? Places(w)!=null && LocalHall(w,reader,d,Places(w)!)?.Building==room :
                        Entry(w,reader,room,HallOwner(w,room))),
                FieldMission=d.Field.Kind!=0,
                FieldTarget=d.Field.Kind==0?-1:d.Field is {Kind:FieldDuty.Escort,Delivered:false}?d.Field.City:
                    d.HomeSchool?-1:Array.FindIndex(Order.All,o=>o.Id==d.SectId)};
    }
}






