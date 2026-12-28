using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Simulation.Saving;
using Meitou.Simulation.Population;
using Meitou.Data.World;
using Meitou.Data.Gameplay.Construction;
using Meitou.Simulation.Production;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Game.Ui;
using Meitou.Simulation.Player;
using Meitou.Simulation.Ai;
using Meitou.Data.Gameplay.Ai;

namespace FourGates;

static class HallFurnishing {
    // Housing is resolved before Initialize. Both renderer and population use this overload.
    static WorldLevelData? levels;
    internal static void Install() {
        var hook=new Harmony("fourgates.hallwork");
        var items=AccessTools.Method(typeof(BuildingLayouts),"Items",[typeof(GameRecord),typeof(BuildingPlacement)]);
        if(Harmony.GetPatchInfo(items)?.Owners.Contains(hook.Id)==true) return;
        SunCompound.Install();
        ServiceProtection.Install();
        hook.Patch(AccessTools.Method(typeof(ResidentRuins),"Apply"),
            prefix:new HarmonyMethod(typeof(HallFurnishing),nameof(PlaceCampus)),postfix:new HarmonyMethod(typeof(HallFurnishing),nameof(Housed)));
        // Both readers need the same layout before any navigation tiles or residents are built.
        hook.Patch(AccessTools.Method(typeof(SaveNavSeed),"Extract"),prefix:new HarmonyMethod(typeof(HallFurnishing),nameof(Align)));
        hook.Patch(AccessTools.Method(typeof(SaveLoader),"Load"),prefix:new HarmonyMethod(typeof(HallFurnishing),nameof(Align)));
        hook.Patch(items,postfix:new HarmonyMethod(typeof(HallFurnishing),nameof(Furnish)));
    }
    // Earlier releases housed chapters in smaller buildings. Only rehouse an existing
    // chapter into a vacant or ruin-placeholder shell in the same town. Keep all
    // physical objects, containers, door handles and building IDs with their sites.
    internal static void Align(SaveGame save,PopulationData data) {
        if(data.Db.Find(Order.All[0].Chapter)==null) return;
        var states=HeldSave.BuildingStates(save);
        string Template(FcsRecord r)=>r.Strings.GetValueOrDefault(ResidentRuins.ResidentsTemplateKey,"");
        bool Protected(FcsRecord r)=>r.Bools.GetValueOrDefault("meitou town construction") ||
            r.Bools.GetValueOrDefault("meitou taken over") || r.Floats.ContainsKey("meitou condition") ||
            r.Strings.GetValueOrDefault("owner faction ID","")== (save.PlayerFaction?.Id ?? Meitou.Data.Gameplay.FactionData.PlayerId);
        foreach(var sect in Order.All) {
            var town=data.Sites.FirstOrDefault(t=>t.Record.Id==sect.Seat.town);
            var target=town?.Buildings.FirstOrDefault(b=>b.ResidentsTemplate==sect.Chapter && !b.Destroyed && b.HasInterior);
            if(town==null || target==null || !states.TryGetValue(target.Key,out var dest) || Protected(dest)) continue;
            var previous=Template(dest);
            if(previous==sect.Chapter) continue;
            if(previous!="" && (!dest.Bools.GetValueOrDefault("destroyed") ||
                data.Db.Find(previous)?.GetBool("building ruined")!=true)) continue;
            var old=town.Buildings.FirstOrDefault(b=>states.TryGetValue(b.Key,out var s) && Template(s)==sect.Chapter);
            if(old==null || !states.TryGetValue(old.Key,out var source) || Protected(source) ||
               source.Strings.GetValueOrDefault("owner faction ID","")!=sect.Id) continue;
            var from=Hand.Read(source,"handle");
            var to=Hand.Read(dest,"handle");
            if(from.IsNull || to.IsNull || from==to) continue;
            var squads=save.Platoons.Where(p=>p.Record.Strings.GetValueOrDefault("squad template")==sect.Chapter &&
                Hand.Read(p.Record,"homebuilding")==from).ToArray();
            if(squads.Length==0 || save.Platoons.Any(p=>Hand.Read(p.Record,"homebuilding")==to &&
                p.Record.Strings.GetValueOrDefault("squad template")!=previous)) continue;
            foreach(var squad in save.Platoons.Where(p=>Hand.Read(p.Record,"homebuilding")==to))
                from.Write(squad.Record,"homebuilding");
            foreach(var squad in squads) to.Write(squad.Record,"homebuilding");
            var prior=Hand.Read(dest,"residents");
            Hand.Read(source,"residents").Write(dest,"residents");
            prior.Write(source,"residents");
            foreach(string key in new[]{ResidentRuins.ResidentsTemplateKey,ResidentRuins.SquadTemplateKey,"meitou template"}) {
                source.Strings[key]=previous;
                dest.Strings[key]=sect.Chapter;
            }
            source.Strings["name"]=data.Db.Find(old.BuildingId)?.Name ?? old.Name;
            dest.Strings["name"]=sect.Name+" Hall";
            dest.Strings["owner faction ID"]=sect.Id;
            dest.Strings[ResidentRuins.InteriorKey]=target.InteriorLayout;
            dest.Strings[ResidentRuins.ExteriorKey]=target.LayoutName(true);
            dest.Bools["destroyed"]=false;
            dest.Bools["is complete"]=true;
            dest.Bools["is public day"]=true;
            dest.Bools["is public night"]=false;
            Console.WriteLine($"FourGates restored {sect.Name} Hall from {old.Key} to {target.Key}");
        }
    }
    static void PlaceCampus(GameDatabase __0,WorldLevelData __1) {
        if(__0.Find("murim-sun-quarters")!=null) SunCompound.Place(__0,__1);
    }
    static void Housed(WorldLevelData __1)=>levels=__1;
    static void Furnish(BuildingLayouts __instance,GameRecord __0,BuildingPlacement __1,GameDatabase ____db,ref IEnumerable<LayoutItem> __result) {
        if(levels==null || __0.GetBool("is exterior") || __1.PlayerOwned) return;
        var chapter=__1.StateIn(levels)?.GetString("residents template");
        // A saved interior can be relaid over a different household in the boot data.
        // Only recognize the former hall's exact shell AND layout, never its new shop.
        string? legacy=__1.Key switch {
            "23.22:669-Newwworld-INGAME"=>"sun",
            "14.23:2-Newwworld-INGAME"=>"mist",
            "12.35:608-rebirth-INGAME"=>"iron",
            _=>null
        };
        if(legacy!=null) chapter="murim-"+legacy+"-chapter";
        if(chapter==null || !chapter.StartsWith("murim-",StringComparison.Ordinal) ||
           ____db.Find(chapter) is not {} template ||
           ____db.Find(__1.BuildingId) is not {} model ||
           __instance.Find(model,template.GetString("layout interior"),false)?.StringId!=__0.StringId) return;
        if(Grounds.Added(__1.InstanceId) && __1.InstanceId.Replace("-yard-","-")==chapter) {
            var role=chapter.Substring(chapter.LastIndexOf('-')+1);
            __result=SunFacilities.Furnish(__result,____db,"murim-sun-"+(role=="quarters"?"northwatch":role));
            if(chapter=="murim-mist-quarters")__result=MistPractice(__result,____db);
            return;
        }
        if(__1.InstanceId.StartsWith(SunCompound.Prefix,StringComparison.Ordinal) &&
           chapter=="murim-sun-"+__1.InstanceId.Substring(SunCompound.Prefix.Length)) {
            __result=SunFacilities.Furnish(__result,____db,chapter);
            return;
        }
        if(!Order.All.Any(o=>o.Chapter==chapter)) return;
        __result=__1.BuildingId=="3809-TwoStorey.mod"?ServiceProtection.YHouse(__result,____db):Replace(__result,____db);
    }
    // The tower is Mist Valley's only training space. Keep the four existing
    // dummy slots and their transforms so saves still address the same fixtures.
    internal static IEnumerable<LayoutItem> MistPractice(IEnumerable<LayoutItem> layout,GameDatabase db) {
        int post=0;
        foreach(var item in layout) {
            if(item.Building.StringId=="1896-gamedata.base" && post<3) {
                string record=post++<2?"898-gamedata.base":"1893-gamedata.base";
                if(db.Find(record) is {} model) { yield return item with {Building=model}; continue; }
            }
            yield return item;
        }
    }
    static IEnumerable<LayoutItem> Replace(IEnumerable<LayoutItem> items,GameDatabase db) {
        // Keep layout indices stable for saved containers, beds and dummy jobs.
        LayoutItem? soak=null;
        (float sx,float sz,float tx,float tz,float cx,float cz,float x2,float z2) extra=default;
        foreach(var item in items) {
            // Append after existing fixtures so original bed and container save keys stay stable.
            (float x,float z)? point=item.InstanceId switch {
                "55191-rebirth-INGAME"=>(36,51),
                "66526-rebirth-INGAME"=>(-19,40),
                "8330-Newwworld-INGAME"=>(-68,60),
                "150572-base-INGAME"=>(-27,106),
                "136772-base-INGAME"=>(-181,-54),
                _=>null
            };
            if(point!=null) extra=item.InstanceId switch {
                "55191-rebirth-INGAME"=>(-24,-48,21,-20,12,17,0,-6),
                "66526-rebirth-INGAME"=>(-45,5,22,-66,9,25,-10,10),
                "8330-Newwworld-INGAME"=>(-24,25,-54,22,25,64,49,60),
                "150572-base-INGAME"=>(-78,50,-78,-9,-47,-11,-47,-31),
                "136772-base-INGAME"=>(-44,-72,-71,-105,14,65,-18,59),
                _=>throw new InvalidOperationException()
            };
            if(point is {} p && db.Find("murim-bath") is {} bath)
                soak=new LayoutItem("fourgates-bath-"+item.InstanceId,bath,new Vector3(p.x,item.Position.Y,p.z),Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.PI/2));
            const string nursery="murim-hall-nursery",bench="murim-hall-alchemy",kiln="murim-hall-furnace",dummy="898-gamedata.base";
            const float side=MathF.PI/2;
            LayoutItem At(string id,float x,float z,float yaw=0)=>item with {
                Building=db.Find(id)!,Position=new(x,item.Position.Y,z),
                Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw)};
            LayoutItem Shelf(string id)=>item with {Building=db.Find(id)!,
                Rotation=item.Rotation*Quaternion.CreateFromAxisAngle(Vector3.UnitY,side)};
            yield return item.InstanceId switch {
                // Storm House variants. Keep the approach at x=-32 open past the dummies.
                "55187-rebirth-INGAME"=>At(nursery,-56,51,side),
                "55191-rebirth-INGAME"=>At(bench,-56,22,side),
                "55195-rebirth-INGAME"=>At(kiln,-56,-23,side),
                "55213-rebirth-INGAME" or "55215-rebirth-INGAME" or "55217-rebirth-INGAME"
                    =>item with {Building=db.Find("5357-furniture_otto.mod")!},
                "66524-rebirth-INGAME"=>Shelf(nursery),
                "66526-rebirth-INGAME"=>Shelf(bench),
                "66528-rebirth-INGAME"=>Shelf(kiln),
                // Outpost barracks. Replace the four cages along the curved wall.
                "8328-Newwworld-INGAME"=>At(nursery,-82,-84,side),
                "8330-Newwworld-INGAME"=>At(bench,-105,-61,side),
                "8332-Newwworld-INGAME"=>At(kiln,-122,-4,side),
                "8334-Newwworld-INGAME"=>At(dummy,-116,22),
                "8354-Newwworld-INGAME"=>item with {Building=db.Find(dummy)!},
                // L-House and Stationhouse
                "150570-base-INGAME"=>At(nursery,-78,108,side),
                "150572-base-INGAME"=>At(bench,-78,78,side),
                "150596-base-INGAME"=>At(kiln,-78,22,side),
                "150574-base-INGAME"=>At(dummy,-72,-92),
                "150578-base-INGAME"=>At(dummy,-72,-58),
                "136770-base-INGAME"=>At(nursery,90,-106),
                "136772-base-INGAME"=>At(bench,119,-106),
                "136764-base-INGAME"=>At(kiln,65,-106),
                "136782-base-INGAME"=>At(dummy,118,-58),
                "136784-base-INGAME"=>At(dummy,129,-32),
                _=>item};
        }
        if(soak!=null) {
            yield return soak;
            LayoutItem Extra(string id,float x,float z)=>new(id+"-"+soak.InstanceId,db.Find(id)!,
                new Vector3(x,soak.Position.Y,z),soak.Rotation);
            yield return Extra("murim-hall-scribe",extra.sx,extra.sz);
            yield return Extra("murim-hall-tailor",extra.tx,extra.tz);
            yield return Extra("murim-cultivation-seat",extra.cx,extra.cz);
            var second=Extra("murim-cultivation-seat",extra.x2,extra.z2);
            yield return second with {InstanceId=second.InstanceId+"-2"};
            // Append after both public cushions. Positions are local to each interior.
            (float ex,float ez,float lx,float lz) seats=soak.InstanceId switch {
                "fourgates-bath-55191-rebirth-INGAME"=>(34,20,42,-4),
                "fourgates-bath-66526-rebirth-INGAME"=>(12,1,17,-24),
                "fourgates-bath-8330-Newwworld-INGAME"=>(20,92,46,89),
                "fourgates-bath-150572-base-INGAME"=>(-21,-11,-21,-36),
                "fourgates-bath-136772-base-INGAME"=>(14,38,-18,32),
                _=>throw new InvalidOperationException(soak.InstanceId)
            };
            yield return Extra(Workshop.ElderSeat,seats.ex,seats.ez);
            yield return Extra(Workshop.LeaderSeat,seats.lx,seats.lz);
        }
    }
}

sealed partial class Path {
    internal static readonly Dictionary<string,int[]> Stations=new(){
        ["murim-hall-nursery"]=[1,7,8,9],["murim-hall-alchemy"]=[2,3,10,5,6,14,15],["murim-hall-furnace"]=[4,11,12,10,13,16]};
    static string Station(int i)=>i is 1 or 7 or 8 or 9?"murim-hall-nursery":i is 4 or 11 or 12 or 13 or 16?"murim-hall-furnace":"murim-hall-alchemy";
    internal static (int a,int n,int b,int m) Ingredients(int i) {
        if(i is >=2 and <=6) return (0,Recipes[i-2].leaves,1,Recipes[i-2].roots);
        return i switch {
            1=>(0,3,0,0),7=>(0,2,1,1),8=>(7,3,1,2),9=>(8,2,7,2),
            10=>(7,1,0,2),11=>(8,1,3,1),12=>(9,1,4,1),13=>(2,1,4,1),
            14=>(7,1,1,1),15=>(8,1,3,1),16=>(8,1,6,1),_=>throw new ArgumentOutOfRangeException(nameof(i))};
    }
    internal static string CostLine(int i) {
        var (a,n,b,m)=Ingredients(i);
        return (n>0?$"{n} {SupplyNames[a]}":"")+(m>0?(n>0?" + ":"")+$"{m} {SupplyNames[b]}":"");
    }
    internal TownBuilding? ChapterRoom(World w,CharacterId id,Disciple d,bool facilities=false) {
        if(d.Standing is <1 or >3 || d.Censured(w) || Places(w) is not {} map ||
           w.Sight.BuildingOf(id.Slot) is not {Length:>0} room || Order.Find(map.Db,d.SectId) is not {} order) return null;
        int faction=map.Relations.IndexOf(order.Id);
        if(Player(w,id)?!Entry(w,id,room,faction):faction<0 || w.Characters.Cold(id.Slot)?.Faction!=faction) return null;
        var building=SeatOf(map,Array.IndexOf(Order.All,order))?.Buildings.FirstOrDefault(b=>b.Key==room);
        if(building==null || building.Destroyed || w.Fixtures.IsDestroyed(building)) return null;
        if(w.Fixtures.ResidentsTemplate(building)==order.Chapter) return building;
        if(w.Fixtures.OwnerOf(room)!=faction || SunHome(w,building) is not {} key ||
           !SunRank(key,d)) return null;
        // Ordinary bedrooms do not issue manuals or authorize officer actions.
        return facilities || key==Grounds.Template(order.Code,"library")?building:null;
    }
    TownLayoutBuilding? StationAt(World w,CharacterId id,Disciple d,int i,string? key) =>
        ChapterRoom(w,id,d,true)?.LayoutBuildings.FirstOrDefault(x=>x.RecordId==Station(i) &&
            (key==null || x.Id==key) && Vector3.DistanceSquared(At(w,id),x.Position)<=35*35);
    internal static bool YardForge(string site,string record)=>
        record is "2033-gamedata.base" or "2262-gamedata.base" && site.Contains(":murim-") && site.Contains("-yard-workshop/");
    internal bool CanOperateHall(World w,CharacterId id,Machine machine) {
        if(!ProductionSystem.IsTownWork(machine.Site) || (!Stations.ContainsKey(machine.Data.Id) && !Scribe.Hall(machine.Data.Id) && !YardForge(machine.Site,machine.Data.Id))) return true;
        if(Trained(w,id) is not {} d || d.Censured(w) || d.Standing is <1 or >3 || Places(w) is not {} data ||
           Order.Find(data.Db,d.SectId) is not {} order) return false;
        int faction=data.Relations.IndexOf(d.SectId);
        if(Player(w,id)?!Member(w,id,faction):w.Characters.Cold(id.Slot)?.Faction!=faction) return false;
        bool Owned(TownBuilding b) {
            int actual=w.Fixtures.OwnerOf(b.Key);
            return actual>=0?actual==faction:HallOwner(w,b.Key)==faction;
        }
        return SeatOf(data,Array.IndexOf(Order.All,order))?.Buildings.Any(b=>ProductionRoom(w,b,order) &&
            !b.Destroyed && !w.Fixtures.IsDestroyed(b) && Owned(b) && b.LayoutBuildings.Any(x=>"townwork:"+x.Id==machine.Site &&
                x.RecordId==machine.Data.Id) && (!Player(w,id) || Entry(w,id,b.Key,faction)))==true;
    }
    // Only claim the increment on the exact stack touched by Finish. A prior
    // sword with the same record may have a different quality, maker or mark.
    internal static int NewPiece(CraftState state,int[] before) {
        for(int i=0;i<state.Done.Count;i++)
            if(state.Done[i].Quantity>(i<before.Length?before[i]:0)) return i;
        return -1;
    }
    [HarmonyPatch(typeof(ProductionSystem),"CraftStep")]
    static class ForgeAccess {
        static bool Prefix(World __0,Machine __1) {
            if(!YardForge(__1.Site,__1.Data.Id) || !ProductionSystem.IsTownWork(__1.Site) || !Player(__0,__1.Smith)) return true;
            return __0.SystemOf<Path>()?.CanOperateHall(__0,__1.Smith,__1)==true;
        }
    }
    [HarmonyPatch(typeof(ProductionSystem),"Finish")]
    static class ForgeDelivery {
        static bool Prefix(World __0,Machine __1,CraftState __2,CraftJob __3,out int[]? __state) {
            __state=null;
            if(!YardForge(__1.Site,__1.Data.Id) || !ProductionSystem.IsTownWork(__1.Site) ||
               !Player(__0,__1.Smith) || __0.SystemOf<Path>() is not {} path) return true;
            if(!path.CanOperateHall(__0,__1.Smith,__1) ||
               __0.Characters.Cold(__1.Smith.Slot)?.Inventory?.Copy() is not {} bag ||
               Places(__0)?.Items.Create(__3.Option.Item) is not {} sample || !bag.Add(sample)) return false;
            __state=__2.Done.Select(x=>x.Quantity).ToArray();
            return true;
        }
        static void Postfix(World __0,Machine __1,CraftState __2,int[]? __state,bool __runOriginal) {
            if(__runOriginal && __state!=null && NewPiece(__2,__state) is int i && i>=0)
                Scribe.Collect(__0,__1,__2,i,1);
        }
    }
    internal static bool ChapterPlot(string site,string record)=>
        record is "murim-field-leaf" or "murim-field-root" or "murim-field-mint" &&
        site.EndsWith(":murim-sun-yard-garden-"+record.Substring(12),StringComparison.Ordinal);
    [HarmonyPatch(typeof(ProductionSystem),"HarvestStep")]
    static class GardenDelivery {
        static void Prefix(World __0,int __1,Machine __2,out int __state) {
            __state=-1;
            if(!ChapterPlot(__2.Site,__2.Data.Id) || !ProductionSystem.IsTownWork(__2.Site) ||
               __2.Output==null || __0.SystemOf<Path>() is not {} path || Places(__0) is not {} data) return;
            var id=__0.Characters.IdOf(__1);
            int owner=data.FactionIndex(Order.All.Single(o=>o.Code=="sun").Id);
            if(path.Member(__0,id,owner) && path.Trained(__0,id)?.Censured(__0)==false &&
               __0.SystemOf<ProductionSystem>()?.TownGoods(__2.Site)?.Owner==owner) __state=__2.Output.Count;
        }
        static void Postfix(World __0,int __1,Machine __2,int __state) {
            if(__state<0 || __2.Output is not {} crop || __0.Characters.Cold(__1)?.Inventory is not {} bag) return;
            while(crop.Count>__state && Places(__0)?.Items.Create(crop.Recipe.Item) is {} herb && bag.Add(herb)) {
                crop.Count--;
                __0.Machines.Touch();
            }
        }
    }
    static readonly System.Reflection.PropertyInfo QueueVersion=AccessTools.Property(typeof(CraftState),"QueueRevision");
    delegate void BindFn(ProductionSystem system,World w,Machine m,CraftState state,CraftJob job);
    static readonly BindFn BindJob=AccessTools.Method(typeof(ProductionSystem),"Bind").CreateDelegate<BindFn>();
    internal bool StartOperator(World w,CharacterId id,Machine m,int seat=0) {
        if(Player(w,id)) {
            w.Defer(new OperateOrder([id],m.Site){Tick=w.Tick+1,Seat=seat});
            return true;
        }
        return TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.Operate,SupplyRow,TaskSource.Goal){Site=m.Site})==StartResult.Started;
    }
    // Supply runners may approach their own chapter from the fields. Player interaction
    // still requires being inside the chapter and selecting the actual piece.
    TownBuilding? WorkChapter(World w,CharacterId id,Disciple d,string? assigned=null) {
        if(Player(w,id)) return ChapterRoom(w,id,d,true);
        if(d.Censured(w) || d.Standing is <1 or >3 || Places(w) is not {} map ||
           Order.Find(map.Db,d.SectId) is not {} sect ||
           map.Relations.IndexOf(d.SectId)!=w.Characters.Cold(id.Slot)?.Faction) return null;
        if(SeatOf(map,Array.IndexOf(Order.All,sect)) is not {} town) return null;
        TownBuilding? nearest=null;
        float distance=5000*5000;
        var from=At(w,id);
        foreach(var b in town.Buildings) {
            if(!ProductionRoom(w,b,sect) || b.Destroyed || w.Fixtures.IsDestroyed(b) ||
               w.Fixtures.OwnerOf(b.Key)!=w.Characters.Cold(id.Slot)!.Faction) continue;
            foreach(var piece in b.LayoutBuildings) {
                if(assigned==null?piece.RecordId!=Station(2):"townwork:"+piece.Id!=assigned) continue;
                float gap=Vector3.DistanceSquared(piece.Position,from);
                if(gap<distance) { nearest=b; distance=gap; }
            }
        }
        return nearest;
    }
    // Standing work is presentation and training only. Never enter Operate or claim a machine.
    internal sealed record BenchVisit(string Site,string Record,Vector3 Position,int Lesson,string Clip);
    static readonly Type WorkInfo=typeof(AiSystem).Assembly.GetType("Meitou.Simulation.Ai.WorkFunctionality",true)!;
    static readonly System.Reflection.MethodInfo WorkClip=AccessTools.Method(WorkInfo,"ClipOf",[typeof(string)]);
    object? benchInfo;
    internal static bool BenchBusy(World w,string site,Vector3 at) {
        if(w.Machines.Find(site) is {} m && (!m.Active || m.Broken || m.Craft?.Queue.Count>0 || m.Operators>0)) return true;
        for(int i=0;i<w.Characters.HighWater;i++) {
            if(w.Characters.Cold(i) is not {} c || c.Departed) continue;
            if(c.OperateSite==site || c.Ai is {WorkActive:true,PretendAt:{} spot} &&
               Vector3.DistanceSquared(spot.Position,at)<4*4) return true;
            if(c.IsPlayer && Player(w,w.Characters.IdOf(i)) &&
               Vector3.DistanceSquared(w.Characters.Previous[i].Position,at)<20*20) return true;
        }
        return false;
    }
    // A reservation belongs to a live study/exercise goal, never to the save or the machine.
    sealed record FacilityVisit(string Site,Vector3 Position,TownBuilding? Room,double Until,MachineData? Dummy=null);
    static bool OwnText(CharacterCold c,Resident r) {
        int page=r.D.Study;
        return page>=Art.All.Length ? r.Manuscript is {} art && Folios.Has(c.Inventory,art,page-Art.All.Length) :
            page>=0 && Manuals.Highest(c.Inventory,page)>=Math.Max(r.CommonEdition,r.D.CommonPages(page)+1);
    }
    bool BeginFacility(World w,CharacterId id,CharacterCold c,Resident r,TaskType row) {
        bool study=row==WorkOrder.Study;
        if(!(study || row==DrillRow && r.Drill is >=10 and <=12) || !r.Cover.IsNone ||
           w.GameHours<r.RetryVisit || w.GameHours%24 is <7 or >=18 || r.D.Censured(w) ||
           r.D.Standing is <1 or >3 || Player(w,id) || study && !OwnText(c,r) ||
           Places(w) is not {} map || Order.Find(map.Db,r.D.SectId) is not {} order ||
           map.Relations.IndexOf(order.Id)!=c.Faction ||
           c.RecordId!=order.Junior && c.RecordId!=order.Peer && c.RecordId!="murim-"+order.Code+"-core-student")return false;
        var from=At(w,id);
        float best=5000*5000;
        FacilityVisit? visit=null;
        void Offer(string site,Vector3 pos,TownBuilding? room) {
            float gap=Vector3.DistanceSquared(from,pos);
            if(gap>=best || residents.Values.Any(o=>o.Destination?.Site==site) || BenchBusy(w,site,pos))return;
            visit=new(site,pos,room,w.GameHours+2); best=gap;
        }
        if(SeatOf(map,Array.IndexOf(Order.All,order)) is not {} town)return false;
        string library=Grounds.Template(order.Code,"library");
        string prefix="murim-"+order.Code+"-yard-";
        foreach(var b in town.Buildings) {
            if(study) {
                if(b.ResidentsTemplate!=library || SunHome(w,b)!=library || w.Fixtures.OwnerOf(b.Key)!=c.Faction)continue;
                foreach(var p in b.LayoutBuildings)if(p.RecordId=="murim-study-desk")Offer("townwork:"+p.Id,p.Position,b);
            } else if(order.Code=="mist" && b.InstanceId==prefix+"quarters" &&
                      SunHome(w,b) is {} home && SunRank(home,r.D) && w.Fixtures.OwnerOf(b.Key)==c.Faction) {
                // Mongrel has no flat outdoor yard. Use the quarters tower, never the watch post.
                foreach(var f in w.Fixtures.OfBuilding(b.Key))
                    if(f.Owner==c.Faction && Tier(f)>0 && Tier(f)<=r.D.Standing)Offer(f.Id,f.Position,b);
            } else if((b.InstanceId.StartsWith(prefix+"forms-",StringComparison.Ordinal) ||
                       b.InstanceId.StartsWith(prefix+"practice-",StringComparison.Ordinal)) && !b.Destroyed && !w.Fixtures.IsDestroyed(b)) {
                foreach(var f in w.Fixtures.OfBuilding(b.Key))
                    if(f.Owner==c.Faction && Tier(f)>0 && Tier(f)<=r.D.Standing)Offer(f.Id,f.Position,null);
            }
        }
        if(visit==null)return false;
        if(r.Drill==10 && !study && w.Fixtures.Find(visit.Site) is {} dummy && map.Db.Find(dummy.RecordId) is {} model)
            visit=visit with {Dummy=MachineData.From(map.Db,model)};
        var delta=from-visit.Position; delta.Y=0;
        var spot=visit.Position+(delta.LengthSquared()<.01f?Vector3.UnitX:Vector3.Normalize(delta))*8;
        r.RetryVisit=w.GameHours+1;
        if(TaskStart.Walk(w,id.Slot,spot,SpeedMode.Run,row,TaskSource.Goal)!=StartResult.Started)return false;
        r.Destination=visit;
        return true;
    }
    bool ApproachFacility(World w,CharacterId id,CharacterCold c,Resident r,FacilityVisit v,bool unsafeNow) {
        bool valid=v.Room==null || SunHome(w,v.Room) is {} template &&
            SunRank(template,r.D) && w.Fixtures.OwnerOf(v.Room.Key)==c.Faction;
        valid &= r.Active==WorkOrder.Study ? OwnText(c,r) :
            w.Fixtures.Find(v.Site) is {} f && f.Owner==c.Faction && Tier(f)>0 && Tier(f)<=r.D.Standing;
        if(!valid || unsafeNow || r.D.Censured(w) || Plan(r)!=r.Active || !AvailableForPractice(w,id,c,true) ||
           !ModGoals.Holds(w,id.Slot,r.Active) || c.Running is not {Source:TaskSource.Goal} run || run.Row!=r.Active ||
           BenchBusy(w,v.Site,v.Position) || w.GameHours>=v.Until) {
            FinishTraining(w,id,r); return true;
        }
        var delta=v.Position-At(w,id);
        if(delta.LengthSquared()>14*14 || v.Room!=null && w.Sight.BuildingOf(id.Slot)!=v.Room.Key) {
            if(r.Work>0 || (CharacterTask)w.Characters.Next[id.Slot].Task!=CharacterTask.GoTo)FinishTraining(w,id,r);
            return true;
        }
        if((CharacterTask)w.Characters.Next[id.Slot].Task!=CharacterTask.Idle) {
            TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.Idle,r.Active,TaskSource.Goal)); return true;
        }
        if(!Quiet(w,id))return true;
        w.Characters.Next[id.Slot].Yaw=MathF.Atan2(delta.X,delta.Z);
        return false;
    }
    BenchVisit? PickBench(World w,CharacterId id,Disciple d) {
        if(Places(w) is not {} data || Player(w,id)) return null;
        var from=At(w,id);
        var options=new List<(string site,string record,Vector3 at,int lesson)>();
        void Offer(string site,string record,Vector3 at) {
            int lesson=record switch {
                "murim-hall-nursery" or "murim-nursery"=>1,
                "murim-hall-alchemy" or "murim-alchemy" or "murim-hall-furnace" or "murim-furnace" or
                "murim-pill-stove" or "murim-elixir-stove" or "murim-poison"=>2,
                "murim-hall-tailor" or "2033-gamedata.base" or "2262-gamedata.base" when !d.HomeSchool &&
                    data.Db.Find(record) is {} model && MachineData.From(data.Db,model) is {Stat:>0} machine=>-machine.Stat,
                _=>0};
            if(lesson==0 || Vector3.DistanceSquared(from,at)>(d.HomeSchool?420*420:5000*5000) || BenchBusy(w,site,at) ||
               residents.Values.Any(x=>x.Bench?.Site==site)) return;
            options.Add((site,record,at,lesson));
        }
        if(d.HomeSchool) {
            foreach(var b in w.Buildings.All)
                if(b.Complete && b.Owner==Clan(w,id) && w.Machines.Find(b.Id)!=null)
                    Offer(b.Id,b.Record,b.Position);
        } else if(Order.Find(data.Db,d.SectId) is {} order && !d.Censured(w) && d.Standing is >=1 and <=3 &&
                  data.Relations.IndexOf(d.SectId)==w.Characters.Cold(id.Slot)?.Faction &&
                  SeatOf(data,Array.IndexOf(Order.All,order)) is {} town) {
            foreach(var hall in town.Buildings) {
                if(!ProductionRoom(w,hall,order) || hall.Destroyed || w.Fixtures.IsDestroyed(hall) ||
                   w.Fixtures.OwnerOf(hall.Key)!=w.Characters.Cold(id.Slot)!.Faction)continue;
                foreach(var p in hall.LayoutBuildings)Offer("townwork:"+p.Id,p.RecordId,p.Position);
            }
        }
        if(options.Count==0) return null;
        var pick=options[(int)((w.Characters.Cold(id.Slot)!.LastingId.Value+(ulong)(w.GameHours/2))%(ulong)options.Count)];
        benchInfo??=Activator.CreateInstance(WorkInfo,data)!;
        return new(pick.site,pick.record,pick.at,pick.lesson,(string)WorkClip.Invoke(benchInfo,[pick.record])!);
    }
    bool BeginSupply(World w,CharacterId id,CharacterCold c,Resident r) {
        if(!r.OnShift || w.GameHours%24>=15.4 || c.Stats==null || r.D.Censured(w) || ChapterPeriod(w.GameHours)!=2 ||
           PickBench(w,id,r.D) is not {} b) return false;
        var from=At(w,id);
        var delta=from-b.Position; delta.Y=0;
        var spot=b.Position+(delta.LengthSquared()<.01f?Vector3.UnitX:Vector3.Normalize(delta))*8;
        if(TaskStart.Walk(w,id.Slot,spot,SpeedMode.Run,SupplyRow,TaskSource.Goal)!=StartResult.Started) return false;
        // Scheduling delays and travel never count toward either the half-hour lesson or its XP.
        r.ShiftUntil=r.D.ServiceHours+(r.D.HomeSchool?1:2);
        r.NextRoutine=r.D.ServiceHours+2;
        r.Bench=b;
        return true;
    }
    static void LeaveBench(World w,CharacterId id,Resident r) {
        if(r.Bench is {} b && r.Work>0 && w.Characters.Cold(id.Slot) is {} c && c.LastingId==r.Key &&
           c.ActionClip==b.Clip && c.ActionWork==null) c.ActionClip=null;
        r.Bench=null; r.Supply=false;
    }
    // Reuse the resident work XP step only. Never run a recipe or modify output inventories.
    static readonly Action<ProductionSystem,World,CharacterCold,int,float> WorkshopXp=
        AccessTools.Method(typeof(ProductionSystem),"OperatingXp").CreateDelegate<Action<ProductionSystem,World,CharacterCold,int,float>>();
    static readonly Action<ProductionSystem,World,CharacterCold,MachineData,float> DummyXp=
        AccessTools.Method(typeof(ProductionSystem),"TrainingXp").CreateDelegate<Action<ProductionSystem,World,CharacterCold,MachineData,float>>();
    bool DummyPractice(World w,CharacterCold c,Resident r) {
        if(r.Drill!=10 || r.Destination?.Dummy is not {IsTraining:true} machine || c.Stats==null ||
           w.SystemOf<ProductionSystem>() is not {} production ||
           c.Stats.Stored((Meitou.Data.Gameplay.Bodies.StatsEnumerated)machine.Stat)>=machine.OutputValue)return false;
        DummyXp(production,w,c,machine,w.TickSeconds);
        return true;
    }
    internal static bool PracticeAtBench(World w,CharacterId id,Disciple d,BenchVisit b,double hours) {
        if(!w.Characters.IsAlive(id) || Player(w,id) || w.Characters.Cold(id.Slot) is not {Stats:{} stats} c ||
           c.OperateSite!=null || c.InCombat || c.Fleeing || c.ActionWork!=null || d.Censured(w) ||
           Vector3.DistanceSquared(At(w,id),b.Position)>14*14 || BenchBusy(w,b.Site,b.Position)) return false;
        var delta=b.Position-At(w,id);
        w.Characters.Next[id.Slot].Yaw=MathF.Atan2(delta.X,delta.Z);
        c.ActionClip=b.Clip;
        if(b.Lesson<0) {
            if(w.SystemOf<ProductionSystem>() is not {} production)return false;
            WorkshopXp(production,w,c,-b.Lesson,w.TickSeconds);
        } else if(hours>=.5) Pharmacy.Train(stats,b.Lesson,d);
        return true;
    }
    void BenchTick(World w,CharacterId id,CharacterCold c,Resident r,double dt) {
        if(r.Bench is not {} b || !r.OnShift || ChapterPeriod(w.GameHours)!=2 ||
           c.Running is not {Source:TaskSource.Goal,Row:SupplyRow} || r.Reserved ||
           (r.D.HomeSchool ? !w.Buildings.All.Any(x=>x.Id==b.Site && x.Complete && x.Owner==Clan(w,id) && x.Record==b.Record)
             : WorkChapter(w,id,r.D,b.Site)?.LayoutBuildings.Any(p=>"townwork:"+p.Id==b.Site && p.RecordId==b.Record)!=true)) {
            FinishTraining(w,id,r); return;
        }
        if(BenchBusy(w,b.Site,b.Position)) {
            var away=At(w,id)-b.Position; away.Y=0;
            FinishTraining(w,id,r);
            if(away.LengthSquared()<18*18) Approach(w,id,b.Position+(away.LengthSquared()<.01f?Vector3.UnitX:Vector3.Normalize(away))*23);
            return;
        }
        if(!Quiet(w,id) || Vector3.DistanceSquared(At(w,id),b.Position)>14*14) {
            if(r.Work>0) FinishTraining(w,id,r);
            return;
        }
        if((CharacterTask)w.Characters.Next[id.Slot].Task!=CharacterTask.Idle) {
            TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.Idle,SupplyRow,TaskSource.Goal)); return;
        }
        r.Work+=Math.Min(dt,.01);
        if(!PracticeAtBench(w,id,r.D,b,r.Work)) { FinishTraining(w,id,r); return; }
        ShowWork(w,id,b.Lesson switch {1=>"Practising Herbalism",2=>"Practising Alchemy",_=>"Workshop practice"},(float)(r.Work*2));
        if(r.Work>=.5) { WorkCredit(w,id,r.D,Labour.Craft,.5); FinishTraining(w,id,r); }
    }
    // Materialize only the selected member's chapter during serial simulation.
    // PieceWork restores a saved machine and its physical inventory on first use.
    // Layout pieces without a persistent zone entry lose their native craft queue.
    // Checkpoint only unfinished work. Replace, never add to, a restored native slot.
    sealed record BatchSave(string Item,float Progress,byte Critical);
    sealed record StackSave(string Item,int Count);
    sealed record SlotSave(string Item,int Count,float Level,StackSave[] Strays);
    sealed record BenchSave(string Site,string Record,bool Repeat,BatchSave[] Jobs,SlotSave[] Inputs,
        Dictionary<string,float> Partial);
    World? benchWorld;
    BenchSave[] pendingBenches=[];
    BenchSave[] CaptureBenches() {
        if(benchWorld==null)return pendingBenches;
        return pendingBenches.Concat(benchWorld.Machines.All.Where(m=>(HallMachine(m) || Scribe.Hall(m.Data.Id)) && m.Craft is {} q &&
            (q.Queue.Count>0 || q.Repeat || q.Partial.Count>0 ||
             m.Inputs.Any(x=>x.Count>0 || x.Level!=0 || x.Strays.Count>0))).Select(m=>
            new BenchSave(m.Site,m.Data.Id,m.Craft!.Repeat,
                m.Craft.Queue.Select(j=>new BatchSave(j.Option.Item,j.Progress,j.Critical)).ToArray(),
                m.Inputs.Select(x=>new SlotSave(x.Item,x.Count,x.Level,
                    x.Strays.Select(s=>new StackSave(s.Item,s.Count)).ToArray())).ToArray(),m.Craft.Partial)))
            .DistinctBy(s=>s.Site).OrderBy(s=>s.Site,StringComparer.Ordinal).ToArray();
    }
    void ReadBenches(BinaryReader reader,int version) {
        benchWorld=null;
        pendingBenches=version<33?[]:JsonSerializer.Deserialize<BenchSave[]>(reader.ReadString())??throw new InvalidDataException();
        if(pendingBenches.Length>128 || pendingBenches.Any(s=>!Stations.TryGetValue(s.Record,out var valid) && !Scribe.Hall(s.Record) ||
            s.Jobs.Length>ProductionSystem.MaxCraftQueue || s.Jobs.Any(j=>!(valid?.Contains(SupplyIndex(j.Item)) ?? Scribe.Product(s.Record,j.Item)) ||
                !float.IsFinite(j.Progress) || j.Progress<0 || j.Progress>1 || j.Critical>2) ||
            s.Inputs.Any(x=>x.Count<0 || !float.IsFinite(x.Level) || x.Strays.Any(t=>t.Count<0 || (Scribe.Hall(s.Record)?t.Item!=(s.Record=="murim-hall-tailor"?CraftBench.Fabrics:Art.Book):SupplyIndex(t.Item)<0)))))
            throw new InvalidDataException("Invalid hall workstation");
    }
    internal void RestoreBenches(World w) {
        benchWorld=w;
        if(pendingBenches.Length==0 || Places(w) is not {} map || w.SystemOf<ProductionSystem>() is not {} production)return;
        var waiting=pendingBenches.ToDictionary(s=>s.Site);
        for(int i=0;i<Order.All.Length && waiting.Count>0;i++) {
            var order=Order.All[i];
            if(SeatOf(map,i) is not {} town)continue;
            foreach(var room in town.Buildings.Where(b=>ProductionRoom(w,b,order) && !b.Destroyed))
            foreach(var piece in room.LayoutBuildings) {
                if(!waiting.TryGetValue("townwork:"+piece.Id,out var saved) || saved.Record!=piece.RecordId ||
                   production.PieceWork(w,room,piece,map.Relations.IndexOf(order.Id)) is not {Craft:{} q,Data.Craft:{} bench} m ||
                   m.Inputs.Length!=saved.Inputs.Length)continue;
                q.Queue.Clear(); q.Partial.Clear(); q.Bound=null; q.Repeat=saved.Repeat;
                foreach(var slot in m.Inputs) {slot.Count=0;slot.Level=0;slot.Strays.Clear();}
                foreach(var job in saved.Jobs) {
                    var option=bench.Options.First(o=>o.Item==job.Item);
                    q.Queue.Add(new CraftJob(bench.Recipe(map.Db,map.Bodies.Constants,option,m.Data.Inputs)){
                        Progress=job.Progress,Critical=job.Critical});
                }
                BindNextHallBatch(production,w,m,q);
                foreach(var pair in saved.Partial) q.Partial[pair.Key]=pair.Value;
                for(int k=0;k<m.Inputs.Length;k++){
                    var slot=m.Inputs[k];var input=saved.Inputs[k];
                    if(input.Count+input.Strays.Sum(t=>t.Count)>slot.Recipe.Capacity)throw new InvalidDataException();
                    slot.Item=input.Item;slot.Count=input.Count;slot.Level=input.Level;
                    foreach(var stack in input.Strays)slot.AddStray(stack.Item,stack.Count);
                }
                QueueVersion.SetValue(q,HallRevision(q)+1);
                w.Machines.Touch();
                waiting.Remove(saved.Site);
            }
        }
        pendingBenches=waiting.Values.ToArray();
    }
    internal void EnsureHallMachines(World w,CharacterId id,Disciple d) {
        benchWorld=w;
        if(pendingBenches.Length>0) RestoreBenches(w);
        if(ChapterRoom(w,id,d,true) is not {} room || Places(w) is not {} map ||
           w.SystemOf<ProductionSystem>() is not {} production) return;
        int owner=map.Relations.IndexOf(d.SectId);
        foreach(var piece in room.LayoutBuildings)
            if(Stations.ContainsKey(piece.RecordId)) production.PieceWork(w,room,piece,owner);
    }

    internal static long HallRevision(CraftState state)=>(long)QueueVersion.GetValue(state)!;
    delegate void CancelFn(ProductionSystem system,World w,CancelCraft order);
    delegate void MoveFn(ProductionSystem system,World w,MoveCraft order);
    static readonly CancelFn CancelJob=AccessTools.Method(typeof(ProductionSystem),"CancelCraft").CreateDelegate<CancelFn>();
    static readonly MoveFn MoveJob=AccessTools.Method(typeof(ProductionSystem),"MoveCraft").CreateDelegate<MoveFn>();

    // Switching recipes can leave unopened ingredients in an incompatible
    // slot. Only return physical units, never partial levels or consumed inputs.
    static bool ClearLeftovers(World w,Machine m,Inventory? bag) {
        bool changed=false,clear=true;
        foreach(var slot in m.Inputs) {
            while(slot.Strays.Count>0) {
                string item=slot.Strays[0].Item;
                if(bag==null || Places(w)?.Items.Create(item) is not {} unit || !bag.Add(unit)) { clear=false; break; }
                slot.TakeStray(item,1);
                changed=true;
            }
        }
        if(changed) w.Machines.Touch();
        return clear;
    }

    static string EditHallQueue(World w,ProductionSystem production,Machine m,CraftState state,Intent cmd) {
        // The native commands identify a site but no individual. Route only after
        // checking the seat, the individual disciple, the hall and the viewed revision.
        long revision=HallRevision(state);
        if((ulong)revision!=cmd.Nature) return "The queue changed. Select the batch again.";
        int row=cmd.Destination;
        switch(cmd.Page) {
            case 100 when (uint)row<state.Queue.Count:
                CancelJob(production,w,new CancelCraft(m.Site,row){Tick=w.Tick,Seat=cmd.Seat});
                return ClearLeftovers(w,m,w.Characters.Cold(cmd.Who.Slot)?.Inventory)?"Batch cancelled.":"Batch cancelled. Make room for spare ingredients.";
            case 101 when (uint)row<state.Queue.Count && (uint)cmd.Cloth<state.Queue.Count:
                MoveJob(production,w,new MoveCraft(m.Site,row,cmd.Cloth,state.Queue.Select(j=>j.Option.Key).ToArray()){Tick=w.Tick,Seat=cmd.Seat,ExpectedRevision=revision});
                return ClearLeftovers(w,m,w.Characters.Cold(cmd.Who.Slot)?.Inventory)?"Queue reordered.":"Queue reordered. Make room for spare ingredients.";
            case 102 when row is 0 or 1:
                state.Repeat=row==1;
                QueueVersion.SetValue(state,revision+1);
                w.Machines.Touch();
                return state.Repeat?"Repeating batches.":"Repeat off.";
            default:return "Invalid queue change.";
        }
    }
    internal string OrderStation(World w,CharacterId id,Disciple d,int i,string? key,Intent? command=null) {
        if(key==null || !CanGather(w,id) || gathering.ContainsKey(id) || Places(w) is not {} map ||
            WorkChapter(w,id,d) is not {} room || w.SystemOf<ProductionSystem>() is not {} production ||
            room.LayoutBuildings.FirstOrDefault(x=>x.Id==key) is not {} piece ||
            !(Stations.TryGetValue(piece.RecordId,out var items)
                ? i==0 || items.Contains(i) || i is 100 or 101 or 102
                : Scribe.Hall(piece.RecordId) && i==102)) return "Select your own sect workstation.";
        var c=w.Characters.Cold(id.Slot)!;
        if(i>=100) {
            if(command==null || command.Who!=id || command.Page!=i || w.Machines.Find("townwork:"+key) is not {Craft:{} state} machine ||
               !CanOperateHall(w,id,machine)) return "Station unavailable.";
            if(Scribe.Hall(piece.RecordId) && !Scribe.Can(w,id,machine)) return "Choose a qualified operator for this order.";
            return EditHallQueue(w,production,machine,state,command);
        }
        if(items==null)return "Unknown recipe.";
        if(i==0){
            if(w.Machines.Find("townwork:"+key) is not {Craft:{Queue.Count:>0} active} station ||
                !CanOperateHall(w,id,station))return "No pending batch.";
            int next=SupplyIndex(active.Queue[0].Option.Item);
            if(!items.Contains(next))return "Unknown recipe.";
            if(Pharmacy.Block(next,Pharmacy.Trade(next).Level(c.Stats!),d) is {} block)return block;
            if(!ClearLeftovers(w,station,c.Inventory))return "Make room for spare ingredients.";
            if(MissingIngredients(station,c.Inventory) is {} missing)return missing;
            if(c.OperateSite!=station.Site && !StartOperator(w,id,station,command?.Seat??0))return "Cannot operate.";
            return $"Resuming {SupplyNames[next]}. {active.Queue.Count} pending.";
        }
        if(Pharmacy.Block(i,Pharmacy.Trade(i).Level(c.Stats!),d) is {} reason) return reason;
        if(production.PieceWork(w,room,piece,map.Relations.IndexOf(d.SectId)) is not {Craft:{} queue,Data.Craft:{} bench} m ||
           !CanOperateHall(w,id,m) || bench.Options.FirstOrDefault(x=>x.Item==MedicineId(i)) is not {} option)
            return "Station unavailable.";
        int count=Math.Min(command?.Trim is >0?command.Trim:1,ProductionSystem.MaxCraftQueue-queue.Queue.Count);
        if(count<=0) return "Station queue full.";
        var recipe=bench.Recipe(map.Db,map.Bodies.Constants,option,m.Data.Inputs);
        for(int n=0;n<count;n++) queue.Queue.Add(new CraftJob(recipe));
        QueueVersion.SetValue(queue,HallRevision(queue)+1);
        BindJob(production,w,m,queue,queue.Queue[0]);
        w.Machines.Touch();
        // A queue is shared, but a work order only ever targets the selected disciple.
        // Do not interrupt another operator or require ingredients to plan production.
        string queued=$"Queued {SupplyNames[i]}. {queue.Queue.Count} pending.";
        if(c.OperateSite==m.Site || m.Operators>0) return queued;
        int first=SupplyIndex(queue.Queue[0].Option.Item);
        if(!items.Contains(first)) return queued;
        if(Pharmacy.Block(first,Pharmacy.Trade(first).Level(c.Stats!),d) is {} blockFirst) return queued+" "+blockFirst;
        if(!ClearLeftovers(w,m,c.Inventory)) return queued+" Make room for spare ingredients.";
        if(MissingIngredients(m,c.Inventory) is {} shortage) return queued+" "+shortage;
        return StartOperator(w,id,m,command?.Seat??0)?queued:queued+" Assign an operator.";
    }
    // The native queue commands have no character field. Remote seats normally
    // cannot address townwork sites, but solo and host input bypass that check.
    // Only the member-checked HallBatch path can edit shared hall queues.
    [HarmonyPatch(typeof(ProductionSystem),nameof(ProductionSystem.Inputs))]
    static class HallCommands {
        static bool Denied(World w,SimCommand order) {
            // A manual withdrawal is still a native theft attempt. Never whitelist
            // a whole machine or its existing stock on the strength of membership.
            if(order is TakeFromMachine request && ProductionSystem.IsTownWork(request.Site) &&
               w.Machines.Find(request.Site) is {} existing && HallMachine(existing))
                return !NetworkCommands.Controls(w,order.Seat,request.Character);
            string? site=order switch {
                QueueCraft x=>x.Site,CancelCraft x=>x.Site,MoveCraft x=>x.Site,RepeatCrafts x=>x.Site,
                PutInMachine x=>x.Site,TakeFromMachine x=>x.Site,_=>null
            };
            if(site==null || !ProductionSystem.IsTownWork(site)) return false;
            var m=w.Machines.Find(site);
            if(m==null) {
                // An inspection earlier in this same input batch can instantiate the piece.
                if(Places(w) is not {} map) return false;
                for(int i=0;i<Order.All.Length;i++)
                    if(SeatOf(map,i)?.Buildings.Any(b=>ProductionRoom(w,b,Order.All[i]) &&
                        b.LayoutBuildings.Any(p=>(Stations.ContainsKey(p.RecordId) || Scribe.Hall(p.RecordId)) && "townwork:"+p.Id==site))==true) return true;
                return false;
            }
            if(!HallMachine(m) && !Scribe.Hall(m.Data.Id)) return false;
            var actor=order switch { PutInMachine put=>put.Character,TakeFromMachine take=>take.Character,_=>CharacterId.None };
            return actor.IsNone || !NetworkCommands.Controls(w,order.Seat,actor) || w.SystemOf<Path>()?.CanOperateHall(w,actor,m)!=true;
        }
        static void Prefix(World __0,ref IReadOnlyList<SimCommand> __1) {
            for(int i=0;i<__1.Count;i++) {
                if(!Denied(__0,__1[i])) continue;
                __1=__1.Where(order=>!Denied(__0,order)).ToArray();
                return;
            }
        }
    }

    // Town machines belong to their sect. Check the individual before any inputs are deposited.
    internal static bool HallMachine(Machine m)=>ProductionSystem.IsTownWork(m.Site) && Stations.ContainsKey(m.Data.Id);
    static int Owed(InputSlot input,float progress)=>
        (int)MathF.Ceiling(input.Rate*(1-progress)-input.Level-.0001f)-input.Count;
    internal static string? MissingIngredients(Machine station,Inventory? bag)=>MissingIngredients(station,bag,out _);
    static string? MissingIngredients(Machine station,Inventory? bag,out string item) {
        item="";
        if(station.Craft is not {Queue.Count:>0} active)return null;
        if(active.Queue[0].Progress>=.999f)return null;
        foreach(var input in station.Inputs){
            if(Scribe.Hall(station.Data.Id) && !input.Idle && input.Rate>0) {
                int carried=bag?.All().Where(x=>!x.IsLocked && x.Record==input.Item).Sum(x=>x.Quantity)??0;
                int need=Owed(input,active.Queue[0].Progress)-carried;
                if(need<=0)continue;
                item=input.Item==Art.Book?"Book":"Fabrics";
                return $"Bring {need} more {item}.";
            }
            if(input.Idle || input.Rate<=0 || !input.Item.StartsWith("murim-remedy-",StringComparison.Ordinal)) continue;
            int i=SupplyIndex(input.Item);
            if(i<0)continue;
            int missing=Owed(input,active.Queue[0].Progress)-Units(bag,i);
            if(missing>0){item=SupplyNames[i];return $"Bring {missing} more {item}.";}
        }
        return null;
    }
    // Stock CraftStep binds on the next work tick, after the input checks.
    // Rebind immediately on a change of recipe, including failed and repeating jobs.
    internal static void BindNextHallBatch(ProductionSystem system,World w,Machine machine,CraftState state) {
        if((HallMachine(machine) || Scribe.Hall(machine.Data.Id)) && state.Queue.Count>0) BindJob(system,w,machine,state,state.Queue[0]);
    }

    // Shared hall recipes take only the current batch from the operator. Do
    // not send the disciple across town to top up the communal storage slots.
    // Disabling auto-haul should not prevent a worker already carrying the
    // ingredients from supplying their station on arrival.
    [HarmonyPatch(typeof(ProductionSystem),"UseSpecial")]
    static class HallArrival {
        static void Postfix(World __0,CharacterCold __3,Machine __5,bool __result) {
            if(__result || __3.Inventory is not {} bag) return;
            bool added=false;
            if(Scribe.Hall(__5.Data.Id)) Scribe.Deposit.Prefix(bag,__5,ref added);
            else if(HallMachine(__5)) BatchInputs.Deposit(bag,__5,ref added);
            if(added)__0.Machines.Touch();
        }
    }
    [HarmonyPatch(typeof(ProductionSystem),"StartHaul")]
    static class HallSupply {
        static bool Prefix(Machine __4,ref bool __result) {
            if(!HallMachine(__4) && !Scribe.Hall(__4.Data.Id))return true;
            __result=false;
            return false;
        }
    }
    // Stock CraftStep returns early at 100% because no work remains. A hall
    // delivers directly to its operator, so a full pack can defer Finish. Retry
    // only that final handoff, after the usual access/skill checks, without
    // charging the materials or advancing the progress counter a second time.
    delegate void FinishFn(ProductionSystem system,World world,Machine mill,CraftState state,CraftJob job,float skill);
    static readonly FinishFn FinishHall=AccessTools.Method(typeof(ProductionSystem),"Finish").CreateDelegate<FinishFn>();
    static readonly Func<World,Machine,string,bool> HeldCraft=AccessTools.Method(typeof(ProductionSystem),"Held",
        [typeof(World),typeof(Machine),typeof(string)]).CreateDelegate<Func<World,Machine,string,bool>>();
    static readonly Func<CraftState,CraftOption,bool> FullCraft=AccessTools.Method(typeof(ProductionSystem),"OutputFull")
        .CreateDelegate<Func<CraftState,CraftOption,bool>>();
    internal static bool RetryDelivery(ProductionSystem system,World w,Machine mill,CraftState state,float skill,ref bool worked) {
        var job=state.Queue[0];
        if(job.Progress<.999f || (!HallMachine(mill) && !Scribe.Hall(mill.Data.Id))) return false;
        worked=false;
        if(HeldCraft(w,mill,job.Option.Item) || FullCraft(state,job.Option) || mill.Inputs.Any(x=>x.Invalid)) return true;
        FinishHall(system,w,mill,state,job,skill);
        worked=state.Queue.Count==0 || state.Queue[0]!=job;
        return true;
    }

    static bool DeliveryBlocked(World w,Machine mill,CharacterCold c) {
        if(mill.Craft is not {Queue.Count:>0} state || state.Queue[0].Progress<.999f) return false;
        var job=state.Queue[0];
        if(c.Inventory is not {} bag || Places(w)?.Items.Create(job.Option.Item) is not {} product) return true;
        return !bag.HasRoomFor(product);
    }

    // A communal station needs a complete batch. Leave the job queued and let
    // the native chooser try lower priority work until the operator is ready.
    [HarmonyPatch(typeof(ProductionSystem),"OperateBlocked")]
    static class HallJobReadiness {
        static void Postfix(World __0,int __1,Machine __4,CharacterCold __5,ref JobStuck? __result) {
            if(__result!=null || __4.Craft is not {Queue.Count:>0} q)return;
            if((HallMachine(__4) || Scribe.Hall(__4.Data.Id)) && DeliveryBlocked(__0,__4,__5)) {
                __result=new JobStuck(JobStuckKind.StorageFull,Places(__0)?.Db.Find(q.Queue[0].Option.Item)?.Name??"Pack");
                return;
            }
            if(Scribe.Hall(__4.Data.Id)) {
                if(!Scribe.Can(__0,__0.Characters.IdOf(__1),__4)) __result=new JobStuck(JobStuckKind.None);
                else if(MissingIngredients(__4,__5.Inventory,out string supply)!=null)
                    __result=new JobStuck(JobStuckKind.NoSupply,supply);
                return;
            }
            if(!HallMachine(__4))return;
            var id=__0.Characters.IdOf(__1);
            int i=SupplyIndex(q.Queue[0].Option.Item);
            if(i<=0 || __0.SystemOf<Path>() is not {} path || !path.CanOperateHall(__0,id,__4) ||
               __5.Stats is not {} stats || Pharmacy.Block(i,Pharmacy.Trade(i).Level(stats),path.Trained(__0,id))!=null)
                __result=new JobStuck(JobStuckKind.None);
            else if(MissingIngredients(__4,__5.Inventory,out string item)!=null)
                __result=new JobStuck(JobStuckKind.NoSupply,item);
        }
    }
    [HarmonyPatch(typeof(ProductionSystem),"Operate")]
    static class OperatorAccess {
        static readonly Action<World,int> End=AccessTools.Method(typeof(ProductionSystem),"End",new[]{typeof(World),typeof(int)}).CreateDelegate<Action<World,int>>();
        static bool Prefix(World __0,int __1) {
            if(__0.Characters.Cold(__1)?.OperateSite is not {} site || !ProductionSystem.IsTownWork(site) ||
               __0.Machines.Find(site) is not {} m) return true;
            if((HallMachine(m) || Scribe.Hall(m.Data.Id)) && DeliveryBlocked(__0,m,__0.Characters.Cold(__1)!)) {
                if(__0.Characters.Cold(__1)!.IsPlayer) __0.Post("Make room in your pack. The finished batch is waiting at the bench.");
                End(__0,__1);
                return false;
            }
            if(!HallMachine(m))return true;
            var id=__0.Characters.IdOf(__1);
            if(m.Craft is {Queue.Count:>0} queue && __0.SystemOf<Path>() is {} path &&
               path.CanOperateHall(__0,id,m) && __0.Characters.Cold(__1)?.Stats is {} stats) {
                int i=SupplyIndex(queue.Queue[0].Option.Item);
                if(i>0 && Pharmacy.Block(i,Pharmacy.Trade(i).Level(stats),path.Trained(__0,id))==null){
                    if(MissingIngredients(m,__0.Characters.Cold(__1)!.Inventory) is not {} missing)return true;
                    if(Player(__0,id))__0.Notify(id,missing+" Select Resume at the bench.");
                }
            }
            End(__0,__1);
            return false;
        }
    }
    // Stock auto-fill normally deposits the entire stack. At a communal bench
    // give it only the outstanding ingredients of the bound recipe.
    [HarmonyPatch(typeof(ProductionSystem),"PutCarried")]
    static class BatchInputs {
        static bool Prefix(Inventory __0,Machine __1,ref bool __result)=>Deposit(__0,__1,ref __result);
        internal static bool Deposit(Inventory __0,Machine __1,ref bool __result) {
            if(!HallMachine(__1)) return true;
            __result=false;
            if(__1.Craft is not {Queue.Count:>0} q) return false;
            foreach(var input in __1.Inputs) {
                if(input.Idle || input.Rate<=0 || !input.Item.StartsWith("murim-remedy-",StringComparison.Ordinal)) continue;
                int want=Owed(input,q.Queue[0].Progress);
                int i=SupplyIndex(input.Item);
                if(i<0) continue;
                int take=Math.Min(Math.Min(want,input.FillRoom),Units(__0,i));
                if(take<=0) continue;
                UseUnits(__0,i,take);
                input.Count+=take;
                __result=true;
            }
            return false;
        }
    }
    // Portable preparation has no building. It retains a short-lived craft state.

    delegate bool AdvanceJob(ProductionSystem system,World world,Machine machine,float skill,float speed,float dt,bool fast);
    static class SectWork {
        internal static readonly AdvanceJob Step=AccessTools.Method(typeof(ProductionSystem),"CraftStep")
            .CreateDelegate<AdvanceJob>();
    }
    internal string StartBatch(World w,CharacterId id,Disciple d,int i) {
        if(i<1 || i>=Supplies.Length || !CanGather(w,id) || !Quiet(w,id) ||
            (CharacterTask)w.Characters.Previous[id.Slot].Task!=CharacterTask.Idle) return "Finish other work and stand still.";
        if(i is <2 or >3) return "Requires a workshop. Use the Alchemy Bench or Pill Furnace.";
        var c=w.Characters.Cold(id.Slot)!;
        float level=Pharmacy.Trade(i).Level(c.Stats!);
        if(Pharmacy.Block(i,level,d) is {} error) return error;
        if(Places(w) is not {} map) return "Workshop data unavailable.";
        string record="murim-alchemy";
        string site="portable:"+id.Slot;
        if(w.SystemOf<ProductionSystem>()==null || map.Db.Find(record) is not {} row ||
           MachineData.From(map.Db,row) is not {Craft:{} craft} data ||
           craft.Options.FirstOrDefault(x=>x.Item==MedicineId(i)) is not {} option)
            return "This workshop is unavailable.";
        var recipe=craft.Recipe(map.Db,map.Bodies.Constants,option,data.Inputs);
        if(gathering.TryGetValue(id,out var current)) {
            if(current.Bench!=site || current.Mill?.Data.Id!=record || current.Mill?.Craft is not {} active || !WorkOrder.Active(w,id,WorkOrder.Batch))
                return "Finish other work before changing benches.";
            if(active.Queue.Count>=20) return "Queue full. Finish a batch first.";
            active.Queue.Add(new CraftJob(recipe));
            return $"Queued {SupplyNames[i]}. {active.Queue.Count} batches at this bench.";
        }
        if(gathering.Values.Any(h=>h.Bench==site) || desk.Values.Any(j=>j.Site==site)) return "This bench is in use.";
        if(!HasInputs(c.Inventory!,recipe)) return "Bring "+CostLine(i)+".";
        if(Player(w,id) && !WorkOrder.Begin(w,id,WorkOrder.Batch)) return "Finish the current task before preparing medicine.";
        StopPractice(w,id);
        var state=new CraftState();
        state.Queue.Add(new CraftJob(recipe));
        var mill=new Machine{Site=site,Data=data,Smith=id,Craft=state,Position=At(w,id),
            Inputs=data.Inputs.Select(x=>new InputSlot(x)).ToArray()};
        gathering[id]=new(At(w,id),i,w.GameHours,recipe.Hours){Bench=site,Mill=mill};
        HarvestBar(w,id,gathering[id]);
        return $"Preparing {SupplyNames[i]}. Stand still to finish the batch.";
    }
    static bool HasInputs(Inventory bag,CraftRecipe recipe)=>recipe.Inputs.All(x=>
        Units(bag,SupplyIndex(x.Item))>=(int)MathF.Ceiling(x.PerItem));
    static void SpendInputs(Inventory bag,CraftRecipe recipe) {
        foreach(var x in recipe.Inputs) UseUnits(bag,SupplyIndex(x.Item),(int)MathF.Ceiling(x.PerItem));
    }
    internal bool PersonalQueue(Machine mill)=>gathering.TryGetValue(mill.Smith,out var h) && h.Mill==mill;
    internal static bool FitsRemedy(World w,Machine mill,CraftJob job,bool bonus) {
        if(w.Characters.Cold(mill.Smith.Slot)?.Inventory?.Copy() is not {} preview ||
           Places(w)?.Items.Create(job.Option.Item) is not {} product) return false;
        if(!HallMachine(mill)) SpendInputs(preview,job.Recipe);
        if(bonus && product.StackLimit>1) product.Quantity++;
        return preview.Add(product);
    }
    string? WorkBatch(World w,CharacterId id,Disciple d,Harvest h) {
        if(w.SystemOf<ProductionSystem>() is not {} production || h.Mill is not {Craft:{Queue.Count:>0} queue} mill ||
           mill.Smith!=id || mill.Site!=h.Bench) return "Workshop unavailable.";
        var c=w.Characters.Cold(id.Slot)!;
        int i=h.Crop;
        var job=queue.Queue[0];
        var bag=c.Inventory!;
        float level=Pharmacy.Trade(i).Level(c.Stats!);
        if(Pharmacy.Block(i,level,d) is {} reason) return reason;
        if(!HasInputs(bag,job.Recipe)) return "Missing "+CostLine(i)+".";
        double elapsed=w.GameHours-h.Start;
        if(elapsed<=0) return null;
        h.Start=w.GameHours;
        // Reserve input levels without transferring property to a town machine.
        // Commit inventory only after a completed job. Movement or revoked access
        // cancels this transient queue without duplicating or losing ingredients.
        if(queue.Bound!=job.Option.Key) {
            SectWork.Step(production,w,mill,level,1,0,false);
            foreach(var input in mill.Inputs) input.Level=input.Rate;
        }
        SectWork.Step(production,w,mill,level,1,(float)(elapsed*(MachineData.DaySeconds/24)),false);
        if(queue.Queue.Count>0 && queue.Queue[0]==job)
            return job.Progress>=.999f?"Make room in your pack.":null;
        SpendInputs(bag,job.Recipe);
        bool made=queue.Done.Count!=0;
        foreach(var item in queue.Done) bag.Add(item);
        queue.Done.Clear();
        if(queue.Queue.Count==0) return made?"Prepared "+SupplyNames[i]+".":"Batch spoiled.";
        h.Crop=SupplyIndex(queue.Queue[0].Option.Item);
        queue.Bound=null;
        return null;
    }
}
