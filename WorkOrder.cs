using System;
using System.Collections.Generic;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Player;
using Meitou.Simulation.Movement;

namespace FourGates;

// Single-use work is a player order. Its progress belongs to the discipline,
// while Meitou owns interruption, priority and yielding to the next order.
sealed class WorkOrder : IOrderOwner {
    public const TaskType Study=(TaskType)7422, Gather=(TaskType)7423, Batch=(TaskType)7424,
        Copy=(TaskType)7426, Bath=(TaskType)7427;
    static readonly WorkOrder instance=new();
    public int SaveKind(OrderEntry entry)=>-1; // active sessions are transient, like their ingredients checks
    public OrderCheck CanRun(World w,int slot,OrderEntry order) =>
        w.Characters.Cold(slot) is {IsPlayer:true,InCombat:false,IsImprisoned:false} c &&
        c.CarriedBy.IsNone && c.Medical is not ({Incapacitated:true} or {Dead:true}) ? OrderCheck.Run : OrderCheck.Gone;
    public void Start(World w,int slot,OrderEntry order) =>
        TaskStart.Start(w,slot,new TaskRequest(CharacterTask.Idle,order.Row,TaskSource.Order));
    internal static bool Active(World w,CharacterId id,TaskType row) =>
        w.Characters.IsAlive(id) && w.Characters.Cold(id.Slot) is {Running:{Source:TaskSource.Order} run,OrderQueue.Front:{} front}
        && front.Owner==instance && front.Row==row && run.Row==row && PlayerOrders.Runs(w,id.Slot,front);
    internal static bool Begin(World w,CharacterId id,TaskType row) {
        var entry=new OrderEntry(row,instance);
        if(PlayerOrders.CanRun(w,id.Slot,entry).Verdict!=OrderVerdict.Run) return false;
        PlayerOrders.Give(w,id.Slot,entry,false);
        return Active(w,id,row);
    }
    internal static void Finish(World w,CharacterId id,TaskType row) {
        if(Active(w,id,row)) TaskStart.End(w,id.Slot,TaskEnd.Done);
    }
}

sealed partial class Path {
    // Only clear bars we published. Another mod may own the current value.
    readonly Dictionary<CharacterId,TaskBar> ownBars=new();
    void HideWork(World w,CharacterId id) {
        if(ownBars.Remove(id,out var bar) && w.Characters.IsAlive(id) &&
            w.Characters.Cold(id.Slot) is {} c && c.ModTaskBar==bar) c.ModTaskBar=null;
    }
    void ShowWork(World w,CharacterId id,string caption,float progress) {
        // Native overhead bars are drawn for every visible actor, including NPCs.
        if(!Player(w,id)) { HideWork(w,id); return; }
        var c=w.Characters.Cold(id.Slot)!;
        if(c.ModTaskBar is {} old && (!ownBars.TryGetValue(id,out var ours) || ours!=old)) return;
        c.ModTaskBar=ownBars[id]=new TaskBar(caption,Math.Clamp(progress,0,1));
    }
    // Machine jobs live in Meitou's production queue, outside the portable harvest loop.
    readonly Dictionary<CharacterId,(long tick,string site,TaskBar bar)> benchBars=new();
    internal void MachineProgress(World w,Meitou.Simulation.Production.Machine machine,int product){
        var id=machine.Smith;
        if(!Player(w,id) || w.Characters.Cold(id.Slot) is not {} c || c.OperateSite!=machine.Site ||
            machine.Craft is not {Queue.Count:>0} q || product<1 || PersonalQueue(machine)) return;
        var job=q.Queue[0];
        var caption=q.Queue.Count>1?$"{SupplyNames[product]} ({q.Queue.Count} left)":SupplyNames[product];
        ShowWork(w,id,caption,job.Progress);
        if(ownBars.TryGetValue(id,out var bar) && c.ModTaskBar==bar)
            benchBars[id]=(w.Tick,machine.Site,bar);
    }
    internal void ClearBenchBars(World w){
        foreach(var (id,entry) in benchBars){
            if(entry.tick==w.Tick && w.Characters.IsAlive(id) && w.Characters.Cold(id.Slot)?.OperateSite==entry.site) continue;
            if(ownBars.TryGetValue(id,out var bar) && bar==entry.bar)HideWork(w,id);
            benchBars.Remove(id);
        }
    }
    void StopPractice(World w,CharacterId id) {
        if(onJob.Contains(id)) EndJob(w,id);
        FinishMeditation(w,id); if(practice.Remove(id)) WorkOrder.Finish(w,id,MeditationJob.Type);
        HideWork(w,id);
    }
    void StopStudy(World w,CharacterId id) {
        if(!lessons.Remove(id)) return;
        WorkOrder.Finish(w,id,WorkOrder.Study);
        HideWork(w,id);
    }
    void StopHarvest(World w,CharacterId id) {
        if(!gathering.Remove(id,out var h)) return;
        WorkOrder.Finish(w,id,h.Bench==null?WorkOrder.Gather:WorkOrder.Batch);
        HideWork(w,id);
    }
    void InterruptWork(World w,CharacterId id) {
        StopInstruction(w,id);
        StopPractice(w,id);
        StopStudy(w,id);
        StopDesk(w,id);
        StopHarvest(w,id);
    }
    void HarvestBar(World w,CharacterId id,Harvest h) {
        if(h.Crop<0) return;
        int count=h.Mill?.Craft?.Queue.Count??0;
        ShowWork(w,id,count>1?$"{SupplyNames[h.Crop]} ({count} left)":SupplyNames[h.Crop],h.Fraction(w));
    }
}

// Released 0.38 clients only display the name of recurring jobs. Newer
// engines can supply the name themselves. Never override their answer.
[HarmonyLib.HarmonyPatch(typeof(AiSystem),"ModJobText")]
static class OrderGoal {
    static void Postfix(CharacterCold __0,IReadOnlyDictionary<TaskType,string>? __1,ref string? __result) {
        if(__result==null && __0.Running is {Source:TaskSource.Order} task && __0.OrderQueue.Front?.Owner is WorkOrder)
            __result=__1?.GetValueOrDefault(task.Row);
    }
}
