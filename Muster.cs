using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;

namespace FourGates;

sealed partial class Disciple {
    // Deeds is the wallet. Earned awards add to both totals. Only spending,
    // penalties and transfers change the difference between them.
    int spentLessGifts;
    internal int Contribution=>(int)Math.Clamp((long)Deeds+spentLessGifts,0L,int.MaxValue);
    internal string MeritSummary=>$"{Deeds} merit / {Contribution} contribution";
    internal void SpendMerit(int cost){
        if(cost<0 || cost>Deeds) throw new ArgumentOutOfRangeException(nameof(cost));
        int earned=Contribution;
        Deeds-=cost;
        spentLessGifts=earned-Deeds;
    }
    internal bool GiveMerit(Disciple recipient,int amount){
        if(recipient==this || amount<=0 || amount>Deeds || recipient.Deeds>int.MaxValue-amount) return false;
        int earned=recipient.Contribution;
        SpendMerit(amount);
        recipient.Deeds+=amount;
        recipient.spentLessGifts=earned-recipient.Deeds;
        return true;
    }
    public double WatchHours,NextWatch,NextSchool,CommandUntil;
    public int Schools,Shifts,Classes,TermMerit,TermsWon,Contests;
    public bool Captain(World w)=>CommandUntil>w.GameHours && Standing==3 && !Censured(w);
    public bool Serving(World w)=>Standing is >=1 and <=3 && CouncilGrade<=5 && !Censured(w);
    public string MusterText(World w)=>!Serving(w)?"":
        (NextWatch>w.GameHours?$"Watch in {Math.Ceiling(NextWatch-w.GameHours)}h":$"Post {Math.Floor(WatchHours*10)/10:0.0}/6h")+
        (NextSchool>w.GameHours?$" / Spars in {Math.Ceiling(NextSchool-w.GameHours)}h":$" / Spars {Schools}/3")+
        $" / Term merit {TermMerit} / Review {Math.Ceiling(72-w.GameHours%72)}h\n"+
        (NextLabour>w.GameHours?$"Work duty in {Math.Ceiling(NextLabour-w.GameHours)}h":$"Work {Math.Floor(WorkHours*10)/10:0.0}/4h");
    public void ClearMuster(){
        spentLessGifts=0; ResetWork(); WatchHours=NextWatch=NextSchool=CommandUntil=0;
        Schools=Shifts=Classes=TermMerit=TermsWon=Contests=0;
    }
    public void WriteMuster(BinaryWriter b,int version=26){
        b.Write(WatchHours);b.Write(NextWatch);b.Write(NextSchool);b.Write(CommandUntil);
        b.Write(Schools);b.Write(Shifts);b.Write(Classes);b.Write(TermMerit);b.Write(TermsWon);b.Write(Contests);
        if(version>=35)b.Write(Contribution);
    }
    public void ReadMuster(BinaryReader b,int version=26){
        WatchHours=b.ReadDouble();NextWatch=b.ReadDouble();NextSchool=b.ReadDouble();CommandUntil=b.ReadDouble();
        Schools=b.ReadInt32();Shifts=b.ReadInt32();Classes=b.ReadInt32();TermMerit=b.ReadInt32();TermsWon=b.ReadInt32();Contests=b.ReadInt32();
        int earned=version>=35?b.ReadInt32():Deeds;
        if(earned<0)throw new InvalidDataException("Invalid sect contribution");
        spentLessGifts=earned-Deeds;
        if(!double.IsFinite(WatchHours+NextWatch+NextSchool+CommandUntil) || WatchHours is <0 or >=6 ||
           NextWatch<0 || NextSchool<0 || CommandUntil<0 || Schools is <0 or >2 || Shifts<0 || Classes<0 || TermMerit<0 || TermsWon<0 || Contests<0)
            throw new InvalidDataException("Invalid sect service record");
    }
    internal void RecoverContribution(){
        // Older saves have no record of purchases. Balance, current term and
        // paid service counts can overlap, so take their maximum, never their sum.
        long duties=6L*Shifts+8L*Classes+6L*WorkShifts;
        spentLessGifts=(int)Math.Min(int.MaxValue,Math.Max(duties,Math.Max(Deeds,TermMerit)))-Deeds;
    }
    public void HashMuster(ref StateHasher h){
        HashRoutine(ref h);h.Add(WatchHours);h.Add(NextWatch);h.Add(NextSchool);h.Add(CommandUntil);
        h.Add(Schools);h.Add(Shifts);h.Add(Classes);h.Add(TermMerit);h.Add(TermsWon);h.Add(Contests);h.Add(Contribution);
    }
    internal int ServiceCredit(World w,double hours,bool spar){
        if(!Serving(w))return 0;
        if(spar){
            if(w.GameHours<NextSchool || ++Schools<3)return 0;
            Schools=0; Classes++; NextSchool=w.GameHours+24;
        }else{
            if(w.GameHours<NextWatch || hours<=0)return 0;
            WatchHours+=hours;
            if(WatchHours<6)return 0;
            WatchHours=0; Shifts++; NextWatch=w.GameHours+24;
        }
        int earned=spar?8:6;
        Deeds+=earned;TermMerit+=earned;
        return earned;
    }
}

sealed partial class Path {
    internal static ulong WatchOrder(ulong key,double hours)=>Rng.Mix(key^((ulong)(hours/6)*0x9E3779B97F4A7C15UL));
    double lastMuster=-1;
    internal static bool Post(TaskType task)=>task is TaskType.StandAtGuardNodeHomebuilding or
        TaskType.StandAtGuardNodeHometownOutside or TaskType.StandAtGuardNodeHomebuildingIndoorsOnly or
        TaskType.StandAtBuildingGuardNode or TaskType.ManTheGate;
    void CreditService(World w,CharacterId id,Disciple d,double hours,bool spar){
        int earned=d.ServiceCredit(w,hours,spar);
        if(earned>0 && !d.Npc) w.Notify(id,(spar?"Training duty":"Post watch")+" complete. Earned "+earned+" merit.");
    }
    internal static bool StationaryDuty(TaskType row)=>Post(row) ||
        row is TaskType.StandAtShopkeeperNode or TaskType.StandAtGeneralNode;
    internal static bool DuePause(ulong key,double hours,long watch,double now)=>
        hours>=2+(key%60)/60.0 && watch!=(long)(now/6);
    void StopPause(World w,CharacterId id,Resident r) {
        if(r.PauseMode==0)return;
        if(r.PauseMode==4)r.Partner=CharacterId.None;
        if(r.PauseMode is 4 or 5)r.Cover=CharacterId.None;
        if(r.PauseMode==1) { sitting.Remove(id); r.D.LeaveSeat(); }
        HideWork(w,id);
        r.PauseTime=0; r.PauseMode=0;
    }
    readonly List<int> visitors=new();
    internal static bool PauseInterrupted(float distanceSquared,bool player,bool emergency,bool stranger,bool hostile)=>
        distanceSquared<=10000 && (player || emergency || stranger && (hostile || distanceSquared<=2500));
    bool NeedsAttention(World w,CharacterId id,CharacterCold c) {
        if(c.Ai?.GuardVisitorHeld!=null || c.Ai?.GuardVisitorAt!=null)return true;
        var p=At(w,id);
        visitors.Clear();
        var list=visitors;
        w.Grid.Query(p.X,p.Z,100,ref list,static (int i,ref List<int> slots)=>slots.Add(i));
        foreach(int slot in list) {
            if(slot==id.Slot || !w.Characters.Previous[slot].Alive || w.Characters.Previous[slot].Dormant ||
               w.Characters.Cold(slot) is not {Departed:false} other || other.Medical?.Dead==true)continue;
            float distance=Vector3.DistanceSquared(p,w.Characters.Previous[slot].Position);
            if(distance>10000)continue;
            bool stranger=other.Faction!=c.Faction;
            if(PauseInterrupted(distance,other.IsPlayer,other.InCombat || other.Fleeing,stranger,
               stranger && Places(w)?.Relations.IsHostile(c.Faction,other.Faction)==true))return true;
        }
        return false;
    }
    // Drill XP, mission contacts and technique practice have independent caps.
    // Require the normal instructor and a whole uninterrupted half hour for all three.
    internal static bool NeedsPostForms(Disciple d) =>
        d.Experience<d.DrillLimit || WantsForms(d) ||
        d.Loadout().Any(a=>a.Level<Math.Min(2,a.Pages));
    // A senior watching a pupil must not start a competing voluntary break
    // on the next tick. Native movement and threats still interrupt both.
    bool PostForms(World w,CharacterId id,CharacterCold c,Resident r) {
        var d=r.D;
        if(c.Running is not {} job || !Post(job.Row) || d.Injury!=0 || !NeedsPostForms(d) ||
           d.ServiceHours<d.NextDrill || d.PracticeBudget-d.Today+r.PauseTime<.5-1e-8)return false;
        var teacher=r.Partner;
        if(r.PauseMode==0) {
            // Filter before choosing. A busy registrar or a nearer trainee must
            // not hide a second, available officer on this very post.
            if(!NearOfficer(w,id,c.Faction,out teacher,supervision:true))return false;
            r.Partner=teacher;
            return true;
        }
        return w.Characters.IsAlive(teacher) && !w.Characters.Previous[teacher.Slot].Dormant &&
            w.Characters.Cold(teacher.Slot) is {} senior && senior.Faction==c.Faction &&
            CanSupervisePost(w,id,teacher,senior);
    }
    bool CanSupervisePost(World w,CharacterId id,CharacterId teacher,CharacterCold senior) =>
        AvailableForPractice(w,teacher,senior) && !AssignedWork(senior) && senior.ActionWork==null &&
        !sitting.Contains(teacher) && SamePost(w,id,teacher,100) &&
        (!residents.TryGetValue(teacher,out var instructor) ||
          instructor.PauseMode==0 && instructor.Active==TaskType.None &&
          !instructor.D.Censured(w) && instructor.D.NpcGrade>=3);
    // A brief conversation is possible at a quiet post. Never treat a guard
    // as a free trainer for lessons, coaching or breakthrough assistance.
    bool CanBrief(World w,CharacterId pupil,CharacterId teacher,CharacterCold c) =>
        residents.TryGetValue(teacher,out var r) && r.D.Serving(w) && !c.Guarding &&
        r.Active==TaskType.None && r.Cover.IsNone && r.WatchCover.IsNone && r.PauseMode==0 &&
        OnWatch(w,teacher) && SamePost(w,pupil,teacher,100) && !NeedsAttention(w,teacher,c) &&
        !residents.Values.Any(x=>x.Cover==teacher || x.WatchCover==teacher);
    void WatchReport(World w,CharacterId id,CharacterCold c,Resident r) {
        var d=r.D;
        long watch=(long)(w.GameHours/6);
        if(c.Guarding || r.Active!=TaskType.None || r.LastBriefing==watch || !d.Serving(w) || d.Injury>0 || d.DantianDamage>=3 ||
           !Post(r.StationRow) || !OnWatch(w,id) || NeedsAttention(w,id,c))return;
        r.LastBriefing=watch;
        var here=At(w,id);
        nearby.Clear();
        var slots=nearby;
        w.Grid.Query(here.X,here.Z,200,ref slots,static (int i,ref List<int> list)=>list.Add(i));
        slots.RemoveAll(i=>!w.Characters.Previous[i].Alive || w.Characters.Previous[i].Dormant || w.Characters.Cold(i) is not {} other ||
            other.Faction!=c.Faction || other.Fleeing || other.ActionWork!=null || AssignedWork(other) ||
            other.Ai?.Behaviour==AiBehaviour.Sleep || InEncounter(w.Characters.IdOf(i)) ||
            !SamePost(w,id,w.Characters.IdOf(i),100));
        if(d.HomeSchool?AtSchool(w,id,d):NearOfficer(w,id,c.Faction,out _,slots)) {
            if(d.Standing is 1 or 2)ReportTraining(w,id,c,d);
            TakeDuty(d,d.ServiceHours);
            if(d.Outstanding)IssuePages(w,c.Inventory,d);
        }
        if(d.Standing!=3 || d.Personal || d.NpcOffice>=5 || d.Lineage==null)return;
        if(d.Teacher==0)Seek(w,id,d,true,slots,briefing:true);
        if(d.Teacher!=0 && d.MasterGoal<=1 && Guided(w,id,d,true))
            Assignment(w,id,d,true);
    }
    // Two half-hour breaks may be spent on the same physical edition.
    // Partial time is transient and never accrues while away or on the job.
    static bool WatchReading(CharacterCold c,Resident r) {
        var (art,page)=r.D.NextManuscript(c.Inventory);
        if(art!=r.WatchBook || page!=r.WatchPage) {
            r.WatchBook=art; r.WatchPage=page; r.ReadHours=0;
        }
        return art!=null;
    }
    // A solitary sentry cannot yield a post. Keep its native goal, guard claims and
    // counter reach intact. Suspend only the work clock during a quiet exercise.
    bool StationPause(World w,CharacterId id,CharacterCold c,Resident r,CharacterTask task,double dt,bool threatened) {
        var d=r.D;
        if(!ChooserEnabled || c.Running is not {Source:TaskSource.Goal} job || !StationaryDuty(job.Row) ||
           !r.Cover.IsNone && (r.PauseMode is not (4 or 5) || !Covered(w,id,c,r)) ||
           r.Active!=TaskType.None || !d.Serving(w) || IsHallTutor(c.RecordId)) {
            StopPause(w,id,r); r.PostHours=0; r.StationRow=TaskType.None; return false;
        }
        if(r.StationRow!=job.Row) { StopPause(w,id,r); r.StationRow=job.Row; r.PostHours=0; }
        if(task!=CharacterTask.Idle || c.Ai?.Goal?.Task.Type is {} next && next!=job.Row || threatened || dt<=0 || dt>.05 || !d.HasTime ||
           d.DantianDamage>=3 || AssignedWork(c) || c.ActionWork!=null || !AvailableForPractice(w,id,c)) {
            StopPause(w,id,r); return false;
        }
        if(r.PauseMode==0) {
            r.PostHours+=dt;
            if(w.Tick%30!=0 || !DuePause(r.Key.Value,r.PostHours,r.LastWatch,w.GameHours) ||
               residents.Values.Any(peer=>peer.Cover==id || peer.WatchCover==id || (peer.Drill==13 || peer.PauseMode==4) && peer.Partner==id) || NeedsAttention(w,id,c))return false;
            WatchReport(w,id,c,r);
            if(!d.Complete && d.Need.Length==0) {
                r.LastWatch=(long)(w.GameHours/6);
                r.PostHours=0;
                d.Advance(MasterRelief(w,id,d)); book=null; Enroll(w,c,d); RestoreFighter(w,id,d);
                return false;
            }
            r.PauseMode=d.NeedsPractice?1:Post(job.Row) && WatchReading(c,r)?5:PostForms(w,id,c,r)?4:2+(int)((r.Key.Value+(ulong)(w.GameHours/6))%2);
            r.LastWatch=(long)(w.GameHours/6);
            r.PostHours=0;
        } else if(r.PauseMode==4 && !PostForms(w,id,c,r) || NeedsAttention(w,id,c) || r.PauseMode==1 && !d.NeedsPractice ||
                  r.PauseMode!=1 && d.Injury>0 || r.PauseTime>=.5) {
            StopPause(w,id,r); return false;
        }
        bool breathing=r.PauseMode==1;
        double elapsed=d.UseTime(Math.Min(dt,.5-r.PauseTime),breathing);
        r.PauseTime+=elapsed;
        if(breathing) {
            sitting.Add(id);
            Cultivate(w,id,d,elapsed,false,false);
        } else if(r.PauseMode==5) {
            if(r.WatchBook is not {} art || !d.CanLearn(art) || d.Progress(art).pages>=r.WatchPage ||
               !Folios.Has(c.Inventory,art,r.WatchPage)) {
                r.WatchBook=null; r.ReadHours=0; StopPause(w,id,r); return false;
            }
            r.ReadHours+=elapsed;
            if(r.ReadHours>=1-1e-9) {
                Folios.RecordStudy(d,c.Inventory,art,r.WatchPage);
                d.LearnPage(art,r.WatchPage);
                SelectLineage(c,d); Art.Apply(w,id,d);
                r.WatchBook=null; r.ReadHours=0; StopPause(w,id,r);
            } else ShowWork(w,id,"Studying "+art.Name,(float)r.ReadHours);
            return true;
        } else if(r.PauseMode==4) {
            if(r.PauseTime>=.5) {
                SchoolDrill(w,id,d,d.ServiceHours);
                StopPause(w,id,r);
                return true;
            }
        } else PhysicalGain(w,id,r.PauseMode,elapsed);
        ShowWork(w,id,breathing?"Break / Meditation":r.PauseMode==4?"Supervised forms":r.PauseMode==2?"Break / Footwork":"Break / Conditioning",(float)(r.PauseTime*2));
        return true;
    }
    // Only a second guard already stationed within sight can cover a break.
    // Keep both actors at the post and let the native chooser interrupt practice.
    bool OnWatch(World w,CharacterId id)=>w.Characters.IsAlive(id) && !w.Characters.Previous[id.Slot].Dormant &&
        w.Characters.Cold(id.Slot) is {IsPlayer:false,Running:{Source:TaskSource.Goal} job} guard &&
        Post(job.Row) && guard.Ai?.GuardVisitorHeld==null && guard.Ai?.GuardVisitorAt==null && !IsHallTutor(guard.RecordId) && !AssignedWork(guard) && guard.ActionWork==null &&
        (CharacterTask)w.Characters.Previous[id.Slot].Task==CharacterTask.Idle && AvailableForPractice(w,id,guard);
    bool Covered(World w,CharacterId id,CharacterCold c,Resident r)=>w.GameHours<r.BreakUntil &&
        r.D.HasTime && r.D.Serving(w) && !AssignedWork(c) && c.ActionWork==null && !NeedsAttention(w,id,c) &&
        OnWatch(w,r.Cover) && w.Characters.Cold(r.Cover.Slot)!.Faction==c.Faction &&
        SamePost(w,id,r.Cover,r.Drill==13?50:35);
    // Only a relieved challenger may approach. A third sentry
    // must be actively covering both posts for the entire exchange.
    bool WatchSafe(World w,CharacterId id,CharacterCold c,Resident r) =>
        !r.WatchCover.IsNone && c.Ai?.GuardVisitorHeld==null && c.Ai?.GuardVisitorAt==null &&
        c.LastingId==r.Key && c.Running is {Source:TaskSource.Goal} job &&
        ((Post(job.Row) && job.Row==r.StationRow) || (job.Row==DrillRow && r.Drill==9 && r.Cover==r.WatchCover && w.GameHours<r.BreakUntil)) && r.D.HasTime && r.D.Serving(w) &&
        (CharacterTask)w.Characters.Previous[id.Slot].Task==CharacterTask.Idle &&
        AvailableForPractice(w,id,c,settling:true,watchBout:true) && !NeedsAttention(w,id,c) &&
        OnWatch(w,r.WatchCover) && residents.TryGetValue(r.WatchCover,out var sentry) &&
        sentry.PauseMode==0 && sentry.Cover.IsNone && sentry.WatchCover.IsNone &&
        w.Characters.Cold(r.WatchCover.Slot) is {} guard && guard.Faction==c.Faction &&
        !NeedsAttention(w,r.WatchCover,guard) && SamePost(w,id,r.WatchCover,50);
    static bool SamePost(World w,CharacterId a,CharacterId b,int radius) =>
        Vector3.DistanceSquared(At(w,a),At(w,b))<=radius*radius &&
        w.Sight.BuildingOf(a.Slot)==w.Sight.BuildingOf(b.Slot) && w.Walkability.LineOfSight(At(w,a),At(w,b));
    internal static bool WatchPair(Disciple a,Disciple b,ulong key,ulong peer) =>
        a.SectId==b.SectId && a.NeedsPracticePoints && ReadyForScore(a) && ReadyForScore(b) &&
        !a.NeedsPractice && !b.NeedsPractice && Math.Abs(a.Rank-b.Rank)<=1 &&
        a.Teacher!=peer && b.Teacher!=key && a.Oath!=peer && b.Oath!=key;
    // Ten units is inside the timed bout strike range. Beyond it the relieved
    // guard must actually reach the other fighter before either commits.
    void WatchRounds(World w,OfficeCandidate[] guards,HashSet<CharacterId> used) {
        long watch=(long)(w.GameHours/6);
        bool Free(OfficeCandidate g) {
            var r=residents[g.Id];
            return !used.Contains(g.Id) && r.PauseMode==0 && !r.Supply &&
                r.Active==TaskType.None && r.Drill==0 && g.D.Study<0 && g.D.PracticeBudget-g.D.Today>=.5 &&
                r.BreakUntil<=w.GameHours && w.Characters.Cold(g.Id.Slot) is {Guarding:false};
        }
        foreach(var a in guards.OrderByDescending(g=>NeedsScore(g.D))) {
            if(!Free(a) || !a.D.NeedsPracticePoints || !ReadyForScore(a.D))continue;
            var left=residents[a.Id];
            if(left.NextReview>left.D.ServiceHours)continue;
            foreach(var b in guards.OrderBy(g=>Vector3.DistanceSquared(At(w,a.Id),At(w,g.Id)))) {
                if(a.Id==b.Id || !Free(b) || !WatchPair(a.D,b.D,a.Key,b.Key) ||
                   !SamePost(w,a.Id,b.Id,50) || CombatLevel(w.Characters.Cold(a.Id.Slot),a.D)>
                    CombatLevel(w.Characters.Cold(b.Id.Slot),b.D) || a.D.ChallengeQuarters(b.Key,w.GameHours)==0)continue;
                var right=residents[b.Id];
                if(left.Faction!=right.Faction)continue;
                foreach(var post in guards) {
                    if(post.Id==a.Id || post.Id==b.Id || used.Contains(post.Id) ||
                       residents[post.Id].Faction!=left.Faction || !SamePost(w,a.Id,post.Id,50) || !SamePost(w,b.Id,post.Id,50))continue;
                    if(!SamePost(w,a.Id,b.Id,10)) {
                        if(NeedsAttention(w,a.Id,w.Characters.Cold(a.Id.Slot)!) ||
                           NeedsAttention(w,b.Id,w.Characters.Cold(b.Id.Slot)!) ||
                           NeedsAttention(w,post.Id,w.Characters.Cold(post.Id.Slot)!))continue;
                        left.Cover=post.Id; left.Partner=b.Id; left.Drill=13;
                        // A failed route may be retried later, not every chooser pass.
                        left.NextReview=left.D.ServiceHours+3;
                        left.BreakUntil=w.GameHours+.55;
                        used.Add(a.Id); used.Add(b.Id); used.Add(post.Id);
                        break;
                    }
                    left.WatchCover=right.WatchCover=post.Id;
                    BeginMatch(w,a.Id,a.D,2,b.Id);
                    if(PairOf(a.Id) is {Kind:2} bout && bout.B==b.Id) {
                        left.LastWatch=right.LastWatch=watch;
                        left.PostHours=right.PostHours=0;
                        RestPair(a.D,b.D,true);
                        used.Add(a.Id); used.Add(b.Id); used.Add(post.Id);
                        break;
                    }
                    left.WatchCover=right.WatchCover=CharacterId.None;
                }
                if(used.Contains(a.Id))break;
            }
        }
    }
    void ApproachWatch(World w,CharacterId id,Resident r,CharacterCold c) {
        var peer=r.Partner;
        if(r.Cover.IsNone || !OnWatch(w,peer) || !residents.TryGetValue(peer,out var other) ||
           !other.Cover.IsNone || !other.WatchCover.IsNone || other.PauseMode!=0 || other.Faction!=r.Faction ||
           other.Drill!=0 || !other.D.Serving(w) || !WatchPair(r.D,other.D,r.Key.Value,other.Key.Value) ||
           !AvailableForPractice(w,id,c,true) || !SamePost(w,id,peer,52) ||
           !SamePost(w,peer,r.Cover,50) || NeedsAttention(w,peer,w.Characters.Cold(peer.Slot)!) ||
           NeedsAttention(w,r.Cover,w.Characters.Cold(r.Cover.Slot)!) ||
           !ModGoals.Holds(w,id.Slot,DrillRow) || w.GameHours>r.BreakUntil-.403) {
            FinishTraining(w,id,r); return;
        }
        if(!SamePost(w,id,peer,9))return;
        if(c.Running is {Task:CharacterTask.GoTo}) {
            TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.Idle,DrillRow,TaskSource.Goal));
            return;
        }
        if(!Quiet(w,id) || (CharacterTask)w.Characters.Previous[id.Slot].Task!=CharacterTask.Idle)return;
        r.Drill=9;
        r.WatchCover=other.WatchCover=r.Cover;
        BeginMatch(w,id,r.D,2,peer);
        if(PairOf(id) is {Kind:2} bout && bout.B==peer) {
            other.LastWatch=(long)(w.GameHours/6);
            other.PostHours=0;
            RestPair(r.D,other.D,true);
        } else {
            r.WatchCover=other.WatchCover=CharacterId.None;
            FinishTraining(w,id,r);
        }
    }
    void RotatePosts(World w,List<OfficeCandidate> roster) {
        if(!ChooserEnabled)return;
        var used=new HashSet<CharacterId>();
        foreach(var state in residents.Values) {
            if(!state.Cover.IsNone)used.Add(state.Cover);
            if(state.Drill==13 || state.PauseMode==4)used.Add(state.Partner);
            if(!state.WatchCover.IsNone)used.Add(state.WatchCover);
        }
        var guards=roster.Where(x=>OnWatch(w,x.Id) && residents.TryGetValue(x.Id,out var slot) && slot.Cover.IsNone)
            .OrderBy(x=>WatchOrder(x.Key,w.GameHours)).ThenBy(x=>x.Key).ToArray();
        foreach(var g in guards)
            if(!used.Contains(g.Id) && g.D.HasTime && residents[g.Id].PauseMode==0 &&
               residents[g.Id].LastWatch!=(long)(w.GameHours/6))
                WatchReport(w,g.Id,w.Characters.Cold(g.Id.Slot)!,residents[g.Id]);
        WatchRounds(w,guards,used);
        foreach(var g in guards) {
            var r=residents[g.Id]; var d=g.D;
            if(used.Contains(g.Id) || r.PauseMode!=0 || !d.HasTime || d.Study>=0 || d.DantianDamage>=3 ||
               r.Active!=TaskType.None || r.Supply || r.Drill!=0 || r.BreakUntil>w.GameHours || r.LastWatch==(long)(w.GameHours/6))continue;
            foreach(var cover in guards) {
                if(g.Id==cover.Id || used.Contains(cover.Id) || residents[cover.Id].Faction!=r.Faction ||
                   residents[cover.Id].PauseMode!=0 ||
                   Vector3.DistanceSquared(At(w,g.Id),At(w,cover.Id))>35*35 ||
                   w.Sight.BuildingOf(g.Id.Slot)!=w.Sight.BuildingOf(cover.Id.Slot) ||
                   !w.Walkability.LineOfSight(At(w,g.Id),At(w,cover.Id)))continue;
                var guard=w.Characters.Cold(g.Id.Slot)!;
                if(NeedsAttention(w,g.Id,guard))break;
                // A relieved sentry may read or drill in place. Retain the actual guard
                // goal and recheck both posts every step, just like a quiet solo break.
                if(!d.NeedsPractice && d.Need.Length>0 && !guard.Guarding && r.PauseMode==0 &&
                   Post(r.StationRow) && d.Serving(w) && !d.Censured(w)) {
                    int mode=WatchReading(guard,r)?5:PostForms(w,g.Id,guard,r)?4:0;
                    if(mode!=0) {
                        r.Cover=cover.Id; r.BreakUntil=w.GameHours+.55;
                        r.LastWatch=(long)(w.GameHours/6); r.PostHours=0;
                        r.PauseMode=mode;
                        if(mode==4)used.Add(r.Partner);
                        used.Add(g.Id); used.Add(cover.Id);
                        break;
                    }
                }
                r.Cover=cover.Id;
                r.BreakUntil=w.GameHours+.55;
                if(!d.NeedsPractice)r.Drill=d.Need.Length==0?6:ScheduledDrill(d,g.Key,w.GameHours);
                used.Add(g.Id); used.Add(cover.Id);
                break;
            }
        }
    }
    internal void Muster(World w){
        double now=w.GameHours, previous=lastMuster;
        lastMuster=now;
        if(previous<0 || now<=previous || Places(w) is not {} map)return;
        double dt=Math.Min(.02,now-previous);
        bool election=(long)(previous/72)!=(long)(now/72);
        var posts=new List<(int faction,Vector3 point)>();
        var roster=new List<OfficeCandidate>();
        // Nomination depends on recorded service, not being stationary at review time.
        var candidates=new List<OfficeCandidate>();
        var loaded=new List<Disciple>();
        for(int i=0;i<w.Characters.HighWater;i++){
            if(!w.Characters.Previous[i].Alive || w.Characters.Previous[i].Dormant) continue;
            if(election && w.Characters.Cold(i) is {Departed:false} active && !active.LastingId.IsNone &&
                students.TryGetValue(active.LastingId.Value,out var present)) loaded.Add(present);
            if(w.Characters.Cold(i) is not {Animal:null,Departed:false,IsImprisoned:false,SlaveState:not 1} c ||
               c.InCombat || c.Fleeing || c.Medical is {Dead:true} or {Incapacitated:true} or {Prone:true} or {Hunger:<1.5f} ||
               !c.CarriedBy.IsNone || c.Ai?.Behaviour==AiBehaviour.Sleep)continue;
            var id=w.Characters.IdOf(i);
            if(election && !c.LastingId.IsNone && students.TryGetValue(c.LastingId.Value,out var nominee) && nominee.Serving(w))
                candidates.Add(new(id,nominee,c.LastingId.Value));
            if(InEncounter(id) || sitting.Contains(id) || residents.TryGetValue(id,out var pause) && pause.PauseMode!=0)continue;
            bool quiet=Quiet(w,id);
            if(ObserveLabour(w,id,c,dt,quiet))continue;
            if(!quiet || c.OperateSite!=null)continue;
            if(c.Running is {} run && Post(run.Row))posts.Add((c.Faction,At(w,id)));
            if(!c.LastingId.IsNone && students.TryGetValue(c.LastingId.Value,out var d) && d.Serving(w))
                roster.Add(new(id,d,c.LastingId.Value));
        }
        if(w.Tick%300==0)RotatePosts(w,roster);
        // Every staffed post keeps its native guard. A single nearby member
        // can assist on a six-hour watch without displacing either actor.
        var relief=new Dictionary<int,OfficeCandidate>();
        foreach(var member in roster){
            var d=member.D;
            if(d.NextWatch>now)continue;
            int faction=d.HomeSchool?Clan(w,member.Id):map.Relations.IndexOf(d.SectId);
            if(faction<0)continue;
            var point=At(w,member.Id);
            if((CharacterTask)w.Characters.Previous[member.Id.Slot].Task!=CharacterTask.Idle)continue;
            if(w.Characters.Cold(member.Id.Slot) is not {} actor)continue;
            if(actor.Running is {} current && Post(current.Row)) {
                if(actor.Faction==faction)CreditService(w,member.Id,d,dt,false);
                continue;
            }
            if(!OffDuty(actor))continue;
            for(int i=0;i<posts.Count;i++){
                var post=posts[i];
                if(post.faction!=faction || Vector3.DistanceSquared(point,post.point)>20*20 ||
                   !w.Walkability.LineOfSight(point,post.point))continue;
                if(!relief.TryGetValue(i,out var prior) ||
                   WatchOrder(member.Key,now)<WatchOrder(prior.Key,now))relief[i]=member;
                break;
            }
        }
        foreach(var member in relief.Values)CreditService(w,member.Id,member.D,dt,false);
        if(!election)return;
        foreach(var group in candidates.Where(x=>x.D.Standing==3 && x.D.CouncilGrade<=4 && x.D.TermMerit>0 && x.D.Seniority(w)>=24 &&
            x.D.Rank>0 && !x.D.HomeSchool && x.D.DantianDamage<3).GroupBy(x=>x.D.SectId)){
            // One term off if another qualified member is available.
            var slate=group.OrderBy(x=>x.D.CommandUntil>now-72 && x.D.CommandUntil>0)
                .ThenByDescending(x=>x.D.TermMerit).ThenByDescending(x=>x.D.CouncilMerit)
                .ThenByDescending(x=>x.D.Seniority(w)).ThenBy(x=>x.Key).ToArray();
            var winner=slate[0];
            winner.D.CommandUntil=(Math.Floor(now/72)+1)*72;
            winner.D.TermsWon++;
            if(slate.Length>1)foreach(var candidate in slate)candidate.D.Contests++;
            if(slate.Length>1) Contest(w,winner,slate[1]);
            if(slate.Length>1 || winner.D.TermsWon==1 || !winner.D.Npc)
                CouncilNews(w,winner,"Watch Captain",slate.Length>1?slate[1]:null);
        }
        CareerReview(w);
        foreach(var d in loaded)d.TermMerit=0;
    }
    static void Contest(World w,OfficeCandidate winner,OfficeCandidate other){
        var senior=winner.D;var lower=other.D;
        if(lower.Oath==winner.Key || senior.Oath==other.Key || lower.Teacher==winner.Key || senior.Teacher==other.Key)return;
        if(lower.Branch==senior.Branch && (lower.Contests<2 || senior.Contests<2))return;
        // A repeat runner-up may resent a rival. Preserve existing blood debts
        // and never escalate a council rivalry into a lethal feud.
        if(lower.Rival==0 || lower.Rival==winner.Key && lower.Grudge<2 && !lower.Vengeance)
            lower.RememberRival(winner.Key,w.Characters.NameOf(winner.Id),1);
        if(senior.Rival==0)senior.RememberRival(other.Key,w.Characters.NameOf(other.Id),1);
    }
}
