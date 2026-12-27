using System;
using System.IO;
using System.Numerics;
using Meitou.Simulation.Production;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Locks;
using System.Collections.Generic;
using HarmonyLib;
using Meitou.Simulation.FirstAid;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;

namespace FourGates;

sealed partial class Disciple {
    // Derive temperament from the saved individual, independently of realm and equipment.
    public int Ambition=>1+(int)(Rng.Mix(Nature^0x5BD1E995UL)%3);
    public int PracticeBudget=>Ambition*2;
    public int PracticeDay=-1,WorkShifts;
    public double Today,Voluntary,BreathTime,WorkHours,NextLabour;
    public double CounterHours,PatrolHours,CraftHours,CareHours,HaulHours;
    public bool HasRoutine=>PracticeDay>=0 || WorkHours>0 || WorkShifts>0;
    public bool HasTime=>Today<PracticeBudget;
    internal void NewDay(double now){
        int day=(int)Math.Floor(now/24);
        if(day==PracticeDay)return;
        PracticeDay=day;Today=0;
    }
    internal double UseTime(double amount,bool breathing=false){
        double used=Math.Clamp(amount,0,Math.Max(0,PracticeBudget-Today));
        Today+=used;Voluntary+=used;
        if(breathing)BreathTime+=used;
        return used;
    }
    internal void ResetWork(){
        WorkHours=NextLabour=CounterHours=PatrolHours=CraftHours=CareHours=HaulHours=0;
        WorkShifts=0;
    }
    internal void WriteRoutine(BinaryWriter b){
        b.Write(PracticeDay);b.Write(Today);b.Write(Voluntary);b.Write(BreathTime);
        b.Write(WorkShifts);b.Write(WorkHours);b.Write(NextLabour);
        b.Write(CounterHours);b.Write(PatrolHours);b.Write(CraftHours);b.Write(CareHours);b.Write(HaulHours);
    }
    internal void ReadRoutine(BinaryReader b){
        PracticeDay=b.ReadInt32();Today=b.ReadDouble();Voluntary=b.ReadDouble();BreathTime=b.ReadDouble();
        WorkShifts=b.ReadInt32();WorkHours=b.ReadDouble();NextLabour=b.ReadDouble();
        CounterHours=b.ReadDouble();PatrolHours=b.ReadDouble();CraftHours=b.ReadDouble();CareHours=b.ReadDouble();HaulHours=b.ReadDouble();
        if(!double.IsFinite(Today+Voluntary+BreathTime+WorkHours+NextLabour+CounterHours+PatrolHours+CraftHours+CareHours+HaulHours) ||
            PracticeDay < -1 || Today<0 || Today>PracticeBudget || Voluntary<0 || BreathTime<0 || WorkShifts<0 ||
            WorkHours is <0 or >=4 || NextLabour<0 || CounterHours<0 || PatrolHours<0 || CraftHours<0 || CareHours<0 || HaulHours<0)
            throw new InvalidDataException("Invalid practice or work record");
    }
    internal void HashRoutine(ref StateHasher h){
        h.Add(PracticeDay);h.Add(Today);h.Add(Voluntary);h.Add(BreathTime);
        h.Add(WorkShifts);h.Add(WorkHours);h.Add(NextLabour);
        h.Add(CounterHours);h.Add(PatrolHours);h.Add(CraftHours);h.Add(CareHours);h.Add(HaulHours);
    }
}

sealed partial class Path {
    internal enum Labour { None, Counter, Patrol, Craft, Care, Haul }
    internal static Labour WorkKind(CharacterTask task,TaskType row,bool moving){
        if(task==CharacterTask.Idle && !moving && row==TaskType.StandAtShopkeeperNode)return Labour.Counter;
        if(moving && row is TaskType.Patrol or TaskType.PatrolTown or TaskType.Bodyguard or TaskType.WanderingTrader)
            return Labour.Patrol;
        if(moving && task is CharacterTask.Haul or CharacterTask.DeliverMaterials or CharacterTask.FetchMaterials)
            return Labour.Haul;
        // Travel and duty are candidates only. Craft and care are credited inside native effects.
        return Labour.None;
    }
    internal static bool LabourCredit(World w,Disciple d,Labour kind,double hours){
        if(kind==Labour.None || !d.Serving(w) || !(hours>0))return false;
        // Use the existing cumulative work clocks, separately from the merit cooldown.
        // Only the matching occupation earns trial credit. No modifier to combat XP.
        double prior;
        switch(kind){
            case Labour.Counter:prior=d.CounterHours;d.CounterHours+=hours;break;
            case Labour.Patrol:prior=d.PatrolHours;d.PatrolHours+=hours;break;
            case Labour.Haul:prior=d.HaulHours;d.HaulHours+=hours;break;
            case Labour.Care:prior=d.CareHours;d.CareHours+=hours;break;
            case Labour.Craft:prior=d.CraftHours;d.CraftHours+=hours;break;
            default:return false;
        }
        if(d.Mission && d.Standing is 1 or 2 && Math.Floor(prior/4)<Math.Floor((prior+hours)/4) &&
           Array.Find(Order.All,o=>o.Id==d.SectId)?.Custom.Work==kind) d.Contact();
        if(w.GameHours<d.NextLabour)return false;
        d.WorkHours+=hours;
        if(d.WorkHours<4)return false;
        d.WorkHours=0;d.NextLabour=w.GameHours+24;d.WorkShifts++;
        d.Deeds+=6;d.TermMerit+=6;
        return true;
    }
    void WorkCredit(World w,CharacterId id,Disciple d,Labour kind,double hours){
        if(LabourCredit(w,d,kind,hours) && !d.Npc)w.Notify(id,"Sect work complete. Earned 6 merit.");
    }
    internal static bool RestRow(TaskType row)=>row is TaskType.None or TaskType.Idle || Leisure(row);
    static bool OffDuty(CharacterCold c)=>!c.Guarding && !AssignedWork(c) && c.OperateSite==null &&
        c.ActionWork==null && !c.InCombat && !c.Fleeing && c.CarriedBy.IsNone && c.Carrying.IsNone &&
        c.Ai?.Behaviour!=AiBehaviour.Sleep && c.Medical is not ({Hunger:<1.5f} or {Bleeding:>0} or {Prone:true} or {Incapacitated:true}) &&
        (c.Running is not {} job || job.Source==TaskSource.Goal && RestRow(job.Row));
    // A teacher can demonstrate while resting. Never conscript a worker, guard,
    // patient, sleeping resident or another participant in an encounter.
    bool InstructorFree(World w,CharacterId id,CharacterCold c) =>
        !c.IsImprisoned && c.SlaveState!=1 && !c.Departed && !c.Guarding && !InEncounter(id) &&
        !w.Characters.Previous[id.Slot].Dormant && OffDuty(c) && Quiet(w,id) &&
        (CharacterTask)w.Characters.Previous[id.Slot].Task is CharacterTask.Idle or CharacterTask.Rest;
    // Two overlapping cohorts. One gets first call as a tutor for four hours,
    // then the other. Both can still work their normal job or answer a pupil.
    internal static bool TutorShift(ulong key,double hour)=>((key^(ulong)(hour/4))&1)==0;
    internal static int ExerciseFor(ulong key,double hour)=>10+(int)((key%3+(ulong)(hour/2))%3);
    bool MayPractise(World w,CharacterId id,Resident r)=>w.Characters.IsAlive(id) && !w.Characters.Previous[id.Slot].Dormant && r.D.HasTime && !r.Reserved &&
        w.Characters.Cold(id.Slot) is {} c && OffDuty(c);
}

sealed partial class Path {
    // Watch only autonomous treatment. The native task owns movement, kits and completion.
    internal sealed class CareWatch {
        internal CharacterId Patient,Blocked;
        internal double Since,Until;
        internal long Seen=-1;
        internal bool Cooling(CharacterId patient,double now)=>now<Until && Blocked==patient;
        internal bool Stalled(CharacterId patient,double now,bool progress) {
            if(Patient!=patient || progress) { Patient=patient; Since=now; return false; }
            if(now-Since<.5)return false;
            Blocked=patient;
            Until=now+1.0/6;
            Patient=CharacterId.None;
            return true;
        }
    }
    readonly SortedDictionary<CharacterId,CareWatch> careWatch=new(Comparer<CharacterId>.Create((a,b)=>
        a.Slot!=b.Slot?a.Slot.CompareTo(b.Slot):a.Generation.CompareTo(b.Generation)));
    readonly List<CharacterId> expiredCare=new();
    void HashCare(ref StateHasher h) {
        foreach(var (id,s) in careWatch) {
            h.Add(id);h.Add(s.Patient);h.Add(s.Blocked);h.Add(s.Since);h.Add(s.Until);h.Add(s.Seen);
        }
    }

    // Only the medic who actually closed a wound, bandaged, repaired or splinted
    // a part uses the corresponding skill inside this serial engine effect.
    [HarmonyPatch(typeof(FirstAidSystem),"Treat")]
    static class TreatmentProgress {
        static void Prefix(World __0,in Effect __1,out long __state) =>
            __state=__0.Characters.Cold(__1.Source)?.SkillInUseTick??long.MinValue;
        static void Postfix(World __0,in Effect __1,long __state) {
            if(__state==__0.Tick || __0.Characters.Cold(__1.Source) is not {} c ||
                c.SkillInUseTick!=__0.Tick || c.SkillInUse is not (StatsEnumerated.Medic or StatsEnumerated.Robotics) ||
                __0.SystemOf<Path>() is not {} path)return;
            var id=__0.Characters.IdOf(__1.Source);
            if(path.careWatch.TryGetValue(id,out var watch))watch.Since=__0.GameHours;
            if(c.IsImprisoned || c.SlaveState==1 || c.Departed || c.Medical is {Hunger:<1.5f} or {Prone:true} ||
                !c.CarriedBy.IsNone || path.InEncounter(id) || c.LastingId.IsNone ||
                !path.students.TryGetValue(c.LastingId.Value,out var worker))return;
            double seconds=c.TreatSplint?__0.TickSeconds:__0.StepSeconds(__1.Source);
            path.WorkCredit(__0,id,worker,Labour.Care,seconds/World.SecondsPerGameHour);
        }
    }

    [HarmonyPatch(typeof(FirstAidSystem),nameof(FirstAidSystem.Schedule))]
    static class ReassessCare {
        static void Postfix(World __0) {
            if(__0.Tick%30==0 && __0.SystemOf<Path>() is {} path){ path.CheckCare(__0); path.PruneLabour(__0); }
        }
    }
    internal void CheckCare(World w) {
        var table=w.Characters;
        for(int i=0;i<table.HighWater;i++) {
            ref readonly var n=ref table.Next[i];
            if(!n.Alive || n.Dormant || n.Task!=(byte)CharacterTask.Treat ||
                table.Cold(i) is not {IsPlayer:false,Departed:false,InCombat:false,Running:{Source:TaskSource.Npc,Task:CharacterTask.Treat}} c ||
                c.TreatTarget.IsNone || c.TreatTarget.Slot==i || !table.IsAlive(c.TreatTarget) ||
                table.Previous[c.TreatTarget.Slot].Dormant) continue;
            var id=table.IdOf(i);
            if(!careWatch.TryGetValue(id,out var watch))careWatch[id]=watch=new();
            watch.Seen=w.Tick;
            if(watch.Stalled(c.TreatTarget,w.GameHours,!Quiet(w,id))) {
                TaskStart.End(w,i,TaskEnd.Done);
            }
        }
        expiredCare.Clear();
        foreach(var (id,s) in careWatch) if(s.Seen!=w.Tick) {
            s.Patient=CharacterId.None;
            if(w.GameHours>=s.Until || !table.IsAlive(id))expiredCare.Add(id);
        }
        foreach(var id in expiredCare)careWatch.Remove(id);
    }
    [HarmonyPatch(typeof(FirstAidSystem),"Need")]
    static class RetryCare {
        static void Postfix(World __0,int __1,int __2,ref float __result) {
            if(__result>0 && __1!=__2 && __0.Characters.Cold(__1) is {IsPlayer:false} &&
                __0.SystemOf<Path>() is {} path && path.careWatch.TryGetValue(__0.Characters.IdOf(__1),out var s) &&
                s.Cooling(__0.Characters.IdOf(__2),__0.GameHours))__result=0;
        }
    }
}

sealed partial class Path : IJobScoreFilter {
    // Per loaded worker, never a saved promise of future merit. Rebuild observations
    // after reload. Character generations prevent a new occupant inheriting a trip.
    internal sealed class WorkTrace {
        internal Vector2 JamAt,Detour;
        internal double RememberUntil,DetourUntil;
        internal int Failures;
        internal TaskType DetourRow;
        internal int FailAt(Vector2 pos,double now){
            if(now>=RememberUntil || Vector2.DistanceSquared(pos,JamAt)>40*40){
                JamAt=pos;Failures=0;
            }
            RememberUntil=now+2;
            return ++Failures;
        }
        internal long Seen=-1;
        internal double Since,Pending,Until,LastAdvance;
        internal Vector2 Last,Goal,Origin,BlockedGoal;
        internal float Best,Bar;
        internal TaskType Row,BlockedRow;
        internal CharacterId Target,BlockedTarget;
        internal string? Site,BlockedSite;
        internal bool Active;
        internal bool Sample(Vector2 point,Vector2 goal,double now,bool route,out bool advanced) {
            advanced=false;
            float distance=Vector2.Distance(point,goal);
            if(!Active) {
                Active=true; Origin=Last=point; Goal=goal; Best=distance;
                LastAdvance=Since=now; return false;
            }
            float step=Vector2.DistanceSquared(point,Last);
            Last=point;
            bool changed=Vector2.DistanceSquared(goal,Goal)>16;
            if(changed){Goal=goal;Best=distance;LastAdvance=now;}
            bool closer=distance+1<Best;
            if(closer){Best=distance;LastAdvance=now;}
            bool displaced=Vector2.DistanceSquared(point,Origin)>64;
            if(displaced || closer){Origin=point;Since=now;}
            // Allow detours. Circling the same unreachable goal eventually fails,
            // even when the velocity never drops to zero.
            advanced=step>.01f && (closer || displaced || now-Since<.05) && (!route || now-LastAdvance<.5);
            return now-Since>=.5 || (route && now-LastAdvance>=2);
        }
        internal bool Reject(TaskType row,CharacterId target,string? site,Vector2 goal,double now)=>
            now<Until && row==BlockedRow && target==BlockedTarget && site==BlockedSite &&
            (site!=null || !target.IsNone || Vector2.DistanceSquared(goal,BlockedGoal)<16);
        internal void Block(double now) {
            Until=now+1.0/6; BlockedRow=Row; BlockedGoal=Goal; BlockedTarget=Target; BlockedSite=Site;
            Reset();
        }
        internal void Reset(){Active=false;Pending=0;}
    }
    readonly SortedDictionary<CharacterId,WorkTrace> labourWatch=new(Comparer<CharacterId>.Create((a,b)=>
        a.Slot!=b.Slot?a.Slot.CompareTo(b.Slot):a.Generation.CompareTo(b.Generation)));
    void HashLabour(ref StateHasher h){
        h.Add(labourWatch.Count);
        foreach(var (id,x) in labourWatch){
            h.Add(id);h.Add(x.Seen);h.Add(x.Active);h.Add(x.Since);h.Add(x.LastAdvance);h.Add(x.Pending);h.Add(x.Until);
            h.Add(x.JamAt);h.Add(x.Detour);h.Add(x.RememberUntil);h.Add(x.DetourUntil);h.Add(x.Failures);h.Add((int)x.DetourRow);
            h.Add(x.Last);h.Add(x.Goal);h.Add(x.Origin);h.Add(x.Best);h.Add(x.Bar);h.Add(x.BlockedGoal);
            h.Add((int)x.Row);h.Add((int)x.BlockedRow);h.Add(x.Target);h.Add(x.BlockedTarget);
            h.Add(x.Site?.Length??-1);if(x.Site!=null)foreach(char ch in x.Site)h.Add((int)ch);
            h.Add(x.BlockedSite?.Length??-1);if(x.BlockedSite!=null)foreach(char ch in x.BlockedSite)h.Add((int)ch);
        }
    }
    void PruneLabour(World w) {
        expiredCare.Clear();
        foreach(var (id,x) in labourWatch) {
            if(!w.Characters.IsAlive(id) || w.Characters.Previous[id.Slot].Dormant){expiredCare.Add(id);continue;}
            if(w.Tick-x.Seen<=30)continue;
            x.Reset();
            if(x.Until<=w.GameHours && x.RememberUntil<=w.GameHours)expiredCare.Add(id);
        }
        foreach(var id in expiredCare)labourWatch.Remove(id);
    }
    static bool Autonomous(CharacterCold c,TaskSource source)=>!c.IsPlayer && !c.Departed && !c.Ordered && c.OrderQueue.Count==0 &&
        source is TaskSource.Goal or TaskSource.Npc or TaskSource.Job && !c.InCombat && !c.Fleeing &&
        !c.IsImprisoned && c.SlaveState!=1 && c.Carrying.IsNone && c.CarriedBy.IsNone;
    static bool Transit(CharacterTask t)=>t is CharacterTask.Haul or CharacterTask.FetchMaterials or CharacterTask.DeliverMaterials;
    // Only score voluntary work candidates. No interruption of a running task,
    // rescue, patrol, assignment, explicit order or a player's crime.
    internal static bool YardChoice(World w,Disciple d,string key) {
        int start=key.IndexOf(":murim-",StringComparison.Ordinal);
        int split=key.IndexOf("-yard-",StringComparison.Ordinal);
        if(start<0 || split<=start+7) return true;
        string code=key.Substring(start+7,split-start-7);
        var order=Array.Find(Order.All,x=>x.Code==code);
        if(order==null) return true;
        string role=key.Substring(split+6).Split('/')[0];
        if(role is not ("workshop" or "library" or "training" or "medicine" or "quarters" or "inner" or "core" or "elders" or "leader") &&
           !role.StartsWith("forms-") && !role.StartsWith("seat-") && !role.StartsWith("garden-")) return true;
        if(d.SectId!=order.Id || d.Censured(w) || d.Standing is <1 or >3) return false;
        return role.Contains('-') || SunRank(Grounds.Template(code,role),d);
    }
    public float Score(World world,in JobScoreAsk ask) {
        if(ask.Kind!=JobCandidateKind.Workplace) return ask.Score;
        if(ask.Site.Contains("-yard-",StringComparison.Ordinal) && residents.TryGetValue(ask.Character,out var resident) &&
           resident.D.Standing>0 && !Player(world,ask.Character) &&
           world.Characters.Cold(ask.Character.Slot) is {} worker && !ProtectedStaff(worker) && !worker.Guarding &&
           !YardChoice(world,resident.D,ask.Site)) return 0;
        return labourWatch.TryGetValue(ask.Character,out var watch) &&
        watch.Until>world.GameHours && watch.BlockedSite==ask.Site && watch.BlockedRow==ask.Type ? 0 : ask.Score;
    }

    static readonly Action<CharacterCold,AiMind> StopNativeWork=AccessTools.Method(typeof(AiSystem),"StopWork")
        .CreateDelegate<Action<CharacterCold,AiMind>>();
    internal bool ObserveLabour(World w,CharacterId id,CharacterCold c,double dt,bool quiet) {
        ref readonly var n=ref w.Characters.Previous[id.Slot];
        var task=(CharacterTask)n.Task;
        var run=c.Running;
        var row=run?.Row??TaskType.None;
        var d=c.LastingId.IsNone?null:students.GetValueOrDefault(c.LastingId.Value);
        var kind=WorkKind(task,row,!quiet);
        if(kind==Labour.Counter){
            if(d!=null)WorkCredit(w,id,d,Labour.Counter,dt);
            return true;
        }
        // Standing orders at seats, training dummies and turrets may legitimately
        // continue without ever producing an item.
        if(task==CharacterTask.Operate && c.HaulSite==null && (row is TaskType.ManATurretPlayerJob or TaskType.UseTrainingDummy ||
            c.OperateSite is {} equipment && w.Machines.Find(equipment)?.Data is {Operable:false}))return true;
        bool guard=row==TaskType.Bodyguard;
        bool patrol=row is TaskType.Patrol or TaskType.PatrolTown or TaskType.WanderingTrader || guard;
        bool town=c.Ai is {Behaviour:AiBehaviour.Work} && row is TaskType.AutoLabouringMines or TaskType.AutoLabouringMinesPretend;
        bool haul=Transit(task) || task==CharacterTask.Operate && c.HaulSite!=null ||
            town && c.Ai!.Step is TaskType.CollectOutputResource or TaskType.FillMachine or TaskType.MoveOnFreeWill or TaskType.MoveOnFreeWillFast;
        bool travel=task is CharacterTask.GoTo or CharacterTask.Follow;
        // Rescue and looting can block other work without generating any merit.
        bool approach=task is CharacterTask.PickUp or CharacterTask.Loot && run is {Target.IsNone:false};
        bool home=task==CharacterTask.GoTo && (c.PathFailed || c.BlockedRepaths>0) &&
            row is TaskType.StayInHome or TaskType.GoHomeAndGoToBed or TaskType.GoHomeAndGoToBedSecure;
        if(!home && !approach && !haul && !(patrol && travel) && !town && task is not (CharacterTask.Build or CharacterTask.Operate))return false;
        if(task is CharacterTask.Attack or CharacterTask.Treat || run==null)return false;
        if(town && c.Ai?.WorkBuilding is {} b && ProductionSystem.TownWorkOf(w,b)?.Data.IsTraining==true)return true;
        var target=run.Target;
        if(guard && target.IsNone)target=!c.FollowOrder.IsNone?c.FollowOrder:c.Ai?.FollowTarget??CharacterId.None;
        var pos=new Vector2(n.Position.X,n.Position.Z);
        var goal=n.Goal;
        bool lost=false;
        if(guard || approach) {
            lost=target.IsNone || !w.Characters.IsAlive(target);
            if(!lost){
                ref readonly var person=ref w.Characters.Previous[target.Slot];
                if(person.Dormant)return true;
                if(guard && w.Characters.Cold(target.Slot)?.Medical?.Dead==true)lost=true;
                goal=new(person.Position.X,person.Position.Z);
            }
        }
        if(!labourWatch.TryGetValue(id,out var x))labourWatch[id]=x=new();
        var site=run.Site??c.BuildSite??c.OperateSite??c.HaulTo??(town?(c.Ai?.WorkBuilding??c.Ai?.WorkPost)?.Key:null);
        if(x.Row!=row || x.Site!=site || x.Target!=target || w.Tick-x.Seen>30)x.Reset();
        x.Row=row;x.Site=site;x.Target=target;x.Seen=w.Tick;
        bool stuck=x.Sample(pos,goal,w.GameHours,travel || haul || approach,out bool advance);
        if(c.PathFailed || c.BlockedRepaths>0 || w.GameHours<x.DetourUntil)advance=false;
        if(!quiet && advance && !lost) {
            if(haul)x.Pending+=dt;
            else if(kind==Labour.Patrol && d!=null)WorkCredit(w,id,d,Labour.Patrol,dt);
        }
        // A waiting escort, a caravan on hold and a follower in formation are on duty.
        bool waiting=patrol && !lost && ((guard && Vector2.DistanceSquared(pos,goal)<40*40) ||
            (!guard && Vector2.DistanceSquared(pos,goal)<4 && !c.PathFailed && c.BlockedRepaths==0) ||
            (task==CharacterTask.Follow && !guard && c.BlockedRepaths==0));
        bool delivering=task==CharacterTask.DeliverMaterials && c.BuildBar>x.Bar;
        x.Bar=c.BuildBar;
        if(waiting || delivering) x.Since=x.LastAdvance=w.GameHours;
        else if((stuck || lost) && Autonomous(c,run.Source) && w.Characters.Next[id.Slot].Task==n.Task &&
            (town || !patrol || task==CharacterTask.GoTo || guard || c.BlockedRepaths>0)) {
            if(run.Source==TaskSource.Goal && task==CharacterTask.GoTo && (home || patrol && !guard) &&
                c.DoorWay==null && x.FailAt(pos,w.GameHours)>=2)
                TryDetour(w,x,n.Position);
            x.Block(w.GameHours);
            if(town && c.Ai is {} mind) {
                // Let the next claim pass rebuild reservations. Do not change the
                // squad's assigned workplace or displace any other worker.
                StopNativeWork(c,mind);
                mind.WorkPost=null;mind.WorkBuilding=null;mind.Target=null;
                mind.WorkOperate=null;mind.FillTo=null;mind.CollectFrom=null;
            }
            TaskStart.End(w,id.Slot,TaskEnd.Done);
        }
        return true;
    }
    // A fresh patrol destination can leave the walker stuck in exactly the same
    // place. Offer one local waypoint for the same duty. Native WalkTo still
    // checks locks, submits the route to the path service and owns movement.
    static readonly Vector2[] Steps={new(48,0),new(34,34),new(0,48),new(-34,34),new(-48,0),new(-34,-34),new(0,-48),new(34,-34)};
    static void TryDetour(World w,WorkTrace x,Vector3 from){
        var nav=w.Walkability;
        var room=nav.InteriorNear(from,8);
        int best=0;
        for(int i=1;i<8;i++)
            if(Vector2.Dot(Steps[i],x.Goal-x.Last)>Vector2.Dot(Steps[best],x.Goal-x.Last))best=i;
        for(int i=0;i<8;i++){
            var step=Steps[(best+x.Failures-2+i)&7];
            var to=from+new Vector3(step.X,0,step.Y);
            if(!nav.TryStand(to.X,to.Z,from.Y,out float y) || MathF.Abs(y-from.Y)>6 || !nav.IsOnSurface(to.X,to.Z,y))continue;
            to.Y=y;
            if(nav.InteriorNear(to,8)!=room || !nav.LineOfSight(from+Vector3.UnitY*6,to+Vector3.UnitY*6))continue;
            bool clear=true;
            for(int j=1;j<12;j++){
                var p=Vector3.Lerp(from,to,j/12f);
                if(!nav.IsOnSurface(p.X,p.Z,p.Y) || MathF.Abs(nav.GroundHeight(p.X,p.Z,p.Y)-p.Y)>4){clear=false;break;}
            }
            if(!clear)continue;
            x.Detour=new(to.X,to.Z);x.DetourRow=x.Row;x.DetourUntil=w.GameHours+.2;
            return;
        }
    }
    [HarmonyPatch(typeof(AiSystem),"WalkTo")]
    static class RetryWalk {
        static void Prefix(World __0,int __1,ref Vector2 __2){
            if(__0.SystemOf<Path>() is not {} path ||
               !path.labourWatch.TryGetValue(__0.Characters.IdOf(__1),out var x) || x.DetourUntil<=__0.GameHours)return;
            var c=__0.Characters.Cold(__1);
            ref readonly var n=ref __0.Characters.Previous[__1];
            var pos=new Vector2(n.Position.X,n.Position.Z);
            if(c==null || n.Dormant || c.DoorWay!=null || c.Ai?.Goal?.Task.Type!=x.DetourRow ||
                !Autonomous(c,TaskSource.Goal) || Vector2.DistanceSquared(pos,x.Detour)<36 ||
                Vector2.DistanceSquared(pos,x.JamAt)>80*80){x.DetourUntil=0;return;}
            __2=x.Detour;
        }
    }
    [HarmonyPatch(typeof(TaskStart),nameof(TaskStart.Start))]
    static class RetryWork {
        static bool Prefix(World __0,int __1,in TaskRequest __2,ref StartResult __result) {
            if(__2.Source is TaskSource.Order or TaskSource.Reaction || __2.Task is not
                (CharacterTask.Build or CharacterTask.Operate or CharacterTask.Haul or CharacterTask.GoTo or CharacterTask.Follow or CharacterTask.PickUp or CharacterTask.Loot
                 or CharacterTask.FetchMaterials or CharacterTask.DeliverMaterials))return true;
            if(__0.SystemOf<Path>() is not {} path || path.labourWatch.Count==0 ||
               !path.labourWatch.TryGetValue(__0.Characters.IdOf(__1),out var x) || x.Until<=__0.GameHours ||
               __0.Characters.Cold(__1) is not {} c || !Autonomous(c,__2.Source))return true;
            var site=__2.Site??(__2.Row is TaskType.AutoLabouringMines or TaskType.AutoLabouringMinesPretend?c.Ai?.WorkBuilding?.Key:null);
            if(!x.Reject(__2.Row,__2.Target,site,__2.Goal??new Vector2(__2.Point.X,__2.Point.Z),__0.GameHours))return true;
            __result=StartResult.Inaccessible;return false;
        }
    }
    static void Productive(World w,int slot,Labour kind,double seconds){
        if(w.SystemOf<Path>() is not {} path || w.Characters.Cold(slot) is not {} c)return;
        var id=w.Characters.IdOf(slot);
        if(path.labourWatch.TryGetValue(id,out var x)){
            x.Since=x.LastAdvance=w.GameHours;
            if(kind==Labour.Haul){
                if(x.Active && w.Tick-x.Seen<=30 && c.Running?.Row==x.Row)seconds+=x.Pending*World.SecondsPerGameHour;
                x.Pending=0;
            }
        }
        if(seconds<=0 || c.LastingId.IsNone || !path.students.TryGetValue(c.LastingId.Value,out var d) ||
            w.Characters.Previous[slot].Dormant || c.IsImprisoned || c.SlaveState==1 || c.Departed || c.InCombat || c.Fleeing ||
            c.Medical is {Hunger:<1.5f} or {Prone:true} or {Dead:true} or {Incapacitated:true} ||
            !c.CarriedBy.IsNone || path.InEncounter(id) || path.sitting.Contains(id))return;
        path.WorkCredit(w,id,d,kind,seconds/World.SecondsPerGameHour);
    }
    [HarmonyPatch(typeof(ProductionSystem),"WorkStep")]
    static class NativeMachineCredit {
        static void Postfix(World __0,int __1,float __4,bool __result){
            if(__result)Productive(__0,__1,Labour.Craft,__4);
        }
    }
    [HarmonyPatch(typeof(ConstructionSystem),"BuildStep")]
    static class BuildProgress {
        static void Prefix(BuildSite __3,out float __state)=>__state=__3.Progress;
        static void Postfix(World __0,int __1,BuildSite __3,float __4,float __state){
            if(__3.Progress>__state)Productive(__0,__1,Labour.Craft,__4);
        }
    }
    [HarmonyPatch(typeof(ConstructionSystem),"DoorStep")]
    static class RepairProgress {
        static void Prefix(Fixture __3,out float __state)=>__state=__3.DoorProgress;
        static void Postfix(World __0,int __1,Fixture __3,float __4,float __state){
            if(__3.DoorProgress>__state)Productive(__0,__1,Labour.Craft,__4);
        }
    }
    static int Units(CharacterCold c) {
        int count=0;
        if(c.Inventory!=null)foreach(var item in c.Inventory.All())count+=item.Quantity;
        return count;
    }
    [HarmonyPatch]
    static class CargoProgress {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods(){
            yield return AccessTools.Method(typeof(ProductionSystem),"HaulStep");
            yield return AccessTools.Method(typeof(ConstructionSystem),"FetchStep");
            yield return AccessTools.Method(typeof(ConstructionSystem),"DeliverStep");
        }
        static void Prefix(World __0,int __1,out int __state){
            var c=__0.Characters.Cold(__1)!;
            // For the final deposit, verify the destination. Dropping an item
            // because both inventories were full is not a delivery.
            __state=c.HaulTo is {} dest && c.HaulSite==dest && c.HaulItem==null ? -1 : Units(c);
        }
        static void Postfix(World __0,int __1,int __state){
            if(__state>=0 && Units(__0.Characters.Cold(__1)!)!=__state)Productive(__0,__1,Labour.Haul,__0.TickSeconds);
        }
    }
    [HarmonyPatch(typeof(ProductionSystem),"Deposit")]
    static class DeliveryCredit {
        static int Stored(Machine m){
            int count=0;
            if(m.Storage!=null)foreach(var item in m.Storage.Items)count+=item.Quantity;
            return count;
        }
        static void Prefix(Machine __3,out int __state)=>__state=Stored(__3);
        static void Postfix(World __0,CharacterCold __1,Machine __3,int __state){
            if(Stored(__3)>__state && __0.LastingIds.Find(__1.LastingId) is {IsNone:false} id)
                Productive(__0,id.Slot,Labour.Haul,__0.TickSeconds);
        }
    }
    [HarmonyPatch]
    static class SupplyProgress {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods(){
            foreach(var m in AccessTools.GetDeclaredMethods(typeof(ProductionSystem)))
                if(m.Name is "HaulAt" or "FillInputs" or "TakeOutput" && m.GetParameters()[0].ParameterType==typeof(World))yield return m;
        }
        static void Prefix(CharacterCold __1,out int __state)=>__state=Units(__1);
        static void Postfix(World __0,CharacterCold __1,int __state){
            if(Units(__1)!=__state && __0.LastingIds.Find(__1.LastingId) is {IsNone:false} id)
                Productive(__0,id.Slot,Labour.Haul,__0.TickSeconds);
        }
    }
}
