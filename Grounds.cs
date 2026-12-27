using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data;
using Meitou.Game.Building;
using Meitou.Data.World;

namespace FourGates;

// Residential grounds are part of the existing town. The registrar, original
// chapter, rulers and city services keep their addresses on both old and new saves.
static class Grounds {
    internal record Pad(string Role,int X,int Z,float Yaw);
    internal record Site(string Code,int X,int Z,float Angle,int Width,int Depth,Pad[] Homes) {
        internal string Prefix=>"murim-"+Code+"-yard-";
        internal Vector2 Point(float x,float z) {
            float a=Angle*MathF.PI/180;
            return new(X+x*MathF.Cos(a)-z*MathF.Sin(a),Z+x*MathF.Sin(a)+z*MathF.Cos(a));
        }
        internal bool Contains(Vector3 p) {
            if(Code=="mist") return Homes.Any(b=>Vector2.DistanceSquared(Point(b.X,b.Z),new(p.X,p.Z))<175*175);
            float a=Angle*MathF.PI/180,x=p.X-X,z=p.Z-Z;
            return MathF.Abs(x*MathF.Cos(a)+z*MathF.Sin(a))<=Width && MathF.Abs(z*MathF.Cos(a)-x*MathF.Sin(a))<=Depth;
        }
    }
    static Pad[] Grand(string code) {
        bool covert=code=="shadow";
        return [
            new("northwatch",-797,-255,0),new("southwatch",-797,255,180),
            new("guard",-800,-615,0),new("quarters",-485,-600,0),
            new("inner",-72,-615,0),new("elders",385,-589,0),new("leader",777,-573,-90),
            new("workshop",-798,606,180),new("dining",-376,610,180),
            new("medicine",35,610,180),new("library",351,604,180),
            new("core",738,591,180),new("training",covert?550:700,0,-90)
        ];
    }
    static Pad[] Terrace(string code)=>[
        new("guard",-570,-394,0),new("quarters",-273,-385,0),new("inner",180,-385,0),
        new("northwatch",579,-378,0),new("library",-570,395,180),
        new(code=="chain"?"medicine":"workshop",-263,395,180),
        new(code=="chain"?"workshop":"medicine",34,395,180),new("core",397,355,180),
        new("elders",534,-20,-90)
    ];
    static Pad[] Retreat(bool hub)=>[
        new("library",-435,-292,0),new(hub?"dining":"inner",-4,-273,0),new("guard",432,-298,0),
        new(hub?"inner":"quarters",hub?-306:-335,277,180),new("workshop",hub?79:-40,290,180),
        new(hub?"core":"medicine",hub?420:306,hub?228:290,180)
    ];
    internal static readonly Site[] Sites=[
        new("court",75172,-71796,157.5f,1020,893,Grand("court")),
        new("iron",-88274,17900,11.25f,765,638,Terrace("iron")),
        new("scroll",-22240,-78786,101.25f,638,510,Retreat(false)),
        new("shadow",36745,-69108,0,1020,893,Grand("shadow")),
        new("reed",-36207,-91984,33.75f,765,638,Terrace("reed")),
        new("chain",55758,69199,56.25f,765,638,Terrace("chain")),
        new("wheel",9247,63994,33.75f,765,638,Terrace("wheel")),
        // A narrow shelf directly east of Mongrel. No gate across either town approach.
        new("mist",-82558,-37630,0,0,0,[
            new("quarters",1280,-560,0),new("library",1260,-240,90),
            new("medicine",1460,20,-90),new("northwatch",1180,480,180)]),
        new("eclipse",-54278,5232,90,638,510,Retreat(true))
    ];
    internal static Site? For(string code)=>Array.Find(Sites,x=>x.Code==code);
    internal static string Template(string code,string role)=>"murim-"+code+"-"+role;
    internal static bool Added(string key)=>key.StartsWith("murim-",StringComparison.Ordinal)&&key.Contains("-yard-",StringComparison.Ordinal)&&!key.StartsWith(SunCompound.Prefix,StringComparison.Ordinal);
    // These exterior practice spots have no interior. Match only their
    // exact transformed coordinates when the ordinary town radius runs out.
    internal static int PracticeX(int width)=>width>=1000?-458:width>=765?-525:45;
    internal static int PracticeZ(int width)=>width>=1000?229:width>=765?155:91;
    internal static string? PracticeTown(Vector3 pt,string model) {
        if(model!="898-gamedata.base" && model!="3461-otto.mod") return null;
        foreach(var st in Sites) {
            if(st.Code=="mist" || !st.Contains(pt))continue;
            foreach(int side in new[]{-1,1})for(int j=0;j<(st.Width>=1000?4:2);j++) {
                var at=model=="898-gamedata.base"?st.Point(PracticeX(st.Width)+43*j,side*PracticeZ(st.Width)):st.Point(-st.Width+240+43*j,side*96);
                if(Vector2.DistanceSquared(new(pt.X,pt.Z),at)<.001f) return Order.All.Single(o=>o.Code==st.Code).Seat.town;
            }
        }
        return null;
    }

    // Local height offsets measured against each doorway and its sloping approach.
    static int Foundation(string code,string role)=>(code,role) switch {
        ("iron","elders")=>31, ("iron","medicine")=>30, ("iron","core")=>21,
        ("court","leader")=>25, ("court","training")=>5,
        ("shadow","core")=>26, ("mist","medicine")=>19,
        ("eclipse","dining")=>16, _=>12
    };

    internal static string Directions(string code)=>code switch {
        "court"=>"The Golden Court grounds lie east of Heft.",
        "iron"=>"Look southeast of Admag for the disciple towers.",
        "scroll"=>"The monastery is down the mountain, southeast of World's End. Follow the pass.",
        "shadow"=>"The training grounds lie southeast of Stoat.",
        "reed"=>"The school is in the hills north of the village, a little to the east.",
        "chain"=>"The lower school is far below Spring, southeast of town.",
        "wheel"=>"Look west of Mourn for the training yard and its windmills.",
        "mist"=>"The disciple towers stand outside Mongrel's eastern wall, up on the shelf.",
        "eclipse"=>"Sleep and recover in town. The practice yard lies southwest of The Hub.",
        _=>""
    };
    internal static void Place(GameDatabase db,WorldLevelData levels,TerrainHeightmap terrain) {
        foreach(var site in Sites) {
            var s=Order.All.Single(o=>o.Code==site.Code);
            if(db.Find(Template(s.Code,"library"))==null) continue;
            void Add(string key,string model,float x,float z,float yaw,float height=0,string layout="") {
                var p=site.Point(x,z);
                string id=site.Prefix+key;
                var zone=WorldLayout.ZoneOf(p.X,p.Y);
                if(levels.Zones.TryGetValue(zone,out var cell) && cell.Find(WorldLevelData.BuildingListId)?.Instances.ContainsKey(id)==true) return;
                var place=new BuildingPlacement(zone,id,model,new(p.X,height,p.Y),
                    Quaternion.CreateFromAxisAngle(Vector3.UnitY,(yaw-site.Angle)*MathF.PI/180),id+"-Smw",terrain.BuildingGroundAt(p.X,p.Y)+height)
                    {InteriorLayout=layout};
                var file=LevelEdits.PlacedFile(place,db.Find(model)!.Name);
                file.Records[0].Strings["owner faction ID"]=s.Id;
                levels.ApplyEdit(zone,file,"Kenshi Martial World");
            }
            foreach(var pad in site.Homes) {
                var spec=SunHomes.Spec(pad.Role);
                Add(pad.Role,spec.Model,pad.X,pad.Z,pad.Yaw,Foundation(site.Code,pad.Role),spec.Layout);
            }
            if(site.Code=="mist") {
                Add("signal","43322-changes_otto.mod",1080,-386,90,14);
                Add("beacon","42309-Newwworld.mod",1335,-93,0);
                Add("lamp","42309-Newwworld.mod",1110,303,0);
                continue;
            }
            int w=site.Width,d=site.Depth;
            const string wall="2916-Walls2.mod";
            foreach(int side in new[]{-1,1}) {
                // Two open ends preserve a continuous public lane even after a change of owner.
                for(int i=0;i<2*w/255;i++) Add($"wall-{side}-{i}",wall,-w+i*255,side*d,90);
                for(int i=0;i<(d-100)/255;i++)
                    foreach(int end in new[]{-1,1})
                        Add($"end-{end}-{side}-{i}",wall,end*w,side*(d-i*255),side>0?180:0);
                Add("standard-"+side,"43322-changes_otto.mod",-w+55,side*66,90,14);
                foreach(int j in new[]{-1,1})Add($"lamp-{side}-{j}","42309-Newwworld.mod",j*(w-35),side*99,0);
                if(w>=1000) {
                    Add("shade-"+side,"18027-small_changes_otto.mod",-390,side*229,90);
                    Add("banner-"+side,"43322-changes_otto.mod",202,side*127,90,14);
                    Add("stores-"+side,"896-gamedata.base",-546,side*330,0);
                }
                for(int j=0;j<(w>=1000?4:2);j++) {
                    Add($"forms-{side}-{j}","898-gamedata.base",PracticeX(w)+43*j,side*PracticeZ(w),side<0?0:180);
                    Add($"seat-{side}-{j}","3461-otto.mod",-w+240+43*j,side*96,90);
                }
                if(w>=765) {
                    Add("light-"+side,"42309-Newwworld.mod",-109,side*164,0);
                    Add("rack-"+side,"5356-furniture_otto.mod",-208,side*168,90);
                }
            }
            if(site.Code=="wheel") {
                Add("wind","1999-gamedata.base",-55,-194,90);
                Add("wind2","1999-gamedata.base",335,-190,90);
                Add("anvil","896-gamedata.base",14,-147,0);
            } else if(site.Code=="court") {
                foreach(int side in new[]{-1,1})for(int j=0;j<3;j++)
                    Add($"court-{side}-{j}","43322-changes_otto.mod",-84+j*113,side*205,90,14);
            } else if(site.Code=="shadow") {
                Add("shelter","18027-small_changes_otto.mod",142,264,0);
                Add("stall","5251-TwoStorey.mod",100,-275,0);
            } else if(site.Code=="reed" || site.Code=="chain") {
                Add("well","1921-gamedata.base",186,162,0);
                Add("water","12840-nodes_otto.mod",105,169,0);
            } else if(site.Code=="iron") {
                Add("weapon-rack","5356-furniture_otto.mod",200,112,90);
                Add("supply","896-gamedata.base",220,-180,0);
            } else if(site.Code=="scroll"){
                Add("flag","43322-changes_otto.mod",230,80,90,14);
                Add("flag2","43322-changes_otto.mod",230,-80,90,14);
            } else if(site.Code=="eclipse") {
                Add("supplies","896-gamedata.base",288,72,0);
            }
        }
    }
}
