using System;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Game.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Player;
using Meitou.Game.Host.Input;

namespace FourGates;

// The level's saved name may still say "Small Shack" after a chapter moves in.
// Match only actual resident chapters and respect explicit building renames.
[HarmonyLib.HarmonyPatch]
static class ChapterSign
{
    static System.Reflection.MethodBase TargetMethod()=>HarmonyLib.AccessTools.Method(
        typeof(Meitou.Modding.ModFrame).Assembly.GetType("Meitou.Game.Host.WorldSync.BuildingSync",true)!,"WorldBuildingName");
    static void Postfix(Meitou.Data.World.TownBuilding? __4,string? __6,ref (string Name,string? Type) __result)
    {
        if(__4 is not {Destroyed:false} building || !string.IsNullOrEmpty(__6) ||
           building.ResidentsTemplate is not {} key || !key.StartsWith("murim-",StringComparison.Ordinal)) return;
        foreach(var order in Order.All) if(order.Chapter==key) {
            string name=order.Name+" Hall";
            if(__result.Name!=name) __result=(name,__result.Type??__result.Name);
            break;
        }
    }
}

sealed partial class Path
{
    long surveyTick=-1;
    Territory[] survey=Array.Empty<Territory>();
    int surveyFaction=-1;
    internal Territory[] Territories(World w,int faction=-1) {
        if(faction<0) faction=w.Player.Faction;
        if(faction!=surveyFaction) { surveyTick=-1; surveyFaction=faction; }
        if(w.Tick>=surveyTick && w.Tick-surveyTick<15 && surveyTick>=0) return survey;
        surveyTick=w.Tick;
        if(Places(w) is not {} map || !Campaign(map)) return survey=Array.Empty<Territory>();
        var seats=new List<Territory>();
        for(int i=0;i<Order.All.Length;i++) {
            var site=SeatOf(map,i);
            if(site==null) continue;
            int owner=map.FactionOfSite(site.Index);
            if(!map.Relations.Knows(owner)) continue;
            bool home=owner==faction;
            var order=Order.All[i];
            var name=w.Players.Of(owner)?.FactionName??map.FactionRecord(owner).Name;
            var hall=site.Buildings.FirstOrDefault(b=>w.Fixtures.ResidentsTemplate(b)==order.Chapter && !b.Destroyed);
            var pos=hall?.Position??site.Position;
            seats.Add(new(i,site.Index,new(pos.X,pos.Z),site.Position,site.Town.Name,name??"Home school",home,
                map.Relations.IsHostile(owner,faction),ConquestStatus(w,i)){Building=hall?.Position,BuildingKey=hall?.Key});
        }
        return survey=seats.ToArray();
    }
}
sealed record Territory(int School,int Site,Vector2 Hall,Vector3 Centre,string City,string Owner,bool Home,bool Enemy,string Status)
{
    public Vector3? Building {get;init;}
    public string? BuildingKey {get;init;}
    internal string HallName=>Home?Owner+" Hall":Order.All[School].Name+" Hall";
    bool Known(WorldSnapshot snap)=>Home || (uint)Site<snap.Towns.Count && (snap.Towns[Site]&TownKnowledge.Discovered)!=0;
    Vector4 Ink=>Home?new(.35f,.97f,.76f,1):Enemy?new(1,.39f,.25f,1):new(1,.8f,.42f,1);
    internal static IEnumerable<Territory> Visible(WorldSnapshot s)=>
        (s.MurimRealm()?.Seats??Array.Empty<Territory>()).Where(x=>x.Known(s));
    internal static void Register(UiRegistration r) {
        static string? Task(WorldSnapshot s,Territory x)=>s.MurimJournal() is {} j &&
            j.FieldTarget==x.School && s.Characters.Any(c=>c.Selected && c.Id==j.Who)?j.FieldOrder:null;
        r.AddMapMarkers(ctx=>Visible(ctx.Snapshot).Select(x=>{
            string? task=Task(ctx.Snapshot,x);
            string label=x.Building!=null?x.HallName:x.Owner;
            return new UiMapMarker(x.Hall,"SmallPlace",task==null?x.Ink:new Vector4(.45f,.9f,1,1),
                task!=null?"Mission / "+label:x.Building!=null || x.Home?label:null,
                x.City+"   /   "+label+"\n"+(task==null?"":task+"\n")+x.Status+"\nCtrl + click for hall directions",
                x.Home || task!=null?0:1,.85f);
        }));
        r.AddTownPanelLines(ctx=>{
            var lines=new List<UiTownLine>();
            foreach(var seat in Visible(ctx.Snapshot).Where(x=>Vector3.DistanceSquared(x.Centre,ctx.Town.Position)<100*100)) {
                if(seat.Home) lines.Add(new UiTownLine("Sect",seat.Owner,seat.Status));
                if(Task(ctx.Snapshot,seat) is {} task) lines.Add(new UiTownLine("Mission",seat.HallName,task));
            }
            return lines.ToArray();
        });
        r.AddMapInput(e=>{
            if(!e.Ctrl || e.Kind!=UiMapInputKind.Press || e.Button!=MouseButton.Left || e.View is not {} map) return false;
            var seat=Visible(e.Snapshot).Where(x=>x.Home || map.Level>=1)
                .OrderBy(x=>Vector2.DistanceSquared(map.WorldToScreen(x.Hall),e.Point)).FirstOrDefault();
            if(seat==null || Vector2.Distance(map.WorldToScreen(seat.Hall),e.Point)>18*map.UiScale) return false;
            var c=e.Snapshot.Characters.FirstOrDefault(x=>x.Selected && x.IsPlayer);
            if(c==null) return false;
            e.Enqueue(new Intent(c.Id,Move.Visit,0){Page=seat.School,Tick=e.Tick});
            return true;
        });
    }
}
