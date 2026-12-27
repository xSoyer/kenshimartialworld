using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Locks;
namespace FourGates;

internal static class HubDistrict {
    internal const string Quarters="murim-eclipse-quarters", Clinic="murim-eclipse-infirmary";
    const string Longhouse="20.32:20-Newwworld-INGAME", StormHouse="20.32:30-Newwworld-INGAME";
    const string Hub="18919-Newwworld.mod", EmptyRuin="44421-rebirth.mod";

    // The same membership and suspension rules as hall beds, but only inside a
    // dedicated residence that still belongs to its founding sect in this save.
    internal static bool Lodging(World w,string room,int owner) {
        if(owner<0 || string.IsNullOrEmpty(room) || w.Fixtures.OwnerOf(room)!=owner ||
           w.Players.InnRentals.TenantOfSite(room)>=0 ||
           w.SystemOf<PopulationSystem>()?.Data is not {} data || owner>=data.Factions.Count ||
           data.IsPlayerFaction(w,owner) || Order.Find(data.Db,data.Factions[owner].Id) is not {} sect ||
           sect.Code is not ("eclipse" or "sun")) return false;
        foreach(var bed in w.Fixtures.OfBuilding(room)) {
            if(bed.Kind!=FixtureKind.Bed || bed.Owner!=owner || bed.Rack ||
               (uint)bed.Site>=data.Sites.Count) continue;
            var site=data.Sites[bed.Site];
            if(site.Record.Id!=sect.Seat.town) return false;
            var home=site.Buildings.FirstOrDefault(x=>x.Key==room);
            if(home==null || home.IsShop || home.IsBar || w.Fixtures.IsDestroyed(home)) return false;
            var expected=sect.Code=="sun"?"murim-sun-quarters":
                room==Longhouse?Quarters:room==StormHouse?Clinic:null;
            return expected!=null && w.Fixtures.ResidentsTemplate(home)==expected;
        }
        return false;
    }
    internal static void Edit(ModDataContext context,Order s) {
        if(s.Code!="eclipse" || context.Data.Find(Hub)==null) return;
        void Home(string key,string name,string layout,string model,bool occupied) {
            var t=context.Add(key,FcsRecordType.SquadTemplate,name);
            t.Strings["building name"]=name;
            t.Strings["layout interior"]=layout;
            t.Bools["public day"]=true;
            t.Bools["public night"]=!occupied;
            t.Bools["sell home"]=false;
            t.Bools["dont multiply"]=true;
            t.References["faction"]=new(){new(s.Id,0,0,0)};
            t.References["building"]=new(){new(model,0,0,0)};
            if(!occupied) return;
            t.References["leader"]=new(){new(s.Junior,1,100,0)};
            t.References["squad"]=new(){new(s.Junior,5,5,0)};
            t.References["AI packages"]=new(){new("2823-gamedata.base",0,0,0)};
        }
        Home(Quarters,"Eclipsed Sun Disciple Quarters","Barracks","4028-TwoStorey.mod",true);
        Home(Clinic,"Eclipsed Sun Infirmary","Hospital","3384-TwoStorey.mod",false);

        // Let native residents pick first. Never compete for properties, even if one
        // of these two shells is already owned and the other is unavailable.
        var assign=AccessTools.GetDeclaredMethods(typeof(ResidentHomes)).Single(m=>m.Name=="Assign" && m.GetParameters().Length==7);
        var hook=new Harmony("fourgates.eclipse.district");
        if(Harmony.GetPatchInfo(assign)?.Owners.Contains(hook.Id)!=true)
            hook.Patch(assign,postfix:new HarmonyMethod(typeof(HubDistrict),nameof(House)));
    }
    static void House(GameDatabase __0,TownData __1,Predicate<SquadTemplate>? __6,
                      List<(TownBuilding Building,SquadTemplate Template)> __result) {
        if(__1.Id!=Hub || !__1.Residents.Any(r=>r.Id=="murim-eclipse-chapter") ||
           !__result.Any(h=>h.Template.Id=="murim-eclipse-chapter")) return;
        for(int i=0;i<__result.Count;i++) {
            var (b,old)=__result[i];
            if(old.Id!=EmptyRuin || !old.BuildingRuined || b.IsBar || b.IsShop) continue;
            string? key=b.Key switch {
                Longhouse when b.BuildingId=="4028-TwoStorey.mod"=>Quarters,
                StormHouse when b.BuildingId=="3384-TwoStorey.mod"=>Clinic,
                _=>null
            };
            if(key==null || __0.Find(key) is not {} record) continue;
            var t=SquadTemplate.From(record);
            if(b.InteriorLayouts.Contains(t.LayoutInterior) && __6?.Invoke(t)!=false)
                __result[i]=(b,t);
        }
    }
}
