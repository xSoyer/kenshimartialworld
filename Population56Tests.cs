using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Simulation.Factions;

namespace FourGates;

static class Population56Tests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        const string prefix="murim-road-";
        var people=db.OfType(FcsRecordType.Character).Where(r=>r.StringId.StartsWith(prefix) && !r.StringId.EndsWith("-walker")).ToArray();
        var squads=db.OfType(FcsRecordType.SquadTemplate).Where(r=>r.StringId.StartsWith(prefix) && (r.StringId.EndsWith("-guest") || r.StringId.EndsWith("-route"))).Select(SquadTemplate.From).ToArray();
        var towns=db.OfType(FcsRecordType.Town).Select(TownData.From).ToArray();
        check(people.Length==16 && squads.Length==21,"sixteen roles and twenty-one road companies");
        foreach(var npc in people) {
            check(npc.GetInt("NPC class")== (int)FundamentalType.Adventurer &&
                npc.GetBool("unique")== (npc.StringId is "murim-road-lin" or "murim-road-qiao" or "murim-road-elder" or "murim-road-fence" or "murim-road-lot"),"independent traveller "+npc.Name);
            foreach(var group in new[]{"clothing","weapons","inventory","color"})
                check(npc.GetReferences(group).All(r=>db.Find(r.TargetStringId)!=null),"existing "+group+" for "+npc.Name);
        }
        foreach(var squad in squads) {
            bool route=squad.Id.EndsWith("-route");
            var locations=towns.Where(t=>(route?t.RoamingSquads:t.BarSquads).Any(x=>x.Id==squad.Id && x.V0==1 && (route || x.V1==100))).ToArray();
            check(locations.Length==(route || squad.Id=="murim-road-physician-guest"?2:1),"independent placement "+squad.Name);
            check(squad.Faction=="51707-rebirth.mod" && squad.DontMultiply && !squad.RoamingMilitary &&
                squad.AiPackages.Count==1 && db.Find(squad.AiPackages[0].Id)?.Type==FcsRecordType.AiPackage,"neutral native AI "+squad.Name);
            var plan=SquadFactory.Plan(db,squad,3,234,2468);
            check(plan.Problems.Count==0 && plan.TotalMembers==(squad.Squad.Count==0?1:2),"native squad plan "+squad.Name+" "+string.Join("/",plan.Problems));
            if(route) check(!db.Find(squad.Leader!.Value.Id)!.GetBool("unique"),"routes cannot repopulate unique people");
        }
        foreach(string seller in new[]{"fence","lot","bookseller"})
            check(db.Find(prefix+seller)!.GetReferences("inventory").Count(r=>r.TargetStringId.StartsWith("murim-folio-"))==(seller=="fence"?2:1),"physical manual on "+seller);
        var heng=TownData.From(db.Find("1074-gamedata.base")!);
        check(heng.BarSquads.Count(x=>x.Id.StartsWith(prefix))==2 && heng.Residents.Count>0,"both courtyards at Heng alongside native shops");
        check(db.Find(prefix+"physician")!.GetReferences("inventory").Count==4,"medical supplies in native inventory");
        check(db.Find(prefix+"elder")!.GetInt("combat stats")==74,"rare elder");
    }
}
