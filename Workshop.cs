using System;
using System.Linq;
using System.Collections.Generic;
using Meitou.Data.Fcs;
using Meitou.Modding;

namespace FourGates;

// All production runs on Meitou's existing queue, storage, research and job systems.
static class Workshop {
    internal const string ElderSeat="murim-hall-elder-seat", LeaderSeat="murim-hall-leader-seat";
    internal static int HallBonus(string record,Disciple d)=>record switch {
        Cushion=>SeatBonus(Cushion),
        "murim-platform" when d.Standing>=2=>SeatBonus(record),
        "murim-refined-platform" when d.Standing==3=>SeatBonus(record),
        ElderSeat when d.NpcOffice is 5 or 7=>SeatBonus("murim-refined-platform"),
        LeaderSeat when d.Reigning=>SeatBonus("murim-qi-platform"),
        _=>0
    };
    internal const string Cushion="murim-cultivation-seat";
    internal static int SeatBonus(string? record)=>record switch {
        Cushion=>15, "murim-platform"=>25, "murim-refined-platform"=>35,
        "murim-qi-platform"=>50, "murim-ancient-chamber"=>75, _=>0
    };
    internal const string Dispensary="murim-chapter-dispensary";
    internal const string GrandHall="murim-grand-hall";
    internal const string Hall="murim-sect-hall";
    internal static readonly (string code,string source,string name,int balance,string vendor)[] Patterns={
        ("court","901-gamedata.base","Jade Court Jian",-2,"52318-rebirth.mod"),
        ("sun","52292-rebirth.mod","Noonday Cleaver",2,"vendWeapon"),
        ("iron","52306-rebirth.mod","Mountain Breaker",-1,"51312-rebirth.mod"),
        ("scroll","52303-rebirth.mod","Scholar's Baton",-2,"1026-gamedata.base"),
        ("shadow","924-gamedata.base","Veiled Knife",2,"50974-rebirth.mod"),
        ("reed","52308-rebirth.mod","Rain Glaive",-1,"1026-gamedata.base"),
        ("wheel","52290-rebirth.mod","Axle Truncheon",2,"51312-rebirth.mod"),
        ("mist","923-gamedata.base","Mist Cutter",-2,"57326-rebirth.mod"),
        ("eclipse","903-gamedata.base","Crescent Dao",1,"1026-gamedata.base")
    };
    internal static string Arm(string code)=>"murim-pattern-"+code;
    internal static void Edit(ModDataContext c) {
        FcsRecord Copy(string source,string id,string name) {
            var record=c.Data.Find(source)!.ToFcsRecord();
            record.StringId=id; record.Name=name;
            c.Apply(record);
            return record;
        }
        FcsRecord Project(string id,string name,string description,int level,string cost,int count,params string[] needs) {
            var r=c.Add("murim-study-"+id,FcsRecordType.Research,name);
            r.Strings["category"]="Martial schools";
            r.Strings["description"]=description;
            r.Ints["level"]=level; r.Ints["time"]=level*3;
            r.References["cost"]=new(){new(cost,count,0,0)};
            r.References["requirements"]=needs.Select(n=>new FcsReference(n,0,0,0)).ToList();
            return r;
        }
        FcsRecord Building(FcsRecord project,string source,string id,string name,string description,string? function=null) {
            var b=Copy(source,id,name);
            b.Strings["building group"]="";
            b.Strings["Description"]=description;
            b.References.Remove("upgrades to");
            if(function!=null) b.References["functionality"]=new(){new(function,0,0,0)};
            if(!project.References.ContainsKey("enable buildings")) project.References["enable buildings"]=new();
            project.References["enable buildings"].Add(new(id,0,0,0));
            return b;
        }
        var room=Project("hall","Chapter furnishings","Build study and writing desks, a tailoring bench, an archive chest and meditation cushions.",1,Art.Book,2,
            "1886-gamedata.base","62165-rebirth.mod");
        Building(room,"1875-gamedata.base","murim-study-desk","Martial Study Desk","Copy carried or learned pages for one Book in one hour. Research new pages in TEC / Martial arts and print them at the Martial Writing Desk.");
        Building(room,"3466-otto.mod","murim-archive","Manual Archive","A metal chest for storing physical manuals and books.");
        Building(room,"5359-furniture_otto.mod","murim-cushion","Disciple's Cushion","A sitting place for the training hall.");
        var finish=Copy("3403-otto.mod","murim-seat-finish","Rush, enamel and aged bronze");
        const string root=@".\mods\Kenshi Martial World\";
        foreach(string suffix in new[]{""," 2"}) {
            finish.Filenames["texture map"+suffix]=root+"meditation.dds";
            finish.Filenames["normal map"+suffix]=root+"meditation_normal.dds";
            finish.Filenames["metalness map"+suffix]=root+"meditation_metal.dds";
        }
        // Reference installed textures. Each surface has its own UV scale and normal map.
        FcsRecord Salvage(string key,string diffuse,string normal) {
            var material=Copy("3403-otto.mod","murim-seat-"+key,key);
            const string atlas=@".\data\buildings\materials\";
            foreach(string suffix in new[]{""," 2"}) {
                material.Filenames["texture map"+suffix]=atlas+diffuse+".dds";
                material.Filenames["normal map"+suffix]=atlas+normal+".dds";
                material.Filenames["metalness map"+suffix]="";
            }
            return material;
        }
        var panels=Salvage("scrap","redpaintrust","redpaintrust_n");
        var stone=Salvage("slab","concrete01","concrete01_n");
        var textile=Salvage("cloth","Tiling_Cloth_diffuse","Tiling_Cloth_normal");
        void Model(FcsRecord seat) {
            var part=Copy("5346-furniture_otto.mod",seat.StringId+"-frame",seat.Name+" frame");
            part.Filenames["phs or mesh"]=root+seat.StringId+".mesh";
            part.References["material"]=new(){new(finish.StringId,0,0,0)};
            seat.References["parts"]=new(){new(part.StringId,0,100,0)};
            void Skin(string suffix,FcsRecord material) {
                var id=seat.StringId+"-"+suffix;
                var trim=Copy("5346-furniture_otto.mod",id,seat.Name+" "+suffix);
                trim.Filenames["phs or mesh"]=root+id+".mesh";
                trim.Filenames["xml collision"]="";
                trim.References["material"]=new(){new(material.StringId,0,0,0)};
                seat.References["parts"].Add(new(id,0,100,0));
            }
            Skin("wrap",textile);
            if(seat.StringId!=Cushion) Skin("metal",panels);
            if(seat.StringId=="murim-platform") Skin("stone",stone);
        }
        Model(Building(room,"5359-furniture_otto.mod",Cushion,"Meditation Cushion","Assign Meditate nearby to walk here and practise seated. Holds one practitioner."));
        const string plates="42159-gamedata.base",cloth="584-gamedata.base",parts="42164-gamedata.base";
        FcsRecord Seat(string id,string name,int level,string? prerequisite,int price,params (string item,int count)[] costs) {
            string desc=$"One practitioner. +{SeatBonus(id)}% Qi from meditation. Shift-click MEDITATE nearby to use the best free seat.";
            FcsRecord tech;
            if(prerequisite!=null)
                tech=Project(id,name,desc,level,level==2?Art.Book:Art.Ancient,level==2?3:1,prerequisite);
            else {
                tech=c.Add("plans-"+id,FcsRecordType.Research,name);
                tech.Bools["blueprint only"]=true;
                tech.Ints["level"]=level;
                tech.Ints["money"]=price;
                tech.Strings["category"]="Martial schools";
                tech.Strings["description"]=desc;
            }
            var seat=Building(tech,"5359-furniture_otto.mod",id,name,desc);
            seat.References["construction"]=costs.Select(x=>new FcsReference(x.item,x.count,0,0)).ToList();
            seat.Ints["build materials"]=costs.Sum(x=>x.count);
            Model(seat);
            if(id is "murim-refined-platform" or "murim-qi-platform") {
                bool elder=id=="murim-refined-platform";
                var reserved=Copy("5359-furniture_otto.mod",elder?ElderSeat:LeaderSeat,
                    elder?"Elder's Refined Meditation Platform":"Sect Leader's Qi Gathering Platform");
                // No generic chair jobs or building unlock. Only the meditation task reserves these.
                reserved.References.Remove("functionality");
                reserved.References.Remove("upgrades to");
                reserved.References["parts"]=new(seat.References["parts"]);
                reserved.Strings["Description"]=(elder?"For this sect's Elders and Grand Elder.":"For this sect's reigning leader.")+
                    $" +{SeatBonus(id)}% Qi from meditation. Shift-click MEDITATE nearby.";
            }
            return tech;
        }
        var platform=Seat("murim-platform","Meditation Platform",2,room.StringId,0,("580-gamedata.base",3),(cloth,2));
        Seat("murim-refined-platform","Refined Meditation Platform",3,platform.StringId,0,(plates,4),(cloth,3),(parts,2));
        var qi=Seat("murim-qi-platform","Qi Gathering Platform",4,null,18000,(plates,6),(cloth,3),(parts,5),(Art.Ancient,1));
        var chamber=Seat("murim-ancient-chamber","Ancient Cultivation Chamber",5,null,48000,
            (plates,10),(parts,8),(Art.Engineering,1),("43392-changes_otto.mod",1));
        // Blueprint references are weighted research IDs. Native shops restock and ruins roll once.
        foreach(var (list,common,rare) in new[]{("52319-rebirth.mod",100,45),("48675-rebirth.mod",12,5),("51378-rebirth.mod",10,3)}) {
            var pool=c.Edit(list);
            pool.References["blueprints"]=new(){new(qi.StringId,common,0,0),new(chamber.StringId,rare,0,0)};
        }
        Scribe.Edit(c,room);
        // Faction research authorizes a first printing. Reading a finished copy
        // is individual and never requires a faction, membership or research.
        for(int i=0;i<Art.All.Length;i++) for(int page=1;page<=4;page++) {
            var art=Art.All[i];
            string cost=page switch {1 or 2=>Art.Book,3=>Art.Ancient,_=>Art.Engineering};
            string needs=page==1?room.StringId:Manuals.Project(i,page-1);
            var tech=Project($"manual-{i}-{page}",$"{art.Name} - Page {page}",
                $"{art.Grade} / {art.Label}. Unlocks printing at a Martial Writing Desk for one Book. "+
                $"Read for an hour to train up to {Manuals.Ceiling(page)} ({Manuals.Goals[page]} points). Includes earlier pages. "+
                (page==1?"":Techniques.Names[i]+" / "+Techniques.Hints[i]),page,cost,page==2?2:1,needs);
            tech.Strings["category"]="Martial arts";
            tech.References["enable item"]=new(){new(Manuals.Record(i,page),0,0,0)};
        }
        var hall=Copy("3384-TwoStorey.mod",Hall,"Sect Hall");
        hall.Strings["Description"]="A school for your disciples. Stand beside the finished hall and hold right-click to found your sect. Install an indoor training dummy to register headquarters.";
        c.Edit("1892-gamedata.base").References["enable buildings"]=new(){new(Hall,0,0,0),new(GrandHall,0,0,0)};

        var grand=Copy("4078-D-TwoStorey.mod",GrandHall,"Grand Sect Hall");
        grand.Strings["Description"]=hall.Strings["Description"];


        // Member queues bind to these layout IDs. Keep the faction storage private.
        foreach(var (source,key,label) in new[]{
            ("5465-new_furniture_otto.mod","nursery","Herb Nursery"),
            ("1936-gamedata.base","alchemy","Alchemy Bench"),
            ("1944-gamedata.base","furnace","Pill Furnace")}) {
            var fixture=Copy(source,"murim-hall-"+key,label);
            // These hand-operated hall variants must also work in towns without a grid.
            fixture.Ints["power output"]=0;
            fixture.Bools["has inventory"]=false;
            fixture.Bools["has lock"]=false;
            fixture.References["functionality"]=new(){new(key=="furnace"?"murim-hall-cooking":"murim-work-"+key,0,0,0)};
            fixture.References.Remove("upgrades to");
            fixture.Strings["building group"]="";
        }

        var herbal=Project("herbs","Mountain pharmacy","Grow herbs, brew tonics and salves, and build medicinal baths. Under Storage, choose shared boxes for herbs and medicines or a separate box for each supply.",2,Art.Book,3,"2263-gamedata.base");
        var advanced=Project("pills","Pill refinement","Build pill and elixir furnaces and a Poison Table. Add Clarity pills and Quiet Needle poison to the dispensary.",3,Art.Ancient,1,
            herbal.StringId,"2270-gamedata.base");
        var apothecary=Copy("2115-gamedata.base","murim-herbal-work","Prepare herbs");
        apothecary.Ints["stat used"]=0;
        apothecary.References.Remove("consumes");
        apothecary.References["item crafts"]=new();
        herbal.References["enable item"]=new(); advanced.References["enable item"]=new();
        for(int i=2;i<=6;i++) {
            var remedy=Path.MedicineId(i);
            apothecary.References["item crafts"].Add(new(remedy,6,0,0));
            (i is 4 or 5?advanced:herbal).References["enable item"].Add(new(remedy,0,0,0));
        }
        Building(herbal,"2267-gamedata.base",Dispensary,"Chapter Dispensary","Bring herbs and power. Stand beside the bench for a one-hour medicinal bath with tonic and salve.",apothecary.StringId);

        void Station(FcsRecord project,string key,string name,string description,params int[] products) {
            var work=Copy("2115-gamedata.base","murim-work-"+key,name);
            work.References.Remove("consumes"); work.Ints["stat used"]=0;
            work.References["item crafts"]=new();
            foreach(int i in products) {
                string item=Path.MedicineId(i);
                work.References["item crafts"].Add(new(item,6,0,0));
                if(i>6 || i==1) project.References["enable item"].Add(new(item,0,0,0));
            }
            Building(project,"2267-gamedata.base","murim-"+key,name,description,work.StringId);
        }
        Station(herbal,"nursery","Herb Nursery","Herbalism. Root 0, Silvermint 25, Snow lotus 75, Golden ginseng 100.",1,7,8,9);
        Station(herbal,"alchemy","Alchemy Bench","Start with Reedleaf tonic and Root salve. Alchemy unlocks Still water 20, Mint decoction 30, poison and antidote 40, Lotus balm 65.",2,3,10,5,6,14,15);
        Station(advanced,"poison","Poison Table","Alchemy 40. Prepare Quiet Needle poison and Clear spring antidote.",5,6);
        Station(advanced,"furnace","Pill Furnace","Alchemy. Clarity 60, Clear blood 70, Silk channel 80, Golden Marrow 95 with the sect formula.",4,11,12,16);

        // All three facilities get independent building records. Only the new
        // stove uses this restricted cooking list. The original still cooks food.
        var cooking=Copy("43954-rebirth.mod","murim-pill-cooking","Prepare medicinal pills");
        cooking.Ints["stat used"]=0;
        cooking.Ints["tech level"]=100;
        cooking.References["item crafts"]=new();
        foreach(int i in new[]{4,11,12,10,16}) cooking.References["item crafts"].Add(new(Path.MedicineId(i),6,0,0));
        Building(advanced,"1944-gamedata.base","murim-pill-stove","Pill Furnace (Stove)",
            "Queue a pill recipe. Supply both ingredients and assign an alchemist. Collect the pills from the output.",cooking.StringId);

        // Preserve the older workbench and its recipe IDs. The town stove also serves as the chapter still.
        var still=Copy("43954-rebirth.mod","murim-elixir-cooking","Distil elixirs");
        still.Ints["stat used"]=0;
        still.Ints["tech level"]=100;
        still.References["item crafts"]=new(){new(Path.MedicineId(13),6,0,0)};
        advanced.References["enable item"].Add(new(Path.MedicineId(13),0,0,0));
        Building(advanced,"1944-gamedata.base","murim-elixir-stove","Elixir Furnace",
            "Alchemy 60. Distil a Reedleaf tonic and a Clarity pill into a Breakthrough elixir.",still.StringId);
        var townStove=Copy("43954-rebirth.mod","murim-hall-cooking","Chapter pill refinement");
        townStove.Ints["stat used"]=0;
        townStove.Ints["tech level"]=100;
        townStove.References["item crafts"]=new();
        foreach(int i in Path.Stations["murim-hall-furnace"])
            townStove.References["item crafts"].Add(new(Path.MedicineId(i),6,0,0));
        // Use the native booze barrel's weathered set at every construction condition.
        var timber=Copy("3403-otto.mod","murim-bath-timber","Worn barrel staves");
        foreach(string map in new[]{"texture map","normal map","metalness map"})
            timber.Filenames[map]=timber.Filenames[map+" 2"];
        var material=Copy("3403-otto.mod","murim-bath-material","Herbal infusion");
        const string prefix=@".\mods\Kenshi Martial World\herbal_bath";
        foreach(string suffix in new[]{""," 2"}) {
            material.Filenames["texture map"+suffix]=prefix+".dds";
            material.Filenames["normal map"+suffix]=prefix+"_normal.dds";
            material.Filenames["metalness map"+suffix]=prefix+"_metal.dds";
        }
        var tub=Copy("3443-D-otto.mod","murim-bath-part","Soaking tub");
        tub.Filenames["phs or mesh"]=prefix+".mesh";
        tub.References["material"]=new(){new(timber.StringId,0,0,0)};
        var water=Copy("3443-D-otto.mod","murim-bath-water","Floating herbs");
        water.Filenames["phs or mesh"]=prefix+"_water.mesh";
        water.Filenames["xml collision"]="";
        water.References["material"]=new(){new(material.StringId,0,0,0)};
        var bath=Copy("3460-otto.mod","murim-bath","Medicinal Bath");
        bath.Strings["building group"]="";
        bath.Strings["Description"]="Bring 1 Reedleaf tonic and 1 Root salve. Select Soak and rest for an hour to recover Qi and ease internal injuries.";
        bath.References["parts"]=new(){new(tub.StringId,0,100,0),new(water.StringId,0,100,0)};
        herbal.References["enable buildings"].Add(new(bath.StringId,0,0,0));

        Path.Plots(c,herbal);
        var standard=Project("arms","Courtyard arms","Forge the Court, Scroll, Shadow, Reed and Eclipse patterns. Sew Chainbreaker Bindings at a clothing bench.",2,Art.Book,4,"52323-rebirth.mod");
        var elite=Project("steel","Tempered school arms","Forge the Sun, Iron, Wheel and Mist patterns.",3,Art.Engineering,1,standard.StringId,"2106-gamedata.base");
        standard.References["enable weapon type"]=new(); elite.References["enable weapon type"]=new();
        foreach(var p in Patterns) {
            var id=Arm(p.code);
            var weapon=Copy(p.source,id,p.name);
            var sect=Order.All.First(o=>o.Code==p.code);
            weapon.Ints["attack mod"]=weapon.Ints.GetValueOrDefault("attack mod")+p.balance;
            weapon.Ints["defence mod"]=weapon.Ints.GetValueOrDefault("defence mod")-p.balance;
            weapon.Strings["description"]=sect.Name+" pattern. "+(p.balance>0?"Balanced for attack at the expense of guard.":"Balanced for guard at the expense of attack.");
            var project=p.code is "sun" or "iron" or "wheel" or "mist"?elite:standard;
            project.References["enable weapon type"].Add(new(id,0,0,0));
            c.Edit(p.vendor).References["weapons"]=new(){new(id,45,0,0)};
        }
        foreach(var maker in new[]{"917-gamedata.base","1057-gamedata.base","927-gamedata.base"})
            c.Edit(maker).References["weapon types"]=Patterns.Select(p=>new FcsReference(Arm(p.code),100,0,0)).ToList();
        var wraps=Copy("2326-gamedata.base",Arm("chain"),"Chainbreaker Bindings");
        wraps.Strings["description"]="Broken Chain hand wraps. A heavier weave trades one point of unarmed skill for greater fist protection.";
        wraps.Ints["unarmed bonus"]=3;
        wraps.Floats["fist injury mult"]=.2f;
        c.Edit("2931-gamedata.base").References["armour crafts"]=new(){new(wraps.StringId,0,0,0)};
        standard.References["enable armour"]=new(){new(wraps.StringId,0,0,0)};
        c.Edit("1026-gamedata.base").References["armours"]=new(){new(wraps.StringId,25,0,0)};

        var meal=Copy("1016-gamedata.base","murim-reed-congee","Reedleaf Congee");
        meal.Strings["description"]="Rice simmered with Reedleaf. A common meal at roadside inns.";
        meal.Floats["charges"]=60;
        meal.Ints["value"]=175;
        // CraftBench has two input sections. Start with cooked rice to keep both costs.
        meal.References["ingredients"]=new(){new("1016-gamedata.base",100,0,0),new(Path.MedicineId(0),100,0,0)};
        c.Edit("43954-rebirth.mod").References["item crafts"]=new(){new(meal.StringId,6,0,0)};
        c.Edit("43962-rebirth.mod").References["enable item"]=new(){new(meal.StringId,0,0,0)};
        var menu=c.Add("murim-inn-menu",FcsRecordType.VendorList,"Tea house fare");
        menu.Ints["items count"]=10;
        menu.References["items"]=new(){new(meal.StringId,100,0,0),new(Path.MedicineId(0),45,0,0),
            new(Path.MedicineId(2),20,0,0),new("1914-gamedata.base",60,0,0)};
    }
}

