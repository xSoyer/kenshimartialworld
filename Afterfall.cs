using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace FourGates;

static class Afterfall {
    internal sealed record Origin(string Key,string Title,int Seat,int Count,int Money,string Gear,string Supply,string Story,
        int Rank=0,int Stage=0,string Form="",int Injury=0,int XP=0,int Units=1,bool Stick=false) {
        internal string Summary {
            get {
                string party=Count==1?"Solo":$"{Count} travellers";
                string art=Form==""?"":$"  /  {Form}";
                string realm=Rank==0?"Uninitiated":(Rank==1?"Third-rate":"Second-rate")+" / "+new[]{"Early","Middle","Late","Peak"}[Stage];
                return $"{Order.All[Seat].Seat.city}  /  {party}  /  {realm}{art}  /  {Money} cats";
            }
        }
        internal void Begin(Disciple d) {
            d.Rank=Rank; d.Stage=Stage; d.Experience=XP; d.Injury=Injury;
            int form=Array.FindIndex(Art.All,a=>a.Name==Form);
            if(form>=0) { d.Learned=1<<form; d.Equipped=form; }
            if(Rank>0) d.Opened=Rank*2;
            if(Injury==0 && (Rank>0 || XP>0)) d.Qi=d.Capacity;
        }
    }
    internal static readonly Origin[] Starts={
        new("rubbings","The Last Copyist",3,1,300,"564-gamedata.base","16855-nodes_otto1.mod",
            "The archive sold your desk for scrap. You kept one Book and a tip about sword marks on a ruined tower. Look for more research notes in the ruins."),
        new("porters","The Three Porters",2,3,600,"550-gamedata.base","209-gamedata.base",
            "Someone paid you to carry an empty coffin to Admag. Each of you has an Iron Stick and a Basic First Aid Kit. Spar together once you have enough Qi.",Stick:true),
        new("salve","A Bitter Prescription",8,1,150,"564-gamedata.base","murim-remedy-salve",
            "The doctor who hired you never made it through the fog. You have one dose of Root salve. Save it for an internal injury or sell it for food."),
        new("toll","The Last Caravan Guard",0,1,450,"550-gamedata.base","209-gamedata.base",
            "The caravan reached Heft without its cargo. Your employer took your sword to cover the loss. You still have an Iron Stick, a Basic First Aid Kit and the guard stance he taught you.",1,2,"Still Water",Stick:true),
        new("courtyard","Outside the Gate",1,1,100,"564-gamedata.base","209-gamedata.base",
            "You learned the morning forms by watching through a gap in the wall. Your Qi is full. You have 3 of 6 combat XP. Challenge a practitioner or fight to earn the rest, then open ARTS to break through.",XP:3),
        new("needle","The Poisoner's Errand",4,1,200,"550-gamedata.base","murim-remedy-poison",
            "Your employer left a vial of Quiet Needle and no name for the target. A single dose coats a melee weapon for one hit. You decide whether to use it.",1,0,"Swallow Step",Stick:true),
        new("ferry","The Ferry Twins",5,2,250,"564-gamedata.base","209-gamedata.base",
            "Slavers burned your ferry. You escaped with a first aid kit apiece and the palm forms you practised on deck. Hold right-click on your partner to spar.",1,0,"Empty Palm"),
        new("wrist","The Broken Fist",6,1,50,"564-gamedata.base","murim-remedy-salve",
            "You broke the last shackle with your bare hands. Now every breath hurts. Meditate to heal six points of internal injury before rebuilding your Qi. Root salve can help living bodies.",2,0,"Empty Palm",6),
        new("bellows","The Furnace Apprentice",7,1,350,"550-gamedata.base","murim-remedy-leaf",
            "When the furnace went cold, your master went looking for spare parts. You kept two Reedleaf. Brew a tonic at an Alchemy Bench you own or have permission to use.",1,1,"Iron Bridge",Units:2),
        new("debt","Two Books and a Debt",9,1,0,"564-gamedata.base","16855-nodes_otto1.mod",
            "The lender took your last cat and left two Books. Sell them for food or save both to research Chapter furnishings and build a Martial Writing Desk.",Units:2)
    };
    internal static string StartId(Origin o)=>"murim-road-"+o.Key;
    internal static Origin? OriginOf(string? record)=>record!=null && record.StartsWith("murim-road-",StringComparison.Ordinal) &&
        record.EndsWith("-walker",StringComparison.Ordinal)?Starts.FirstOrDefault(o=>record==StartId(o)+"-walker"):null;
    // Native loot lists seed individual leaves. No player needs to own a leaf to find its site.
    // Append only. Indices after the six founding schools are saved as rubbing bits.
    internal static readonly (string town,string name,string key,int page,int order,string title,string line,string pool)[] Remnants={
        ("44883-rebirth.mod","School of the Last Step","dust",1,3,"A child's sandals","The smallest tracks turn sideways before the breach. The adults ran straight.","49936"),
        ("44853-rebirth.mod","Tollkeeper's Yard","seal",2,0,"Brass toll token","Golden Court stamped both sides. A third cut across the rim shows how the king took the gate.","49934"),
        ("44884-rebirth.mod","Hall of Threaded Sleeves","sleeve",2,4,"Split cuff","A bent pin sewn into the lining points to the second doorway.","48675"),
        ("96390-Dialogue.mod","Surgeon's Retreat","vale",2,8,"Salt-stiff gauze","The Murim Alliance sent twelve elders to inspect the Heavenly Puppet Sect. I stitched the one who came back. He made me copy the names of the captives before I set his arm.","62771"),
        ("95727-rebirth.mod","Qiao Family Courtyard","brush",2,3,"A broken writing brush","The Qiao water ledger ends on the day the Lin arrived. Its last strokes describe a staff guard.","49936"),
        ("63140-rebirth.mod","Jailers' Practice Yard","chainlock",2,6,"Two loose links","Each prisoner filed a link. Only one knew the wrist turn.","49934"),
        ("95726-rebirth.mod","School of the Iron Heel","heel",3,6,"Cracked manacle","An imprint on the lock matches the bare foot of a prisoner.","48675"),
        ("51817-rebirth.mod","Mist Valley Lookout","ridge",2,8,"A rusted scabbard","Old sentries cut the fog by ear. A notch marks where the blade changed direction.","62771"),
        ("64919-rebirth.mod","Mechanist's Dispensary","spring",2,7,"A snapped spring","The Heavenly Puppet Sect charged a copper for a new hand. A second slip lists the price of erasing a puppet's memory. Someone has driven the repair needle through that figure.","49936"),
        ("53084-rebirth.mod","Hermit of the Dry Well","reedstaff",2,3,"Well rope","Every knot measures a different distance from which a staff can catch the rope.","49934"),
        ("58703-rebirth.mod","The Quarantine Ward","splint",3,8,"Two bone pins","The Heavenly Puppet Sect promised Brother Wen immortality in a body of brass. He signed with a thumbprint. Two pins mark where to join the vessel's meridians to its artificial Dantian.","48675"),
        ("96403-rebirth.mod","Hidden Relay Court","peg",2,7,"Broken relay arm","The relay orders every puppet to march on the Murim Alliance. Below, in a dozen hands, the operators have scratched out the road to the refugee camp.","62771"),
        ("62795-rebirth.mod","Archive of the Iron Pass","quarry",3,2,"A dented breastplate","Three dents mark a guard's breastplate. The Iron Mountain drill beside them teaches how to roll clear of a colossal puppet's heel. Someone has drawn a fourth footprint over the entire page.","49936"),
        ("49369-rebirth.mod","The Black Thorn Index","venom",2,4,"A black glass stopper","The clinic burned its register. The poisoner's antidote ratios survived on a slate.","49934"),
        ("66538-rebirth.mod","Red Quarry School","anvil",2,1,"Chipped millstone","Twin grooves record a lesson in turning a heavy blade after a miss.","48675"),
        ("64915-rebirth.mod","Lin Family Landing","pole",3,5,"Lin ferry ticket","The Lin paid the Qiao for water in advance. A spearhead still pins their receipt to the dock.","62771"),
        ("95725-rebirth.mod","The Silk Ladder","rope",3,6,"Silken knot","The climbers learned to bind a wrist before a spider could pull a partner away.","49936"),
        ("98551-rebirth.mod","Coin Thrower's Perch","coin",2,4,"Pierced copper","A coin wedged in the parapet marks the only blind spot under the shooters.","49934"),
        ("51004-rebirth.mod","Field of Broken Standards","scree",3,2,"Two boot soles","Both armies fled the same way when the colossal puppets rose. A survivor of the War of a Thousand Puppets traced the path between their feet in charcoal.","48675"),
        ("1366-gamedata.base","The Pulse Keeper's Vault","joint",2,0,"Glass pulse chart","First awakening. We drew Brother Wen's soul into the puppet and injected Qi. It woke afraid and asked who Wen was. The master marked the trial a failure.","62771"),
        ("48447-rebirth.mod","The Hermit's Rain Gauge","skiff",2,5,"A copper ladle","A skeleton measured a human stride by the time between drops of rain.","49936"),
        ("51482-rebirth.mod","Moonless Saber Hall","moon",3,9,"Half a sword guard","The stolen guard fits an officer's blade. His final lesson survives in the raiders' cuts.","49934"),
        ("51383-rebirth.mod","Marsh Crane Platform","crane",2,5,"A sunken sandal","One foot sank to the ankle. The other left a heel print high on the wall.","48675"),
        ("51400-rebirth.mod","The Sealed Infirmary","gall",3,9,"A bitter rind","An apprentice marked the safe dose on the door after the last patient died.","62771"),
        ("49367-rebirth.mod","House of the Flood Line","skiff",2,5,"Waterline on a lintel","The ferry families notched each flood beside the names of children taught to balance on the rail.","49936"),
        ("49366-rebirth.mod","Clinic of the Free Hand","splint",1,8,"A hinged brace","Every soldier treated here left one buckle for the next patient.","49934"),
        ("50522-rebirth.mod","The Captive Anatomist","joint",3,0,"Scoring on a feeding bowl","The prisoner counted the pulses in the cook's wrist while waiting for the ladle to turn.","48675"),
        ("50994-rebirth.mod","Wall of Departures","scree",2,2,"Flint heel","The last company trained to kick the legs of the ladders away from below.","62771"),
        ("50995-rebirth.mod","Spider Silk Pavilion","rope",4,6,"Six waxed strings","The prisoner bound both elbows in a single turn. Even the keeper asked for a lesson.","49936"),
        ("51005-rebirth.mod","War College of the Pass","quarry",3,2,"A slate split in two","A guard taught the hammer stroke here before taking the oath of Iron Mountain.","49934"),
        ("51396-rebirth.mod","Forbidden Surgical Archive","vale",4,8,"The lower register","The first volunteers signed in their own hands. The last hundred bear the same thumbprint. A prisoner's note names the Heavenly Puppet Sect and three villages emptied in one night.","48675"),
        ("51646-rebirth.mod","Rain Knife Conservatory","venom",3,4,"A map on oilskin","Each village upstream received a different antidote. A Shadow Hand seal marks the only safe well.","62771"),
        ("62790-rebirth.mod","Archive of Tempered Steel","peg",3,7,"A smith's chalk line","Between two rivets a smith marked the point at which a steel arm can be turned.","49936"),
        ("62846-rebirth.mod","The Silk Foundry","spring",4,7,"A bent feeler","A machinist taught the rebels to fire a broken feeler through the eye of a patrol spider.","49934"),
        ("64903-rebirth.mod","School of the Narrow Hoof","heel",2,6,"A chipped bell","The goatherd practised on a ledge so narrow that every kick returned to the same print.","48675"),
        ("64912-rebirth.mod","The Unlettered Academy","brush",1,3,"An unbaked tablet","The villagers taught a traveller to write by drawing his staff forms in the clay.","62771"),
        ("66517-Dialogue.mod","Hearth of Bitter Roots","gall",2,9,"Seven cracked cups","The mother tasted from the smallest cup first. Her son switched both cups and house seals before the treaty.","49936"),
        ("96159-Dialogue.mod","The Saddle School","coin",2,4,"A holed bridle","The rider struck the buckle from a galloping mount with one copper from her pay.","49934"),
        ("96389-Dialogue.mod","The Salt Pier","pole",3,5,"A torn seine","Ferry guards drove their spears through the mesh. A hooked barb marks the point of the turn.","48675"),
        ("96402-rebirth.mod","The Red Furnace Camp","cinder",2,1,"Charcoal handprints","Sun deserters banked the fire with bare palms. The foreman's mark is crossed out.","62771"),
        ("96499-Dialogue.mod","House of Returning Horns","ridge",3,8,"A splintered shield","Grey Horn's daughters cut the crest from the captured shield and left the leather whole.","49936"),
        ("96519-Dialogue.mod","The Houndmasters' Yard","chainlock",2,6,"A polished collar","A freed handler carved her escape on the ring that once held her.","49934"),
        ("97071-Dialogue.mod","The Burnt Offering","moon",3,9,"A sabre in soot","The priest blamed a rival school. Under his seal the survivor drew the priest's own cut.","48675"),
        ("97848-__March 18.mod","The Empty Parade","seal",2,0,"A warrant with no name","The court paid thirty imaginary soldiers. One real guard left a lesson on the back of each warrant.","62771")
    };
    internal static readonly (string town,string title,string line,string pool)[] Leaves=new (string town,string title,string line,string pool)[]{
        ("50243-rebirth.mod","Netting needle","Empty Bell School. The net mender's hands close before the shaft touches his palm.","49936"),
        ("55394-Newwworld.mod","A crane in charcoal","At the Abandoned Crane School a thin footmark always falls outside the arc of the blade.","49936"),
        ("48702-rebirth.mod","The watchman's pay","The pay chest was empty. The last watchman left his guard carved beside the tomb.","48675"),
        ("50992-rebirth.mod","Potter's thumbprint","The Tomb of Three Shields bears the same mark on all three shields, a heel driven into clay.","62771"),
        ("55396-Newwworld.mod","Blackened catalogue","The Ashen Library lost the shelves. One lesson survived in the binding.","49934"),
        ("55397-rebirth.mod","A thief's receipt","No sound. No witness. Silent Hand School keeps its last lesson out in the open.","49934"),
        ("47959-rebirth.mod","Bent copper tally","A clerk counted the cuts on a leaning wall. The slant of each tally shows the guard he used.","49936"),
        ("44852-rebirth.mod","Lamp oil account","A sentry pressed her palm into the soot of the last brazier. Each finger left a separate trail.","62771"),
        ("51362-rebirth.mod","Lathe repair slip","A Heavenly Puppet Sect plan shows how to turn a lathe by circulating Qi through a wooden wrist. A Tin Wrist apprentice copied the motion as a staff drill.","48675"),
        ("49943-rebirth.mod","A ration tally","A barefoot farmer traced the sweep of a scythe on the empty granary floor.","49936"),
        ("1079-gamedata.base","Gate toll slate","A Shek tally lists the price of a broken horn. Six old guard positions crowd the reverse.","62771"),
        ("55660-rebirth.mod","Cup of watered rum","The bottom of a tin cup shows a ferryman turning away a knife with an open hand.","49936"),
        ("52210-Newwworld.mod","Ceramic finger","The Skeleton who taught me to grip a sword said the Heavenly Puppet Sect gave him hands. He picked his own name. I left space for it beside the Tin Wrist seal.","48675"),
        ("96498-Dialogue.mod","Half a horn","Grey Horn dragged her broken shield through the pass. The axe called Broken Crest bears the same exile marks. Iron Mountain still teaches her shoulder stance.","62771"),
        ("62796-rebirth.mod","Frayed drive belt","A Heavenly Puppet Sect order calls for a finger joint the length of a ferry. The foreman has written twice to check the units. Both replies say to keep casting.","48675"),
        ("49387-rebirth.mod","Reed flute","Three finger holes sit too close together to play. They line up with cuts on a ruined door.","49934"),
        ("96219-rebirth.mod","Signal mirror","A Scorchlander runner slips beneath the spear. Her mirror still points at the next White Glass tower. Two lines scratched on the back carry the same signal the Court tried to suppress.","49934"),
        ("55663-rebirth.mod","Seed measure","The Ash Row farmers turned the levy aside with long hoe handles. Greenlander children still draw the Furrow Guard in the dust. The Court ledger calls it a failed harvest.","49936")
    }.Concat(Remnants.Select(x=>(x.town,x.title,x.line,x.pool))).Concat(new (string,string,string,string)[]{
        ("1532814-rebirth.mod","The Fourth Expedition","Under the giants at Obedience, a scout copied the Heavenly Puppet Sect seal from a buried wrist. She recognised it from the hinge of her own artificial knee.","49936"),
        ("1532822-rebirth.mod","Watch of Seven Gates","A warrant orders the arrest of every Heavenly Puppet Sect artificer. The guard copied it onto a brass arm. On the inside he scratched the name of the woman who fitted it.","49934"),
        ("1532823-rebirth.mod","House of Unguent","A forgotten physician kept two accounts.","48675"),
        ("1532824-rebirth.mod","The Regent's Archive","The old register calls the awakened puppets property. A later hand lists them as citizens of the Jianghu. Someone has cut away the date and the emperor's seal.","62771"),
        ("1532834-rebirth.mod","The Brass Examination","The Heavenly Puppet Sect built No. 7 to test young swordsmen. When ordered to kill a boy, Seven struck the rack instead. The examiner entered the incident under faults.","49936"),
        ("1533506-rebirth.mod","The Night Muster","The Murim Alliance issued blindfolds before the siege. Our master made us drill by sound. When the sky over Venge caught fire we could hear her calling the steps.","49934"),
        ("64561-rebirth.mod","The White Cinder Archive","First Refusal. A Lost Scroll copyist found the boy's account of the brass examiner. Blazing Sun struck out the words 'He chose to spare me.'","48675"),
        ("1533507-rebirth.mod","Court of the Fourth Bell","Three bells called the puppets to defend the Heavenly Puppet Sect. At the fourth, a company broke ranks and carried the prisoners out. Their captain signed the release in oil.","62771"),
        ("55655-rebirth.mod","The Two Graves","A standard lies between two graves.","49936"),
        ("55654-rebirth.mod","The Brothers' Ford","An old trail leads back to Bast.","49934"),
        ("55662-rebirth.mod","The Captains' School","A map of the wall has holes instead of gates.","48675"),
        ("55656-rebirth.mod","The Restricted Catalogue","The Murim Alliance struck the Heavenly Puppet Sect from the orthodox rolls. Its old entry lists gifts to the poor, artificial limbs for veterans and a school for orphans.","62771"),
        ("49368-rebirth.mod","The Veiled Academy","A laundress taught the women of the safehouses.","49936"),
        ("51402-rebirth.mod","The Ropewalk","Six parallel tracks rise out of the mud. A Reed pupil traced them on the back of a Hive courier's map. The last runner turned back to carry a stranger.","49934"),
        ("51381-rebirth.mod","The Brothers of Mud","The smugglers named a blade for every crossing.","48675"),
        ("50326-rebirth.mod","House of the River Birds","A channel winds around the practice ground.","62771"),
        ("95755-__december17.mod","The Skin Ledger","A runaway wrote on the underside of a strap.","49936"),
        ("98552-rebirth.mod","The Fifth Expedition","The fifth expedition found the graves of the last Murim Alliance masters. The names of the dead fill both sides of a gate. Their heirs signed on a scrap of cloth.","49934")
    }).ToArray();
    internal static readonly (string zone,string herb,int seed,int weight,string lead)[] Gardens={
        ("5736","ginseng",4317771,6,"In the Ancient Hills the roots run deep. Look for wild golden ginseng."),
        ("3629","lotus",4317772,9,"The wet ground of Swamp Head Outcrop still yields snow lotus."),
        ("4442","mint",4317773,16,"The old forest paths smell of silvermint after the rain.")
    };
    static void FieldNotes(ModDataContext c) {
        if(c.Data.Find("16855-nodes_otto1.mod") is not {} book) return;
        foreach(var (zone,herb,seed,weight,_) in Gardens) {
            if(c.Data.Find("4317753-murim-herbs") is not {} source || c.Data.Find("murim-plant-"+herb)==null ||
                c.Data.Find(zone+"-Newwworld.mod") is not {} biome) continue;
            var grove=source.ToFcsRecord();
            grove.StringId=seed+"-murim-garden";
            grove.Name="Abandoned herb garden / "+biome.Name;
            grove.References["meshes"]=new(){new("murim-plant-"+herb,weight,0,0)};
            c.Apply(grove);
            c.Edit(zone+"-Newwworld.mod").References["foliage"]=new(){new(grove.StringId,0,0,0)};
        }
        // Complete copies of lost teachings in other archives are independent
        // finds. Reuse existing manuscript recipes and knowledge slots.
        foreach(var pool in Leaves.GroupBy(x=>x.pool)) {
            string list=pool.Key+"-rebirth.mod";
            if(c.Data.Find(list)?.Type!=FcsRecordType.VendorList) continue;
            var stock=c.Edit(list);
            stock.References.TryAdd("items",new());
            foreach(var (source,school) in new[]{("49934","52210"),("49934","96498"),("48675","96219"),("62771","55663")})
                if(pool.Key==source && c.Data.Find("murim-folio-lost-"+school+"-4") is {} volume)
                    stock.References["items"].Add(new(volume.StringId,1,0,0));
            foreach(var leaf in pool) {
                if(c.Data.Find(leaf.town) is not {} town) continue;
                var note=(c.Data.Find(leaf.pool is "49934" or "49936"?"43953-rebirth.mod":"43951-rebirth.mod")??book).ToFcsRecord();
                note.Bools["auto icon image"]=false;
                note.Filenames["icon"]=@".\data\items\icons\"+(leaf.pool is "49934" or "49936"?"BlueprintsLargegreen.png":"BlueprintsLargeyellow.png");
                note.Ints["stackable"]=1;
                note.StringId="murim-road-leaf-"+leaf.town.Split('-')[0];
                note.Name="Martial research / "+leaf.title;
                note.Ints["value"]=20;
                note.Ints["inventory footprint width"]=note.Ints["inventory footprint height"]=1;
                int index=Array.IndexOf(Leaves,leaf);
                note.Strings["description"]=$"{town.Name}. {leaf.line} Right-click to study. Includes all earlier pages.\n\nIn the margin, {Gardens[index%Gardens.Length].lead}";
                c.Apply(note);
                stock.References["items"].Add(new(note.StringId,1,0,0));
            }
        }
    }
    internal static string Guide(Order order,string story,bool trained=false) {
        string location=order.Code=="sun"?"about 500 metres southeast of Blister Hill":"in "+order.Seat.city;
        string route=$"Seek {order.Way.Keeper} at the {order.Name} Hall {location} during the day. Choose Talk To and ask to join.";
        if(Grounds.Directions(order.Code) is {Length:>0} directions) route+=" "+directions;
        return story+"\n\n"+route+(trained?" Your realm qualifies you to take the oath without an exam.":
            " Beginners can take supervised lessons or combine an examination spar with meditation. Return to take the oath.");
    }
    internal static void Edit(ModDataContext context) {
        FieldNotes(context);
        var db=context.Data;
        foreach(var origin in Starts) {
            string town=Order.All[origin.Seat].Seat.town, key=StartId(origin);
            if(db.Find("1980-gamedata.base") is not {} wander || db.Find("45550-gamedata.base") is not {} group ||
                db.Find("1533662-rebirth.mod") is not {} baseWalker || db.Find(town)==null ||
                db.Find(origin.Supply)==null || db.Find(origin.Gear)==null) continue;
            var walker=baseWalker.ToFcsRecord();
            walker.StringId=key+"-walker";
            walker.Name=origin.Key=="porters"?"Porter":"Traveller";
            walker.References["clothing"]=new(){new(origin.Gear,1,100,0),new("557-gamedata.base",1,100,0)};
            if(origin.Gear!="550-gamedata.base") walker.References["clothing"].Add(new("550-gamedata.base",1,100,0));
            walker.References["inventory"]=new(){new(origin.Supply,origin.Units,100,0)};
            walker.References.Remove("weapons");
            if(origin.Stick) walker.References["weapons"]=new(){new("2064-gamedata.base",1,100,0)};
            context.Apply(walker);
            var squad=group.ToFcsRecord();
            squad.StringId=key+"-squad";
            squad.Name=origin.Title;
            squad.References.Remove("leader");
            squad.References[origin.Count==1?"leader":"squad"]=new(){new(walker.StringId,origin.Count,0,0)};
            context.Apply(squad);
            var row=wander.ToFcsRecord();
            row.StringId=key; row.Name=origin.Title;
            row.Strings["description"]=Guide(Order.All[origin.Seat],origin.Summary+"\n"+origin.Story,origin.Rank>0);
            row.Strings["difficulty"]=origin.Key is "salve" or "wrist" or "debt"?"Hard":"Default";
            row.Strings["style"]="Murim";
            row.Ints["money"]=origin.Money;
            row.References["squad"]=new(){new(squad.StringId,0,0,0)};
            row.References["town"]=new(){new(town,0,0,0)};
            context.Apply(row);
        }
    }
    internal sealed record Tale(string Town,string Name,int Owner,int Page,string Pennant,string Clue,string First,string Last,
        string? Lineage=null,Design? Lost=null) {
        internal Design Art=>Lost??Order.All[Owner].Signature;
        internal string Origin=>Lineage??Order.All[Owner].Name;
    }
    // Append only. Positions in this list are the saved inscription and transcript bits.
    internal static readonly Tale[] Tales={
        new("47959-rebirth.mod","The Leaning Tower",0,2,"43324-changes_otto.mod",
            "A tax clerk counted sword cuts in place of coins.",
            "The tally marks run uphill. The clerk drilled on a tilted floor.",
            "On level ground his first step still rose over a low cut."),
        new("44852-rebirth.mod","The Last Brazier",1,3,"43322-changes_otto.mod",
            "A border sentry kept watch long after the oil ran out.",
            "She rubbed ash into the handles so she could feel a loose grip.",
            "Two palm prints flank the ledger. Only the left is black."),
        new("51362-rebirth.mod","The Broken Lathe",7,3,"54552-Newwworld.mod",
            "A lathe diagram bears two seals.",
            "Tin Wrist kept the puppet makers' turning drill.",
            "Heavenly Mechanism copied it with both seals filed off."),
        new("49943-rebirth.mod","The Empty Granary",8,4,"43325-changes_otto.mod",
            "A farmer hid a manual where hungry raiders would look first.",
            "They lifted every sack. No one stooped to read the floor.",
            "The sweep of a scythe is carved beneath each pair of heels."),
        new("1079-gamedata.base","The Narrow Gate",-1,2,"43324-changes_otto.mod",
            "Two gates held Squin. The third was the space between shields.",
            "When Iron Mountain took the watch, the old guard surrendered their swords.",
            "They kept the heavy gate bars and taught their children to turn them.",
            "Flint Gate Guard",new("Lintel Turn",11,2,4)),
        new("55660-rebirth.mod","The Empty Ferry",-1,2,"43325-changes_otto.mod",
            "Look for a boatman's mark where smugglers drink.",
            "The Reed patrol searched their boats for blades. The ferrymen carried none.",
            "Their oath survived on a bar tab. Take no toll from a runaway.",
            "Nine Oars",new("Ferryman's Palm",5,2,1)),
        new("52210-Newwworld.mod","The Spare Hand",-1,3,"54552-Newwworld.mod",
            "A Skeleton repaired one hand for three centuries.",
            "I asked if he remembered the man who gave him his soul.",
            "He asked if I remembered the woman who gave me my name.",
            "Tin Wrist Guild",new("Ratchet Guard",14,2,3)),
        new("96498-Dialogue.mod","The Broken Horn",-1,3,"43322-changes_otto.mod",
            "An outcast trained where no master would follow.",
            "Her shield split on the seventh day of exile. She walked home on the ninth.",
            "The sentries saw the family stance and lowered their weapons.",
            "Grey Horn Family",new("Shoulder of Stone",4,2,4)),
        new("62796-rebirth.mod","The Last Shift",-1,4,"54552-Newwworld.mod",
            "A foundry order survives on a copper belt.",
            "Our last shift cast the giant's thumb. The smith hid a flaw in it.",
            "She drew her axe stroke beside the weak point.",
            "Copper Belt Union",new("Shearing Tooth",10,3,5)),
        new("49387-rebirth.mod","The Quiet Village",-1,4,"43325-changes_otto.mod",
            "The night watch passed a flute from house to house.",
            "One winter the last watcher cut a sword exercise into a kitchen door.",
            "The little marks belong to children who learnt it standing on stools.",
            "Hollow Reed Watch",new("Winter Sparrow",7,3,0)),
        new("96219-rebirth.mod","The Blind Signal",-1,3,"43324-changes_otto.mod",
            "The old tower once passed orders by reflected light.",
            "A keeper sent a false order to draw the Court away from a caravan.",
            "She escaped the spearmen by turning inside their reach at the last step.",
            "White Glass Couriers",new("Sunblind Step",6,2,2)),
        new("55663-rebirth.mod","The Last Furrow",-1,3,"43322-changes_otto.mod",
            "Soldiers took the crop and left the tools.",
            "Three farmsteads learned to turn the levy aside with long ash handles.",
            "Their neighbours carried that lesson south and traded it for seed.",
            "Ash Row Commune",new("Gleaner's Reach",9,2,3)),
        new("1532814-rebirth.mod","The Fourth Expedition",7,2,"43325-changes_otto.mod",
            "A scout measured the hand of a buried giant.",
            "The finger lay across the trench at Obedience.",
            "A child's tin puppet stood in the hollow of its palm."),
        new("1532822-rebirth.mod","Watch of Seven Gates",0,3,"43324-changes_otto.mod",
            "A border warrant survives beneath a rivet.",
            "Seven gates passed the artificer in a cart of spare parts.",
            "At each gate a guard added a copper for her fare."),
        new("1532823-rebirth.mod","House of Unguent",8,3,"43324-changes_otto.mod",
            "A forgotten physician kept two accounts.",
            "In one the Court paid for every dose to the last cat.",
            "In the other she taught each debtor a form of self defence."),
        new("1532824-rebirth.mod","The Regent's Archive",9,4,"43322-changes_otto.mod",
            "A second hand amended the register of artificial life.",
            "A Skeleton signed for the brass body he wore.",
            "He paid the full price to keep his own hands."),
        new("1532834-rebirth.mod","The Brass Examination",7,3,"43325-changes_otto.mod",
            "A practice staff bears a flat on one side.",
            "Seven lowered the staff and asked the boy his name.",
            "The boy came back the next day to ask Seven the same question."),
        new("1533506-rebirth.mod","The Night Muster",1,4,"43322-changes_otto.mod",
            "The old army drilled without light.",
            "We buried the blind sword master facing her mountain.",
            "None of us could remember where the road had been."),
        new("64561-rebirth.mod","The White Cinder Archive",3,4,"43325-changes_otto.mod",
            "An archive survived beneath the ash.",
            "The copyist read the dents on the sheet beneath.",
            "The boy had written Seven's name in the space for his teacher."),
        new("1533507-rebirth.mod","Court of the Fourth Bell",2,4,"54552-Newwworld.mod",
            "A company deserted at the fourth bell.",
            "A puppet carried my mother out of the prison.",
            "She taught me the wrist lock he used to break her irons."),
        new("55655-rebirth.mod","The Two Graves",1,3,"43322-changes_otto.mod",
            "A standard lies between two graves.",
            "Both poles bear the same family brand.",
            "The Court kept the elder son and Blazing Sun the younger."),
        new("55654-rebirth.mod","The Brothers' Ford",0,2,"43324-changes_otto.mod",
            "An old trail leads back to Bast.",
            "A mother crossed twice carrying the robes of her sons.",
            "She left both swords in the shallows where the boys had trained."),
        new("55662-rebirth.mod","The Captains' School",2,3,"54552-Newwworld.mod",
            "A map of the wall has holes instead of gates.",
            "A nail hammered into each hole held the practice cord.",
            "The captains learned to fight with only a palm of space."),
        new("55656-rebirth.mod","The Restricted Catalogue",3,2,"43325-changes_otto.mod",
            "A second register lists the forbidden titles.",
            "The oldest scroll promises immortality through puppetry.",
            "The final volume has been missing since the Cataclysm."),
        new("49368-rebirth.mod","The Veiled Academy",6,2,"54552-Newwworld.mod",
            "A laundress taught the women of the safehouses.",
            "She hung wet cloth to hide their feet from patrols.",
            "The marks on the posts show the correct height for a throw."),
        new("51402-rebirth.mod","The Ropewalk",5,2,"43322-changes_otto.mod",
            "A stranded crew trained on dry land.",
            "The apprentices tied their ankles to a single rope.",
            "They stepped together until the cord hung slack."),
        new("51381-rebirth.mod","The Brothers of Mud",4,2,"43324-changes_otto.mod",
            "The smugglers named a blade for every crossing.",
            "On the last crossing they lost their cargo and the youngest brother.",
            "The names are cut in reverse to read in still water."),
        new("50326-rebirth.mod","House of the River Birds",5,3,"43322-changes_otto.mod",
            "A channel winds around the practice ground.",
            "A fisher watched the birds change direction in flight.",
            "Her students learned to turn without disturbing a nest."),
        new("95755-__december17.mod","The Skin Ledger",6,3,"54552-Newwworld.mod",
            "A runaway wrote on the underside of a strap.",
            "The keeper marked a tally for each failed escape.",
            "After the eleventh mark a wrist lock replaces the tally."),
        new("98552-rebirth.mod","The Fifth Expedition",7,2,"43325-changes_otto.mod",
            "A caravan retraced the fourth expedition's steps.",
            "The last gate lists the masters who went up the mountain.",
            "The column for those who returned is bare.")
    };
}

sealed partial class Disciple {
    internal int Tale,Inscriptions,Transcripts;
    internal void WriteAfterfall(BinaryWriter b) { b.Write(Tale);b.Write(Inscriptions);b.Write(Transcripts); }
    internal void ReadAfterfall(BinaryReader b) {
        Tale=b.ReadInt32();Inscriptions=b.ReadInt32();Transcripts=b.ReadInt32();
        if((uint)Tale>=Afterfall.Tales.Length || (uint)Inscriptions>=1<<Afterfall.Tales.Length || (Transcripts&~Inscriptions)!=0)
            throw new InvalidDataException("Invalid road inscriptions");
    }
    internal void HashAfterfall(ref StateHasher h) { h.Add(Tale);h.Add(Inscriptions);h.Add(Transcripts); }
}


sealed partial class Path {
    internal string[] AfterfallView(World w,CharacterId id,Disciple d) {
        int i=d.Tale;
        var t=Afterfall.Tales[i];
        bool read=(d.Inscriptions&(1<<i))!=0;

        return new[]{
            $"{i+1} / {Afterfall.Tales.Length}    {t.Name}    /    {BitOperations.PopCount((uint)d.Transcripts)} recorded",
            t.Clue,
            read?t.First:"The rest of the inscription is missing from this account.",
            read?t.Last:"Search the shelves and chests of old libraries and laboratories.",
            read?$"{t.Origin}    /    {t.Art.Name}    page {t.Page}":"Look for martial research papers.",
            (d.Transcripts&(1<<i))!=0?"Account recorded.":"Right-click the paper in inventory to study."
        };
    }
    internal string AfterfallAction(World w,CharacterId id,Disciple d,int action) {
        if(action is 0 or 1) {
            int count=Afterfall.Tales.Length;
            d.Tale=(d.Tale+(action==0?count-1:1))%count;
            return Afterfall.Tales[d.Tale].Name;
        }
        return "Search ancient libraries, labs and workshops for martial papers.";
    }
}


