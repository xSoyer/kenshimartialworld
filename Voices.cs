using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using Meitou.Modding;
using Meitou.Data.Fcs;

namespace FourGates;

static class Voices
{
    // Individual readings where the original line explains doctrine or asks the player to make a choice.
    static readonly Dictionary<string,string[]> Lines=new(){
        // Companion banter at Bast, quarry orders and the surviving schools.
        ["64781-Dialogue.mod"]=["Bast. See that ditch? There used to be a row of mulberries all the way down to the pump."],
        ["64783-Dialogue.mod"]=["The Court takes the well by morning. By nightfall the Sun holds it again."],
        ["64785-Dialogue.mod"]=["The Sun burned the noble alive and marched the young ones off to Rebirth. All for a crate of pump parts, they say..."],
        ["49700-Dialogue.mod"]=["Bringing us new hands, brother? The quarry clerk will take them. Give him the names before he issues their numbers."],
        ["17144-Dialogue.mod"]=["Every block you cut at Rebirth takes one fault off your account. A fine mercy from the Sun."],
        ["43450-Dialogue.mod"]=["The First Master taught us too! Drifting Reed will take the valley back!"],
        ["60289-Dialogue.mod"]=["Our daughters will train in the valley again!"],
        ["50284-Dialogue.mod"]=["I'll serve you, sister. No more men. My father taught my brother the sword. I watched from the roof until the Reed took me in. They threw me out for losing my temper. Six thousand Cats for my blade."],
        ["50297-Dialogue.mod"]=["Hard finding trained swords here, /BROTHER/. Half these people came out of the quarries. Anyone who could fight stayed with the Reed to bring the next lot through."],
        ["47988-Dialogue.mod"]=["The Stone Golem brought twelve of us home from the pass. By spring each of us had a pupil. I'll follow her judgement."],
        ["43144-Dialogue.mod"]=["","/TCH/! Bayan says we need the grain. Otherwise you'd be dead at the gate, /FLATSKIN/."],
        ["47753-Dialogue.mod"]=["","","","","","","","","","","","","","","Kral's Chosen! Finish Shager's charge!","Kral's Chosen! No retreat this time!"],
        ["16863-Dialogue.mod"]=["The First Master left us a discipline. Show me you know it.","How do you salute the Blazing Sun?","The Sun Patriarch keeps the seal. Who keeps the oath?","Under the Sun, even a stranger knows the first salute.","The pass is open to those who remember the First Master.","Before we speak, the salute.","Have you forgotten the custom of this hall?","The First Master stood where you stand. Pay your respects.","What binds the valley together, traveller?","At this gate the Sun asks one thing. Your oath."],
        ["16864-Dialogue.mod"]=["I keep the First Discipline. (Bow)","Honour to the First Master. (Bow)","My hands keep the oath of the Sun. (Bow)","I stand by the First Discipline. (Bow)"],
        ["16867-Dialogue.mod"]=["... Cut down the oathbreakers!","... Break every renegade blade!","... Drive the renegades out!","... Burn their halls to the ground!","... Put every traitor to the sword!","... No quarter for oathbreakers!","... Death to the enemies of the Sun!"],
        ["16868-Dialogue.mod"]=["Honour to the Second Master! (Bow)","I keep the Fifth Discipline. (Bow)","Glory to the Moon Patriarch! (Bow)","I keep the Second Discipline. (Bow)","My sword belongs to Kral! (Bow)","Honour to the Stone Horn! (Bow)","The oath of the Setting Sun! (Bow)"],
        ["16869-Dialogue.mod"]=["/DUMB/ fool! Say it right or drag your /GREASY/ bones to Rebirth!","You /GREASY/ wretch! Shall I have you carve the oath into a quarry wall?","/GREASY/ fool! Again!"],
        ["16870-Dialogue.mod"]=["First Master, forgive my mistake! (/GROVEL/)","I beg the Sun Patriarch's pardon! (/GROVEL/)","Forgive my /DIRTY/ tongue, First Master! (/GROVEL/)","First Master, pardon my /GREASY/ manners! (/GROVEL/)","I have dishonoured the First Discipline! (/GROVEL/)"],
        ["16871-Dialogue.mod"]=["Second Master, forgive me! (/GROVEL/)","Moon Patriarch, I beg your pardon! (/GROVEL/)","Kral, forgive my /DIRTY/ tongue! (/GROVEL/)","Second Master, pardon my /GREASY/ manners! (/GROVEL/)","Forgive me, Master of the Setting Sun! (/GROVEL/)"],
        ["16872-Dialogue.mod"]=["I stumbled over the words, Preceptor.","A slip of the tongue. Forgive me.","Sorry, Preceptor. I misspoke.","My tongue got ahead of me. Please forgive me.","I meant no offence, Preceptor."],
        ["16873-Dialogue.mod"]=["/TAINT/ed woman! Spend another night copying the oath!","/DUMB/ wench! Say it right!","/TAINT/ed wench! A week in the yard will cure those /GREASY/ manners!"],
        ["16876-Dialogue.mod"]=["Steady yourself. The first lesson is restraint.","Is this how a master reins in his temper?","Remember your breathing, Preceptor.","Anger makes a poor instructor."],
        ["16878-Dialogue.mod"]=["I shall overlook it this once.","Mind your tongue next time, /BROTHER/.","Even the First Master stumbled once.","Stand up. Consider the matter settled."],
        ["16879-Dialogue.mod"]=["Keep your edge, /BROTHER/.","Walk in the Sun, /BROTHER/.","A steady hand, /BROTHER/."],
        ["19104-Dialogue.mod"]=["A steady hand, /BROTHER/.","Honour to the First Master.","I keep the First Discipline.","My oath to the Sun."],
        ["19105-Dialogue.mod"]=["Hand over the non-humans, foreigner. The valley code binds them to labour at Rebirth.","Surrender your beasts, /BROTHER/. The Sun Patriarch needs labourers. The quarry wardens will teach them discipline."],
        ["19106-Dialogue.mod"]=["The First Discipline begins with restraint."],
        ["19107-Dialogue.mod"]=["Honour to the Second Master.","My oath to Kral.","Long live the Stone Horn.","I keep the Fifth Discipline.","Glory to the Setting Sun."],
        ["19108-Dialogue.mod"]=["I keep the oath. (Kneel and bow)","Honour to the First Master. (Bend to the ground)"],
        ["42821-Dialogue.mod"]=["Long live the Ash Widow and her iron disciples!","The Ash Widow taught us better.","I'd sooner bow to the Ash Widow's goat!","The Ash Widow sends her regards, old man!"],
        ["49597-Dialogue.mod"]=["Under the seal of the Sun Patriarch..."],
        ["49598-Dialogue.mod"]=["I keep the First Discipline.","My blade is his...","Honour to the First Master."],
        ["14517-gamedata.base"]=["I'd like to buy the protection of the Shadow Hand."],
        ["51840-Dialogue.mod"]=["What does a contract with the Shadow Hand cost?"],
        ["51852-Dialogue.mod"]=["*You clasp hands* Our doors are open to you, /BROTHER/. For the inner teachings, speak with a registrar."],
        ["11821-Dialogue (10).mod"]=["The Stone Golem would have your name cut into the mountain."],
        ["50973-Dialogue.mod"]=["Are you Moll, who leads the Drifting Reed?"],
        ["50975-Dialogue.mod"]=["Can I swear my blade to the Drifting Reed?"],
        ["54048-Dialogue.mod"]=["At the Golden Court they weigh a man's silver before they ask his name."],
        ["58812-Dialogue.mod"]=["There are three keys to a Court gate. A purse, a seal or a sword."],
        ["43317-Dialogue.mod"]=["One good deed buys you a place by the fire. The Sun will judge what you do next."],
        ["43278-Dialogue.mod"]=["A sworn brother is welcome in every Sun hall. The old world left us blades and machines. The First Master taught us when to use them."],
        ["42549-Dialogue.mod"]=["When the old roads fell, the First Master held the pass with forty students. His finest pupil kept a second roll of names. She had been teaching the families the hall turned away. You know her today as the Ash Widow."],
        ["42550-Dialogue.mod"]=["The elders burned her roll and drove her into the hills. By the next winter every village knew her footwork. The hall says her daughters still teach the forbidden forms. A warden sees a strange stance and calls it treason."],
        ["42552-Dialogue.mod"]=["If you want to walk these roads freely, child, learn our forms. The wardens watch the way you carry your hands. A few months of honest work in the yard can put your name beyond suspicion. Let me guide you."],
        ["42558-Dialogue.mod"]=["Recite the First Discipline. The elders judge a woman by her dress and her speech before they ever see her sword. Keep your head down or a warden will take you for one of the Widow's pupils."],
        ["42559-Dialogue.mod"]=["Our elders leave the choice of husband to the men. They expect you to keep his household, raise his children and teach them the forms of the Sun. That is the rule of this hall."],
        ["42561-Dialogue.mod"]=["So you've read the Sun Patriarch's commentary. He blames every woman who takes up a blade for the old split in the school. I can teach you how to pass the wardens' inspection, child."],
        ["50198-Dialogue.mod"]=["Of course. I learned my first form in chains. It helped me get free. The Sun Patriarch wrote the commentary himself and gave men every privilege in it. Why should I throw away the First Master's teaching on his account?"],
        ["50993-Dialogue.mod"]=["Most of my people still practise the Sun forms. They argue over who taught them first. Have a look at the manuscripts in our outpost. Some give the Ash Widow credit for half the school. Me? I reckon they stole the lot, hah."],
        ["49747-Dialogue.mod"]=["Read the First Discipline. Learn the breathing count and show respect to the hall attendants, brother. If your hands are steady enough, take a look at the warrants. Bring wanted renegades to the Hall of Inquiry."],
        ["49655-Dialogue.mod"]=["You want pay for doing your duty? Read the fifth volume of the Five Forms. A master who injures a pupil carries his water. Still, you served the school well today. I'll cover your expenses.",
            "*sigh*... I suppose we can pay your expenses. Read the First Discipline sometime, brother. A purse makes a poor master."],
        ["59815-Dialogue.mod"]=["You serve the Sun so well, yet take coin from its enemies. Cut those ties, brother. Read the First Discipline again before you sell your name to some desert lord."],
        ["59816-Dialogue.mod"]=["You serve the Sun so well, yet take coin from its enemies. Cut those ties, brother. Read the First Discipline again before you sell your name to some desert lord."],
        ["52782-Dialogue.mod"]=["Narcotics! Stimulants are forbidden here. A drugged trainee can kill a partner in the yard. Have you a final plea before the hall passes sentence?"],
        ["57103-Dialogue.mod"]=["They spoke of your deeds at morning assembly, sworn brother. There's a place for both of us in the work ahead... Come! [He motions for you to come closer]"],
        ["60135-Dialogue.mod"]=["The first Sun Patriarch decreed that his master's statue must stand before the first roof beam is laid. Every pupil ought to know whose ground they train on."],
        ["49803-Dialogue.mod"]=["Cannibals killed our suppliers, so we'll let you trade in the village. Then you leave. First, prove you're no warden's spy. Swear on the Sun Patriarch and your master's name that you're here for trade alone."],
        ["49830-Dialogue.mod"]=["A merchant, huh? Cannibals killed our suppliers, so we'll let you trade in the village. Then you leave. Swear on the Sun Patriarch and your master's name that you're here for trade alone."],
        ["43677-Dialogue.mod"]=["I've seen what your kind do on the roads. Cannibalism, extortion, slavery... the wardens say the Ash Widow taught your ancestors. Only years of hard labour under the hall elders can break such habits."],
        ["49565-Dialogue.mod"]=["Morning drill and evening reflection. That is how we keep the First Master's teaching alive.","","Each dawn we renew our oath to the First Master and practise the forms.","Recite the oath every day. Think on what the First Master asked of us."],
        ["16906-Dialogue.mod"]=["We hold the old passes in the First Master's name. Let every school that would take them hear us!","The Sun Patriarch will lead us through the pass himself! Honour the First Master!","The hall attendants will stand the last watch. We will never let the old world fall a second time!"],
        ["49604-Dialogue.mod"]=["My loyalty to the First Master"],
        ["49630-Dialogue.mod"]=["We pledge our strength to the First Master's school"],
        ["49562-Dialogue.mod"]=["First Master, forgive my faults... Have pity on this lowly woman...","I lost my way. Let me take the oath again...","I submit to the elders... Forgive this lowly woman..."],
        ["49611-Dialogue.mod"]=["The First Master... taught us well...","The First Master... keeper of the pass...","...First Master... you founded our school...","First Master... you were so great..."],
        ["98906-Dialogue.mod"]=["/HOLYGREET/. It's a long walk from here to one of our /HOLY/ halls. I've come to hear your oath in person, /BROTHER/."],
        ["98911-Dialogue.mod"]=["I'll start! In the name of the Ash Widow..."],
        ["98912-Dialogue.mod"]=["Repeat after me. In the First Master's name..."],
        ["98913-Dialogue.mod"]=["In the First Master's name."],
        ["98914-Dialogue.mod"]=["I will keep the watchfire lit..."],
        ["98915-Dialogue.mod"]=["I will keep the watchfire lit."],
        ["98916-Dialogue.mod"]=["I will train these hands each morning..."],
        ["98917-Dialogue.mod"]=["I will train these hands each morning."],
        ["98918-Dialogue.mod"]=["I will refuse the Widow's teachings..."],
        ["98919-Dialogue.mod"]=["I will refuse the Widow's teachings."],
        ["98920-Dialogue.mod"]=["I will draw no blade for silver..."],
        ["98921-Dialogue.mod"]=["I will draw no blade for silver."],
        ["98922-Dialogue.mod"]=["I will hold the pass for the school..."],
        ["98923-Dialogue.mod"]=["I will hold the pass for the school."],
        ["98924-Dialogue.mod"]=["I will honour my sworn brothers..."],
        ["98925-Dialogue.mod"]=["I will honour my sworn brothers."],
        ["98926-Dialogue.mod"]=["I will keep a clear head on watch..."],
        ["98927-Dialogue.mod"]=["I will keep a clear head on watch."],
        ["98928-Dialogue.mod"]=["For a sleeping guard loses the gate..."],
        ["98929-Dialogue.mod"]=["For a sleeping guard loses the gate."],
        ["98930-Dialogue.mod"]=["I will bring the last traveller home."],
        ["98931-Dialogue.mod"]=["I will bring the last traveller home."],
        ["98932-Dialogue.mod"]=["On my honour."],
        ["98933-Dialogue.mod"]=["On my honour."],
        ["98934-Dialogue.mod"]=["Until the next Oath Day, /BROTHER/. A pleasure."],
        ["98935-Dialogue.mod"]=["Sorry, I don't swear oaths..."],
        ["98938-Dialogue.mod"]=["You refuse the oath? Yet you live on our /HOLY/ land? An outrage!"],
        ["98947-Dialogue.mod"]=["*cough*... IN THE FIRST MASTER'S NAME..."],
        ["98958-Dialogue.mod"]=["*Ahem*... I WILL DRAW NO BLADE... FOR SILVER..."],
        ["98966-Dialogue.mod"]=["*Cough*... I WILL HOLD THE PASS... FOR THE SCHOOL..."],
        ["98967-Dialogue.mod"]=["I said... I WILL HONOUR... MY SWORN BROTHERS..."],
        ["98968-Dialogue.mod"]=["[He chokes emphatically]... I WILL KEEP A CLEAR HEAD... ON WATCH..."],
        ["98969-Dialogue.mod"]=["*sigh*... FOR A SLEEPING GUARD... LOSES THE GATE..."],
        ["98970-Dialogue.mod"]=["*ahem* *cough*... I WILL BRING THE LAST TRAVELLER HOME."],
        ["98982-Dialogue.mod"]=["You need this oath more than most. It's a long walk to one of our /HOLY/ halls, so I'll hear you recite it here."],
        // WordSwaps link to DialogueLine records. Keep the tags and weighted alternatives intact.
        ["40755-Dialogue.mod"]=["sworn","honoured","ancestral","guarded","cherished"],
        ["16048-Dialogue.mod"]=["Ash Widow's pupils","Ash Widow herself","rival schools","exiles"],
        ["42972-Dialogue.mod"]=["Steady hands, /BROTHER/","Walk in good health, /BROTHER/","Keep your footing, /BROTHER/","The hall welcomes you, /BROTHER/"],
        ["40531-Dialogue.mod"]=["honoured","disciplined","upright","sworn","loyal","devoted","steadfast"],
        ["51299-rebirth.mod"]=["the Widow's cracked heels","the First Master's bald head","the First Master's missing teeth","the Widow's crooked cane"],
        ["51293-rebirth.mod"]=["the First Master","the Ash Widow"]
    };

    // Longest whole phrase wins. Only match the source once, so inserted titles never cascade.
    static readonly (string from,string to)[] Terms={
        ("unfaithful","disloyal"),("heathen offences","breaches of the code"),("heathens","renegades"),("heathen","renegade"),
        ("anti-slavery activities","abolitionist activities"),("anti-slavery activity","abolitionist activity"),
        ("anti-slavery","abolitionism"),("anti slavery","abolitionism"),("Paladin's Cross","Warden's Cross"),
        ("Wrath of God","Sun Punitive Expedition"),("Retribution of God","Sun Reprisal"),
        ("the Holy Lord Phoenix' seal","the Sun Patriarch's seal"),("the Phoenix' seal","the Sun Patriarch's seal"),
        ("Black Dragon Clan","Black Dragon School"),("Red Sabres","Red Ford Raiders"),("Red Sabre","Red Ford raider"),
        ("Rebel Farmers","Fields of Revolt"),("rebel farmer","rebel cultivator"),("free traders","Free Caravans"),
        ("caravan guard","caravan escort"),("caravan guards","caravan escorts"),("Hungry Bandit","Famine Outcast"),
        ("starving bandit","Famine Outcast"),("UC","Golden Court"),("HN","Blazing Sun Sect"),
        ("the Phoenix' crusade","the Sun Patriarch's campaign"),("the Holy Lord Phoenix' crusade","the Sun Patriarch's campaign"),
        ("the Phoenix' life","the Sun Patriarch's life"),("crusade","campaign"),("crusades","campaigns"),
        ("a sacred","an honoured"),("a blessed","an honoured"),("a holy one","an honoured one"),
        ("your Holiness","honoured elder"),("holiest","strictest"),("holier","more upright"),("holiness","discipline"),
        ("the creator","the founder"),("our Creator","our founder"),("creator","founder"),
        ("oh Okran","First Master"),("Okran, Lord of Light","the First Master"),("Okran Lord of Light","the First Master"),
        ("the the anti-slavers","the Broken Chain fighters"),("the Okran dogs","the Sun dogs"),("Unholyness","Disgrace"),
        ("a bounty hunter","an Iron Warrant hunter"),("a prayer","an oath"),("Blessin's","greetings"),
        ("the one and only divine Okran","the First Master"),("Okran's Will will","the First Master's will shall"),
        ("churches","halls"),("church","hall"),("piety","loyalty"),
        ("the the Holy Nation","the Blazing Sun Sect"),("Holy Nation Outlaws","Eclipsed Sun exiles"),("Holy Nation","Blazing Sun Sect"),
        ("United Cities","Golden Court"),("Shek Kingdom","Iron Mountain Sect"),("Shinobi Thieves","Shadow Hand"),("Shinobi Thief","Shadow Hand agent"),("Shinobi","Shadow Hand"),
        ("Flotsam Ninjas","Drifting Reed Sect"),("Flotsam Ninja","Drifting Reed fighter"),("Flotsam","Drifting Reed"),
        ("Tech Hunters","Lost Scroll seekers"),("Tech Hunter","Lost Scroll seeker"),("tech hunting","relic hunting"),
        ("Anti-Slavers","Broken Chain fighters"),("Anti-Slaver","Broken Chain fighter"),("Anti Slavers","Broken Chain fighters"),("Anti Slaver","Broken Chain fighter"),
        ("anti-slavery guild","Broken Chain Sect"),("anti slavery guild","Broken Chain Sect"),
        ("Machinists","Heavenly Mechanism artificers"),("Machinist","Heavenly Mechanism artificer"),
        ("Traders Guild","Silk Road Merchant Alliance"),("Traders' Guild","Silk Road Merchant Alliance"),("Trader's Guild","Silk Road Merchant Alliance"),
        ("Mercenary Guild","Long Road Escort Agency"),("Bounty Hunters","Iron Warrant hunters"),("Bounty Hunter","Iron Warrant hunter"),
        ("Dust Bandits","Dust Ridge Brotherhood"),("Dust Bandit","Dust Ridge brigand"),("Black Dragon Ninjas","Black Dragon School"),("Black Dragon Ninja","Black Dragon fighter"),
        ("Sand Ninjas","Sand Veil Assassins"),("Sand Ninja","Sand Veil assassin"),("Slave Traders","Black Ledger slavers"),("Slave Trader","Black Ledger slaver"),
        ("Manhunters","Chain Hounds"),("Manhunter","Chain Hound"),("Hungry Bandits","Famine Outcasts"),("Starving Bandits","Famine Outcasts"),
        ("Shek Warriors","Shek mountain fighters"),("Shek Warrior","Shek mountain fighter"),("Hundred Guardians","Mountain Sentinels"),("Hundred Guardian","Mountain Sentinel"),
        ("Samurai guards","Court guards"),("Samurai guard","Court guard"),("Samurai captain","Court road marshal"),("Samurai","Court retainer"),
        ("Okran's Fist","Sun Fist"),("Okran's Shield","Sun Shield"),("Okran's Pride","Sunheart"),("Okran's Gulf","Sun Gulf"),
        ("Okran's Valley","Sun Valley"),("Arm of Okran","Sun Ridge"),("Narko's Trap","Widow's Trap"),
        ("Holy Flame","First Discipline"),("Holy Mines","Sun Mines"),("Holy Mine","Sun Mine"),("Holy Farm","Sun Farm"),
        ("the Holy Lord Phoenix himself, blessed be his name","the Sun Patriarch himself, keeper of the seal"),
        ("the Holy Lord Phoenix, blessed be his name","the Sun Patriarch, keeper of the seal"),
        ("Holy Lord Phoenix","Sun Patriarch"),("Holy Phoenixes","Sun Patriarchs"),("Phoenixes","Sun Patriarchs"),
        ("Holy Phoenix","Sun Patriarch"),("Lord Phoenix","Sun Patriarch"),("Phoenix","Sun Patriarch"),("Holy Lord","Sun Patriarch"),
        ("Holy Brothers","sworn brothers"),("Holy Brother","sworn brother"),("Holy Brethren","sworn brethren"),("Holy One","honoured one"),
        ("Holy Servants","Temple Attendants"),("Holy Servant","Temple Attendant"),("Holy Chosen","Sun Acolyte"),
        ("Holy Priests","Sun Preceptors"),("Holy Priest","Sun Preceptor"),("Holy Father","Sun Preceptor"),
        ("Holy Paladins","Sun Wardens"),("Holy Paladin","Sun Warden"),("High Paladins","Senior Sun Wardens"),("High Paladin","Senior Sun Warden"),
        ("Paladins","Sun Wardens"),("Paladin","Sun Warden"),("Paladinsss","Sun Wardensss"),
        ("High Inquisitors","Senior Hall Examiners"),("High Inquisitor","Senior Hall Examiner"),
        ("Holy Inquisitor","Hall Examiner"),("inquisitorium","Hall of Inquiry"),("inquisition","Hall of Inquiry"),
        ("Inquisitors","Hall Examiners"),("Inquisitor","Hall Examiner"),
        ("Holy Sentinel","Sun Sentinel"),("Holy clergy","hall elders"),("clergy","hall elders"),("Holy Temple","Sun Hall"),
        ("Holy Society","Sun school"),("Holy mission","sect mission"),("Holy crusade","Sun campaign"),("Holy path","path of discipline"),
        ("Holy Lands","Sun lands"),("Holy Land","Sun land"),("Holy plains","Sun plains"),("Holy soil","Sun territory"),
        ("Holy light","Sun teaching"),("Holy scriptures of radiance","First Discipline"),("Scriptures of radiance","First Discipline"),
        ("Scripture of radiance","First Discipline"),("Scriptures of light","First Discipline"),("Holy scriptures","founding texts"),("scriptures","manuals"),("scripture","manual"),
        ("Holy crap","oh hell"),("holy shit","damn it"),("holy","Sun"),("unholy","disgraced"),
        ("the Lord of Light, Okran","the First Master"),("Lord of Light, Okran","the First Master"),("the Lord of Light Okran","the First Master"),
        ("Lord of Light Okran","the First Master"),("the Lord of Light","the First Master"),("Lord of Light","the First Master"),
        ("Okran Lord of the Light","the First Master"),("the Lord Okran","the First Master"),("Lord Okran","the First Master"),
        ("the dark demoness Narko","the Ash Widow"),("the demoness Narko","the Ash Widow"),("demoness Narko","the Ash Widow"),
        ("the dark demoness","the Ash Widow"),("dark demoness","Ash Widow"),("demoness","Ash Widow"),
        ("agents of darkness","outlaw schools"),("children of Okran","disciples of the Sun"),("Okran's children","the Sun disciples"),
        ("the light of Okran","the First Discipline"),("light of Okran","the First Discipline"),("the flame of Okran","the fury of the Sun"),
        ("the divine flame of Okran","the fury of the Sun"),("Okran's light","the First Discipline"),("Okran's will","the First Master's will"),
        ("Okran's crusade","the Sun campaign"),("Okran's cause","the Sun cause"),("Okran's retribution","the school's justice"),
        ("Okran's name","the First Master's name"),("Okran's land","Sun territory"),("Okran's doctrine","the First Discipline"),
        ("Okran knows","heavens know"),("Okran bless you","steady hands to you"),("Okran blesses you","you have the hall's gratitude"),
        ("Okran protect me","steady my hand"),("Okran save me","someone help me"),("Okran have mercy","show mercy"),
        ("Okranite women","women of the Sun"),("Okranite men","men of the Sun"),("Okranite soil","Sun territory"),
        ("Okranite land","Sun territory"),("Okranite lackey","Sun lackey"),("Okranite scum","Sun scum"),
        ("an Okranite","a Sun disciple"),("Okranites","Sun disciples"),("Okranite","Sun disciple"),("Okranism","the First Discipline"),
        ("Okran","the First Master"),("Okrane","the First Master"),("Narko","the Ash Widow"),
        ("blessed be his name","long may he lead"),("blessed be his","honour his"),("blessed be","honour to"),
        ("blessings upon you","safe travels"),("blessings from","greetings from"),("divine blessings","good fortune"),
        ("blessed with","gifted with"),("blessings","good wishes"),("blessing","approval"),("blessed","honoured"),
        ("blesses","favours"),("bless","guard"),("divine","ancestral"),("sacred","honoured"),
        ("the priesthood","the teaching hall"),("priests","preceptors"),("priest","preceptor"),
        ("heretics","renegades"),("heretic","renegade"),("heresy","betrayal"),("godless","lawless"),
        ("ungodly","shameless"),("Godly Powers","Iron Sinews"),("Elixer","Elixir"),
        ("items of sacrilege","forbidden goods"),("items of blasphemy","forbidden goods"),
        ("such blasphemy into","contraband into"),("sacrilege","a breach of the code"),
        ("blasphemy","treason"),("blasphemous","disloyal"),("zealots","fanatics"),("zealot","fanatic"),
        ("posessed by Skeletons","taking orders from Skeletons"),("Possessed by robots","In league with the machines"),
        ("faithless","oathless"),("faithful","loyal"),("faithlessness","disloyalty"),("faith","trust"),
        ("sinful","dishonourable"),("sinners","oathbreakers"),("sinner","oathbreaker"),("sins","offences"),("sin","offence"),
        ("sinned","broken the code"),("sinning","breaking the code"),("sinless","blameless"),
        ("piousness","discipline"),("pious","disciplined"),("unpious","undisciplined"),("apostles","disciples"),("apostle","disciple"),
        ("devoutness","dedication"),("devout","dedicated"),("religious","sectarian"),("religion","tradition"),
        ("praying to","bowing to"),("pray to","bow to"),("praying","reciting the forms"),("prayer day","Oath Day"),
        ("prayers","oaths"),("prayer","oath"),("pray for","ask for"),("pray","recite"),
        ("worshippers","followers"),("worshipers","followers"),("worshipping","honouring"),("worships","honours"),("worship","honour"),
        ("Oh god","oh hell"),("my God","by the stars"),("god lord","patriarch"),("god of mercy","merciful teacher"),
        ("merciful god","merciful master"),("goddess","matriarch"),("gods","ancestors"),("god","master")
    };

    static readonly Dictionary<char,(string from,string to)[]> ByInitial=Terms
        .GroupBy(p=>char.ToUpperInvariant(p.from[0])).ToDictionary(g=>g.Key,g=>g.OrderByDescending(p=>p.from.Length).ToArray());

    // Retain /BROTHER/, /GOD/, /HOLY/ and player-name substitution syntax, even inside a compound.
    static int TagEnd(string s,int i) {
        if(s[i]!='/') return -1;
        int end=i+1;
        while(end<s.Length && (char.IsLetterOrDigit(s[end]) || s[end]=='_')) end++;
        return end>i+1 && end<s.Length && s[end]=='/'?end:-1;
    }
    internal static string Rewrite(string id,string key,string source) {
        if(Lines.TryGetValue(id,out var custom) && int.TryParse(key.AsSpan(4),out var n) &&
            (uint)n<custom.Length && custom[n].Length>0) return custom[n];
        StringBuilder? result=null;
        int last=0;
        for(int i=0;i<source.Length;i++) {
            int tag=TagEnd(source,i);
            if(tag>i) { i=tag; continue; }
            if((i>0 && char.IsLetterOrDigit(source[i-1])) || !ByInitial.TryGetValue(char.ToUpperInvariant(source[i]),out var options)) continue;
            foreach(var (from,to) in options) {
                int end=i+from.Length;
                if(end>source.Length || (end<source.Length && char.IsLetterOrDigit(source[end])) ||
                    !source.AsSpan(i,from.Length).Equals(from.AsSpan(),StringComparison.OrdinalIgnoreCase)) continue;
                result??=new StringBuilder(source.Length+24);
                result.Append(source,last,i-last);
                bool upper=char.IsUpper(source[i]) && from.Length>2 && char.IsUpper(source[i+1]);
                int prev=i-1;
                while(prev>=0 && char.IsWhiteSpace(source[prev])) prev--;
                if(upper) result.Append(to.ToUpperInvariant());
                else if((prev<0 || source[prev] is '.' or '?' or '!') && char.IsUpper(source[i])) result.Append(char.ToUpperInvariant(to[0])).Append(to,1,to.Length-1);
                else result.Append(to);
                last=end; i=end-1; break;
            }
        }
        return result==null?source:result.Append(source,last,source.Length-last).ToString();
    }
    internal static void Edit(ModDataContext c) {
        foreach(var row in c.Data.OfType(FcsRecordType.DialogueLine)) {
            FcsRecord? edit=null;
            foreach(var (key,text) in row.ToFcsRecord().Strings) {
                if(!key.StartsWith("text",StringComparison.Ordinal) || text.Length==0) continue;
                string changed=Rewrite(row.StringId,key,text);
                if(changed!=text) (edit??=c.Edit(row.StringId)).Strings[key]=changed;
            }
        }
    }
}
