using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using Meitou.Simulation.Items;
using Meitou.Data.Fcs;
using Meitou.Data.World;

namespace FourGates;

// Meitou gives freestanding fixtures to the town faction, even when the
// placed record names a different sect. Correct only identified compound fixtures.
static class YardOwnership {
    internal static int Resolve(PopulationData data,TownBuilding b,int owner) {
        string? role=b.BuildingId switch {
            "898-gamedata.base"=>"forms-", "3461-otto.mod"=>"seat-",
            "43322-changes_otto.mod"=>"standard-", "896-gamedata.base"=>"stores-",
            "42309-Newwworld.mod"=>b.InstanceId.Contains("-yard-lamp-")?"lamp-":"light-", _=>null
        };
        if(role==null || !Grounds.Added(b.InstanceId) || b.IsShop || b.IsBar ||
           owner<0 || data.Relations.IsHuman(owner) || b.Destroyed)return owner;
        foreach(var order in Order.All) {
            if(!b.InstanceId.StartsWith("murim-"+order.Code+"-yard-"+role,StringComparison.Ordinal))continue;
            var town=data.Sites.FirstOrDefault(t=>t.Record.Id==order.Seat.town);
            if(town?.Record.Faction is not {} original || data.FactionIndex(original)!=owner ||
               data.FactionOfSite(town.Index)!=owner ||
               !town.Buildings.Any(x=>x.Key==b.Key && x.BuildingId==b.BuildingId && x.Position==b.Position) ||
               (role is "forms-" or "seat-" && Grounds.PracticeTown(b.Position,b.BuildingId)!=order.Seat.town))
                return owner;
            int faction=data.FactionIndex(order.Id);
            return faction>=0?faction:owner;
        }
        return owner;
    }
}
[HarmonyPatch(typeof(PopulationData),nameof(PopulationData.LevelOwnerOf))]
static class YardLevelOwner {
    static void Postfix(PopulationData __instance,TownBuilding __0,ref int __result) =>
        __result=YardOwnership.Resolve(__instance,__0,__result);
}
// Previous versions may have persisted the default town owner on the dummy.
[HarmonyPatch(typeof(FixtureRegistry),nameof(FixtureRegistry.SavedOwner))]
static class YardSavedOwner {
    static void Postfix(PopulationData __0,TownBuilding __1,ref int? __result) {
        if(__result is int owner)__result=YardOwnership.Resolve(__0,__1,owner);
    }
}

sealed partial class Path : IBedFilter,Meitou.Simulation.Ai.IIdleSeatFilter
{
    // Never infer rights from the visible name. Check both the placed building and
    // its current household. A sold, conquered or re-let home loses these privileges.
    internal static bool SunRank(string template,Disciple d) {
        if(d.Standing is <1 or >3) return false;
        var order=Array.Find(Order.All,o=>o.Id==d.SectId);
        if(order==null || !template.StartsWith("murim-"+order.Code+"-",StringComparison.Ordinal)) return false;
        template="murim-sun-"+template.Substring(order.Code.Length+7);
        return template switch {
            "murim-sun-inner"=>d.Standing>=2,
            "murim-sun-core"=>d.Standing==3,
            "murim-sun-elders"=>d.NpcOffice is 5 or 7 || d.Reigning,
            "murim-sun-leader"=>d.Reigning,
            "murim-sun-guard" or "murim-sun-northwatch" or "murim-sun-southwatch"=>d.NpcOffice>=4,
            "murim-sun-quarters" or "murim-sun-training" or "murim-sun-library" or
            "murim-sun-workshop" or "murim-sun-medicine" or "murim-sun-dining"=>true,
            _=>false
        };
    }
    static string? SunHome(World w,TownBuilding b) {
        if(!(Grounds.Added(b.InstanceId) || b.InstanceId.StartsWith(SunCompound.Prefix,StringComparison.Ordinal)) || b.Destroyed ||
           w.Fixtures.IsDestroyed(b) || w.Players.InnRentals.TenantOfSite(b.Key)>=0) return null;
        var template=w.Fixtures.ResidentsTemplate(b);
        if(template!=b.InstanceId.Replace("-yard-","-")) return null;
        return template;
    }
    static TownBuilding? SunProperty(World w,string room,int owner) {
        if(owner<0 || !room.Contains("-yard-",StringComparison.Ordinal) ||
           Places(w) is not {} data || owner>=data.Factions.Count || w.Fixtures.OwnerOf(room)!=owner) return null;
        int index=Array.FindIndex(Order.All,o=>o.Id==data.Factions[owner].Id);
        if(index<0 || SeatOf(data,index) is not {} town) return null;
        var house=town.Buildings.FirstOrDefault(b=>b.Key==room);
        return house!=null && SunHome(w,house)!=null?house:null;
    }
    static bool ProductionRoom(World w,TownBuilding b,Order order)=>
        w.Fixtures.ResidentsTemplate(b)==order.Chapter || SunHome(w,b) is {} key &&
        (key==Grounds.Template(order.Code,"medicine") || key==Grounds.Template(order.Code,"workshop") || key==Grounds.Template(order.Code,"library"));
    internal static int Tier(Fixture f)=>f.Kind!=FixtureKind.Training?0:f.RecordId switch {
        "898-gamedata.base" or "43868-rebirth.mod" or "2999-gamedata.base"=>1,
        "1893-gamedata.base" or "43872-rebirth.mod" or "3003-gamedata.base"=>2,
        "1896-gamedata.base" or "43873-rebirth.mod" or "3004-gamedata.base"=>3,
        _=>0
    };
    internal static int HallOwner(World w,string building)
    {
        if(string.IsNullOrEmpty(building)) return -1;
        int owner=w.Fixtures.OwnerOf(building);
        if(w.Players.InnRentals.TenantOfSite(building)>=0) return -1;
        bool hall=false;
        foreach(var f in w.Fixtures.OfBuilding(building)) {
            if(f.Kind==FixtureKind.Cage || f.Rack) return -1;
            if(Tier(f)==0) continue;
            if(f.Site>=0 && Places(w) is {} data && f.Site<data.Sites.Count) {
                var b=data.Sites[f.Site].Buildings.FirstOrDefault(x=>x.Key==building);
                if(b==null || b.IsShop || b.IsBar) return -1;
                string layout=b.InteriorLayout.ToLowerInvariant();
                if(layout.Contains("prison") || layout.Contains("police") || layout.Contains("throne") ||
                   layout.Contains("government") || layout.Contains("goverment") || layout.Contains("trashed")) return -1;
            }
            if(f.Owner<0 || owner>=0 && owner!=f.Owner) return -1;
            owner=f.Owner;
            hall=true;
        }
        return hall?owner:-1;
    }
    internal bool Member(World w,CharacterId id,int faction,int tier=1)
    {
        if(tier<1 || faction<0 || !Player(w,id) || Trained(w,id) is not {Standing:>=1 and <=3} d ||
           Places(w) is not {} data || faction>=data.Factions.Count || data.Factions[faction].Id!=d.SectId ||
           Order.Find(data.Db,d.SectId)==null || data.Relations.IsHostile(faction,w.Characters.Cold(id.Slot)!.Faction)) return false;
        if(d.Standing>=tier) return true;
        if(tier!=2 || d.Teacher==0 || !Guided(w,id,d)) return false;
        var elder=w.LastingIds.Find(new LastingId(d.Teacher));
        return w.Characters.Cold(elder.Slot) is {} c && c.Faction==faction && Skill(c)>=55;
    }
    internal bool TrainingAllowed(World w,CharacterId who,Fixture f)=>
        Tier(f)>0 && Trained(w,who)?.Censured(w)!=true && Member(w,who,f.Owner,Tier(f)) && HallOwner(w,f.Building)==f.Owner &&
        (SunProperty(w,f.Building,f.Owner)==null || Entry(w,who,f.Building,f.Owner));
    internal bool Entry(World w,CharacterId id,string room,int owner) {
        if(Trained(w,id)?.Censured(w)==true) return false;
        if(SunProperty(w,room,owner) is {} house)
            return Member(w,id,owner) && Trained(w,id) is {} d && !d.Censured(w) &&
                SunRank(w.Fixtures.ResidentsTemplate(house),d);
        if(HubDistrict.Lodging(w,room,owner)) return Member(w,id,owner) && Trained(w,id)?.Censured(w)!=true;
        if(owner<0 || HallOwner(w,room)!=owner) return false;
        foreach(var f in w.Fixtures.OfBuilding(room))
            if(Tier(f)>0 && Member(w,id,owner,Tier(f))) return true;
        return false;
    }
    string RoomStatus(World w,CharacterId id) {
        if(w.Sight.BuildingOf(id.Slot) is not {} room || Places(w) is not {} data) return "SECT HALL    /    MEMBERSHIP";
        int owner=w.Fixtures.OwnerOf(room);
        if(SunProperty(w,room,owner) is {} house)
            return house.Name+"   /   "+(Entry(w,id,room,owner)?"Authorized":"Restricted");
        owner=HallOwner(w,room);
        if((uint)owner>=data.Factions.Count || Order.Find(data.Db,data.Factions[owner].Id) is not {} sect)
            return "SECT HALL    /    MEMBERSHIP";
        return sect.Name+" Hall   /   "+(Entry(w,id,room,owner)?"Authorized":"No permission");
    }
    internal bool HallAllowed(World w,int slot,int witness) {
        var room=w.Sight.BuildingOf(slot);
        return room!=null && Entry(w,w.Characters.IdOf(slot),room,witness);
    }
    internal bool Dorm(World w,CharacterId id,Fixture f)=>f.Kind==FixtureKind.Bed && !f.Rack &&
        w.Players.InnRentals.TenantOfSite(f.Building)<0 && Entry(w,id,f.Building,f.Owner);
    // Search and home claims should leave treatment beds free. Explicit
    // use-bed orders target their fixture directly and still pay normally.
    // Stock 0.53 dispatches IdleSeatAsk only for chairs and thrones.
    // Its existing idle selector also handles dummy claims before that filter.
    [HarmonyPatch]
    static class IdleDummy {
        static MethodBase TargetMethod()=>AccessTools.Method(typeof(World).Assembly.GetType("Meitou.Simulation.Ai.IdleSeatPolicy"),"Allows");
        static void Postfix(World __0,CharacterId __1,TownBuilding __2,HomeSpot __3,ref bool __result) {
            if(!__result || __3.Kind!=HomeSpotKind.Training || !__2.Key.Contains("-yard-") ||
               __0.SystemOf<Path>() is not {} path || !path.residents.TryGetValue(__1,out var r) ||
               r.D.Standing<1 || Player(__0,__1)) return;
            if(!YardChoice(__0,r.D,__2.Key)) { __result=false; return; }
            foreach(var f in __0.Fixtures.OfBuilding(__2.Key))
                if(f.Position==__3.Position && Tier(f)>0) {
                    __result=f.Owner==r.Faction && Tier(f)<=r.D.Standing;
                    return;
                }
        }
    }
    public bool Allows(World w,in Meitou.Simulation.Ai.IdleSeatAsk ask) {
        if(!ask.Allowed || !ask.Building.Contains("-yard-") ||
           !residents.TryGetValue(ask.Character,out var r) || r.D.Standing<1 || Player(w,ask.Character)) return ask.Allowed;
        return YardChoice(w,r.D,ask.Building);
    }
    public bool Allows(World w,in BedAsk ask) {
        var bed=w.Fixtures.Find(ask.Bed);
        // Keep the native home bed and treatment/rescue decisions. Restrict
        // voluntary visits to another house only while fit and off duty.
        if(bed!=null && ask.Allowed && bed.Building.Contains("-yard-") &&
           residents.TryGetValue(ask.Sleeper,out var r) && r.D.Standing>0 &&
           w.Characters.Cold(ask.Sleeper.Slot) is {IsPlayer:false} sleeper &&
           !ProtectedStaff(sleeper) && OffDuty(sleeper) && sleeper.Ai?.Squad.Ai?.Home is {} home &&
           home.Key!=bed.Building && sleeper.Ai.Squad.HomeBuilding?.Key!=bed.Building &&
           sleeper.Ai.Squad.Ai.OwnHome?.Key!=bed.Building &&
           !YardChoice(w,r.D,bed.Building)) return false;
        return bed?.RecordId!="murim-bath" && (ask.Allowed || bed!=null && Dorm(w,ask.Sleeper,bed));
    }
}

// Only the two dialogue checks use this answer. Keep the real owner on the fixture and machine.
[HarmonyPatch(typeof(DialogueSystem),"TrainingDummyOwner")]
static class LawfulTraining
{
    static void Postfix(World __0,int __1,ref int __result) {
        if(__result>=0 && __0.Characters.Cold(__1) is {IsPlayer:true,OperateSite:{} site} &&
           __0.Fixtures.Find(site) is {} f && f.Owner==__result &&
           __0.SystemOf<Path>()?.TrainingAllowed(__0,__0.Characters.IdOf(__1),f)==true) __result=-1;
    }
}
[HarmonyPatch(typeof(CrimeSystem),"Trespasses")]
static class HallEntry
{
    static void Postfix(World __0,int __1,int __2,ref bool __result) {
        if(__result && __0.SystemOf<Path>()?.HallAllowed(__0,__2,__0.Characters.Cold(__1)?.Faction??-1)==true) __result=false;
    }
}
[HarmonyPatch]
static class HallWelcome
{
    static IEnumerable<MethodBase> TargetMethods(){
        var type=typeof(World).Assembly.GetType("Meitou.Simulation.Perception.SightCrimes",true)!;
        yield return AccessTools.Method(type,"HomeIntruder");
        yield return AccessTools.Method(type,"TownIntruder");
    }
    static void Postfix(World __0,CharacterCold __3,int __4,ref bool __result) {
        if(__result && __0.SystemOf<Path>()?.HallAllowed(__0,__4,__3.Faction)==true) __result=false;
    }
}
// Cost is faction-wide. Only adjust the payment for a specific sleeper.
[HarmonyPatch(typeof(BedSystem),"Pay")]
static class Dormitory
{
    static void Prefix(World __0,int __1,Fixture __2,ref int __3) {
        if(__3!=0 && __0.Characters.Cold(__1) is {IsPlayer:true} c && c.Carrying.IsNone &&
           __0.SystemOf<Path>()?.Dorm(__0,__0.Characters.IdOf(__1),__2)==true) __3=0;
    }
}
