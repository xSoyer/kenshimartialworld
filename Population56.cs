using System.Linq;
using System.Collections.Generic;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation.Bodies;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Modding;

namespace FourGates;

// Neutral road companies use their own squad templates under the existing
// Drifters faction. No new diplomacy indices, housing claims or police jobs.
static class Population56 {
    const string Drifters="51707-rebirth.mod";
    const string Inn="14499-gamedata.base", Walk="3382-gamedata.base";
    const string Roads="2675-gamedata.base", Patrol="50852-rebirth.mod";
    const string Sabre="903-gamedata.base", Blade="924-gamedata.base";
    const string Gi="564-gamedata.base", Robe="2189-gamedata.base", Dyed="51707-Dialogue.mod";
    const string Straw="575-gamedata.base", Rattan="2185-gamedata.base", Basket="45556-changes_otto.mod";
    const string Prefix="murim-road-";

    internal static void Edit(ModDataContext context) {
        if(context.Data.Find(Drifters)==null || context.Data.Find("44861-rebirth.mod") is not {} source) return;
        void Person(string role,string name,int ability,string coat,string hat,string blade="",bool unique=false) {
            var actor=source.ToFcsRecord();
            actor.StringId=Prefix+role;
            actor.Name=name;
            actor.Bools["unique"]=unique;
            foreach(var group in new[]{"stats","bounties","dialogue package","dialogue","color","crossbows","weapons"})
                actor.References.Remove(group);
            actor.Ints["combat stats"]=actor.Ints["unarmed stats"]=actor.Ints["strength"]=ability;
            actor.Ints["stats randomise"]=unique?0:3;
            // Seed only new spawns. Existing residents keep their saved bodies and careers.
            string? origin=role switch {
                "elder"=>"17946-stick_people.mod","carver"=>"5276-chareditor.mod",
                "pilgrim"=>"18960-gamedata.base","lin"=>"17-gamedata.quack","qiao"=>"18019-gamedata.base",_=>null
            };
            if(origin!=null && context.Data.Find(origin)!=null)
                actor.References["race"]=new(){new(origin,100,0,0)};
            if(role=="elder") {
                var profile=context.Add(Prefix+"elder-craft",FcsRecordType.Stats,"Reed Mat / old joint repairer");
                var values=CharacterStats.FromGroups(ability,ability,actor.Ints.GetValueOrDefault("stealth stats"),actor.Ints.GetValueOrDefault("ranged stats"),ability);
                values[(int)StatsEnumerated.Robotics]=70;
                foreach(var skill in StatsInfo.RecordStats)profile.Floats[StatsInfo.FieldName(skill)!]=values[(int)skill];
                actor.References["stats"]=new(){new(profile.StringId,0,100,0)};
            }
            actor.Ints["NPC class"]=(int)FundamentalType.Adventurer;
            actor.Floats["faction importance"]=0;
            actor.References["clothing"]=new(){new(coat,1,100,0),new("550-gamedata.base",1,100,0),
                new("557-gamedata.base",1,100,0),new(hat,1,100,0)};
            if(blade!="") actor.References["weapons"]=new(){new(blade,1,100,0)};
            actor.References["inventory"]=new(){new("209-gamedata.base",1,100,0)};
            string? lot=role switch {"lot"=>"coin-3","fence"=>"worm-2","bookseller"=>"splint-1",_=>null};
            if(lot!=null && context.Data.Find("murim-folio-"+lot)!=null)
                actor.References["inventory"].Add(new("murim-folio-"+lot,1,100,0));
            if(role=="fence") foreach(string stock in new[]{"murim-remedy-poison","murim-folio-coin-3"})
                if(context.Data.Find(stock)!=null) actor.References["inventory"].Add(new(stock,1,100,0));
            if(role=="physician") foreach(string item in new[]{"murim-remedy-tonic","murim-remedy-salve","murim-remedy-antidote"})
                if(context.Data.Find(item)!=null) actor.References["inventory"].Add(new(item,1,100,0));
            if(role is "escort" or "beggar") actor.References["inventory"].Add(new("42334-changes_otto.mod",1,100,0));
            if(role.StartsWith("lin") || role.StartsWith("qiao")) {
                bool lin=role.StartsWith("lin");
                var dye=context.Add(actor.StringId+"-dye",FcsRecordType.ColorData,name+" livery");
                dye.Ints["color 1"]=lin?0x38484B:0x73352E;
                dye.Ints["color 2"]=lin?0xC1D4BC:0xEDBB68;
                actor.References["color"]=new(){new(dye.StringId,0,0,0)};
            }
            context.Apply(actor);
        }
        Person("lin","Lin Wen",48,Dyed,Rattan,Sabre,true);
        Person("qiao","Qiao Yu",46,Dyed,Straw,Blade,true);
        Person("lin-student","Lin House Disciple",34,Dyed,Rattan,Sabre);
        Person("qiao-student","Qiao House Disciple",34,Dyed,Straw,Blade);
        Person("escort","Ferry Road Escort",32,Gi,Rattan,Sabre);
        Person("beggar","Bowl Carrier",16,Gi,Straw);
        Person("physician","Wayfarer Physician",25,Robe,Rattan);
        Person("rogue","Disowned Disciple",35,Gi,Basket,Blade);
        Person("elder","Reed Mat Elder",74,Robe,Straw,unique:true);
        Person("assassin","Ash Knife",44,"2154-gamedata.base",Basket,Blade);
        Person("lot","Shen, Nine Seals Auction House",35,Dyed,Straw,unique:true);
        Person("fence","The Black Ledger",40,Gi,Basket,unique:true);
        Person("bookseller","Long Road Bookseller",24,Robe,Straw);
        Person("pilgrim","Rain Road Pilgrim",68,Robe,Straw,Sabre);
        Person("carver","Stone Carver",72,Gi,Rattan,Blade);
        Person("hunter","Warrant Reader",41,Gi,Straw,Sabre);

        void Group(string role,string title,string ai,string[] stops,string? partner=null) {
            bool mobile=ai is Roads or Patrol;
            var template=context.Add(Prefix+role+(mobile?"-route":"-guest"),FcsRecordType.SquadTemplate,title);
            template.Bools["dont multiply"]=true;
            template.References["leader"]=new(){new(Prefix+role,1,100,0)};
            if(partner!=null) template.References["squad"]=new(){new(Prefix+partner,1,1,0)};
            template.References["faction"]=new(){new(Drifters,0,0,0)};
            template.References["AI packages"]=new(){new(ai,0,0,0)};
            foreach(var stop in stops) {
                string town=stop=="heng"?"1074-gamedata.base":Order.All.Single(o=>o.Code==stop).Seat.town;
                if(context.Data.Find(town)?.Type!=FcsRecordType.Town) continue;
                var patch=context.Edit(town);
                string list=mobile?"roaming squads":"bar squads";
                patch.References.TryAdd(list,new());
                patch.References[list].Add(new(template.StringId,1,mobile?0:100,0));
            }
        }
        Group("lin","House Lin",Walk,["court"],"lin-student");
        Group("qiao","House Qiao",Walk,["shadow"],"qiao-student");
        Group("lin-student","Lin Courtyard",Inn,["heng"]);
        Group("qiao-student","Qiao Courtyard",Inn,["heng"]);
        Group("escort","Ferry Road Agency",Walk,["reed"],"escort");
        Group("beggar","Empty Bowl Brotherhood",Walk,["sun"]);
        Group("physician","Wayfarer Clinic",Inn,["iron","eclipse"]);
        Group("rogue","Exiled Student",Inn,["scroll"]);
        Group("elder","Reed Mat School",Inn,["chain"]);
        Group("assassin","Ash Knife Society",Inn,["mist"]);
        Group("lot","Nine Seals Auction House",Inn,["court"]);
        Group("fence","Black Ledger Market",Inn,["eclipse"]);
        Group("bookseller","Long Road Books",Roads,["reed","wheel"],"escort");
        Group("hunter","Warrant Office",Walk,["wheel"]);
        // One slot per origin, sharing the native roaming budget. Uniques only
        // appear in their home town, never in replenishable travelling groups.
        Group("escort","Ferry Road Caravan",Roads,["court","heng"],"escort");
        Group("physician","Travelling Dispensary",Roads,["iron","scroll"],"escort");
        Group("rogue","Road Exile",Roads,["eclipse","chain"]);
        Group("pilgrim","Pilgrims of Nine Oars",Roads,["reed","mist"]);
        Group("carver","Grey Horn Carvers",Roads,["iron","chain"]);
        Group("hunter","Warrant Patrol",Patrol,["shadow","wheel"]);
        Group("assassin","Ash Knife Scout",Patrol,["mist","reed"]);
    }
}
