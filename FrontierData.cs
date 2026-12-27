using Meitou.Modding;
using Meitou.Data.Gameplay;
using Meitou.Data.Fcs;
using System.Collections.Generic;
namespace FourGates;

static class Frontiers {
    internal static string Courier(Order o)=>"murim-"+o.Code+"-courier";
    // The saved replacementTown must name a real record. Keep each existing
    // world-state variant's residents, buildings, name and vendor references.
    static void Versions(ModDataContext context,Order o) {
        var todo=new Queue<string>();
        var seen=new HashSet<string>();
        todo.Enqueue(o.Seat.town);
        while(todo.Count!=0 && seen.Count<24) {
            string source=todo.Dequeue();
            if(!seen.Add(source) || context.Data.Find(source) is not {Type:FcsRecordType.Town} original) continue;
            foreach(var child in original.GetReferences("override town")) todo.Enqueue(child.TargetStringId);
            for(int i=0;i<=Order.All.Length;i++) {
                string owner=i==Order.All.Length?FactionData.PlayerId:Order.All[i].Id;
                if(context.Data.Find(owner)?.Type!=FcsRecordType.Faction) continue;
                var town=original.ToFcsRecord();
                town.Name=Gazette.Adapt(town.Name);
                town.StringId="murim-seat-"+o.Code+"-"+i+"-"+source;
                town.References["faction"]=new(){new(owner,0,0,0)};
                if(source==o.Seat.town) {
                    if(!town.References.ContainsKey("residents")) town.References["residents"]=new();
                    town.References["residents"].Add(new(o.Chapter,1,o.ChapterPriority,0));
                }
                context.Apply(town);
            }
        }
    }
    internal static void Edit(ModDataContext context) {
        foreach(var o in Order.All) {
            // A local council keeps the native NPC platoons, vendors and their homes together.
            if(context.Data.Find("51707-rebirth.mod") is {} drifters) {
                var locals=drifters.ToFcsRecord();
                locals.StringId="murim-council-"+o.Code;
                locals.Name=o.Seat.city+" Residents";
                locals.References.Remove("relations");
                context.Apply(locals);
            }
            var (town,source,_)=o.Seat;
            if(context.Data.Find(town)==null || context.Data.Find(source) is not {} npc || npc.GetBool("unique")) continue;
            var courier=npc.ToFcsRecord();
            courier.StringId=Courier(o);
            courier.Name=o.Name+" Courier";
            Culture.Dress(context,o,courier);
            courier.Bools["unique"]=false;
            courier.References.Remove("bounties");
            context.Apply(courier);
            Versions(context,o);
        }
    }
}
