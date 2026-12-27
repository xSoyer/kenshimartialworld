using System;
using System.Linq;
using System.Collections.Generic;
using Meitou.Data.Fcs;
using Meitou.Modding;

namespace FourGates;

// Both assemblies use stock race IDs. Display names can be localised.
// Exercise preferences and lore are shared. Gameplay effects use the same groups.
sealed record OralHistory(string Form,string Relic,string Pool,string Title,string Text,string TitleOfTeacher,string Question,string Reply,string Reading) {
    internal string Record=>"murim-trace-"+Relic;
    internal string Witness=>"murim-relic-"+Relic+"-testimony";
    internal string Memory=>Relic switch {
        "wake"=>"They pulled Seven's battery at sundown. The fingers still held the staff. Watch mine. Even when the wrist goes slack, the last two hold.",
        "horn"=>"They argued over her name for years. Every child on the pass knew the stance. Press your shoulder into mine.",
        "tracks"=>"Try it without the cord. Listen for the fifth footfall, then take the place beside it.",
        "mist"=>"The scouts at Mongrel could barely see each other. A twitch of the guide cord gave them the same warning as a flash in the glass.",
        _=>"The porters of Catun put rings on the guard. A farmer ties knots in the handle. Both tell your hands where to stop in the dark."
    };
    internal static readonly OralHistory[] All={
        new("Returning Stroke","wake","48675","Examiner's maintenance slip",
            "Unit Seven requested oil for a joint that tested sound. Inside its wrist we found a child's name scratched into the brass. The repairer filed the letters flat. The next morning they were back.",
            "Brass Examiner","Why draw the staff back along the cut?",
            "A boy stepped into the cut. Seven turned the blow into the rack. The Heavenly Puppet Sect called that a fault. We teach it to every new hand.",
            "See the hook under the oil? The boy carved his own name into Seven's wrist. Years later he taught us how to cut it again after a repair."),
        new("Stone Shoulder","horn","49934","Grey Horn's baggage roll",
            "Twelve shields out. Eleven shields home. Twelve bearers home. One exile paid in full, her name still struck through. The quartermaster has drawn a shield rim across the left shoulder.",
            "Keeper of the Pass","Why do you carry a stone on one shoulder?",
            "Grey Horn came back without a shield. The council counted the missing iron. The families counted the children she brought through the pass.",
            "They made her pay for the shield twice. See the two cuts? Her youngest carried the rim up the pass every winter. Rest it here, against the bone."),
        new("Six Tracks","tracks","62771","Ropewalk tally",
            "Five runners drew six rations until the river fell. Each night the sixth bowl came back full of silt. A plan of the crossing shows five short strokes and one long gap.",
            "Bank Runner","Whose place do you leave open in the line?",
            "The sixth runner swam with the rope. When we left the Hive we could still hear five feet on the bank. Now we keep the sixth place open for strangers.",
            "The mud in the bowl was a depth gauge. When it came back dry we could walk across. Step into that long gap and turn before your heel sinks."),
        new("Glass Step","mist","48675","White Glass shutter log",
            "West mirror dark. The keeper walked three paces sideways and the flash returned. We sent the last caravan down the dry channel before the tower fell.",
            "Mirror Courier","Why watch my shadow while you walk?",
            "The signal towers are gone. A face still catches the light. Watch the ground and you can see a blade coming from behind.",
            "The mirror stayed put. The keeper moved out of the beam. Cross my shadow without breaking the light on that wall."),
        new("Furrow Guard","debt","49934","Winter seed receipt",
            "Ash Row delivered nine sacks to the levy. Nine empty sacks came back, stitched up the middle to hold grain on either side of a hoe shaft. Nobody weighed the handles.",
            "Seed Warden","Why hold a weapon like a hoe?",
            "The levy took the winter seed. A farmer could carry a hoe through the gate. Keep both hands low and a rider has to lean down to reach you.",
            "Two loads, one on each side. When a rider hooks the shaft, let the far end drop. His own weight pulls the hook free.")
    };
}

static class BodyTradition {
    internal static string Group(string id,string group)=>id is "95870-Newwworld.mod" or "1533504-Newwworld.mod"?"42903-rebirth.mod":group;
    internal static (string Name,int Exercise,string Story) Of(string id,string group)=>Group(id,group) switch {
        "42903-rebirth.mod"=>("Returning Stroke",1,
            "The Heavenly Puppet Sect sought immortality. A mortal soul and a pulse of Qi awakened the first Skeleton. It asked its own name. No one knows if the donor lived on inside it. Skeletons circulate Qi through artificial meridians. A skilled Skeleton can recall a torn form at the writing desk. Robotics and repair kits mend the frame. Root salve cannot."),
        "42902-rebirth.mod"=>("Stone Shoulder",3,
            "Grey Horn taught the Shek to hold the pass with a broken shield. Iron Mountain still trains by carrying a stone on the shoulder the shield once covered. Shek conditioning hardens the body. Defeating a higher realm in a challenge or tournament earns extra fame."),
        "42901-rebirth.mod" or "1533856-rebirth.mod"=>("Six Tracks",2,
            "Hive runners learnt to cross the same patch of mud six abreast without touching heels. A lone Hiver follows the missing five by tracing their tracks in the dust. A nearby Hive squadmate extends lightness steps by one second. At 40 Dodge you can sustain the pattern alone."),
        "42900-rebirth.mod" when id=="18019-gamedata.base"=>("Glass Step",2,
            "Scorchlander couriers carried mirrors for the White Glass towers. They drilled the sidestep until they could change direction without breaking a signal."),
        "42900-rebirth.mod"=>("Furrow Guard",1,
            "The Ash Row farmers stood between the levy and their winter seed. Greenlander households still teach children the first guard with the handle of a hoe."),
        _=>("",0,"")
    };
    internal static string Description(string id,string group,string original) {
        var t=Of(id,group);
        if(t.Exercise==0)return original;
        var drill=t.Exercise switch {1=>"weapon or fist drills",2=>"footwork",_=>"conditioning"};
        // The default Skeleton biography leaves their creation unexplained.
        var old=Group(id,group)=="42903-rebirth.mod"?" Skeletons need no food.":"\n\n"+original;
        return t.Story+"\n\n"+t.Name+" grants 10% more training experience during "+drill+"."+old;
    }
}

// Ordered by stable code rather than translated text. Keep all story and race links intact.
sealed record Tradition(string School,string Oath,string Relic,string Law,string Lesson,string Keeper,string Post);
sealed partial record Order {
    internal Tradition Way=>Traditions[Code];
    static readonly Dictionary<string,Tradition> Traditions=new() {
        ["court"]=new("Imperial","The roads are the Court's veins. Keep them open.","Old engines carry the grain tax across the desert.","No burglary, even in a rival town.","Escort drill   /   +2 guard practice","Shen Rui","Road Marshal"),
        ["sun"]=new("Orthodox","Judge the hand that holds a weapon.","Seal the old minds. Keep the pumps running.","No theft, whatever the victim's banner.","Noonday vigil   /   +2 purity","Yan Zhao","Sun Warden"),
        ["iron"]=new("Mountain clans","Steel breaks. The mountain bears the blow.","A forged limb is a warrior's second oath.","No kidnapping, even of an enemy.","Stone stance   /   +3 qi","Ruka Han","Stone Instructor"),
        ["scroll"]=new("Scholars","Copy the last page before the roof comes down.","Bring the old charts home for every school to read.","No burglary of an occupied building.","Transcription   /   +3 art practice","Luo Wen","Archive Keeper"),
        ["shadow"]=new("Unorthodox","Leave no witness who can name your school.","Trade old locks and the tools to open them.","No witnessed murder.","Silent forms   /   +2 art practice","Mo Qiu","Veil Keeper"),
        ["reed"]=new("Free school","Give shelter before you ask a name.","Salvaged windmills keep our refuges alive.","No enslavement or kidnapping.","Reed breathing   /   +2 qi and 1 art practice","Lin Yu","Refuge Warden"),
        ["chain"]=new("Righteous","Break the chain. Let the captive choose the road.","A Skeleton owns its own hands.","No enslavement or kidnapping.","Open palm   /   +2 unarmed practice","Gu Ning","Liberator"),
        ["wheel"]=new("Artificers","What one hand built, another can mend.","Study a machine before you take it apart.","No theft, whoever owns the workshop.","Joint alignment   /   +1 purity","Gong Yi","Master Artificer"),
        ["mist"]=new("Secluded","Keep a lamp burning for the last traveller.","Old rangefinders can see through the fog.","No witnessed murder.","Mist vigil   /   +4 qi","Bai Lan","Pass Keeper"),
        ["eclipse"]=new("Exiles","A broken oath can save a village.","Hide the forbidden records in plain sight.","No enslavement.","Dusk forms   /   +1 art practice and 2 qi","Su Ye","Night Warden")
    };
    internal bool Principal(string id)=>Code is "scroll" or "shadow" or "eclipse"?id==Registrar:(Code,id) is ("court","51751-Dialogue.mod") or ("sun","17225-Dialogue.mod") or ("iron","43159-Dialogue.mod") or
        ("reed","50350-rebirth.mod") or ("chain","59030-Dialogue.mod") or ("wheel","50919-Dialogue.mod") or ("mist","42069-rebirth.mod");
}

static class Culture {
    static readonly (string id,string name)[] Guilds={
        ("1234-gamedata.base","Jade Needle Physicians"),("14508-gamedata.base","Iron Warrant Bureau"),
        ("1088-gamedata.base","Silk Road Merchant Alliance"),("1214-gamedata.base","Long Road Escort Agency"),
        ("1084-gamedata.base","Black Ledger Slavers"),("1087-gamedata.base","Houses of the Court"),
        ("1085-gamedata.base","Sand Veil Assassins"),("200-gamedata.base","Dust Ridge Brotherhood"),
        ("1305-gamedata.base","Famine Outcasts"),("54587-rebirth.mod","Chain Hounds"),
        ("18007-rebirth.mod","Black Dragon School"),("54297-rebirth.mod","Fields of Revolt"),
        ("51638-rebirth.mod","Marsh Needle Clan"),("51652-rebirth.mod","Red Sabre Brotherhood"),
        ("16860-gamedata.base","Red Ford Raiders"),("40551-rebirth.mod","Caravan Wardens"),
        ("1229-gamedata.base","Free Caravans"),("48760-Dialogue.mod","Twin Blade Society")
    };
    static readonly Dictionary<string,string> Roles=new(StringComparer.Ordinal) {
        ["Samurai"]="Court Retainer",["Samurai Captain"]="Court Road Marshal",["Samurai Heavy"]="Court Iron Guard",
        ["Samurai Gate Guard"]="Court Gate Guard",["Samurai Police"]="Court Constable",["Samurai Scout"]="Court Outrider",
        ["Samurai Sergeant"]="Court Banner Guard",["Samurai Elite"]="Gold Guard",["Samurai Conscript"]="Court Levy",
        ["Holy Chosen"]="Sun Acolyte",["Holy Servant"]="Hall Attendant",["Holy Priest"]="Sun Preceptor",
        ["Paladin"]="Sun Warden",["High Paladin"]="Senior Sun Warden",["Inquisitor"]="Hall Examiner",
        ["Hundred Guardian"]="Mountain Sentinel",["Shek Warrior"]="Shek Mountain Fighter",
        ["Tech Hunter Guard"]="Archive Guard",["Tech Hunter"]="Scroll Seeker",["Tech Hunter Gate Guard"]="Archive Gate Guard",
        ["Machinist"]="Wheel Artificer",["Ninja Guard"]="Veil Guard",["Shinobi Trader"]="Shadow Broker",
        ["Flotsam Jonin"]="Reed Swordmaster",["Flotsam Smith"]="Reed Smith",["Flotsam Recruit"]="Reed Aspirant",
        ["Anti-Slaver Jonin"]="Chainbreaker",["Anti-Slaver"]="Free Palm",["Anti-Slaver unarmed"]="Palm Fighter",
        ["Dust Bandit"]="Dust Ridge Brigand",["Dust Boss"]="Dust Ridge Chief",["Sand Ninja"]="Sand Veil Assassin",
        ["Mercenary Captain"]="Escort Captain",["Mercenary"]="Caravan Escort",["Mercenary Heavy"]="Escort Vanguard",
        ["Manhunter"]="Chain Hound",["Black Dragon Genin"]="Black Dragon Scout",["Black Dragon Jonin"]="Black Dragon Swordsman",
        ["Warrior doctor"]="Battlefield Physician",["Bounty Hunter"]="Warrant Bounty Hunter"
    };
    static readonly (string id,string title)[] Leaders={
        ("51751-Dialogue.mod","Emperor Tengu of the Golden Court"),("17225-Dialogue.mod","Sun Patriarch of the Blazing Sun"),
        ("43159-Dialogue.mod","Esata the Stone Golem, Mountain Chief"),("50350-rebirth.mod","Moll of the Drifting Reed"),
        ("59030-Dialogue.mod","Tinfist, Breaker of Chains"),("50919-Dialogue.mod","Finch, Keeper of the Wheel"),
        ("42069-rebirth.mod","Arc, Lord of the Mist"),("56365-Dialogue.mod","Longen, Master of Caravans"),
        ("2849-gamedata.base","Dust King of the Ridge"),("65004-Dialogue.mod","Simion, Blade of the Fields")
    };
    // Append a single observation to the original item. Use exact record IDs so modern
    // heirlooms, character stumps and unrelated modded variants keep their own histories.
    internal static readonly (string id,string note)[] Relics={
        (Art.Book,"In the training halls, a blank margin is worth a page. Teachers sketch the footwork there."),
        (Art.Ancient,"Lost Scroll scholars recognise the seal of the Heavenly Puppet Sect. Under a diagram of a mortal soul entering a puppet, a physician wrote, 'It woke when we gave it Qi. It did not know its wife.'"),
        (Art.Engineering,"The Heavenly Puppet Sect drew this joint twice. One drawing fits a man's wrist. On the other, a staircase leads inside the pin.\n\nTin Wrist drill. Practise weapons or fists with a fitted arm, or footwork with a fitted leg, to train Robotics."),
        ("64917-rebirth.mod","A requisition for twenty prisoners survives in the binding. Someone has eaten the page bearing the names."),
        ("43392-changes_otto.mod","The Heavenly Puppet Sect called this an artificial Dantian. Two spaces on its casing were reserved for names. The first is in a clerk's neat hand. The second was scratched in from inside."),
        ("18020-gamedata.base","The old Heavenly Puppet Sect instructions say to bind the patient's hands. A Jade Needle physician has crossed that out and written, 'Ask where it hurts.'"),
        ("97903-rebirth.mod","A Hive repairer has stamped a little open hand over the old puppet seal. The fine print promises a steady grip for the life of the hand."),
        ("43395-changes_otto.mod","Iron Mountain pupils trace the winding of these fibres to learn how the giant puppets could draw a bow."),
        ("583-gamedata.base","Heavenly Mechanism still cuts threads to the gauge of the Heavenly Puppet Sect. Even the screws fit."),
        ("42189-rebirth.mod","One of these kept a Murim Alliance field hospital lit through the last siege. Drifting Reed still guards its spares."),
        ("43398-changes_otto.mod","A rubbing from Obedience shows a row of these set into a giant's heel. The smallest one kept a roadside inn warm for years."),
        ("43394-changes_otto.mod","An Alliance warrant ordered these removed from captured puppets. The Broken Chain keeps a roll of those who never spoke again."),
        ("45557-changes_otto.mod","An old repairer's test for a sound eye. Hold up two fingers, then ask the patient the colour of the sky outside the workshop."),
        ("43397-changes_otto.mod","The same motor that turned a village mill wound the cable of an Alliance siege bow."),
        ("1533855-rebirth.mod","A travelling Skeleton once offered the price of a house for one of these. It hoped to hear its brother's voice."),
        ("95747-Newwworld.mod","The wrist bears the open palm of the Heavenly Puppet Sect's charity wards. They fitted hands to wounded swordsmen free of charge."),
        ("95748-Newwworld.mod","The same charity seal appears on a list of missing swordsmen. Each name has a measurement beside it."),
        ("95872-rebirth.mod","The old artificers marked a channel from ankle to knee. Tin Wrist pupils follow it with a thumb before taking their first step."),
        ("96022-rebirth.mod","A second channel returns to the heel. The earliest walking forms call this the path home."),
        ("95579-Newwworld.mod","Shadow Hand scouts once wore these to slip past the giant puppets while they knelt for repairs."),
        ("95742-Newwworld.mod","A field instruction from the last siege. 'Wait for the hammer. Take one step with each blow.'"),
        ("96020-Newwworld.mod","The Murim Alliance paid a courier a silver piece for every gate reached before the giants."),
        ("96021-Newwworld.mod","The last courier came back with a full purse. There were no gates left to warn."),
        ("96022-Newwworld.mod","The foundry stamp matches a chain link at Obedience. It took six lifters to carry a single link."),
        ("96024-Newwworld.mod","Iron Mountain remembers the lifters who tore down the foundry doors to let the prisoners out."),
        ("96134-Newwworld.mod","A Hive fitter has drawn the path of the wrist meridian in charcoal around an old dent."),
        ("96137-Newwworld.mod","The Hive sells a lesson in holding chopsticks with every claw. The second lesson costs extra."),
        ("96135-Newwworld.mod","Hive apprentices test the knee by carrying a brimming bowl down a flight of stairs."),
        ("96136-Newwworld.mod","A Hive caravan mark covers an older seal. The Heavenly Puppet Sect once sold the same hinge for the price of a horse."),
        ("96186-Newwworld.mod","The Murim Alliance stamped a broken circle on the arms of puppets who joined its ranks."),
        ("96187-Newwworld.mod","The Blazing Sun keeps a rubbing of the broken circle as proof that puppets can betray their makers."),
        ("96188-Newwworld.mod","Pairs of these stood guard over the last mountain road while refugees crossed."),
        ("96189-Newwworld.mod","Drifting Reed still sets a bowl of oil beside the road each year for the guards who stayed behind."),
        ("95870-rebirth.mod","Thieves say a disciple of Shadow Hand used fingers like these to steal the Heavenly Puppet Sect's register of prisoners."),
        ("95871-rebirth.mod","Heavenly Mechanism calls the little captive mind a balancing device. A Broken Chain bowyer once spent a winter trying to set one free.")
    };
    // Edit only newly created chapter templates, never a recruit's existing inventory.
    internal static void Dress(ModDataContext c,Order s,FcsRecord npc) {
        string arm="murim-pattern-"+s.Code;
        if(c.Data.Find(arm)==null) return;
        npc.References.Remove("crossbows");
        npc.References.Remove("weapons");
        if(s.Code!="chain") {
            npc.References["weapons"]=new(){new(arm,1,100,100)};
            return;
        }
        if(!npc.References.TryGetValue("clothing",out var clothes))
            npc.References["clothing"]=clothes=new();
        clothes.RemoveAll(l=>c.Data.Find(l.TargetStringId)?.GetInt("slot")==8);
        clothes.Add(new(arm,1,100,0));
    }
    internal static void Edit(ModDataContext c) {
        Afterfall.Edit(c);
        Voices.Edit(c);
        Gazette.Edit(c);
        var db=c.Data;
        foreach(var race in db.OfType(FcsRecordType.Race)) {
            string id=race.StringId;
            string group=Meitou.Data.Gameplay.Bodies.RaceGroups.Of(db,id);
            var old=Gazette.Adapt(race.GetString("description"));
            var story=BodyTradition.Description(id,group,old);
            if(story!=old)c.Edit(id).Strings["description"]=story;
        }
        void Rename(string id,string name) {
            if(db.Find(id)==null) return;
            var row=c.Edit(id); row.Flags|=2; row.Name=name;
        }
        foreach(var (id,name) in Guilds) Rename(id,name);
        foreach(var (id,title) in Leaders) Rename(id,title);
        foreach(var person in db.OfType(FcsRecordType.Character))
            if(!person.GetBool("unique") && Roles.TryGetValue(person.Name,out var title)) Rename(person.StringId,title);
        foreach(var (id,note) in Relics)
            if(db.Find(id) is {} item) {
                string original=item.GetString("description").Replace("University of Machinists","Wheel Academy");
                if(!original.EndsWith(note,StringComparison.Ordinal))
                    c.Edit(id).Strings["description"]=string.IsNullOrWhiteSpace(original)?note:original+"\n\n"+note;
            }
        // Only change the named pairs. Preserve unrelated diplomacy and the player's saved relations.
        var bonds=new (string a,string b,int value)[]{
            ("scroll","wheel",100),("reed","chain",80),("mist","scroll",90),("reed","eclipse",70),
            ("shadow","eclipse",60),("iron","reed",35),("court","wheel",25),("chain","scroll",55),
            ("sun","eclipse",-100),("sun","reed",-100),("sun","iron",-100),("court","sun",-100),
            ("court","chain",-100),("sun","chain",-60),("sun","wheel",-20),("court","shadow",-15)
        };
        foreach(var s in Order.All) {
            if(db.Find(s.Id)==null) continue;
            var row=c.Edit(s.Id);
            row.References["relations"]=new();
            foreach(var (a,b,n) in bonds) {
                if(a!=s.Code && b!=s.Code) continue;
                var target=Order.All.First(t=>t.Code==(a==s.Code?b:a));
                if(db.Find(target.Id)!=null) row.References["relations"].Add(new(target.Id,n,0,0));
            }
        }
    }
}


