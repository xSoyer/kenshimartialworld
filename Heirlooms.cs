using System.Collections.Generic;
using Meitou.Data.Fcs;
using Meitou.Modding;

namespace FourGates;

// Surviving examples of old patterns. Their makers, condition and ownership
// come from the container's normal roll. No quest flag or new save section.
static class Heirlooms {
    internal sealed record Legacy(string Code,string Source,string Name,int Bias,string Account,
        string Title,string Witness,string Vendor,string Template,int Weight) {
        internal string Arm=>"murim-relic-"+Code;
        internal string Paper=>Arm+"-testimony";
    }
    internal static readonly Legacy[] Finds={
        new("bell","52303-rebirth.mod","Bell Warden",-3,
            "The hook catches the edge of a blade. A tally mark runs across each of the five iron bands. The last wardens of Empty Bell carried these truncheons north to buy back their prisoners.",
            "An empty ransom bowl","The north road took five wardens and all the copper. The cannibal camps still turn up their iron batons. We rang the bell on the sixth morning and took down the school sign.",
            "48781-rebirth.mod","2609-gamedata.base",18),
        new("ash","924-gamedata.base","Ash Clerk",2,
            "An unusually short guard leaves room for a second hand on the draw. The messengers who smuggled records out of the Ashen Library bound their knives in the grey silk of the old book covers.",
            "Library confiscation list","Twenty knives seized from the clerks. Their covers wrapped around the handles still bore the library stamps. A thief bought the lot for less than the price of one manuscript.",
            "42079-rebirth.mod","14494-rebirth.mod",12),
        new("ferry","52308-rebirth.mod","Last Ferry",-2,
            "Rust rings the heel of the shaft where someone used it to sound the river. The ferrymen of Drifting Reed carried these long blades to keep the gangplank clear when the eastern granaries emptied.",
            "Ferryman's indenture","The reed houses took us in. We left our glaives in their refuge and swore to row free passage for anyone carrying a child.",
            "49379-rebirth.mod","49378-rebirth.mod",14),
        new("kiln","52292-rebirth.mod","Kiln Tooth",3,
            "A short cleaver weighted well forward. Some bear the twin stamps of the Blazing Sun foundries and the potters whose village they occupied.",
            "Kiln overseer's tally","A shield in clay for every son the furnace took. The Sun quartermasters drew the last cleavers at dawn. At dusk we sealed the tomb with three shields.",
            "49572-rebirth.mod","17223-Dialogue.mod",6),
        new("lathe","52290-rebirth.mod","Axle Key",-2,
            "The haft has the square socket of an old machine wrench. Skeleton smiths copied the balance of the first watch weapons forged from the remains of the broken lathe.",
            "A machinist's petition","After the siege, the elders forbade us to melt any iron bearing the Heavenly Puppet seal. A Skeleton hammered the wrench into a guard's baton cold. You can still read the seal.",
            "56358-rebirth.mod","56357-rebirth.mod",9),
        new("mist","923-gamedata.base","Fog Thread",3,
            "A guardless blade with a notch at the pommel. Scouts on the Mongrel road tied a cord through it so the next scout could follow through the mist.",
            "Receipt for seven cords","Tell the smith in Mongrel the cords held. We brought six people back. Salt ate through the seventh blade before it touched a man.",
            "57326-rebirth.mod","57327-rebirth.mod",1),
        new("debt","903-gamedata.base","Porter's Due",-2,
            "Four rings, one for each share of a caravan. Catun smiths still leave the fifth hole empty in memory of the carriers who won their freedom with these sabres.",
            "Copy of the carriers' charter","We cut our brands from the cargo ledger and carried it to Catun. The smiths offered another ring for the victory. We asked them to leave room for a debt still unpaid.",
            "98508-rebirth.mod","52334-rebirth.mod",1),
        new("wake","52302-rebirth.mod","First Refusal",-3,
            "A brass practice staff stamped with the Heavenly Puppet Sect seal. No. 7 struck the rack instead of the student. Even the Scraphouse copies have a little flat where the brass took the blow.",
            "Examination return, No. 7","The brass examiner interrupted a fatal cut and asked us the boy's name. We drained its battery. The Qi in its wrists kept the staff upright through the night.",
            "52319-rebirth.mod","56154-rebirth.mod",1),
        new("horn","477-gamedata.base","Broken Crest",2,
            "An axe head cast around the rim of a shattered shield. Iron Mountain smiths copied Grey Horn's pattern with the weight close to the shoulder. Two old rivets bear her exile mark.",
            "Petition from the pass","We ask that Grey Horn's family be readmitted. Our warriors came back from the pass with her shield iron in their axes and her stance in their bones.",
            "51312-rebirth.mod","51311-rebirth.mod",1),
        new("tracks","52301-rebirth.mod","Six Tracks",-2,
            "Six little hollows run down the shaft. Five Hive couriers held the ropewalk while the sixth brought the refugees across. Reed smiths laid their polearms along the bank as a second bridge.",
            "Sixth runner's account","The Reed apprentices tied our ankles together. We had to run the bank with five strangers before anyone could cross. A lesson for those of us who no longer hear the Hive.",
            "50974-rebirth.mod","50973-rebirth.mod",1)
    };
    // These are equipment and provisions, not manuscripts. The native loot roll
    // sets limb quality. Wearing, repairing, trading and consuming use vanilla rules.
    internal sealed record Vestige(string Code,string Source,string Pool,string Tradition,string Name,
        string History,string Lesson) {
        internal string Id=>"murim-vestige-"+Code;
        internal string Vendor=>Pool+"-rebirth.mod";
    }
    internal static readonly Vestige[] Remains={
        new("brake","95748-Newwworld.mod","48675","wake","Examiner's brake (right arm)",
            "A Tin Wrist copy of Seven's drawing hand. A slip clutch lets go before the staff can crush a pupil's throat. Quick fingers, a weaker grip.",
            "Try to crush this nut. See how the clutch slips? Seven had already stopped the stroke when they fitted the first one. They needed a part to blame."),
        new("yoke","96022-Newwworld.mod","62771","horn","Pass bearer's yoke (left arm)",
            "A broad socket bears the exile stamp of Grey Horn. Shek porters braced it under a shield rim to lift the wounded. Strong but slow to turn.",
            "Grey Horn carried a litter on this side. The sword stayed in her other hand. Turn the socket inward and lean until the whole shoulder takes the weight."),
        new("bank","96020-Newwworld.mod","49934","tracks","Sixth runner's stride (left leg)",
            "Bank runners bored drain holes through the shin. On the last crossing the Hive sent six scouts for a bridge that had washed away. Fast on land and light in water.",
            "Feel the holes under the calf. Water flowed through so the swimmer could kick with the current. The others copied that kick on dry land."),
        new("shutter","96021-Newwworld.mod","49936","mist","Shutter keeper's step (right leg)",
            "White Glass couriers lined the heel with felt. A Scorchlander named Rei reached the shutters without waking the men who had seized the tower. Quiet at the cost of a scout's speed.",
            "Rei could cross a roof while the men slept beneath it. Put your toes down before the heel. Close the shutter when the sun reaches your shadow."),
        new("oil","18020-gamedata.base","49936","wake","Tin Wrist repair roll",
            "Robotics repair kit. Seven's repairer kept a scrap of brass among the tools. Each time the boy's name came back she cut another notch in it.",
            "She found Qi passing through the joint with the power cut. Run your thumb over the notches. She visited Seven every night for a year."),
        new("brace","1436-gamedata.base","49934","horn","Grey Horn's field splints",
            "Advanced splint kit. The Shek wounded walked down from the pass in splints lashed with the leather of the missing shield.",
            "The quartermaster wanted that shield back. Grey Horn showed him the twelve walking down the slope. Bind the knee with the leg still bent."),
        new("bind","1359-gamedata.base","62771","debt","Ash Row field dressings",
            "Advanced first aid kit. The seed wardens cut bandages from levy sacks. One still bears the name of a Catun porter who fought beside them.",
            "He brought us the first sack and stayed for the harvest. Wrap the hoe shaft as you would a wound and feel where the grain rubs your hand."),
        new("bowl","42337-changes_otto.mod","48675","tracks","Ropewalk crossing ration",
            "Ration pack. Six dry cakes share a wax seal. At the old ferry each Hiver carried enough to feed the other five if the rope gave way.",
            "Count the cakes. Even on the day we lost the rope nobody had to eat alone. Keep your weight forward as if you still had five people to pull.")
    };
    static readonly Dictionary<string,Vestige> known=System.Linq.Enumerable.ToDictionary(Remains,x=>x.Id);
    internal static Vestige? Recognize(string record,OralHistory story)=>
        known.TryGetValue(record,out var find) && find.Tradition==story.Relic?find:null;
    static void Supplies(ModDataContext c) {
        foreach(var find in Remains) {
            if(c.Data.Find(find.Source) is not {} source || c.Data.Find(find.Vendor)?.Type!=FcsRecordType.VendorList) continue;
            var item=source.ToFcsRecord();
            item.StringId=find.Id;
            item.Name=find.Name;
            var teacher=System.Array.Find(OralHistory.All,t=>t.Relic==find.Tradition)!;
            item.Strings["description"]=find.History+"\n\nA "+teacher.TitleOfTeacher+" can show you the "+teacher.Form+" lesson while you carry this.";
            void Tune(string field,float low,float high) {
                item.Floats[field+" mult"]=low;
                item.Floats[field+" mult 1"]=high;
            }
            switch(find.Code) {
                case "brake": Tune("dexterity",1.03f,1.18f); Tune("strength",.82f,.94f); break;
                case "yoke": Tune("strength",1.05f,1.22f); Tune("dexterity",.80f,.95f); break;
                case "bank": Tune("athletics",1.04f,1.15f); Tune("swimming",.95f,1.12f); break;
                case "shutter": Tune("athletics",.93f,1.04f); Tune("stealth",1.03f,1.16f); break;
            }
            c.Apply(item);
            string branch=source.Type==FcsRecordType.LimbReplacement?"robotics":"items";
            var list=c.Edit(find.Vendor);
            list.References.TryAdd(branch,new());
            list.References[branch].Add(new(find.Id,1,0,0));
        }
    }
    // Keep the original seven papers in their respective markets.
    internal static Legacy WitnessAt(int index)=>Finds[index<7?(index+3)%7:7+(index-7+1)%3];
    // Papers are ordinary possessions. Only a learned formula survives loss of its copy.
    internal const string Formula="murim-archive-marrow", Socket="murim-archive-socket",
        Breath="murim-archive-breath", Triage="murim-archive-triage", Roll="murim-archive-roll";
    internal static readonly (string Id,string Pool,string Title,string Text)[] Archive={
        (Formula,"49936","Golden Marrow / rejected batch",
            "The fourth kiln was too hot. We buried the pills with the men. On the reverse a second hand has corrected the firing order. Right-click to learn the Golden Marrow formula. Brewing still requires Alchemy 95."),
        (Socket,"48675","Drawing of a floating socket",
            "Seven wore through three left knees before the smith put a finger of play in the hinge. Carry while practising forms with a working prosthesis for two extra points of calibration bonus, up to the usual limit."),
        (Breath,"49934","Breathing beneath the bells",
            "The wardens slept by turns. Count the silence after the bell until the sound returns on its own. Carry while meditating at night for an extra 5% of base Qi gain."),
        (Triage,"49936","Surgeon's field strip",
            "The men with quiet pulses go first. A thumbprint beside each drawing shows where to feel for a damaged channel. Carry for one extra point of internal injury relief from soothing medicines."),
        (Roll,"48675","The names beneath the numbers",
            "Seven was called An. Eight was called Ro. Someone pricked their names through every copy of the Heavenly Puppet Sect levy. Show this to a Skeleton versed in Robotics to study Returning Stroke."),
        ("murim-archive-pass","62771","Letter to a stone cutter",
            "You asked who taught me to stand when the iron gates gave way. Ruka Han still teaches in Admag. Take the old road up to the Iron Mountain hall. Leave your axe outside."),
        ("murim-archive-laundry","49934","A laundry ticket",
            "Two small coats left for mending. One sleeve shortened. Paid in full. On the back, in faded charcoal, a child has drawn a puppet bending down to tie a shoe."),
        ("murim-archive-ford","62771","Last entry in a ferry book",
            "No toll today. The giant has fallen across the river. Everybody walks.")
    };
    internal static void Edit(ModDataContext c) {
        foreach(var find in Archive) {
            string pool=find.Pool+"-rebirth.mod";
            if(c.Data.Find(pool)?.Type!=FcsRecordType.VendorList)continue;
            var paper=c.Data.Find(find.Id==Socket || find.Id==Roll?Art.Engineering:Art.Ancient)!.ToFcsRecord();
            paper.StringId=find.Id;
            paper.Name=find.Title;
            paper.Strings["description"]=find.Text;
            paper.Ints["value"]=5;
            paper.Ints["stackable"]=1;
            paper.Ints["inventory footprint width"]=paper.Ints["inventory footprint height"]=1;
            c.Apply(paper);
            var list=c.Edit(pool);
            list.References.TryAdd("items",new());
            list.References["items"].Add(new(find.Id,1,0,0));
        }
        var broken=c.Data.Find("477-gamedata.base")!.ToFcsRecord();
        broken.StringId="murim-broken-crest";
        broken.Name="Broken Crest / snapped blade";
        broken.Ints["attack mod"]=broken.Ints.GetValueOrDefault("attack mod")-6;
        broken.Strings["description"]="A smith has ground a new point halfway down the blade. One of the twin notches from the ford at Bast survives just above the guard. The Grey Horn exile mark is still sharp.";
        c.Apply(broken);
        Supplies(c);
        var book=c.Data.Find("16855-nodes_otto1.mod")!;
        // Append to the existing archive rolls. Keep the stock already supplied by other mods.
        foreach(var story in OralHistory.All) {
            var pool=story.Pool+"-rebirth.mod";
            if(c.Data.Find(pool)?.Type!=FcsRecordType.VendorList)continue;
            var leaf=(c.Data.Find("43951-rebirth.mod")??book).ToFcsRecord();
            leaf.StringId=story.Record;
            leaf.Name=story.Title;
            leaf.Ints["value"]=32;
            leaf.Ints["stackable"]=1;
            leaf.Ints["inventory footprint width"]=leaf.Ints["inventory footprint height"]=1;
            leaf.Strings["description"]=story.Text+"\n\nMarked with the "+story.Form+" sign. A "+story.TitleOfTeacher+" can demonstrate the missing movement during a personal lesson.";
            c.Apply(leaf);
            var list=c.Edit(pool);
            list.References.TryAdd("items",new());
            list.References["items"].Add(new(story.Record,1,0,0));
        }
        for(int i=0;i<Finds.Length;i++) {
            var x=Finds[i];
            var arm=c.Data.Find(x.Source)!.ToFcsRecord();
            arm.StringId=x.Arm;
            arm.Name=x.Name;
            arm.Ints["attack mod"]=arm.Ints.GetValueOrDefault("attack mod")+x.Bias;
            arm.Ints["defence mod"]=arm.Ints.GetValueOrDefault("defence mod")-x.Bias;
            arm.Strings["description"]=x.Account;
            c.Apply(arm);
            var list=c.Data.Find(x.Vendor)!;
            foreach(var maker in list.GetReferences("weapon manufacturers")) {
                var types=c.Edit(maker.TargetStringId).References["weapon types"]=new(){new(x.Arm,100,0,0)};
                if(x.Code=="horn") types.Add(new(broken.StringId,100,0,0));
            }
            var stock=c.Edit(x.Vendor);
            stock.References["weapons"]=new(){new(x.Arm,x.Weight,0,0)};
            if(x.Code=="horn") {
                stock.References["weapons"].Add(new(broken.StringId,1,0,0));
            }
            // The matching witness account turns up elsewhere. The chance
            // to find either object is independent of owning the other.
            var other=WitnessAt(i);
            var leaf=book.ToFcsRecord();
            leaf.StringId=other.Paper;
            leaf.Name=other.Title;
            leaf.Ints["value"]=32;
            leaf.Ints["inventory footprint width"]=leaf.Ints["inventory footprint height"]=1;
            leaf.Strings["description"]=other.Witness+"\n\nA charcoal sketch of "+other.Name+" fills the margin.";
            var teaching=System.Array.Find(OralHistory.All,t=>t.Relic==other.Code);
            if(teaching!=null)leaf.Strings["description"]+="\nA "+teaching.TitleOfTeacher+" knows this version of "+teaching.Form+". Bring it to a personal lesson.";
            c.Apply(leaf);
            stock.References["items"]=new(){new(other.Paper,x.Weight*2,0,0)};
        }
    }
}
