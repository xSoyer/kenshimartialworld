using System;
using System.Collections.Generic;
using Meitou.Modding;
using Meitou.Data.Fcs;
namespace FourGates;

static class Gazette {
    // Preserve book identities. Patrols, traders and quest scripts still look for the same IDs.
    static readonly Dictionary<int,(string title,string text)> Papers=new(){
        [42322]=("The First Discipline","Every household under the Blazing Sun keeps a copy. Bring it to the roll call when the wardens visit.\n\nAt dawn the First Master set down three bowls. One held water, one held oil and one was empty. Before a disciple could speak, he tipped the oil into the sand. 'Now which of you knows how to start the pump?'"),
        [42320]=("Small Patriarch Statue","A cast of the Sun Patriarch. Under the plinth is the stamp of a foundry that also makes latrine fittings."),
        [49045]=("The Five Forms I","Stance. The First Master balanced two cups of tea on his knees. By noon every pupil could hold the stance. Only one remembered to bring him fresh tea."),
        [49046]=("The Five Forms II","Breath. Set your breathing to the rise and fall of the pump. When the belt slips, keep the rhythm. You will hear the fault before the mechanic does."),
        [49047]=("The Five Forms III","Distance. The point of a long blade describes a circle. Stand outside it until you can step inside the elbow. The drawing on the facing page has been cut away."),
        [49048]=("The Five Forms IV","Listening. A metal wrist clicks before the fingers close. A living shoulder rises before the blow. Both can be taught to lie."),
        [49049]=("The Five Forms V","Release. A master who breaks a student's arm must carry the student's water. The last six lines are in a different hand, smaller and angrier."),
        [49050]=("The First Sun Patriarch","A torn succession register. The first four signatures are different. The thumbprint beneath them is the same. A note in the margin asks who kept the seal while the masters fought."),
        [49051]=("Orders for the Western Pass","The Sun Patriarch orders every third hall to send its best sword to Sun Shield. Leave one instructor at each well. A seized engine is to be returned intact, with the operator alive."),
        [49052]=("Why We Keep the Watch","The engines under the valley ran for three days after their keepers died. On the fourth day every field flooded. Our watch begins where their instructions end."),
        [49053]=("The Sealed Furnace Edict","By order of the Sun Patriarch, no hall may give an old thinking engine a new body. Any artificer who refuses inspection forfeits the workshop."),
        [49054]=("Letter to Preceptor Ton","Ton, your inspector took my daughter's hand apart at the gate. She made it herself. Tell me which part of the edict says that a spring can think."),
        [49055]=("Letter to a Preceptor","Kong died holding the west sluice. His brother asks for the broken sword. I have sent the hilt. The blade still holds the sluice shut."),
        [49057]=("Letter to Moll","Moll, they struck my father's name from the register. He taught the old forms to anyone with a pair of hands. Keep a place for me at the village."),
        [49058]=("Forbidden Sympathy","A banned account of a Skeleton who maintained an irrigation channel for forty years, and the village that hid its tools when the inspectors came."),
        [48291]=("Shager's Overthrow","An Iron Mountain instructor's account.\n\nShager ordered one last charge against the Sun. Bayan counted the survivors aloud. When the king called for his head, Esata stepped between them. Shager fell to her blade.\n\nOn the next page the twelve survivors of the pass have signed for their first pupils."),
        [48293]=("King Shager's Reign","Copied in a camp of Kral's Chosen.\n\nThe Sun came over the ridge in ranks so deep we wore out two swords apiece. Twelve walked back down the pass. Ask them who held the crest while they walked. Ask them why the Stone Golem teaches their children to call that victory."),
        [48295]=("Wardens' Handbook I","Count the mouths at each gate. Count the water skins. A convoy carrying less water than the road requires will take the difference from the next village."),
        [48296]=("Wardens' Handbook II","Question a traveller twice, once before the meal and once after. Record both answers. Send the bill for the meal to the traveller."),
        [48297]=("Wardens' Handbook III","Confiscate repair tools at the gate. A note in pencil adds, 'Ask the smith which ones first. The surgeon asks whether to take back the hand he fitted to your son.'"),
        [49043]=("Wardens' Handbook IV","At roll call the senior householder presents the First Discipline. Check the seal. Missing pages and unexplained absences go in the same ledger."),
        [49056]=("Wardens' Handbook V","A pupil may repeat only the forms entered against their name. Any instructor teaching outside the register answers personally to the examiner."),
        [49780]=("Wardens' Handbook VI","Hive couriers carry messages in pairs. Search both packs. An exasperated clerk has added, 'The last pair were delivering the packs themselves.'"),
        [48298]=("Timmy and the Iron Hand","A Blazing Sun primer. A child reaches into a stalled machine. In the last picture a Skeleton fits him with a new hand. Someone has tried to scratch out the last picture."),
        [49781]=("Ludin's Report I","The Hub has changed hands again. We took the barracks at noon. By dusk the locals had sold the roof to a caravan."),
        [49782]=("Ludin's Report II","The soldiers found bundles of practice swords in the grain stores. None were sharp. The sentries insist the bruises are real."),
        [49783]=("Ludin's Report III","We withdrew before sunrise. The Eclipsed Sun knows every alley. Send masons and a pay chest if you expect us to hold this town."),
        [49786]=("Preceptor Varloo's Note","The Hub has swallowed three garrisons. Close the road, post a single watcher and let the exiles quarrel over the empty houses."),
        [49787]=("Preceptor Tyluig's Note","Varloo neglects the well. Whoever controls the last clean water south of the valley controls the caravan road."),
        [50381]=("Moll's Speech","They say a hand that holds a needle cannot hold a sword. Bring me your torn coat and your best fighter. We can settle both questions before supper."),
        [50382]=("The Widow's Account","A banned history. The Ash Widow and the First Master kept the same school until the famine. One would open its storehouse. The other had promised the grain to his soldiers."),
        [50383]=("The Second Key","The Ash Widow gave a copy of the grain store key to every village. The next register lists no deaths that winter. It lists forty-seven expulsions."),
        [50384]=("Letter from Bad Teeth","Senior Examiner, we found Warden Orsin hanging at the north gate. The Reed left a message on his body. I sent six men after them. This morning I counted eight empty beds in the women's quarters. Please send someone who knows these hills."),
        [49492]=("Letter from a Freedom Fighter","Fuu, the examiners have the names. Renid was taken in the square. Leave the ledger beneath the loose stair and follow the water north."),
        [49493]=("Letter of Farewell","I left the house key with your sister. I took the short sword and my own name. If anyone asks where I went, let them ask the river."),
        [49494]=("Last Letter of a Sentinel","I stood at the gate while they turned away my own family. Keep the coat. Burn the register. I am tired of hearing my name called at dawn."),
        [49495]=("Memo from Moll","Reed scouts, travel in twos. Change the wraps on your swords before you cross the valley. The wardens have learned to recognize our knots."),
        [49198]=("Maril's Diary I","My first evening outside the valley. A Hiver sold me a map and a Skeleton showed me which way to hold it. I keep thinking of the things our teachers left out."),
        [51310]=("The Sun Archives I","The oldest Sun registers date the collapse by harvests. A missing page spans what the archivists once took for a single winter. The water stains suggest several floods."),
        [51311]=("The Sun Archives II","The Wheel dates the same years by serial numbers on replacement pumps. The totals agree with the Sun archives if we allow for one missing town."),
        [51307]=("Mass Extinction I","The blast scars run in straight lines. Find the far end of one and we may learn whether the old cities died in a war or in an industrial accident."),
        [51314]=("The Lost Ancients II","Two styles of masonry lie under the same ash. The sect chronicles place their builders centuries apart. Our next expedition will take a mason."),
        [57222]=("Chalice of Fire","A dented cup attributed to the forty-seventh Sun Patriarch. Turn it over and the maker's mark reads 'canteen service, batch 19'."),
        [1533445]=("Sun Patriarch's Seal","An iron warrant bearing the Sun Patriarch's mark. Show it to Sun Wardens to request aid."),
        [51393]=("WANTED: Moll","Blazing Sun warrant. Moll of the Drifting Reed is accused of treason, breaking prisoners out of Rebirth and teaching forbidden forms. Bring her to the wardens. Reward: c.30,000."),
        [49381]=("Drifting Reed Safehouse Note","Escaped from Rebirth? Eat. Take clothes and tools for the irons. Rest here. The old salute is safe with us. I learnt it from my mother too. Follow the road north to the Drifting Reed. Leave enough for the next traveller.  — Moll"),
        [1533014]=("Note from Moll","Show this sealed letter to a Drifting Reed patrol for temporary help against the Blazing Sun."),
        [52299]=("Warden's Cross","A hooked cleaver carried by the Sun Wardens. The long grip gives leverage against plate and the heavy limbs of old machines."),
        [1533582]=("Sun Valley Citizen","You live under the protection of the Blazing Sun Sect. Keep your household in good standing and present the First Discipline when the wardens call."),
        [1532934]=("The Slaves","You labour in the pits at Rebirth, cutting stone for a monument to the Sun Patriarch. The wardens count heads at dawn. A guard's key hangs just out of reach."),
        [2060]=("The Stolen Sword","You took a fine blade from a battlefield. The Golden Court and the Blazing Sun both claim it. Both have put a price on your head.")
    };
    internal static string Adapt(string s) {
        s=s.Replace("Heathen","Oathbreaker").Replace("Wrath Of God","Sun Punitive Expedition").Replace("Retribution Of God","Sun Reprisal")
           .Replace("Temple of truth","Hall of Records").Replace("Big Temple","Grand Practice Hall")
           .Replace("Holy Sinner Torch","Disciplinary Post").Replace("Protector Of The Flame","Keeper of the First Discipline")
           .Replace("Paladin's Cross","Warden's Cross").Replace("Inquisitor","Examiner").Replace("Temple Examiner","Hall Examiner")
           .Replace("Okranites","Sun Disciples").Replace("Flotsam Safehouse","Drifting Reed Safehouse")
           .Replace("Priest","Preceptor").Replace("The Holy Flame","The First Discipline")
           .Replace("University of Machinists","Wheel Academy").Replace("Tech Hunter's Notes","Scroll Seeker's Notes")
           .Replace("Tech Hunter Library","Lost Scroll Library").Replace("religious faction logos","sect insignia")
           .Replace("religions","sect doctrines").Replace("religious scripts","sect chronicles")
           .Replace("Samurai","Court").Replace("samurai","court warrior");
        return Voices.Rewrite("","text0",s);
    }
    internal static void Edit(ModDataContext c) {
        foreach(var type in new[]{FcsRecordType.Item,FcsRecordType.Weapon,FcsRecordType.Armour,FcsRecordType.Research,
            FcsRecordType.MapItem,FcsRecordType.NewGameStartoff,FcsRecordType.BiomeGroup,FcsRecordType.Town,
            FcsRecordType.Character,FcsRecordType.Building,FcsRecordType.Faction,FcsRecordType.FactionCampaign,
            FcsRecordType.SquadTemplate,FcsRecordType.Race,FcsRecordType.Crossbow,FcsRecordType.Tutorial}) {
            foreach(var r in c.Data.OfType(type)) {
                if(r.StringId.StartsWith("murim-",StringComparison.Ordinal)) continue;
                FcsRecord? row=null;
                FcsRecord Change()=>row??=c.Edit(r.StringId);
                void Rename(string name) {
                    if(name==r.Name) return;
                    Change().Flags|=2; Change().Name=name;
                }
                int dash=r.StringId.IndexOf('-');
                if(type==FcsRecordType.NewGameStartoff && dash>0 && int.TryParse(r.StringId.AsSpan(0,dash),out int start)) {
                    int seat=start switch {
                        1533582=>1, 1532934=>5, 2918=>3, 1533657=>8,
                        2287 or 1994 or 47924 or 1533659=>0,
                        1980 or 1981 or 1985 or 2060 or 3062=>9, _=>-1
                    };
                    if(seat>=0) {
                        string story=Adapt(r.GetString("description"));
                        if(Papers.TryGetValue(start,out var page)) { Rename(page.title); story=page.text; }
                        Change().Strings["description"]=Afterfall.Guide(Order.All[seat],story);
                        continue;
                    }
                }
                if(type is FcsRecordType.Item or FcsRecordType.Weapon &&
                   dash>0 && int.TryParse(r.StringId.AsSpan(0,dash),out int n) && Papers.TryGetValue(n,out var paper)) {
                    Rename(paper.title);
                    Change().Strings["description"]=paper.text;
                    continue;
                }
                if(type is not (FcsRecordType.FactionCampaign or FcsRecordType.SquadTemplate or FcsRecordType.Race or FcsRecordType.Tutorial))
                    Rename(Adapt(r.Name));
                foreach(var pair in r.ToFcsRecord().Strings) {
                    var k=pair.Key;
                    if(k is not ("description" or "Description" or "display name" or "building name" or "unexplored name")
                        && !(type==FcsRecordType.Faction && k.Contains("rank"))) continue;
                    var text=Adapt(pair.Value);
                    if(text!=pair.Value) Change().Strings[k]=text;
                }
            }
        }
    }
}

