using System.Collections.Generic;
using System;
using Meitou.Data.Fcs;
using Meitou.Modding;
namespace FourGates;

internal static class WorldModule
{
    static void Chapter(ModDataContext context,Order s)
    {
        var (town,source,_)=s.Seat;
        if(context.Data.Find(town)?.Type!=FcsRecordType.Town ||
            context.Data.Find(source) is not {} baseNpc || baseNpc.GetBool("unique")) return;
        var officer=baseNpc.ToFcsRecord();
        officer.StringId=s.Registrar;
        officer.Name=s.Way.Keeper+" / "+s.Way.Post;
        Culture.Dress(context,s,officer);
        officer.Bools["unique"]=false;
        officer.References.Remove("bounties");
        if(context.Data.Find("fourgates-chapter-register")!=null)
            officer.References["dialogue"]=new(){new("fourgates-chapter-register",0,0,0)};
        context.Apply(officer);
        // An ordinary resident, free to train and earn promotion after joining.
        var junior=baseNpc.ToFcsRecord();
        junior.StringId=s.Junior;
        junior.Name="Hall Student";
        junior.Bools["unique"]=false;
        junior.References.Remove("bounties");
        junior.References.Remove("stats");
        junior.Ints["combat stats"]=junior.Ints["unarmed stats"]=junior.Ints["strength"]=30;
        junior.Ints["stats randomise"]=0;
        junior.Ints["NPC class"]=(int)Meitou.Data.Gameplay.FundamentalType.Adventurer;
        junior.Floats["faction importance"]=0;
        Culture.Dress(context,s,junior);
        context.Apply(junior);
        // Native chapter residents live and stream with the town. Never re-spawn a saved household.
        void Resident(string key,string name,int skill) {
            var resident=baseNpc.ToFcsRecord();
            resident.StringId=key; resident.Name=name; resident.Bools["unique"]=false;
            resident.References.Remove("bounties"); resident.References.Remove("stats");
            resident.Ints["combat stats"]=resident.Ints["unarmed stats"]=resident.Ints["strength"]=skill;
            resident.Ints["stats randomise"]=2;
            resident.Ints["NPC class"]=(int)Meitou.Data.Gameplay.FundamentalType.Adventurer;
            resident.Floats["faction importance"]=0;
            Culture.Dress(context,s,resident);
            context.Apply(resident);
        }
        Resident(s.Peer,"Hall Companion",42);
        Resident(s.Tutor,"Forms Teacher",70);
        Resident(s.Senior,"Keeper of the Lineage",82);
        var hall=context.Add(s.Chapter,FcsRecordType.SquadTemplate,s.Name+" Chapter");
        hall.Strings["building name"]=s.Name+" Hall";
        hall.Strings["layout interior"]=s.Code switch {
            "court" or "wheel"=>"Barracks","mist" or "scroll"=>"Residential",
            "eclipse"=>"Storm Shelter","iron"=>"Thieves",_=>"Outpost"};
        hall.Bools["public day"]=true;
        hall.Bools["public night"]=false;
        hall.Bools["sell home"]=false;
        hall.Bools["dont multiply"]=true;
        hall.References["faction"]=new(){new(s.Id,0,0,0)};
        hall.References["leader"]=new(){new(s.Registrar,1,100,0)};
        hall.References["squad"]=new(){new(s.Tutor,1,1,0)};
        if(s.Code=="mist") hall.References["squad"].Add(new(s.Peer,2,2,0));
        if(s.Principal(s.Registrar)) hall.References["squad"].Add(new(s.Senior,1,1,0));
        hall.References["squad"].Add(new(Frontiers.Courier(s),1,1,0));
        // Separate households keep the same six juniors, with the registrar and tutors at the hall.

        if(s.Code=="sun") {
            var home=context.Add("murim-sun-quarters",FcsRecordType.SquadTemplate,"Blazing Sun Disciples");
            home.Strings["building name"]="Blazing Sun Disciple Quarters";
            home.Strings["layout interior"]="Barracks";
            home.Bools["public day"]=true;
            home.Bools["public night"]=home.Bools["sell home"]=false;
            home.Bools["dont multiply"]=true;
            home.References["building"]=new(){new("1111-gamedata.base",0,0,0)};
            home.References["leader"]=new(){new(s.Junior,1,100,0)};
            home.References["squad"]=new(){new(s.Junior,5,5,0)};
            home.References["faction"]=new(){new(s.Id,0,0,0)};
            home.References["AI packages"]=new(){new(SunHomes.Residence,0,0,0)};
        }
        hall.References["AI packages"]=new(){new(s.Code=="sun"?SunHomes.Watch:"2823-gamedata.base",0,0,0)};
        string building=s.Code switch {
            "court" or "wheel"=>"1111-gamedata.base","mist" or "scroll"=>"4014-TwoStorey.mod",
            "eclipse"=>"4078-D-TwoStorey.mod","reed"=>"3793-TwoStorey.mod","iron"=>"4104-D-TwoStorey.mod","chain"=>"56171-Newwworld.mod",_=>"3384-TwoStorey.mod" };
        hall.References["building"]=new(){new(building,0,0,0)};
        context.Edit(town).References["residents"]=new(){new(s.Chapter,1,s.ChapterPriority,0)};
    }
    // A second stock table for staffed shops. No residential slots or AI schedules replaced.
    static void MedicineCounters(ModDataContext context) {
        if(context.Data.Find("murim-remedy-leaf")==null) return;
        var list=context.Add("murim-apothecary",FcsRecordType.VendorList,"Four Gates Apothecary");
        list.Ints["items count"]=12;
        list.References["items"]=new(){
            new("murim-remedy-leaf",130,0,0),new("murim-remedy-root",55,0,0),
            new("murim-remedy-tonic",80,0,0),new("murim-remedy-salve",70,0,0),
            new("murim-remedy-clarity",12,0,0),new("murim-remedy-antidote",50,0,0)};
        foreach(string id in new[]{"44422-rebirth.mod","64652-rebirth.mod","1174-gamedata.base",
            "1824-gamedata.base","2241-gamedata.base","43353-Dialogue.mod","56184-rebirth.mod",
            "2240-gamedata.base","64655-rebirth.mod","50357-rebirth.mod","44856-rebirth.mod","40549-rebirth.mod"}) {
            if(context.Data.Find(id) is not {} shop || !shop.GetBool("is trader")) continue;
            int weight=0;
            foreach(var item in shop.GetReferences("vendors")) weight+=item.Values.Value0==0?100:item.Values.Value0;
            context.Edit(id).References["vendors"]=new(){new(list.StringId,Math.Max(1,weight/6),0,0)};
        }
    }
    internal static void EditData(ModDataContext context)
    {
        Culture.Edit(context);
        // Apply specific testimony after the general faction terminology pass.
        OldEmpire.Edit(context);
        Liberation.Edit(context);
        RegionalLore.Edit(context);
        MedicineCounters(context);
        Discoveries(context);
        Inns(context);
        var db=context.Data;
        var baseRobe=db.Find("51707-Dialogue.mod")??throw new InvalidOperationException("Missing Dyed Robes");
        var book=db.Find("16855-nodes_otto1.mod")??throw new InvalidOperationException("Missing Book");
        foreach(var s in Order.All) {
            if(db.Find(s.Id)?.Type!=FcsRecordType.Faction) continue;
            Chapter(context,s);
            HubDistrict.Edit(context,s);
            SunHomes.Edit(context,s);
            var faction=context.Edit(s.Id);
            faction.Flags|=2;
            faction.Name=s.Name;
            var seal=book.ToFcsRecord();
            seal.StringId=s.Token;
            seal.Name=s.Name+" Seal";
            seal.Ints["inventory footprint width"]=seal.Ints["inventory footprint height"]=1;
            seal.Ints["value"]=1;
            seal.Strings["description"]="A disciple's token. The hall keeps its own roll of members.";
            context.Apply(seal);
            var pants=db.Find("51746-Dialogue.mod")!.ToFcsRecord();
            pants.StringId=s.Trousers;
            pants.Name=s.Name+" Trousers";
            pants.Bools["dont colorise"]=false;
            pants.References["color"]=new(){new FcsReference(s.Dye(1),0,0,0)};
            pants.Strings["description"]="Loose training trousers in the colours of "+s.Name+".";
            pants.Ints["value"]=50;
            context.Apply(pants);
            for(int rank=1;rank<=6;rank++){
                var colour=new FcsRecord{RecordType=FcsRecordType.ColorData,StringId=s.Dye(rank),Name=s.Name+" "+Order.Ranks[rank]};
                colour.Ints["color 1"]=s.Main;
                colour.Ints["color 2"]=s.Accent(rank);
                context.Apply(colour);
                var robe=baseRobe.ToFcsRecord();
                robe.StringId=s.Robe(rank);
                robe.Name=s.Name+" "+Order.Ranks[rank]+" Robes";
                robe.Bools["dont colorise"]=false;
                robe.References["color"]=new(){new FcsReference(colour.StringId,0,0,0)};
                robe.Strings["description"]="Issued by "+s.Name+". Rank is recorded by the hall. Wearing these robes outside the order risks impersonation.";
                robe.Ints["value"]=50*rank;
                context.Apply(robe);
            }
        }
        Frontiers.Edit(context);
        Population56.Edit(context);
        Heirlooms.Edit(context);
    }
    static void Discoveries(ModDataContext c) {
        // Use separate placement seeds. The ordinary herbs and native mineral
        // deposits retain their existing locations and machine inventories.
        foreach(var (biome,code,seed,weight) in new[]{
            ("3395-Newwworld.mod","mint","4317761",28),
            ("51632-Newwworld.mod","ginseng","4317762",8),
            ("3247-Newwworld.mod","lotus","4317763",12)}) {
            if(c.Data.Find("4317753-murim-herbs") is not {} source ||
               c.Data.Find("murim-plant-"+code)==null) continue;
            var grove=source.ToFcsRecord();
            grove.StringId=seed+"-murim-grove";
            grove.Name="Wild stands / "+code;
            grove.References["meshes"]=new(){new("murim-plant-"+code,weight,0,0)};
            c.Apply(grove);
            c.Edit(biome).References["foliage"]=new(){new(grove.StringId,0,0,0)};
        }
        // Reuse the ancient lab's security job only in intact archives. Ruined
        // libraries keep their ordinary risks and do not receive a sentry.
        var archive=c.Edit("49932-rebirth.mod");
        archive.References["AI packages"]=new(){new("48677-rebirth.mod",0,0,0)};
        archive.References["animals"]=new(){new("48670-rebirth.mod",1,1,100)};

        // Place the final lessons only in occupied archive and laboratory loot.
        // The underlying room's security, loot ownership and AI remain native.
        foreach(var (pool,folio) in new[]{("49934","ink"),("48675","pulse"),("62771","chainlock")}) {
            string item="murim-folio-"+folio+"-4";
            if(c.Data.Find(item)!=null)
                c.Edit(pool+"-rebirth.mod").References["items"]=new(){new(item,1,0,0)};
        }

        // These are individual possessions, absent from vendor generation.
        foreach(var (code,model,title,history,bias) in new[]{
            ("rain","903-gamedata.base","Rain on Tin","The Nine Oars ferrymen hammered a toll chain into this blade. A ferryman who knew its sound could tell which link the warden used to bind his daughter.",-3),
            ("stone","923-gamedata.base","Unbroken Edge","The Grey Horn matriarch carried this blade to the ford at Bast. The twin notches match the dead brothers' scabbards. Both houses blame her for the deaths.",3),
            ("ink","924-gamedata.base","Last Index","A slim blade engraved with the final roll of the White Cinder Archive. The last name is the keeper's own, added when the Court outlawed the school.",2)}) {
            var blade=c.Data.Find(model)!.ToFcsRecord();
            blade.StringId="murim-legacy-"+code;
            blade.Name=title;
            blade.Strings["description"]=history;
            blade.Ints["attack mod"]=blade.Ints.GetValueOrDefault("attack mod")+bias;
            blade.Ints["defence mod"]=blade.Ints.GetValueOrDefault("defence mod")-bias;
            c.Apply(blade);
        }
        // Native town guest squads spawn at town guard nodes, or the settlement
        // centre in ruins. Their explicit Drifters allegiance keeps them independent.
        foreach(var (code,town,name,ability,weapon,herb,lead,sources) in new[]{
            ("bell","50243-rebirth.mod","Old Net Mender",81,"924-gamedata.base","mint",
                "Go west from the northern Fishing Village to the Old Village. The net mender catches an arrow in an empty hand. Bring a Book for the Empty Bell carving. Silvermint grows thick in the Floodwastes.",
                new[]{"50345-rebirth.mod","50357-rebirth.mod","44856-rebirth.mod"}),
            ("shields","50992-rebirth.mod","Lame Potter",87,"903-gamedata.base","ginseng",
                "East of Admag, search the Shek Ruins. The potter keeps count of every crack in the Three Shields. Search ancient archives for his papers. Look for golden ginseng in the Southern Flint Hills.",
                new[]{"51483-rebirth.mod","51484-rebirth.mod","44856-rebirth.mod"}),
            ("rain","50321-rebirth.mod","Old Boat Caulker",78,"murim-legacy-rain","lotus",
                "Listen for Rain on Tin in Shark. The old caulker once led the Nine Oars across the flooded causeway.",
                new[]{"50345-rebirth.mod","50357-rebirth.mod","44856-rebirth.mod"}),
            ("stone","50994-rebirth.mod","Shield Mender",83,"murim-legacy-stone","ginseng",
                "At Last Stand a mender stitches shields beneath a sword with two notches. Ask her about the brothers of Bast.",
                new[]{"51483-rebirth.mod","51484-rebirth.mod","44856-rebirth.mod"}),
            ("ink","55656-rebirth.mod","Lamp Trimmer",88,"murim-legacy-ink","mint",
                "A clerk in Black Scratch knows the names of every keeper lost in the third dome. His blade bears the entire roll.",
                new[]{"95554-Mourn.mod","14487-rebirth.mod","95581-__Mourn.mod"}),
            ("mill","963-gamedata.base","Ash Sifter",91,"476-gamedata.base","lotus",
                "A traveller at the Old Wheel Inn in Mourn knows the old cutting forms. The intact libraries still have working sentries. Take damaged folios to a Martial Writing Desk. Snow lotus grows in pockets of the Swamps.",
                new[]{"95554-Mourn.mod","14487-rebirth.mod","95581-__Mourn.mod"})}) {
            var key="murim-hermit-"+code;
            var person=c.Data.Find("44861-rebirth.mod")!.ToFcsRecord();
            person.StringId=key; person.Name=name;
            person.Bools["unique"]=true;
            foreach(string part in new[]{"stats","bounties","dialogue package","color","crossbows"}) person.References.Remove(part);
            person.Ints["combat stats"]=person.Ints["unarmed stats"]=person.Ints["strength"]=ability;
            person.Ints["stats randomise"]=0;
            person.Ints["NPC class"]=(int)Meitou.Data.Gameplay.FundamentalType.Adventurer;
            person.Floats["faction importance"]=0;
            person.References["clothing"]=new(){new("550-gamedata.base",1,100,0),new("557-gamedata.base",1,100,0)};
            person.References["weapons"]=new(){new(weapon,1,100,0)};
            person.References["inventory"]=new(){new("209-gamedata.base",1,100,0),new("murim-remedy-"+herb,1,100,0)};
            c.Apply(person);
            var guest=c.Add(key+"-guest",FcsRecordType.SquadTemplate,name);
            guest.Bools["dont multiply"]=true;
            guest.References["faction"]=new(){new("51707-rebirth.mod",0,0,0)};
            guest.References["leader"]=new(){new(key,1,100,0)};
            if(code is "mill" or "rain" or "ink") guest.References["AI packages"]=new(){new("14499-gamedata.base",0,0,0)};
            c.Edit(town).References["bar squads"]=new(){new(guest.StringId,1,100,0)};

            var note=c.Data.Find("16855-nodes_otto1.mod")!.ToFcsRecord();
            note.StringId=key+"-note"; note.Name="Road letter / "+name;
            note.Strings["description"]=lead+" Ask the traveller for instruction.";
            note.Ints["value"]=35;
            note.Ints["inventory footprint width"]=note.Ints["inventory footprint height"]=1;
            c.Apply(note);
            var letters=c.Add(key+"-letters",FcsRecordType.VendorList,"Road letters / "+name);
            letters.Ints["items count"]=1;
            letters.References["items"]=new(){new(note.StringId,100,0,0)};
            foreach(string source in sources)
                if(c.Data.Find(source)?.GetBool("is trader")==true)
                    c.Edit(source).References["vendors"]=new(){new(letters.StringId,8,0,0)};
        }
    }

    // Retain the innkeeper, beds, rental cost, housemates, AI and housing preferences.
    static void Inns(ModDataContext context) {
        foreach(var (id,name) in new[]{
            ("14487-rebirth.mod","Travellers' Tea House"),("43355-Dialogue.mod","Dawn Bell Inn"),
            ("13241-Escapes.mod","Golden Carp Inn"),("44856-rebirth.mod","Wayfarer's Rest"),
            ("44422-rebirth.mod","Black Lantern Inn"),("40560-rebirth.mod","Wandering Reed Inn"),
            ("51483-rebirth.mod","Stone Lion Inn"),("51484-rebirth.mod","Last Cup Inn"),
            ("64853-rebirth.mod","Silk Road Tea House"),("95554-Mourn.mod","Old Wheel Inn")}) {
            if(context.Data.Find(id) is not {} inn || !inn.GetBool("is trader") || !inn.GetBool("public beds")) continue;
            var edit=context.Edit(id);
            edit.Strings["building name"]=name;
            if(context.Data.Find("murim-reed-congee")!=null)
                edit.References["vendors"]=new(){new("murim-inn-menu",24,0,0)};
        }
    }

}
