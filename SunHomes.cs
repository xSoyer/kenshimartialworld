using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Modding;

namespace FourGates;

static class SunHomes {
    const string Prefix="murim-sun-";
    internal const string CoreStudent=Prefix+"core-student", Watch=Prefix+"watch";
    internal const string Residence=Prefix+"residence", Workshop=Prefix+"craft-duty";
    const string LHouse="4014-TwoStorey.mod", Longhouse="4028-TwoStorey.mod",
        Storm="3384-TwoStorey.mod", Tower="4104-D-TwoStorey.mod";
    internal static readonly (string Suffix,string Model,string Layout,string Name,bool Public)[] Homes={
        ("leader",LHouse,"Residential","Sect Leader's Residence",false),
        ("elders",LHouse,"Residential","Elders' Residence",false),
        ("inner",Longhouse,"Barracks","Inner Disciple Quarters",false),
        ("core",LHouse,"Residential","Core Disciple Residence",false),
        ("library",Tower,"Residential","Scripture Pavilion",false),
        ("training","4078-D-TwoStorey.mod","Storm Shelter","Training Hall",true),
        ("medicine",Storm,"Hospital","Medicine Hall",true),
        ("workshop",Storm,"Mechanical Shop","Sect Workshop",false),
        ("dining",Longhouse,"Bakery","Communal Hall",false),
        ("guard",Storm,"Outpost","Guardhouse",false),
        ("northwatch",Tower,"Barracks","North Watchtower",false),
        ("southwatch",Tower,"Barracks","South Watchtower",false)
    };

    // No town-wide resident entries. The same protected placement pass handles
    // the two original buildings and these homes, including admission on load.
    internal static void Assign(GameDatabase db,IReadOnlyList<TownBuilding> buildings,Action<string,TownBuilding?> reserve) {
        foreach(var home in Homes) {
            string id=Prefix+home.Suffix;
            if(db.Find(id)==null) continue;
            var b=buildings.FirstOrDefault(b=>b.InstanceId==SunCompound.Prefix+home.Suffix && b.BuildingId==home.Model);
            if(b!=null) reserve(id,b);
        }
    }

    internal static (string Suffix,string Model,string Layout,string Name,bool Public) Spec(string role)=>
        role=="quarters" ? ("quarters",Tower,"Barracks","Outer Disciple Tower",true) : Homes.Single(b=>b.Suffix==role);
    internal static void Edit(ModDataContext c,Order s) {
        string prefix="murim-"+s.Code+"-";
        string core=prefix+"core-student";
        // Keep local defence, treatment, alarms and night shifts. Never send
        // these guards back to the city's patrol nodes to fill a missing post.
        void Package(string key,string name,bool sentry,bool craft=false) {
            var role=c.Data.Find("2823-gamedata.base")!.ToFcsRecord();
            role.StringId=key;
            role.Name=name;
            foreach(string slot in new[]{"Leader AI Goals","Squad AI Goals"}) {
                var goals=role.References[slot];
                goals.RemoveAll(g=>g.TargetStringId=="965-gamedata.base" ||
                    (!sentry && g.TargetStringId is "1188-gamedata.base" or "2891-gamedata.base"));
                if(craft) goals.AddRange(c.Data.Find("50354-rebirth.mod")!.ToFcsRecord().References["Leader AI Goals"]
                    .Where(g=>g.TargetStringId=="43932-rebirth.mod"));
                if(goals.All(g=>g.TargetStringId!="1136-gamedata.base"))
                    goals.Add(role.References["Squad AI Goals"].Single(g=>g.TargetStringId=="1136-gamedata.base"));
            }
            c.Apply(role);
        }
        if(s.Code=="sun") {
        Package(Watch,"Blazing Sun building watch",true);
        Package(Residence,"Blazing Sun household",false);
        Package(Workshop,"Blazing Sun workshop practice",false,true);
        }
        string Resident(string id,string name,int skill,bool military=false) {
            var r=c.Data.Find(s.Seat.officer)!.ToFcsRecord();
            r.StringId=id;
            r.Name=name;
            r.Bools["unique"]=false;
            foreach(string key in new[]{"bounties","stats","dialogue","dialogue package"}) r.References.Remove(key);
            r.Ints["combat stats"]=r.Ints["unarmed stats"]=r.Ints["strength"]=skill;
            r.Ints["stats randomise"]=2;
            r.Ints["NPC class"]=(int)(military?FundamentalType.Military:FundamentalType.Adventurer);
            r.Floats["faction importance"]=0;
            Culture.Dress(c,s,r);
            c.Apply(r);
            return id;
        }
        Resident(core,"Core Disciple",56);
        string guard=Resident(prefix+"compound-sentry","Courtyard Warden",44,true);
        string attendant=Resident(prefix+"attendant","Hall Steward",32);
        string copyist=Resident(prefix+"copyist","Scripture Keeper",45);
        string healer=Resident(prefix+"healer","Medicine Keeper",38);
        string artisan=Resident(prefix+"artisan","Sect Artisan",36);
        string cook=Resident(prefix+"cook","Kitchen Steward",28);
        var list=s.Code=="sun"?Homes:Grounds.For(s.Code)!.Homes.Select(p=>Spec(p.Role)).ToArray();
        foreach(var home in list) {
            string label=s.Name.Replace(" Sect","")+" "+home.Name;
            var t=c.Add(prefix+home.Suffix,FcsRecordType.SquadTemplate,label);
            t.Strings["building name"]=label;
            t.Strings["layout interior"]=home.Layout;
            t.Bools["public day"]=home.Public;
            t.Bools["public night"]=t.Bools["sell home"]=false;
            t.Bools["dont multiply"]=true;
            t.References["building"]=new(){new(home.Model,0,0,0)};
            t.References["faction"]=new(){new(s.Id,0,0,0)};
            void Household(string lead,string? apprentice=null,int count=1,string job=Residence) {
                t.References["leader"]=new(){new(lead,1,100,0)};
                if(apprentice!=null) t.References["squad"]=new(){new(apprentice,count,count,0)};
                t.References["AI packages"]=new(){new(job,0,0,0)};
            }
            switch(home.Suffix) {
                // The sole patriarch remains at his existing native home.
                case "leader": break;
                case "elders": Household(s.Senior); break;
                case "inner": Household(s.Peer,s.Peer); break;
                case "quarters": Household(s.Junior,s.Junior,5); break;
                case "core": Household(core,core); break;
                case "library": Household(copyist,attendant); break;
                case "training": Household(s.Tutor,attendant); break;
                case "medicine": Household(healer,attendant,job:Workshop); break;
                case "workshop": Household(artisan,attendant,job:Workshop); break;
                case "dining": Household(cook,attendant,job:Workshop); break;
                case "guard": Household(guard,guard,3,Watch); break;
                case "northwatch": case "southwatch":
                    // Mongrel has no separate guardhouse. Its tower houses the whole watch.
                    if(s.Code=="mist") Household(guard,guard,3,Watch);
                    else Household(guard,job:Watch);
                    break;
            }
        }
    }
}
