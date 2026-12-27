using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Production;

namespace FourGates;

sealed class MeditationJob : ITickSystem,IChooserOwner,IJobSource
{
    public const TaskType Type=(TaskType)7421;
    public void Register(ChooserRegistry chooser)=>chooser.Jobs(Type,this);
    public DecisionCheck CanRun(World w,int slot,int k)
    {
        var c=w.Characters.Cold(slot)!;
        var path=w.SystemOf<Path>();
        if(path==null || !path.CanSit(w,w.Characters.IdOf(slot))) return DecisionCheck.No("Cannot meditate now");
        if(c.Running is {Row:Type,Source:TaskSource.Job,Task:CharacterTask.GoTo} &&
            (CharacterTask)w.Characters.Previous[slot].Task!=CharacterTask.GoTo) return DecisionCheck.Run;
        return c.Running is {Row:Type,Source:TaskSource.Job} ? DecisionCheck.Runs : DecisionCheck.Run;
    }
    public void Start(World w,int slot,int k)
    {
        if(w.SystemOf<Path>() is not {} path || !path.BeginCushion(w,w.Characters.IdOf(slot),TaskSource.Job,k)) return;
        if(w.Characters.Cold(slot)?.Running is {Row:Type,Source:TaskSource.Job})
            w.SystemOf<Path>()?.Sit(w,w.Characters.IdOf(slot));
    }
    public void Stop(World w,int slot,int k)
    {
        if(w.Characters.Cold(slot)?.Running is {Row:Type,Source:TaskSource.Job}) TaskStart.End(w,slot,TaskEnd.Done);
    }
}

sealed partial class Path
{
    readonly HashSet<CharacterId> onJob=new();
    readonly Dictionary<CharacterId,long> swift=new();
    const string Footwork="fourgates.swift";

    internal IEnumerable<(string Key,Vector3 Position,int Bonus)> HallSeats(World w,CharacterId id,Disciple d) {
        if(ChapterRoom(w,id,d,true) is not {} room || Places(w) is not {} data) yield break;
        int faction=data.Relations.IndexOf(d.SectId);
        if(SunHome(w,room)==null && HallOwner(w,room.Key)!=faction) yield break;
        foreach(var part in room.LayoutBuildings) {
            int bonus=Workshop.HallBonus(part.RecordId,d);
            if(bonus>0) yield return (part.Id,part.Position,bonus);
        }
    }

    // A native GoTo reaching a cushion must hand off to seated practice under the same goal.
    bool SeatApproach(World w,CharacterId id,Resident r,string site,bool walking,bool interrupted) {
        Vector3? target=null;
        if(!interrupted && ModGoals.Holds(w,id.Slot,MeditationJob.Type) && WantsPractice(r)) {
            if(w.Buildings.Find(site) is {} b && b.Owner==w.Characters.Cold(id.Slot)!.Faction &&
               b.Complete && !b.Destroyed && !b.Stowed && Workshop.SeatBonus(b.Record)>0)target=b.Position;
            else foreach(var seat in HallSeats(w,id,r.D))if(seat.Key==site) { target=seat.Position; break; }
        }
        if(target is {} at && !BenchBusy(w,site,at)) {
            if(Vector3.DistanceSquared(At(w,id),at)<=25) {
                if(!walking)return false;
                if(TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.Idle,MeditationJob.Type,TaskSource.Goal)
                   {Site=site})==StartResult.Started) {
                    r.SettleUntil=w.Tick+(long)Math.Ceiling(2/w.TickSeconds);
                    return true;
                }
            } else if(walking && (CharacterTask)w.Characters.Next[id.Slot].Task==CharacterTask.GoTo)return true;
        }
        FinishTraining(w,id,r);
        return true;
    }

    // The native job or AI goal holds the seat while approaching and sitting.
    // A displaced task releases it immediately, including on unload.
    internal bool BeginCushion(World w,CharacterId id,TaskSource source,int job=-1) {
        var here=At(w,id);
        var c=w.Characters.Cold(id.Slot)!;
        string? target=null;
        Vector3 dest=here;
        float best=45*45;
        int priority=0;
        void Offer(string key,Vector3 p,int bonus) {
            float dist=Vector3.DistanceSquared(here,p);
            if(dist>=45*45 || source==TaskSource.Goal && BenchBusy(w,key,p) || bonus<priority || bonus==priority && dist>=best || Math.Abs(p.Y-here.Y)>5 ||
               (string.IsNullOrEmpty(w.Sight.BuildingOf(id.Slot)) && !w.Walkability.LineOfSight(here+Vector3.UnitY*3,p+Vector3.UnitY*3)) ||
               DestinationAccess.WalkRefused(w,id.Slot,MeditationJob.Type,p)) return;
            for(int i=0;i<w.Characters.HighWater;i++) {
                if(i==id.Slot || w.Characters.Cold(i) is not {} other) continue;
                if(other.Running is {Row:MeditationJob.Type} task && task.Site==key || other.OperateSite==key ||
                   Vector3.DistanceSquared(w.Characters.Previous[i].Position,p)<4*4) return;
            }
            priority=bonus; best=dist; target=key; dest=p;
        }
        var d=Trained(w,id);
        if(Places(w) is {} data) {
            if(data.IsPlayerFaction(w,c.Faction) || d is {HomeSchool:true,Standing:>0} && !d.Censured(w))
                foreach(var b in w.Buildings.All)
                    if(Workshop.SeatBonus(b.Record)>0 && b.Owner==c.Faction && b.Complete && !b.Destroyed && !b.Stowed)
                        Offer(b.Id,b.Position,Workshop.SeatBonus(b.Record));
            if(d!=null)
                foreach(var seat in HallSeats(w,id,d)) Offer(seat.Key,seat.Position,seat.Bonus);
        }
        if(target!=null && best>5*5 && c.WalkEnd!=WalkEnd.Failed) {
            if(TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.GoTo,MeditationJob.Type,source)
               {Point=dest,Mode=SpeedMode.Run,Site=target,Job=job})==StartResult.Started) return false;
        }
        return TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.Idle,MeditationJob.Type,source)
            {Site=best<=5*5?target:null,Job=job})==StartResult.Started;
    }
    public bool CanSit(World w,CharacterId id)
    {
        if((practice.ContainsKey(id) && !onJob.Contains(id)) || InEncounter(id) || gathering.ContainsKey(id) || lessons.ContainsKey(id) || !Player(w,id) || Owner==id) return false;
        var c=w.Characters.Cold(id.Slot)!;
        if(c.Medical is {Hunger:<1} || (c.Orders&CharacterOrders.Jobs)==0) return false;
        if(!Quiet(w,id) && !(c.Running is {Row:MeditationJob.Type,Task:CharacterTask.GoTo,Source:TaskSource.Job} && !c.InCombat && c.Medical?.Incapacitated!=true && c.CarriedBy.IsNone)) return false;
        return !students.TryGetValue(c.LastingId.Value,out var d) || d.NeedsPractice || (onJob.Contains(id) && CanPurify(w,id,d));
    }
    public void Sit(World w,CharacterId id)
    {
        var key=w.LastingIds.GetOrGive(id);
        if(key.IsNone) return;
        if(!students.ContainsKey(key.Value)) students[key.Value]=Create(w,id);
        onJob.Add(id);
        practice.TryAdd(id,w.GameHours);
    }
    string ToggleJob(World w,CharacterId id,bool assign=false)
    {
        var c=w.Characters.Cold(id.Slot)!;
        if(assign) {
            if(Trained(w,id)?.DantianDamage==3) return Disciple.ShatteredNotice;
            if(!c.Jobs.Exists(j=>j.Type==MeditationJob.Type))
                c.Jobs.Add(PermaJob.Untargeted(MeditationJob.Type));
            if(!onJob.Contains(id) && practice.ContainsKey(id)) StopPractice(w,id);
            c.Orders|=CharacterOrders.Jobs;
            DecisionSystem.Request(c);
            return "Meditation assigned.";
        }
        if(c.Jobs.RemoveAll(j=>j.Type==MeditationJob.Type)>0) {
            EndJob(w,id);
            return "Meditation job removed.";
        }
        if(Trained(w,id)?.DantianDamage==3) return Disciple.ShatteredNotice;
        c.Jobs.Add(PermaJob.Untargeted(MeditationJob.Type));
        DecisionSystem.Request(c);
        return "Meditation added to Jobs. Enable Jobs to practise.";
    }
    void EndJob(World w,CharacterId id)
    {
        if(onJob.Remove(id)) { FinishMeditation(w,id); practice.Remove(id); HideWork(w,id); }
        if(Player(w,id) && w.Characters.Cold(id.Slot)?.Running is {Row:MeditationJob.Type,Source:TaskSource.Job})
            TaskStart.End(w,id.Slot,TaskEnd.Done);
    }
    string Step(World w,CharacterId id,Disciple d)=>UseStep(w,id,d,d.FootworkMode);

    // Read the native escape and chase state. Never issue a movement order,
    // create a target, or spend qi on a normal walking, hauling or escort job.
    internal static int Motion(CharacterCold c) {
        if(c.Animal!=null || c.Departed || c.IsImprisoned || !c.CarriedBy.IsNone ||
           !c.Carrying.IsNone || c.OperateSite!=null || c.ActionWork!=null ||
           c.Medical is {Dead:true} or {Prone:true} or {LegsMessedUp:true} or {Incapacitated:true}) return 0;
        if(c.Fleeing) return 1;
        return c.InCombat && !c.PathFailed && (c.TargetFleeingTime>=.5f || c.Steer is {ChaseTarget:>=0})?2:0;
    }
    internal void AutoQinggong(World w,CharacterId id) {
        if(!w.Characters.IsAlive(id)) return;
        ref readonly var body=ref w.Characters.Previous[id.Slot];
        if(body.Dormant || body.Velocity.LengthSquared()<1 || w.Characters.Cold(id.Slot) is not {} c) return;
        int motion=Motion(c);
        if(motion==0 || swift.ContainsKey(id) || InEncounter(id) || Trained(w,id) is not {} d ||
           d.NextTechnique>w.Tick || d.FootworkMode!=0 && d.FootworkMode!=motion ||
           !d.CanSpend(Depth.StepCosts[d.FootworkMode])) return;
        UseStep(w,id,d,d.FootworkMode,motion);
    }
    string UseStep(World w,CharacterId id,Disciple d,int mode,int motion=0)
    {
        if(d.DantianDamage>=3) return Disciple.ShatteredNotice;
        var swallow=mode==0?d.Loadout().FirstOrDefault(a=>a.Form==2 && a.Pages>=2 &&
            (motion==0?d.AllowsPrimary(a):d.AllowsSpecial(a) &&
                Disciplines.Find(a.Design)?.Key==(motion==1?"skiff":"dust"))):default;
        if(mode==0 && swallow.Pages<2) return "Enable Passing Swallow and equip its art.";
        if(!d.MeetsChannel(Depth.StepNeeds[mode])) return "Required channel sealed.";
        if(w.Tick<d.NextTechnique || swift.ContainsKey(id)) return "Footwork recovering.";
        if(w.Characters.Previous[id.Slot].Dormant || w.Characters.Cold(id.Slot)?.Medical is {Dead:true} or {Prone:true} or {LegsMessedUp:true} or {Incapacitated:true}) return "Leg injury prevents footwork.";
        int cost=Depth.StepCosts[mode];
        if(!d.Spend(cost)) return $"Need {d.QiCost(cost)} available qi and healthy circulation.";
        int duration=(mode==0?4:mode==1?3+d.FocusLevel(6)/4:6)+(d.Sound(16)?1:0);
        bool tracks=SixTracks(w,id);
        if(tracks)duration++;
        int level=swallow.Level;
        d.NextTechnique=w.Tick+(long)Math.Ceiling(d.Recovery(8)/w.TickSeconds);
        int special=mode==0?motion:0;
        d.ShowForm(w.Tick,w.TickSeconds,special switch {1=>"Skiff Step / Slip the Bank",2=>"Dust Road / Close the Gap",_=>Depth.Steps[mode]},tracks?"Six Tracks +1s":"Footwork");
        d.CueArt=swallow;
        Flash(w,id,d,ArtMotion.Step);
        float run=special switch {1=>.4f+level*.04f,2=>.2f+level*.03f,_=>mode==1?.55f:mode==2?.15f:.25f+level*.05f};
        float combat=special switch {1=>.15f,2=>.24f+level*.04f,_=>mode==1?.08f:mode==2?.35f:.18f};
        d.FreeStep=mode!=0;
        var mod=w.Modifiers.ForCharacter(id);
        mod.Set(Footwork,ModifierTarget.Of(BodyNumber.RunSpeed),ModifierOp.Scale,run);
        mod.Set(Footwork,ModifierTarget.Of(BodyNumber.CombatMoveSpeed),ModifierOp.Scale,combat);
        swift[id]=w.Tick+(long)Math.Ceiling(duration/w.TickSeconds);
        if(mode==0) {
            d.FollowUp=true;
            d.LastDefenceForm=2;
            d.PracticeOne(swallow,1);
            Art.Apply(w,id,d);
        }
        return $"{d.LastMove} for {duration} seconds.";
    }
    void TrainingTick(World w)
    {
        // Stagger checks over 12 ticks rather than walking every roster every tick.
        for(int slot=(int)(w.Tick%12);slot<w.Characters.HighWater;slot+=12)
            if(w.Characters.Previous[slot].Alive) AutoQinggong(w,w.Characters.IdOf(slot));
        foreach(var id in onJob) {
            var c=Player(w,id)?w.Characters.Cold(id.Slot):null;
            if(c?.Running is not {Row:MeditationJob.Type,Source:TaskSource.Job} ||
                !c.Jobs.Exists(j=>j.Type==MeditationJob.Type) || !CanSit(w,id)) EndJob(w,id);
        }
        foreach(var (id,until) in swift) {
            if(!w.Characters.IsAlive(id)) { swift.Remove(id); continue; }
            var c=w.Characters.Cold(id.Slot)!;
            if(!w.Characters.Previous[id.Slot].Dormant && w.Tick<until && Trained(w,id) is {Policy:1 or 2,DantianDamage:<3,Injury:0} d && (d.FreeStep || d.FormLevel(2)>=0) && c.CarriedBy.IsNone && c.Medical is not ({Dead:true} or {Prone:true} or {LegsMessedUp:true} or {Incapacitated:true})) continue;
            if(c.Stats!=null) w.Modifiers.ForCharacter(id).RemoveAll(Footwork);
            swift.Remove(id);
        }
    }
}



