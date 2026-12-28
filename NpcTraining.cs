using System;
using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Ai;
using Meitou.Data.Gameplay.Ai;

namespace FourGates;

sealed partial class Disciple
{
    public bool Npc;
    // Reuse the retired field within its old range. Legacy max-Insight characters
    // already at the ceiling keep their history without a new background.
    internal const int BackgroundMarker=900;
    internal bool BackgroundSet;
    internal int BackgroundSlot=>BackgroundSet?BackgroundMarker:0;
    public int NpcOffice,Study=-1;
    public int NpcGrade=>!Npc?0:NpcOffice==7?5:NpcOffice!=0?NpcOffice:Standing;
    // Only elapsed time in the live roster enters this clock. Joined and NextDuty use its epoch.
    public double ServiceHours,QuietHours;
    public void WriteNpc(BinaryWriter b) {
        b.Write(Npc); b.Write(NpcOffice); b.Write(ServiceHours); b.Write(QuietHours); b.Write(Study);
    }
    public void ReadNpc(BinaryReader b) {
        Npc=b.ReadBoolean(); NpcOffice=b.ReadInt32(); ServiceHours=b.ReadDouble(); QuietHours=b.ReadDouble(); Study=b.ReadInt32();
        if(!double.IsFinite(ServiceHours) || ServiceHours<0 || !double.IsFinite(QuietHours) ||
           QuietHours<0 || QuietHours>=.5 || Study< -1 || Study>Art.All.Length+4 ||
           NpcOffice is not (0 or 4 or 5 or 6 or 7) || NpcOffice==6 && HomeSchool || (NpcOffice!=0 && (Standing!=3 || (!Npc && (HomeSchool || !Order.All.Any(s=>s.Id==SectId))))) ||
           (Npc && Standing==4)) throw new InvalidDataException("Invalid NPC training");
    }
    public void HashNpc(ref StateHasher h) {
        h.Add(BranchSeat); h.Add(Acting); h.Add(Captive); HashMuster(ref h); h.Add(Npc); h.Add(NpcOffice); h.Add(ServiceHours); h.Add(QuietHours); h.Add(Study);
    }
}

sealed partial class Path : ICharacterRemovedObserver,IChooserOwner,IModGoal,IGoalDesireFilter
{
    internal const TaskType DrillRow=(TaskType)7425, PetitionRow=(TaskType)7428, SupplyRow=(TaskType)7429;
    internal const string PracticeId="fourgates-meditate-goal";
    // Only the registered mod factory has claimed the goal type. Isolated rules
    // tests construct Path without an AI host or content registry.
    internal bool ChooserEnabled {get;init;}
    // Emergency goals, orders and jobs keep their native scores.
    float IGoalDesireFilter.Desire(World world,in GoalDesireAsk ask) {
        if(ask.Kind is not (GoalDesireKind.Goal or GoalDesireKind.HeldScore))return ask.Desire;
        if(Post(ask.Type) && residents.TryGetValue(ask.Character,out var r) &&
           r.PauseMode==0 && !r.Cover.IsNone && world.GameHours<r.BreakUntil)return 0;
        return GroundsPriority(world,ask);
    }
    internal const TaskType YardRow=(TaskType)7430;
    // The chooser runs in parallel. Read only settled squad order and the world clock.
    internal static bool WatchShift(int ordinal,int count,double time) {
        double hour=time%24;
        if(count<2) return hour>=7 && hour<19;
        // Nobody has to leave a bed to relieve a night watch. Rotate at noon,
        // when the day watch is up and the night watch has already stood down.
        int shift=(ordinal+(int)Math.Floor((time+12)/24))%count;
        if(shift==0)return hour>=18 || hour<8;
        if(count==2)return hour>=6 && hour<20;
        if(shift==1)return hour>=6 && hour<15;
        if(shift==2)return hour>=12 && hour<20;
        return hour>=9 && hour<17;
    }
    static float GroundsPriority(World w,in GoalDesireAsk ask) {
        var row=ask.Type;
        bool guard=Post(row),sleep=row is TaskType.GoHomeAndGoToBed or TaskType.GoHomeAndGoToBedSecure;
        bool free=Leisure(row) || row is MeditationJob.Type or DrillRow or WorkOrder.Study or SupplyRow;
        if(!guard && !sleep && !free && row!=TaskType.AutoLabouringMinesPretend)return ask.Desire;
        var id=ask.Character;
        if(w.Characters.Cold(id.Slot) is not {IsPlayer:false,Departed:false,RecordId:{} key} c ||
           !key.StartsWith("murim-",StringComparison.Ordinal) || c.InCombat || c.Fleeing || c.IsImprisoned ||
           c.Medical is {Prone:true} or {Incapacitated:true} or {Bleeding:>0} || !c.Carrying.IsNone)return ask.Desire;
        double hour=w.GameHours%24;
        if(key.EndsWith("-compound-sentry",StringComparison.Ordinal) && w.Squads.Find(c.SquadId) is {} squad) {
            int ordinal=-1,count=0;
            foreach(var member in squad.Members) {
                if(!w.Characters.IsAlive(member) || w.Characters.Previous[member.Slot].Dormant ||
                   w.Characters.Cold(member.Slot) is not {IsPlayer:false,Departed:false,IsImprisoned:false} other ||
                   other.RecordId!=key || other.Medical is {Dead:true} or {Prone:true} or {Incapacitated:true} or {Bleeding:>0})continue;
                if(member==id)ordinal=count;
                count++;
            }
            if(ordinal<0)return ask.Desire;
            if(WatchShift(ordinal,count,w.GameHours)) {
                if(guard)return ask.Desire*6;
                if(free || sleep)return 0;
            } else if(guard)return ask.Desire*.05f;
        }
        // Keep the native bed finder and its danger, visitor and robot checks.
        // A voluntary drill must not outscore a healthy resident's night routine.
        if((hour>=22 || hour<6) && c.Race?.IsRobot!=true &&
           (key.EndsWith("-junior",StringComparison.Ordinal) || key.EndsWith("-junior-peer",StringComparison.Ordinal) ||
            key.EndsWith("-core-student",StringComparison.Ordinal))) {
            if(sleep)return ask.Desire*2;
            if(row is MeditationJob.Type or DrillRow or WorkOrder.Study or SupplyRow)return 0;
        }
        if((key.EndsWith("-artisan",StringComparison.Ordinal) || key.EndsWith("-healer",StringComparison.Ordinal) ||
            key.EndsWith("-cook",StringComparison.Ordinal)) && hour>=8 && hour<17) {
            if(row==TaskType.AutoLabouringMinesPretend)return ask.Desire*3;
            if(row is MeditationJob.Type or DrillRow or WorkOrder.Study)return 0;
        }
        return ask.Desire;
    }
    public void Register(ChooserRegistry chooser) {
        chooser.DesireFilter(this);
        if(!ChooserEnabled) return;
        chooser.Goal(MeditationJob.Type,this);
        chooser.Goal(WorkOrder.Study,this);
        chooser.Goal(DrillRow,this);
        chooser.Goal(PetitionRow,this);
        chooser.Goal(SupplyRow,this);
        chooser.Goal(YardRow,this);
    }
    static bool WantsPractice(Resident r)=>r.D.Npc && (r.D.NeedsPractice || r.Purify) && (r.D.Study<0 || r.D.Injury>0);
    static TaskType Plan(Resident r)=>r.D.Injury>0 && WantsPractice(r)?MeditationJob.Type:
        r.Examiner!=null?PetitionRow:r.Supply?SupplyRow:r.D.Study>=0?WorkOrder.Study:r.Drill!=0?DrillRow:WantsPractice(r)?MeditationJob.Type:TaskType.None;
    internal static bool Leisure(TaskType row)=>row is TaskType.StayInHome or TaskType.Wanderer or TaskType.WanderTown
        or TaskType.GoToTheBarAndDrink or TaskType.RelaxInTownPackage or TaskType.SitAround;
    internal static bool StudentBreak(Disciple d,TaskType row)=>d.NpcGrade>=1 && Leisure(row);
    // A hall resident with StayInHome spends most of the day walking between
    // seats. Waiting for an idle *row* before offering meditation starves it.
    // Both volunteers need a chooser goal. Otherwise the target can start a patrol
    // immediately after leaving a seat, before either fighter can score.
    bool Volunteer(CharacterId id)=>PairOf(id) is {Kind:2} bout &&
        residents.TryGetValue(bout.A,out var lead) && lead.WatchCover.IsNone && residents.ContainsKey(bout.B);
    public float Desire(in ModGoalAsk ask) {
        if(ask.Type==YardRow)return 0; // Retired walk-only goal retained for existing saves.
        if(Volunteer(ask.Id))return ask.Type==DrillRow && !ask.InCombat &&
            (ask.Running || RestRow(ask.RunningRow)) ? 1 : 0;
        if(ask.IsAnimal || ask.InCombat || !ask.Carrying.IsNone ||
           !residents.TryGetValue(ask.Id,out var r) || Plan(r)!=ask.Type) return 0;
        if(r.PauseMode!=0) return 0;
        if(!r.Cover.IsNone && (ask.Running || Post(ask.RunningRow) || ask.RunningRow is TaskType.None or TaskType.Idle)) return 1;
        if(!ask.Running && r.Reserved) return 0;
        if(ask.Type!=PetitionRow && ask.Type!=SupplyRow && !r.D.HasTime && r.Drill!=9)return 0;
        bool pupil=StudentBreak(r.D,ask.RunningRow);
        bool idle=(CharacterTask)ask.Self.Task==CharacterTask.Idle &&
           ask.RunningRow is TaskType.None or TaskType.Idle or MeditationJob.Type or WorkOrder.Study or DrillRow or PetitionRow or SupplyRow;
        if(!ask.Running && !idle && !pupil &&
           !(ask.Type==PetitionRow && Leisure(ask.RunningRow) && ask.RunningRow!=TaskType.StayInHome)) return 0;
        // Only compete with an existing leisure goal or an empty slot. More
        // ambitious students choose practice over another idle activity more often.
        return ask.Type==PetitionRow ? 1 : ask.Type==SupplyRow ? .7f : .25f*r.D.Ambition;
    }
    bool AvailableForPractice(World w,CharacterId id,CharacterCold c,bool settling=false,bool watchBout=false) => !w.Characters.Previous[id.Slot].Dormant &&
        c.CarriedBy.IsNone && c.Carrying.IsNone && !c.IsImprisoned && !c.Departed && c.SlaveState!=1 &&
        !c.InCombat && !c.Fleeing && c.Ai?.Behaviour!=AiBehaviour.Sleep &&
        c.Medical is not ({Dead:true} or {Prone:true} or {Incapacitated:true} or {Hunger:<1.5f} or {Bleeding:>0}) &&
        !gathering.ContainsKey(id) && !replies.ContainsKey(id) && (watchBout || !InEncounter(id)) &&
        c.OperateSite==null && !Player(w,id) && (settling || Quiet(w,id));
    static bool AssignedWork(CharacterCold c)=>c.Ai?.WorkActive==true &&
        !(c.Ai.PretendAt!=null && c.Ai.Behaviour is AiBehaviour.Sit or AiBehaviour.Relax);
    public bool Start(World w,in ModGoalStart ask) {
        if(ask.Type==YardRow)return false;
        if(ask.Type==DrillRow && Volunteer(ask.Id) && residents.TryGetValue(ask.Id,out var guest) &&
           w.Characters.Cold(ask.Slot) is {} actor && OffDuty(actor) && Fit(w,ask.Id)) {
            TaskStart.Start(w,ask.Slot,new TaskRequest(CharacterTask.Idle,DrillRow,TaskSource.Goal));
            if(actor.Running is not {Row:DrillRow,Source:TaskSource.Goal})return false;
            guest.Active=DrillRow; guest.Drill=9; guest.Last=w.GameHours;
            return true;
        }
        if(!residents.TryGetValue(ask.Id,out var r) || Plan(r)!=ask.Type ||
           w.Characters.Cold(ask.Slot) is not {} c || c.LastingId!=r.Key) return false;
        if(ask.Type==PetitionRow) {
            if(r.Examiner is not {} h || Places(w) is not {} data || !Candidate(w,data,ask.Id,r,h)) return false;
            if(!AtExam(w,ask.Id,h)) {
                if(TaskStart.Walk(w,ask.Slot,h.Place,SpeedMode.Run,PetitionRow,TaskSource.Goal)!=StartResult.Started) return false;
            } else TaskStart.Start(w,ask.Slot,new TaskRequest(CharacterTask.Idle,ask.Type,TaskSource.Goal));
        } else {
            bool relieved=!r.Cover.IsNone;
            if(relieved && (!Covered(w,ask.Id,c,r) || c.Running is {} watch && !Post(watch.Row) && watch.Row is not (TaskType.Idle or TaskType.None)))return false;
            if(!relieved && !OffDuty(c) || ask.Type!=SupplyRow && !r.D.HasTime)return false;
            bool walking=!Quiet(w,ask.Id);
            if(c.Running is {Source:not TaskSource.Goal} || c.Running is {} existing && Leisure(existing.Row) &&
               AssignedWork(c)) return false;
            if(walking && (r.D.NpcGrade is not (>=1 and <=3) ||
               c.Running is {} travel && !Leisure(travel.Row))) return false;
            if(!AvailableForPractice(w,ask.Id,c,walking)) return false;
            r.SettleUntil=walking?w.Tick+(long)Math.Ceiling(2/w.TickSeconds):0;
            if(ask.Type==SupplyRow) {
                if(!BeginSupply(w,ask.Id,c,r)) { r.Supply=false; return false; }
            } else if(BeginFacility(w,ask.Id,c,r,ask.Type)) {
                // The same goal owns the approach and the subsequent lesson.
            } else if(ask.Type==DrillRow && r.Drill is 7 or 8 or 13) {
                if(!w.Characters.IsAlive(r.Partner) || TaskStart.Walk(w,ask.Slot,At(w,r.Partner),SpeedMode.Run,DrillRow,TaskSource.Goal)!=StartResult.Started) {
                    r.Drill=0; return false;
                }
                r.NextReview=r.D.ServiceHours+1;
            } else if(ask.Type==MeditationJob.Type) {
                if(relieved) TaskStart.Start(w,ask.Slot,new TaskRequest(CharacterTask.Idle,ask.Type,TaskSource.Goal));
                else BeginCushion(w,ask.Id,TaskSource.Goal);
            } else TaskStart.Start(w,ask.Slot,new TaskRequest(CharacterTask.Idle,ask.Type,TaskSource.Goal));
        }
        if(c.Running is not {Source:TaskSource.Goal} run || run.Row!=ask.Type) {
            r.Destination=null;
            if(ask.Type==SupplyRow) LeaveBench(w,ask.Id,r);
            return false;
        }
        if(!r.Cover.IsNone) { r.LastWatch=(long)(w.GameHours/6); r.BreakUntil=w.GameHours+.501; }
        r.Active=ask.Type;
        r.Work=0;
        r.D.QuietHours=0;
        r.Last=w.GameHours;
        return true;
    }
    public void End(World w,int slot,CharacterId id,TaskType type,ModGoalEnd why) {
        if(type==YardRow)return;
        sitting.Remove(id);
        if(residents.TryGetValue(id,out var r) && r.Active==type) {
            if(type==DrillRow && r.Drill is 1 or 2 or 3 or >=10 and <=12 && w.Characters.Cold(slot) is {} practitioner) PracticeDraw(practitioner,false);
            r.Destination=null;
            if(type==SupplyRow) LeaveBench(w,id,r);
            if(type==WorkOrder.Study) r.ClearStudy();
            if(type==DrillRow && r.Drill>=4) { r.Drill=0; r.Partner=CharacterId.None; }
            if(type!=MeditationJob.Type) HideWork(w,id); else r.D.LeaveSeat();
            r.Cover=CharacterId.None;
            r.Active=TaskType.None; r.Work=0; r.D.QuietHours=0;
        }
    }
    sealed class Resident(Disciple student,double now,int faction,LastingId key) {
        public FacilityVisit? Destination;
        public double RetryVisit;
        public readonly LastingId Key=key;
        public readonly Disciple D=student;
        public double Last=now,Work,DummyHours,NextRoutine,ShiftUntil;
        public CharacterId Visiting=CharacterId.None;
        public bool Reserved,Purify;
        public CharacterId Cover=CharacterId.None, WatchCover=CharacterId.None;
        public double BreakUntil;
        public long LastWatch=-1;
        public double PostHours,PauseTime;
        public TaskType StationRow;
        public int PauseMode; // 1 breathing, 2 footwork, 3 conditioning, 4 supervised forms, 5 reading
        public long LastBriefing=-1;
        public Design? WatchBook;
        public int WatchPage;
        public double ReadHours;
        public long SettleUntil;
        public bool OnShift=>ShiftUntil>D.ServiceHours;
        public int Drill;
        // The saved Study code only encodes a page. Bind it to the actual
        // design for this session so equal-numbered pages cannot be swapped.
        public Design? Manuscript;
        public int CommonEdition;
        public void ClearStudy() { CommonEdition=0; Manuscript=null; D.Study=-1; }
        public double NextReview,NextReviewForms;
        public CharacterId Partner=CharacterId.None;
        public Host? Examiner;
        public bool Supply; public BenchVisit? Bench;
        public TaskType Active;
        public int Faction=faction;
    }
    readonly Dictionary<CharacterId,Resident> residents=new();
    readonly HashSet<CharacterId> sitting=new();
    readonly SortedSet<string> vacancies=new(StringComparer.Ordinal);
    readonly List<int> nearby=new();
    void HashNpcs(ref StateHasher h) {
        foreach(var (id,r) in residents) { h.Add(id); h.Add(r.Last); h.Add(r.Faction); h.Add(r.Work); h.Add(r.DummyHours); h.Add(r.Drill); h.Add((int)r.Active);
            Folios.Hash(ref h,r.Manuscript);
            Folios.Hash(ref h,r.WatchBook); h.Add(r.WatchPage); h.Add(r.ReadHours); h.Add(r.LastBriefing);
            h.Add(r.RetryVisit); h.Add(r.Destination!=null);
            if(r.Destination is {} v) { h.Add(v.Until); foreach(char ch in v.Site)h.Add((int)ch); }
            h.Add(r.PostHours); h.Add(r.PauseTime); h.Add((int)r.StationRow); h.Add(r.PauseMode); h.Add(r.NextReviewForms); h.Add(r.Cover); h.Add(r.WatchCover); h.Add(r.LastWatch); h.Add(r.BreakUntil); h.Add(r.Partner); h.Add(r.NextReview); h.Add(r.Reserved); h.Add(r.SettleUntil); h.Add(r.NextRoutine); h.Add(r.ShiftUntil); h.Add(r.Visiting); h.Add(r.Supply); h.Add(r.Bench?.Site.Length??0); if(r.Bench is {} b) foreach(char ch in b.Site) h.Add((int)ch); h.Add(r.Examiner?.Key??0);
            if(r.Examiner is {} host) { h.Add(host.Faction); h.Add(host.Place.X); h.Add(host.Place.Y); h.Add(host.Place.Z); }
        }
        foreach(var (id,l) in instruction) {
            h.Add(id); h.Add(l.Teacher); h.Add(l.Exam); h.Add(l.Personal); h.Add(l.Start);
            h.Add(l.Forms); h.Add(l.Exercise); h.Add((int)l.Style); h.Add(l.Paid);
            h.Add(l.Sect.Length); foreach(var ch in l.Sect) h.Add((int)ch);
        }
        foreach(var s in vacancies) { h.Add(s.Length); foreach(char ch in s) h.Add((int)ch); }
    }
    void ResetNpcs(BinaryReader b,int version) {
        int count=version>=7?b.ReadInt32():0;
        if(count<0 || count>Order.All.Length) throw new InvalidDataException();
        vacancies.Clear();
        for(int i=0;i<count;i++) {
            string s=b.ReadString();
            if(!Order.All.Any(o=>o.Id==s) || !vacancies.Add(s)) throw new InvalidDataException();
        }
        residents.Clear(); sitting.Clear(); instruction.Clear();
    }
    public void Removed(World w,in CharacterRemoved notice) {
        var id=notice.Character;
        residents.Remove(id); sitting.Remove(id); ownBars.Remove(id); instruction.Remove(id);
        // A hit can precede removal in the same tick, before Attach.
        if(pending.Remove(id,out var d) && w.Characters.Cold(id.Slot) is {} c && !c.LastingId.IsNone)
            students.TryAdd(c.LastingId.Value,d);
    }
    internal static int PriorStanding(ulong nature)=>(Rng.Mix(nature^0x73656174UL)%100) switch {
        <58=>1,<88=>2,_=>3
    };
    void Enroll(World w,CharacterCold c,Disciple d,bool initial=false) {
        if(c.IsPlayer && d.HomeSchool) return;
        var data=Places(w);
        var sect=data!=null && (uint)c.Faction<data.Factions.Count && c.Faction!=data.PlayerFaction ?
            Order.Find(data.Db,data.Factions[c.Faction].Id):null;
        if(d.SectId!="" && d.SectId!=sect?.Id) { if(d.NpcOffice==6)vacancies.Add(d.SectId); Resign(d); d.NpcOffice=0; }
        if(sect==null || (d.Expulsions&Disciple.SchoolBit(sect.Id))!=0 || !d.Welcome(sect.Id) || d.Standing!=0 || c.SlaveState==1 || c.IsImprisoned) return;
        int grade=SectDress.Grade(sect,c);
        if(grade==0)return;
        if(!initial) grade=1;
        else if(grade==1 && c.RecordId.Length>0 && c.RecordId!=sect.Junior) {
            // One prior service history at first enrolment, independent of combat skill.
            // Existing disciples always keep their saved standing on subsequent loads.
            grade=PriorStanding(d.Nature);
        }
        if(d.Rank==0 && grade!=6 && c.RecordId!=sect.Registrar && LocalLord(sect,c.RecordId)<0) return;
        d.SectId=sect.Id; d.Sect=sect.Name; d.Standing=Math.Min(3,grade);
        d.NpcOffice=grade>3?grade:0;
        WelcomeOfficer(w,c,d,sect);
        d.Joined=d.ServiceHours;
        d.BeginLineage(sect.Signature);
        if(!IssuePages(w,c.Inventory,d) && initial && c.Inventory is {} pack &&
           Meitou.Simulation.Items.InventoryCommands.Arrange(pack))
            IssuePages(w,pack,d);
        SelectLineage(c,d);
    }
    static bool SelectLineage(CharacterCold c,Disciple d) {
        bool changed=d.FillArts();
        if(d.Lineage is not {} spec || d.Progress(spec).pages==0 || c.Fighter==null) return changed;
        if((spec.Focus is <5 or 6 or >12 || spec.Target==c.Fighter.WeaponSkill) &&
            (d.Equipped!=Design.Slot || d.Signature!=spec)){
            if(d.HasArt(Design.Slot,spec)) d.ToggleArt(Design.Slot,spec);
            return d.ToggleArt(Design.Slot,spec) || changed;
        }
        return changed;
    }
    static void Recruit(World w,Disciple d) {
        if(!d.Npc) return;
        d.Joined+=w.GameHours-d.ServiceHours;
        d.NextDrill=w.GameHours+Math.Max(0,d.NextDrill-d.ServiceHours);
        if(d.ApplicantSect!="") d.ClearExam();
        d.NextDuty=w.GameHours+Math.Max(0,d.NextDuty-d.ServiceHours);
        d.Npc=false; if(d.HomeSchool)d.NpcOffice=0; d.Study=-1; d.QuietHours=0;
    }
    // Career history belongs to the original resident record, never to an
    // office gained through play. Raw skills exclude gear, wounds and realm buffs.
    readonly record struct Background(int Rank,int Stage,int Base,int Specialty,int Channels,int Mastery);
    static Background FoundingProfile(Order sect,int grade)=>grade switch {
        1=>new(1,0,20,30,2,0),
        2=>new(1,2,36,44,3,1),
        3=>new(2,2,53,61,5,2),
        4=>new(3,3,66,75,8,2),
        5=>new(4,2,76,84,11,3),
        6=>sect.Code switch {
            "court"=>new(5,1,86,94,13,3),
            "sun"=>new(5,3,90,97,15,4),
            "iron"=>new(6,1,94,99,16,4),
            "scroll"=>new(5,2,85,92,15,4),
            "shadow"=>new(5,2,88,96,14,3),
            "reed"=>new(6,0,91,98,16,4),
            "chain"=>new(6,3,96,100,18,4),
            "wheel"=>new(5,0,85,91,13,3),
            "mist"=>new(5,3,89,97,15,4),
            "eclipse"=>new(5,2,87,95,14,4),
            _=>throw new InvalidOperationException(sect.Code)
        },
        _=>throw new ArgumentOutOfRangeException(nameof(grade))
    };
    internal static bool FoundingTraining(Order sect,CharacterCold c,Disciple d,bool fresh) {
        if(d.BackgroundSet || c.IsPlayer || !d.Npc || d.HomeSchool || d.SectId!=sect.Id ||
           c.Stats is not {} stats || d.DantianDamage!=0 || d.Severed!=0) return false;
        int grade=SectDress.Grade(sect,c);
        if(grade<1 || grade==1 && c.RecordId!=sect.Junior ||
           d.Standing!=Math.Min(3,grade) || d.NpcOffice!=(grade>3?grade:0)) return false;
        var p=FoundingProfile(sect,grade);
        d.BackgroundSet=true;
        void Floor(S skill,int value) { if(stats.Stored(skill)<value) stats[skill]=value; }
        Floor(S.MeleeAttack,p.Base); Floor(S.MeleeDefence,p.Base);
        Floor(S.Strength,p.Base); Floor(S.Dexterity,p.Base); Floor(S.Toughness,p.Base);
        Floor(S.Dodge,p.Base); Floor(S.MartialArts,p.Base);
        var art=sect.Signature;
        Floor(art.Target,p.Specialty);
        if(c.Fighter?.WeaponSkill is S weapon && weapon is S.Katanas or S.Sabres or S.Polearms or S.Hackers or S.HeavyWeapons or S.Blunt)
            Floor(weapon,p.Specialty);
        if(d.Rank<p.Rank || d.Rank==p.Rank && d.Stage<p.Stage) (d.Rank,d.Stage)=(p.Rank,p.Stage);
        d.Opened=Math.Max(d.Opened,p.Channels);
        if(fresh)d.Qi=d.Capacity;
        if(p.Mastery>0 && d.CanLearn(art) && !d.Forgotten.ContainsKey(art)) {
            d.LearnPage(art,d.Entitled);
            var (pages,drills)=d.Progress(art);
            int trained=Math.Max(drills,art.Goal(p.Mastery));
            if(d.Signature==art)d.Drills=trained;
            else d.Archive[art]=(pages,trained);
        }
        return true;
    }
    void Track(World w,CharacterId id,CharacterCold c,Disciple d) {
        if(Player(w,id)) { Recruit(w,d); return; }
        if(c.Animal!=null || c.Fighter?.IsAnimal==true || c.Departed || c.Medical?.Dead==true) return;
        bool first=!d.Npc;
        d.Npc=true;
        Enroll(w,c,d,first);
        if(!first && !d.HomeSchool && d.Standing>0 && School(w,d) is {} existing && d.NpcOffice is not (6 or 7)) {
            int branch=LocalLord(existing,c.RecordId);
            if(branch>=0 && (establishedBranches&(1<<branch))==0) {
                d.Standing=3;d.NpcOffice=5;WelcomeOfficer(w,c,d,existing);
            } else if(existing.Principal(c.RecordId) && !vacancies.Contains(d.SectId) &&
                !students.Values.Any(x=>x.SectId==d.SectId && x.Reigning) && !d.Censured(w)) {
                d.Standing=3;d.NpcOffice=6;
            }
        }
        if(!d.BackgroundSet && d.Standing>0 && School(w,d) is {} founding &&
           FoundingTraining(founding,c,d,first)) book=null;
        // A later promotion, recruitment or repair cannot grant a new past.
        d.BackgroundSet=true;
        ChapterName(w,c,d);
        d.SeedExpert(c);
        SelectLineage(c,d);
        if(c.Stats!=null) d.RestoreTrades(c.Stats);
        if(residents.TryAdd(id,new Resident(d,w.GameHours,c.Faction,c.LastingId){Reserved=ProtectedStaff(c)}) &&
           d.Study>=Art.All.Length) d.Study=-1; // Recheck the bag after streaming or loading a save.
    }
    internal static bool StudyTime(CharacterTask task,AiBehaviour? behaviour) =>
        behaviour!=AiBehaviour.Sleep && (task==CharacterTask.Idle ||
            task==CharacterTask.Rest && behaviour is AiBehaviour.Sit or AiBehaviour.Relax);
    // Stock DutyGoals.StopActOut leaves an Idle task untouched. After the
    // chooser releases training, its stale row can mask the next native post.
    // Only retire our own idle goal, never an order, pursuit or live exercise.
    internal static bool ReleaseIdleTraining(World w,CharacterId id) {
        if(!w.Characters.IsAlive(id) || w.Characters.Previous[id.Slot].Dormant ||
           w.Characters.Cold(id.Slot) is not {IsPlayer:false,InCombat:false,Fleeing:false,
               Running:{Row:DrillRow or MeditationJob.Type or WorkOrder.Study,Source:TaskSource.Goal} idle} ||
           (CharacterTask)w.Characters.Next[id.Slot].Task!=CharacterTask.Idle ||
           ModGoals.Holds(w,id.Slot,idle.Row))return false;
        TaskStart.End(w,id.Slot,TaskEnd.Done);
        return true;
    }
    void NpcTick(World w) {
        foreach(var (id,r) in residents) {
            var d=r.D;
            if(!w.Characters.IsAlive(id) || w.Characters.Cold(id.Slot) is not {} c ||
               c.Departed || c.Medical?.Dead==true || Player(w,id) || c.LastingId!=r.Key) {
                if(Player(w,id) && Trained(w,id)==d) Recruit(w,d);
                if(r.Bench!=null && w.Characters.IsAlive(id)) LeaveBench(w,id,r);
                if(w.Characters.IsAlive(id))StopPause(w,id,r);
                residents.Remove(id); sitting.Remove(id); continue;
            }
            // The practice goal itself replaces the leisure row. It is not a new guard assignment.
            bool ownPractice=r.Active is DrillRow or WorkOrder.Study or MeditationJob.Type &&
                c.Running is {Source:TaskSource.Goal} goal && goal.Row==r.Active;
            r.Reserved=c.Guarding || ProtectedStaff(c) && !ownPractice && !OffDuty(c) || c.Fleeing || AssignedWork(c) || c.Ai?.Behaviour==AiBehaviour.Sleep ||
                c.Running is {Source:not TaskSource.Goal} || c.OperateSite!=null;
            double dt=Math.Max(0,w.GameHours-r.Last);
            r.Last=w.GameHours;
            if(w.Characters.Previous[id.Slot].Dormant) { StopPause(w,id,r); r.PostHours=0; sitting.Remove(id); d.QuietHours=0; continue; }
            if(r.Active==TaskType.None && c.Running is {Row:DrillRow or MeditationJob.Type or WorkOrder.Study} && !InEncounter(id))
                ReleaseIdleTraining(w,id);
            if(r.Faction!=c.Faction) { Enroll(w,c,d); r.Faction=c.Faction; RestoreFighter(w,id,d); }
            if(SelectLineage(c,d)) Art.Apply(w,id,d);
            bool free=!c.IsImprisoned && c.SlaveState!=1 && c.CarriedBy.IsNone && c.Medical?.Incapacitated!=true;
            d.NewDay(w.GameHours);
            if(free) d.ServiceHours+=dt;
            var task=(CharacterTask)w.Characters.Previous[id.Slot].Task;
            bool threatened=Drawn && !Owner.IsNone && w.Characters.IsAlive(Owner) &&
                System.Numerics.Vector3.DistanceSquared(w.Characters.Previous[id.Slot].Position,
                    w.Characters.Previous[Owner.Slot].Position)<26*26 &&
                w.SystemOf<Meitou.Simulation.Combat.CombatSystem>() is {} system &&
                Meitou.Simulation.Bodies.CharacterFacts.HostileToPlayer(system.Relations,w.Player.Faction,c.Faction,c.InCombat);
            if(!r.WatchCover.IsNone) {
                if(InEncounter(id)) { d.UseTime(Math.Min(.05,dt)); continue; }
                r.WatchCover=CharacterId.None;
            }
            if((r.StationRow!=TaskType.None || c.Running is {} station && StationaryDuty(station.Row)) &&
               StationPause(w,id,c,r,task,dt,threatened)) continue;
            // A resident already using its home dummy receives native weapon XP
            // from ProductionSystem. Credit only martial practice here.
            bool held=r.Active!=TaskType.None;
            r.Purify=free && !threatened && !NeedsScore(d) && d.Experience<d.DrillLimit && !d.NeedsPractice && (r.Active==MeditationJob.Type ||
                task==CharacterTask.Rest || (task==CharacterTask.Idle && d.Study<0 && d.Experience<d.Required))
                && CanPurify(w,id,d);
            // Stagger inventory checks across residents once per five game minutes.
            double careSlot=12*w.GameHours+(id.Slot%60)/60.0;
            if(free && !held && !r.Reserved && !threatened && task==CharacterTask.Idle &&
                Math.Floor(careSlot)>Math.Floor(careSlot-12*dt) &&
                !InEncounter(id) && c.ActionWork==null && !gathering.ContainsKey(id))
                SelfCare(w,id,d);
            if(!r.Cover.IsNone && (!Covered(w,id,c,r) || !held && c.Running is {} pendingWatch &&
               (pendingWatch.Source!=TaskSource.Goal || !Post(pendingWatch.Row) && !RestRow(pendingWatch.Row)))) {
                r.Cover=CharacterId.None;
                if(held) FinishTraining(w,id,r);
                else { r.Drill=0; r.Partner=CharacterId.None; }
                continue;
            }
            bool voluntary=r.Active==DrillRow || r.Active==WorkOrder.Study || r.Active==MeditationJob.Type;
            if(voluntary && (r.Reserved || !d.HasTime && r.Drill!=9 || c.ActionWork!=null ||
               c.Running is {} current && current.Row!=r.Active)){
                FinishTraining(w,id,r); sitting.Remove(id); continue;
            }
            if(held && r.Destination is {} visit && ApproachFacility(w,id,c,r,visit,threatened || !free))continue;
            if(held && (r.Active==DrillRow || r.Active==WorkOrder.Study) && r.Drill<10)
                d.UseTime(Math.Min(.5,dt));
            // Retire legacy autonomous errands without consuming carried items or awarding merit.
            if(d.Field.Kind is FieldDuty.Tonic or FieldDuty.Herbs) d.Field.Clear();
            if(r.Active==SupplyRow) {
                if(threatened || !free || !ModGoals.Holds(w,id.Slot,SupplyRow) || c.InCombat || c.Fleeing ||
                   d.Censured(w) || InEncounter(id) || d.Standing==0) FinishTraining(w,id,r);
                else BenchTick(w,id,c,r,dt);
                continue;
            }
            if(!r.OnShift) r.Supply=false;
            if(r.Active==DrillRow && r.Drill==13) {
                ApproachWatch(w,id,r,c); continue;
            }
            if(r.Active==DrillRow && r.Drill==9) {
                if(!InEncounter(id) || !free || threatened || c.InCombat || c.Fleeing ||
                   !ModGoals.Holds(w,id.Slot,DrillRow)) FinishTraining(w,id,r);
                continue;
            }
            if(r.Active==DrillRow && r.Drill is 7 or 8) {
                if(!free || threatened || c.InCombat || c.Fleeing || d.Censured(w) || r.Reserved ||
                   !ModGoals.Holds(w,id.Slot,DrillRow) || !w.Characters.IsAlive(r.Partner) ||
                   d.ServiceHours>=r.NextReview) {
                    r.Drill=0; FinishTraining(w,id,r);
                } else if(r.Drill==8) {
                    if(System.Numerics.Vector3.DistanceSquared(At(w,id),At(w,r.Partner))<=10*10 &&
                       FreePartner(w,id,d,r.Partner)) {
                        r.Drill=5; r.Work=0;
                        r.SettleUntil=w.Tick+(long)Math.Ceiling(2/w.TickSeconds);
                        TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.Idle,DrillRow,TaskSource.Goal));
                    }
                } else if(System.Numerics.Vector3.DistanceSquared(At(w,id),At(w,r.Partner))<25*25 &&
                         (d.HomeSchool?AtSchool(w,id,d):NearOfficer(w,id,c.Faction,out _))) {
                    r.Drill=4; r.Work=0;
                    r.SettleUntil=w.Tick+(long)Math.Ceiling(2/w.TickSeconds);
                    TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.Idle,DrillRow,TaskSource.Goal));
                }
                continue;
            }
            if(!r.Visiting.IsNone) {
                if(!free || threatened || c.InCombat || c.Fleeing || d.Censured(w) || !w.Characters.IsAlive(r.Visiting) ||
                   d.ServiceHours>=r.NextRoutine || c.Running?.Row!=TaskType.MoveCusOrdered ||
                   (CharacterTask)w.Characters.Next[id.Slot].Task!=CharacterTask.GoTo) r.Visiting=CharacterId.None;
                else continue;
            }
            if(r.Active==PetitionRow) {
                AttendExam(w,id,r,c,dt,threatened);
                continue;
            }
            if(!held && free && !threatened && d.Standing>0 && !d.Censured(w) && !InEncounter(id) &&
               c.Ai is {WorkActive:true,PretendAt:{Kind:Meitou.Data.World.HomeSpotKind.Training} spot,
                   Behaviour:AiBehaviour.Sit or AiBehaviour.Relax} &&
               task==CharacterTask.Idle && Quiet(w,id) && d.Injury==0 && d.DantianDamage<3 &&
               c.Medical is not ({Hunger:<1.5f} or {Bleeding:>0} or {Prone:true}) &&
               AtDummy(w,id,c,d,spot.Position)) {
                sitting.Remove(id); d.QuietHours=0;
                r.DummyHours+=Math.Min(dt,.5);
                if(r.DummyHours>=.5) { Fundamentals(w,id,d,1); r.DummyHours-=.5; }
                continue;
            }
            r.DummyHours=0;
            if(r.Active==MeditationJob.Type && c.Running is {Row:MeditationJob.Type,Site:{} seat,Source:TaskSource.Goal} sit &&
               SeatApproach(w,id,r,seat,sit.Task==CharacterTask.GoTo,threatened || !free || c.InCombat || c.Fleeing)) {
                sitting.Remove(id);
                continue;
            }
            // Stop the previous walk first. Never count braking as meditation, study or instruction.
            if(held && w.Tick<r.SettleUntil && !Quiet(w,id) && !threatened &&
               AvailableForPractice(w,id,c,true) && ModGoals.Holds(w,id.Slot,r.Active) &&
               c.Running is {Source:TaskSource.Goal} braking && braking.Row==r.Active) continue;
            if(held && (threatened || Plan(r)!=r.Active || !AvailableForPractice(w,id,c) ||
               !ModGoals.Holds(w,id.Slot,r.Active) || c.Running is not {Source:TaskSource.Goal} run || run.Row!=r.Active)) {
                FinishTraining(w,id,r);
                continue;
            }
            if(held && r.Active!=MeditationJob.Type) {
                WorkAtSchool(w,id,c,r,dt);
                continue;
            }
            // Idle is also the low-level task of a guard at a post. Require a
            // leisure goal before passive practice, including the fallback path.
            if(!held && (!OffDuty(c) || !d.HasTime)){
                sitting.Remove(id); d.QuietHours=0;
                if(c.InCombat || c.Fleeing || !free || !d.HasTime)r.ClearStudy();
                continue;
            }
            if(!free || threatened || replies.ContainsKey(id) || InEncounter(id) || !Quiet(w,id) || c.Medical?.Prone==true ||
               !StudyTime(task,c.Ai?.Behaviour) || c.OperateSite!=null) {
                sitting.Remove(id); d.QuietHours=0;
                if(!free || threatened || c.InCombat || c.Running is not {} roaming || !StudentBreak(d,roaming.Row)) r.ClearStudy();
                continue;
            }
            if(gathering.ContainsKey(id)) { sitting.Remove(id); continue; }
            bool needs=d.Injury>0 || d.Qi<d.Capacity ||
                (d.Mission && d.Sessions<(d.Standing==1?2:6));
            // Breathing while seated does not need to displace the native rest goal.
            bool resting=task==CharacterTask.Rest && c.Ai?.Behaviour is AiBehaviour.Sit or AiBehaviour.Relax;
            if(ChooserEnabled && Plan(r)!=TaskType.None && !held && !(resting && WantsPractice(r))) {
                sitting.Remove(id); d.QuietHours=0; continue;
            }
            if(task==CharacterTask.Idle && WantsPractice(r)) sitting.Add(id); else sitting.Remove(id);
            double training=WantsPractice(r)?d.UseTime(Math.Min(.5,dt),true):0;
            d.QuietHours+=dt;
            if(d.QuietHours<.5) {
                if(training>0) Cultivate(w,id,d,training,Guided(w,id,d),c.Medical is {Hunger:<1.5f} or {Bleeding:>0});
                continue;
            }
            d.QuietHours%=.5; // At most one decision per step, never replay a gap.
            Session(w,id,c,d,needs,task==CharacterTask.Idle,training);
        }
        if(w.Tick%30==0) Muster(w);
        if(vacancies.Count>0) CareerReview(w,true);
    }
    void FinishTraining(World w,CharacterId id,Resident r) {
        var row=r.Active;
        ModGoals.Done(w,id.Slot,row);
        End(w,id.Slot,id,row,ModGoalEnd.Displaced);
    }
    void WorkAtSchool(World w,CharacterId id,CharacterCold c,Resident r,double dt) {
        var d=r.D;
        bool study=r.Active==WorkOrder.Study;
        if(!study && r.Drill is 1 or 2 or 3 or >=10 and <=12) PracticeDraw(c,true);
        if(!study && r.Drill is >=10 and <=12) {
            if(d.Injury>0 || d.DantianDamage>=3 || d.Censured(w)) { FinishTraining(w,id,r); return; }
            double elapsed=d.UseTime(Math.Min(dt,.5-r.Work));
            if(elapsed>0 && !DummyPractice(w,c,r)) PhysicalGain(w,id,r.Drill-9,elapsed);
            r.Work+=elapsed;
            if(r.Work>=.5 || !d.HasTime) FinishTraining(w,id,r);
            else ShowWork(w,id,r.Drill switch {10=>"Weapon forms",11=>"Footwork",_=>"Conditioning"},(float)(r.Work*2));
            return;
        }
        r.Work+=Math.Min(.5,dt);
        bool Officer()=>d.Standing!=0 && (d.HomeSchool?AtSchool(w,id,d):NearOfficer(w,id,c.Faction,out _));
        if(!study && r.Drill==6) {
            // The last spar may fill the last requirement after meditation
            // has ended. Take the same breakthrough roll as a resting pupil.
            r.Drill=0;
            FinishTraining(w,id,r);
            if(!d.Complete && d.Need.Length==0) {
                d.Advance(MasterRelief(w,id,d)); book=null; Enroll(w,c,d); RestoreFighter(w,id,d);
            }
            return;
        }
        if(!study && r.Drill==5) { AttendPartner(w,id,r); return; }
        if(!study && r.Drill==4) {
            if(Officer() && !d.Censured(w) && d.Standing is 1 or 2) {
                ReportTraining(w,id,c,d);
                if(WantsForms(d)) r.Drill=1;
            }
            if(r.Drill==4) { r.Drill=0; FinishTraining(w,id,r); return; }
        }
        bool Valid() {
            if(!study && r.Drill==3) return Guided(w,id,d) && d.ServiceHours>=d.NextDrill && !d.Censured(w);
            if(!study) return d.Standing!=0 && !d.Censured(w) && (r.Drill==1?
                (d.Mission || d.Standing==3) && d.ServiceHours>=d.NextDrill && Officer():AtDummy(w,id,c,d));
            if(d.Study>=Art.All.Length) return r.Manuscript is {} art && d.DantianDamage<3 && d.CanLearn(art) &&
                d.Progress(art).pages<d.Study-Art.All.Length && Folios.Has(c.Inventory,art,d.Study-Art.All.Length);
            // A saved study task retains the discipline, but its source must be rebound after load.
            if(d.Study>=0 && r.CommonEdition==0)
                r.CommonEdition=CommonSource(w,id,d,d.Study,Guided(w,id,d),out _);
            return d.Study>=0 && (d.Room || d.CommonPages(d.Study)>0) &&
                r.CommonEdition>d.CommonPages(d.Study) && CommonSource(w,id,d,d.Study,Guided(w,id,d),out _)>=r.CommonEdition;
        }
        double duration=study?1:.5;
        if((r.Work<=dt || r.Work>=duration || (w.Tick+id.Slot)%30==0) && !Valid()) {
            if(study) r.ClearStudy();
            FinishTraining(w,id,r);
            r.Drill=0;
            return;
        }
        if(r.Work<duration) {
            ShowWork(w,id,study?"Studying":"Practice forms",(float)(r.Work/duration));
            return;
        }
        if(!study) {
            if(r.Drill is 1 or 3) {
                var who=w.LastingIds.Find(new LastingId(d.Teacher));
                SchoolDrill(w,id,d,d.ServiceHours,r.Drill==3 && w.Characters.IsAlive(who) && Trained(w,who) is {} mentor?
                    Guidance(w,id,d,who,mentor):0);
            }
            else Fundamentals(w,id,d,1);
        } else if(d.Study>=Art.All.Length) {
            Folios.RecordStudy(d,c.Inventory,r.Manuscript!,d.Study-Art.All.Length);
            d.LearnPage(r.Manuscript!,d.Study-Art.All.Length);
            SelectLineage(c,d); Art.Apply(w,id,d);
        } else {
            d.LearnCommon(d.Study,r.CommonEdition);
            d.FillArts(); Art.Apply(w,id,d);
        }
        if(study) r.ClearStudy();
        FinishTraining(w,id,r);
        r.Drill=0;
        // Report completed training at the officer while the pupil is still here.
        if(!study && Officer() && !d.Censured(w) && d.Mission && d.Standing is 1 or 2) ReportTraining(w,id,c,d);
    }
    void ReportTraining(World w,CharacterId id,CharacterCold c,Disciple d) {
        int rank=d.Standing;
        Submit(d,d.ServiceHours);
        if(rank==d.Standing) return;
        if(d.HomeSchool) Redye(w,id,d);
        IssuePages(w,c.Inventory,d);
        RestoreFighter(w,id,d);
    }
    void Session(World w,CharacterId id,CharacterCold c,Disciple d,bool needs,bool canDrill,double training) {
        if(d.Rank>0 && d.Standing==0) {
            Enroll(w,c,d);
            if(d.Standing>0) RestoreFighter(w,id,d);
        }
        bool officer=false;
        var tutor=d.Teacher==0?CharacterId.None:w.LastingIds.Find(new LastingId(d.Teacher));
        if(!tutor.IsNone &&
           w.Characters.Cold(tutor.Slot) is {} master && (master.Medical?.Dead==true || Coach(c,d,master,Trained(w,tutor)).Guidance==0)) {
            d.Teacher=0; d.Master=""; residents[id].ClearStudy(); d.PersonalTask=false; d.MasterGoal=0;
        }
        if(d.Standing>0 || (d.Teacher==0 && (needs || d.Knowledge<Math.Max(1,d.ArtGoal)))) {
            nearby.Clear();
            var at=At(w,id);
            var slots=nearby;
            w.Grid.Query(at.X,at.Z,d.Fame>=15 || d.Wanted?200:100,ref slots,static (int i,ref List<int> list)=>list.Add(i));
            if(d.Teacher==0) Seek(w,id,d,d.Standing>0,slots);
            else if(d.Standing==3 && !d.Personal && d.NpcOffice<5 && d.MasterGoal==0 && tutor.IsNone) {
                // Preserve the bond unless an advanced trial needs a better teacher.
                ulong old=d.Teacher;
                d.Teacher=0;
                Seek(w,id,d,true,slots);
                if(d.Teacher==0) d.Teacher=old;
            }
            officer=d.Standing>0 && (d.HomeSchool?AtSchool(w,id,d):NearOfficer(w,id,c.Faction,out _,slots));
        }
        int grade=d.NpcGrade;
        if(officer && !d.Censured(w)) {
            if(canDrill && (d.Mission || d.Standing==3) && d.ServiceHours>=d.NextDrill) {
                if(ChooserEnabled) residents[id].Drill=1;
                else SchoolDrill(w,id,d,d.ServiceHours);
            }
            if(d.Standing is 1 or 2) Submit(d,d.ServiceHours);
            TakeDuty(d,d.ServiceHours);
            if(d.HomeSchool && grade is 3 or 4 && d.Rank>=grade && d.Contribution>=20*grade &&
               d.HasMastery(grade-1) && d.ServiceHours-d.Joined>=24*grade) {
                d.NpcOffice=grade+1; d.Joined=d.ServiceHours;
            }
            if(d.HomeSchool && (!d.ReceivedRobe || (d.Issued&Disciple.PantsIssued)==0)) DressMember(w,id,d);
            if(grade!=d.NpcGrade) { if(d.HomeSchool) Redye(w,id,d); IssuePages(w,c.Inventory,d); RestoreFighter(w,id,d); }
        }
        bool guided=Guided(w,id,d);
        if(ChooserEnabled && guided && canDrill && d.ServiceHours>=d.NextDrill &&
           (d.Experience<d.DrillLimit || d.Equipped>=0) &&
           !d.Censured(w) && d.Injury==0 && d.DantianDamage!=3 && residents[id].Drill is 0 or 1)
            residents[id].Drill=3;
        if(guided && d.Standing==3 && !d.Personal && d.NpcOffice<5 && d.MasterGoal<=1)
            Assignment(w,id,d);
        bool impaired=c.Medical is {Hunger:<1.5f} or {Bleeding:>0};
        bool recovering=d.Injury>0;
        if(training>0) Cultivate(w,id,d,training,guided,impaired);
        var resident=residents[id];
        if(recovering) { resident.ClearStudy(); return; }
        if(canDrill && TowerCuts(w,id,d) is {Studied:false} cuts) StudyCuts(w,id,d,cuts.Index);
        if(d.Outstanding) IssuePages(w,c.Inventory,d);
        if(d.NextManuscript(c.Inventory) is ({} text,int p)) {
            if(ChooserEnabled || d.Study!=Art.All.Length+p || resident.Manuscript!=text) {
                resident.Manuscript=text;
                d.Study=Art.All.Length+p;
                return;
            }
            Folios.RecordStudy(d,c.Inventory,text,p);
            d.LearnPage(text,p); resident.ClearStudy();
            SelectLineage(c,d); Art.Apply(w,id,d); return;
        }
        if(d.Study>=Art.All.Length) { resident.ClearStudy(); return; }
        if(d.Study>=0 || !needs && (d.Room || d.Learned!=0)) {
            int page=StudyPage(w,id,d,guided,officer);
            if(page>=0) {
                int edition=CommonSource(w,id,d,page,guided,out _);
                if(ChooserEnabled || d.Study!=page || resident.CommonEdition!=edition) {
                    resident.CommonEdition=edition; d.Study=page; return;
                }
                d.LearnCommon(page,edition);
                d.FillArts(); Art.Apply(w,id,d);
                d.Study=-1;
                return;
            }
            d.Study=-1;
        }
        if(!NeedsScore(d) && !needs && !impaired && d.Standing>0 && (d.Experience<d.DrillLimit || (d.Equipped>=0 && d.Level(d.Equipped)<2))) {
            if(canDrill && AtDummy(w,id,c,d)) {
                if(!ChooserEnabled) Fundamentals(w,id,d,1);
                else if(residents[id].Drill==0) residents[id].Drill=2;
            }
        }
        if(ChooserEnabled && !NeedsScore(d) && !needs && !impaired && canDrill && resident.Drill==0 && d.HasTime &&
           d.Standing>0 && !d.Censured(w) && d.DantianDamage<3 && d.Need.Length!=0 &&
           (d.NpcGrade<4 || !TutorShift(resident.Key.Value,w.GameHours)))
            resident.Drill=ScheduledDrill(d,resident.Key.Value,w.GameHours);
        if(d.Need.Length!=0 && d.Opened<d.ChannelGoal && d.Qi>=15) {
            int preference=Styles78.Benefit(d,"Medical")>0?3:d.Form switch {2=>6,3 or 4=>1,-1=>0,_=>5};
            d.Open(d.HasChannel(preference)?-1:preference);
        }
        if(d.Need.Length==0) {
            d.Advance(MasterRelief(w,id,d)); book=null;
            Enroll(w,c,d); RestoreFighter(w,id,d);
        } else if(!needs && !impaired && canDrill && d.SoundChannels>=d.ChannelGoal) {
            int before=d.Refinements;
            d.RefineAtRest();
            if(before!=d.Refinements) Realm.Apply(w,id,d);
        }
    }
    static bool AtDummy(World w,CharacterId id,CharacterCold c,Disciple d,System.Numerics.Vector3? operating=null) {
        var here=At(w,id);
        var room=w.Sight.BuildingOf(id.Slot);
        var items=string.IsNullOrEmpty(room)?w.Fixtures.All:w.Fixtures.OfBuilding(room);
        for(int i=0;i<items.Count;i++) {
            var f=items[i];
            if(f.Owner!=c.Faction || Tier(f)==0 || Tier(f)>d.Standing || HallOwner(w,f.Building)!=c.Faction ||
               d.Censured(w) || SunProperty(w,f.Building,f.Owner) is {} house && !SunRank(w.Fixtures.ResidentsTemplate(house),d)) continue;
            if(operating!=null) { if(f.Position==operating.Value) return true; continue; }
            float gap=System.Numerics.Vector3.Distance(here,f.Position);
            if(gap>10) continue;
            // The centre of a dummy is cut out of the walkable surface.
            // Check the approach on this floor, just short of the post.
            var edge=System.Numerics.Vector3.Lerp(here,f.Position,Math.Max(0,1-3.5f/Math.Max(.01f,gap)));
            if(room==f.Building && w.Walkability.LineOfSight(here,edge)) return true;
        }
        return false;
    }
    int StudyPage(World w,CharacterId id,Disciple d,bool guided,bool officer) {
        if(d.DantianDamage>=3) return -1;
        for(int i=0;i<Art.All.Length;i++)
            if((d.CommonPages(i)>0 || d.Room) && CommonSource(w,id,d,i,guided,out _)>d.CommonPages(i)) return i;
        if(d.Standing>=1 && d.Deeds>0 && !d.Censured(w) && School(w,d) is {} s &&
           (officer || ChapterRoom(w,id,d)!=null)) {
            // Prefer the chapter's usual discipline, then an upgrade or another usable text.
            for(int offset=0;offset<Art.All.Length;offset++) {
                int i=(s.Art+d.Standing-1+offset)%Art.All.Length;
                int known=d.CommonPages(i);
                if(!d.Room && known==0) continue;
                int page=Manuals.Affordable(i,d.Entitled,known,d.Deeds);
                if(page>0 && Library(w,id,d,i,page)) return i;
            }
        }
        return -1;
    }
}
