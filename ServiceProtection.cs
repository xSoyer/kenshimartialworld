using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.World;

namespace FourGates;

static class ServiceProtection {
    // Apply to the shared overload: level interiors, population and save rebuilding must agree.
    internal static void Install() {
        var owner=new Harmony("fourgates.hall.services");
        var target=AccessTools.Method(typeof(ResidentHomes),nameof(ResidentHomes.Assign),
            [typeof(GameDatabase),typeof(TownData),typeof(FactionData),typeof(IReadOnlyList<TownBuilding>),
             typeof(string),typeof(IReadOnlySet<string>),typeof(Predicate<SquadTemplate>)]);
        if(Harmony.GetPatchInfo(target)?.Owners.Contains(owner.Id)!=true)
            owner.Patch(target,postfix:new HarmonyMethod(typeof(ServiceProtection),nameof(Protect)));
    }

    const string Quarters="murim-sun-quarters";
    static bool Yard(TownBuilding b)=>b.InstanceId.StartsWith(SunCompound.Prefix,StringComparison.Ordinal);
    static void Protect(GameDatabase __0,TownData __1,FactionData? __2,IReadOnlyList<TownBuilding> __3,
        string? __4,IReadOnlySet<string>? __5,Predicate<SquadTemplate>? __6,
        ref List<(TownBuilding Building,SquadTemplate Template)> __result) {
        if(__2==null) return;
        var town=__1;
        var sect=Order.All.FirstOrDefault(s=>s.Seat.town==town.Id);
        // Allocate all existing homes first, with the same input and order as 0.76.
        // Only then append the residential extension to the town.
        if(sect!=null && Grounds.For(sect.Code) is {} site && __3.Any(b=>b.InstanceId.StartsWith(site.Prefix,StringComparison.Ordinal))) {
            var old=__3.Where(b=>!b.InstanceId.StartsWith(site.Prefix,StringComparison.Ordinal)).ToArray();
            __result=ResidentHomes.Assign(__0,town,__2,old,__4,__5,__6);
            if(!town.Residents.Any(r=>r.Id==sect.Chapter && r.V0>0)) return;
            foreach(var pad in site.Homes) {
                var spec=SunHomes.Spec(pad.Role);
                var b=__3.FirstOrDefault(x=>x.InstanceId==site.Prefix+pad.Role && x.BuildingId==spec.Model);
                if(b==null || !b.CanHouse || __4!=null && b.OwnerFactionId==__4 || __5?.Contains(b.Key)==true ||
                   __0.Find(Grounds.Template(sect.Code,pad.Role)) is not {} rec) continue;
                var home=SquadTemplate.From(rec);
                if(__6?.Invoke(home)!=false && b.InteriorLayouts.Contains(home.LayoutInterior)) __result.Add((b,home));
            }
            return;
        }
        if(sect?.Code is not ("sun" or "mist" or "chain" or "iron")) return;
        if(sect==null || !town.Residents.Any(r=>r.Id==sect.Chapter && r.V0>0)) return;
        bool sun=sect.Code=="sun";
        var ordinary=town with {Residents=town.Residents.Where(r=>r.Id!=sect.Chapter && r.Id!=Quarters).ToArray()};
        // Calling Assign without this chapter short-circuits this hook. All original services keep
        // the exact buildings that stock assignment picks, including each individual inn.
        var stock=ResidentHomes.Assign(__0,ordinary,__2,sun?__3.Where(b=>!Yard(b)).ToArray():__3,__4,__5,__6);
        bool Available(TownBuilding b)=>b.CanHouse && (__4==null || b.OwnerFactionId!=__4) && __5?.Contains(b.Key)!=true;
        void Reserve(string id,TownBuilding? b) {
            if(b==null || !Available(b) || __0.Find(id) is not {} record) return;
            var t=SquadTemplate.From(record);
            if(__6?.Invoke(t)==false || !b.InteriorLayouts.Contains(t.LayoutInterior)) return;
            stock.RemoveAll(p=>p.Building.Key==b.Key);
            stock.Add((b,t));
        }
        if(sun) {
            Reserve(sect.Chapter,__3.FirstOrDefault(b=>b.InstanceId==SunCompound.Hall));
            Reserve(Quarters,__3.FirstOrDefault(b=>b.InstanceId==SunCompound.Quarters));
            SunHomes.Assign(__0,__3,Reserve);
        } else if(sect.Code=="iron") {
            // Restore the derelict tower instead of displacing police and guild merchants.
            Reserve(sect.Chapter,stock.FirstOrDefault(p=>p.Building.Key=="12.35:508-rebirth-INGAME" &&
                p.Template.Id=="44421-rebirth.mod" && p.Template.BuildingRuined).Building);
        } else if(sect.Code=="chain") {
            // The chapter already occupies a hydroponics site. Keep that address without
            // letting the changed priority order swap an adventure shop with another farm.
            var farm=stock.FirstOrDefault(p=>p.Building.Key=="43.45:19-rebirth-INGAME" &&
                p.Template.Id=="50508-rebirth.mod").Building;
            Reserve(sect.Chapter,farm);
        } else {
            // The old pick consumed one of Mongrel's three bars. Only a residential Y-House
            // qualifies. Never fall back to a bar, shop, occupied guardhouse or player property.
            var residence=stock.FirstOrDefault(p=>p.Building.BuildingId=="3809-TwoStorey.mod" &&
                p.Template.Id=="42058-rebirth.mod").Building;
            Reserve(sect.Chapter,residence);
        }
        // Population uses housing order as part of squad seeds. Preserve existing template
        // indices where possible and append restored or newly constructed homes.
        var final=new List<(TownBuilding Building,SquadTemplate Template)>();
        foreach(var home in __result) {
            int i=stock.FindIndex(p=>p.Template.Id==home.Template.Id && p.Building.Key==home.Building.Key);
            if(i<0) i=stock.FindIndex(p=>p.Template.Id==home.Template.Id);
            if(i<0) continue;
            final.Add(stock[i]);
            stock.RemoveAt(i);
        }
        final.AddRange(stock);
        __result=final;
    }

    // Residential Y-House: keep the sleeping wing, replace loose kitchen clutter and
    // the central dining group, and keep the entry stem clear for pedestrians.
    internal static IEnumerable<LayoutItem> YHouse(IEnumerable<LayoutItem> items,GameDatabase db) {
        var original=items.ToArray();
        var anchor=original.FirstOrDefault(i=>i.InstanceId=="148388-base-INGAME");
        if(anchor==null) return original;
        var keep=original.Where(i=>i.Floor!=0 || i.InstanceId.Split('-')[0] is not
            ("148334" or "148336" or "148338" or "148340" or "148342" or "148344" or "148346" or "148348"
            or "148350" or "148352" or "148354" or "148358" or "148360" or "148362" or "148388" or "148391"
            or "148394" or "148397" or "148400" or "148403" or "148406")).ToList();
        const float side=MathF.PI/2;
        void Add(string id,int x,int z,float yaw=0) {
            keep.Add(new LayoutItem("murim-mist-y-"+id+"-"+keep.Count,db.Find(id)!,
                new Vector3(x,anchor.Position.Y,z),Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw)));
        }
        Add("murim-hall-nursery",129,-107);
        Add("murim-hall-alchemy",153,-88);
        Add("murim-hall-furnace",174,-61);
        Add("murim-bath",125,-58,side);
        Add("murim-hall-tailor",-15,-35,side);
        Add("murim-hall-scribe",-15,-5,side);
        Add("898-gamedata.base",-15,28);
        Add("898-gamedata.base",-15,54);
        Add(Workshop.Cushion,33,38);
        Add(Workshop.Cushion,60,38);
        Add(Workshop.ElderSeat,33,65);
        Add(Workshop.LeaderSeat,59,65);
        return keep;
    }
}
