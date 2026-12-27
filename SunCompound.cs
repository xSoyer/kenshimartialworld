using System;
using System.Numerics;
using HarmonyLib;
using System.Collections.Generic;
using Meitou.Data.Gameplay;
using Meitou.Data;
using Meitou.Data.World;
using Meitou.Game.Building;

namespace FourGates;

static class SunCompound {
    internal const string Prefix="murim-sun-yard-", Hall=Prefix+"hall", Quarters=Prefix+"quarters";
    internal const int X=-33300, Z=-40400;

    // Narrow extension of the seat's defence perimeter. The road between
    // the city and the compound remains neutral for occupation checks.
    internal static bool Within(Vector3 point)=>point.X-X is >= -596 and <= 1444 &&
        point.Z-Z is >= -892 and <= 893;

    internal static void Install() {
        var hook=new Harmony("fourgates.sun.yard");
        var target=AccessTools.Method(typeof(TownBuildingBuilder),"MemberOf");
        if(Harmony.GetPatchInfo(target)?.Owners.Contains(hook.Id)!=true)
            hook.Patch(target,postfix:new HarmonyMethod(typeof(SunCompound),nameof(Outdoor)));
    }

    // Freestanding dummies and benches have no interior. Bind these exact
    // positions to the seat so native fixtures work beyond the town radius.
    static void Outdoor(List<(TownPlacement Placement,TownData Town)> __0,Vector3 __1,GameRecord __2,ref TownPlacement? __result) {
        if(__result!=null) return;
        float x=__1.X-X, z=MathF.Abs(__1.Z-Z);
        bool training=__2.StringId=="898-gamedata.base" && z==222 && x is -228 or -186 or -144;
        bool bench=__2.StringId=="3461-otto.mod" && z==93 && x is -358 or -318 or -278 or -238;
        bool forms=__2.StringId=="898-gamedata.base" && (__1.Z-Z) is -243 or 133 && x is 630 or 672 or 714;
        bool garden=__2.StringId.StartsWith("murim-field-",StringComparison.Ordinal) && x==488 && (__1.Z-Z) is 455 or 605 or 755;
        var target=training || bench || forms || garden ? Order.All[1].Seat.town : Grounds.PracticeTown(__1,__2.StringId);
        if(target==null)return;
        foreach(var town in __0)
            if(town.Placement.TownId==target) {
                __result=town.Placement;
                return;
            }
    }

    // The flat terrace east of the south road. All placements are split across two zones.
    // A town's nearest interior catchment extends to 10000 even beyond the walls.
    // Appending to the level before housing keeps these shells in Blister Hill's
    // normal home pool, without inserting a settlement or changing the town index.
    internal static void Place(GameDatabase db,WorldLevelData levels) {
        if(db.Find(Order.All[1].Chapter)==null) return;
        var cell=WorldLayout.ZoneOf(X,Z);
        if(levels.Zones.TryGetValue(cell,out var zone) &&
            zone.Find(WorldLevelData.BuildingListId)?.Instances.ContainsKey(Hall)==true) return;
        // ResidentRuins runs after stock level loading has stood all its original buildings.
        // Sample the same grid once here for this layer's additions, also on headless hosts.
        var terrainFile=levels.Layers.Count==0 ? null : System.IO.Path.GetFullPath(
            System.IO.Path.Combine(levels.Layers[0].Directory,"..","..",TerrainHeightmap.RelativePath));
        using var terrain=System.IO.File.Exists(terrainFile)?TerrainHeightmap.OpenBase(terrainFile):null;
        if(terrain!=null) Grounds.Place(db,levels,terrain);
        void Add(string key,string record,int x,int z,float yaw,float offset=0,string layout="") {
            var id=Prefix+key;
            float ground=terrain?.BuildingGroundAt(X+x,Z+z)??162;
            var place=new BuildingPlacement(WorldLayout.ZoneOf(X+x,Z+z),id,record,new Vector3(X+x,offset,Z+z),
                Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw*MathF.PI/180),id+"-Smw",ground+offset)
                {InteriorLayout=layout};
            var file=LevelEdits.PlacedFile(place,db.Find(record)!.Name);
            file.Records[0].Strings["owner faction ID"]=Order.All[1].Id;
            levels.ApplyEdit(place.Zone,file,"Kenshi Martial World");
        }

        Add("hall","3793-TwoStorey.mod",282,158,-108,5,"Outpost");
        // The vanilla s-IV entry ramp starts 85 units above its model pivot.
        Add("quarters","1111-gamedata.base",102,-182,-100,-108,"Barracks");

        // Visitors enter from the west. Public halls flank the training court;
        // the residences and archive face inward around the quieter east garden.
        const string watch="4104-D-TwoStorey.mod", home="4014-TwoStorey.mod";
        const string storm="3384-TwoStorey.mod", lodge="4028-TwoStorey.mod";
        Add("northwatch",watch,-407,-276,0,10,"Barracks");
        Add("southwatch",watch,-407,276,180,10,"Barracks");
        Add("guard",storm,-405,-620,0,12,"Outpost");
        Add("workshop",storm,-405,605,180,11,"Mechanical Shop");
        Add("dining",lodge,-15,-630,0,13,"Bakery");
        Add("medicine",storm,-70,585,180,10,"Hospital");
        Add("inner",lodge,535,-630,0,13,"Barracks");
        Add("library",watch,267,614,180,11,"Residential");
        Add("elders",home,1082,-616,-90,12,"Residential");
        Add("core",home,719,611,90,12,"Residential");
        Add("leader",home,1168,603,180,14,"Residential");
        Add("training","4078-D-TwoStorey.mod",1177,-49,-90,14,"Storm Shelter");

        // Open west gate on the existing southern road. No keyholder is needed.
        const string wall="2916-Walls2.mod", end="3087-walls.mod";
        const int west=-596, east=1444, north=-892, south=893;
        for(int i=0;i<8;i++) {
            Add("north-"+i,wall,west+i*255,north,90);
            Add("south-"+i,wall,east-i*255,south,-90);
        }
        for(int i=0;i<7;i++) Add("east-"+i,wall,east,north+255*i,0);
        for(int i=0;i<3;i++) {
            Add("west-s"+i,wall,west,south-255*i,180);
            Add("west-n"+i,wall,west,-127-255*i,180);
        }
        for(int i=0;i<2;i++) {
            Add("south-post-"+i,end,west,128-i*42,180);
            Add("north-post-"+i,end,west,-127+(i+1)*42,180);
        }
        for(int i=0;i<2;i++) {
            int side=i==0?-1:1;
            Add("watch-"+i,"42309-Newwworld.mod",-625,side*66,90);
            Add("shade-"+i,"18027-small_changes_otto.mod",-186,side*213,90);
            for(int j=0;j<3;j++) Add("forms-"+i+"-"+j,"898-gamedata.base",-228+j*42,side*222,side<0?0:180);
            Add("court-"+i,"44905-rebirth.mod",-120,side*267,0);
            Add("standard-"+i,"43322-changes_otto.mod",-520,side*57,90,13.8f);
            Add("rail-"+i,"18912-Newwworld.mod",-274,side*222,90);
            Add("rack-"+i,"5356-furniture_otto.mod",-257,side*215,90);
            Add("barrels-"+i,"896-gamedata.base",-255,side*166,0);
            // A clear lane through the gate. Benches face the open court.
            for(int j=0;j<4;j++) Add("bench-"+i+"-"+j,"3461-otto.mod",-358+j*40,side*93,side<0?0:180);
            for(int j=0;j<2;j++) {
                Add("ring-"+i+"-"+j,"43322-changes_otto.mod",-298+(j==0?-57:57),side*54,j==0?0:180,13.8f);
                Add("marker-"+i+"-"+j,"5437-new_furniture_otto.mod",-298+(j==0?-75:75),side*54,0);
            }
        }
        Add("water","1921-gamedata.base",-23,345,45);
        Add("tank","12840-nodes_otto.mod",-98,378,0);
        Add("store","5251-TwoStorey.mod",-102,325,-70);
        Add("barrels","896-gamedata.base",-143,325,0);
        Add("market","18028-small_changes_otto.mod",-87,328,20);
        Add("fire","16848-nodes_otto1.mod",-41,289,20);
        Add("sun-gate-n","43322-changes_otto.mod",123,123,90,13.8f);
        Add("sun-gate-s","43322-changes_otto.mod",156,226,90,13.8f);

        // Native farm plots and wells on the level ground below the archive.
        foreach(var (code,x,z) in new[]{("leaf",488,455),("mint",488,605),("root",488,755)}) {
            string plot="murim-field-"+code;
            if(db.Find(plot)!=null) Add("garden-"+code,plot,x,z,0);
        }
        Add("garden-well","1921-gamedata.base",379,430,0);
        Add("garden-store","12840-nodes_otto.mod",325,430,0);
        Add("wind","1999-gamedata.base",-470,756,180);
        Add("wind-ne","1999-gamedata.base",1284,-694,180);
        Add("wind-sw","40636-Newwworld.mod",-288,745,180);
        Add("anvil-stores","896-gamedata.base",-255,539,90);

        // Lanterns mark the main paths at dusk. Avoid a fence across the
        // public lane, as junior disciples use the same route to the registrar.
        foreach(var (x,z) in new[]{(-518,-455),(-515,447),(-181,-421),(-193,452),
            (321,-410),(295,451),(623,-395),(610,340),(875,-363),(890,329),
            (941,80),(941,-190),(931,571),(1310,308),(1327,-441)})
            Add($"lamp-{x}-{z}","42309-Newwworld.mod",x,z,0);
        for(int i=0;i<2;i++) {
            int side=i==0?-1:1;
            Add("training-flag-"+i,"43322-changes_otto.mod",921,-49+side*122,90,13.8f);
            Add("view-"+i,"18027-small_changes_otto.mod",672,-55+side*188,90);
            for(int j=0;j<3;j++) Add("practice-"+i+"-"+j,"898-gamedata.base",630+j*42,-55+side*188,side<0?0:180);
        }
    }
}
