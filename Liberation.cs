using Meitou.Modding;

namespace FourGates;

// Keep the original speakers, branching, access and world-state checks.
// Some numbered records occur in multiple stock files. Always use full IDs.
static class Liberation {
    internal static readonly (string id,string line)[] Lines={
        // Spring. The matching exercise appears in a Second Empire record.
        ("1534025-rebirth.mod","Tinfist. I lead the Broken Chain Sect."),
        ("1534026-rebirth.mod","We get people out of chains. Anyone tries to put them back in, we get in the way."),
        ("1534027-rebirth.mod","Why fight empty-handed? And why start with your wrists together?"),
        ("1534028-rebirth.mod","Gatwood the Soft taught me. Founded the modern art, never lost a fight, never killed a soul. I kept his vow for a hundred and fifty years. Then I slipped. Still try, though."),
        ("1534029-rebirth.mod","Two Hands Lift the Beam. An old friend and I taught it at a canal gate. One shoulder each under the beam. Works on a prison bar too. Try it with your wrists tied. That's why a slave learns it first."),
        ("1533908-Dialogue.mod","The Golden Court signs the warrants. The Silk Road Merchant Alliance advances the Cats. Black Ledger brings the chains. Whose neck do you grab first? I say we go after their money."),
        ("1533910-Dialogue.mod","They drove out the farmers. Now the capital eats from the slave farm in Heng and draws its coin from South Stone Camp. Start with the masters there. See Longen buy his way out of that."),
        ("1533915-Dialogue.mod","The slaves are hungry too. A woman died loading grain for the capital last week. How many harvests should her children wait?"),
        // The same loss is booked twice, in different columns.
        ("56294-Dialogue.mod","Tinfist. His disciples opened our pens. I lost a caravan of grain and paid twice over for guards. Tell me, country/MAN/, what becomes of those runaway slaves?"),
        ("56303-Dialogue.mod","Give a hungry man a fighting lesson and turn him out into the sand. Come morning he's got his hands round a carter's throat. Ask the carter's widow what she thinks of freedom."),
        ("56304-Dialogue.mod","And Tinfist calls that justice. I'd have kept the man fed and under lock and key."),
        ("1534300-Dialogue.mod","Leave Simion be, sir. With the small farmers up in the hills, our slave farms set the price of grain. The loss on the caravans? Already made it back, sir."),
        ("60536-Dialogue.mod","Yes, 1500 Cats extra. Tinfist hits a stone camp, the Houses demand more guards. Who did you think was going to pay for them?"),
        ("18906-gamedata.base","Slaves, of course. Black Ledger handles the contracts. You want a name crossed off, you'll have to pay for it."),
        ("59135-Dialogue.mod","With Tinfist gone, the grain will flow again! No more hunger. I'll put my seal on it. And you, /YOURNAME/, shall have the protection of the Golden Court."),
        ("59562-Dialogue.mod","Tengu's gone. The Court's weak. But I saw a warrant for a family of six this morning. All they had to change was the name beneath the seal."),
        ("59563-Dialogue.mod","Longen's gone. He lent the masters the Cats to buy workers against next year's grain. Let's see who'll take that bet now."),
        // Simion can still refuse an alliance. Keep his responsibility for the raids.
        ("64838-Dialogue.mod","Slave farms sell below the cost of seed. Miss a tax payment, lose your land. Sleep rough and the Chain Hounds take you. No wonder the farmers took to the road."),
        ("64981-Dialogue.mod","Aye, Broken Chain. Now ye want us? Me girl died hungry while I waited for help. What took ye so long?"),
        ("64987-Dialogue.mod","I've killed traders and robbed travellers to keep these people fed. Ye think I'm proud of it? Where was Tinfist when we ate the seed grain?"),
        ("64991-Dialogue.mod","Sorry? I murdered a trader for a sack of millet. His widow's here now. She eats with us. Where was Tinfist when that was the choice?"),
        ("64989-Dialogue.mod","Lost me temper, /BROTHER/. We need hands to hold the fields once we take 'em back."),
        ("64990-Dialogue.mod","Aye. We'll join Broken Chain. But the folk who sow the fields keep the seed this time."),
        ("1533180-__world reactions NE.mod","Aye. We're farmers. Their fighters could reach Tengu. Instead they hit slave caravans. One lad they freed was the tally clerk who took our last sack of grain. Me baby girl died that winter."),
        // Luquin only asks about the Emperor after his escape. Leave the answer open.
        ("62413-Dialogue.mod","Good work, /BROTHER/. Call me Lu. Keep your voice down."),
        ("62427-Dialogue.mod","Fifteen years in the Vault. They had me writing praise for the man whose Court sold my family. Beautiful handwriting now."),
        ("62428-Dialogue.mod","Tell me, is Tengu still sitting at the head of the Golden Court?"),
        ("62431-Dialogue.mod","I owe him a visit. I remember every name on that warrant, right down to the man who ground the ink.")
    };

    internal static readonly (string id,string account)[] Papers={
        ("53653-Dialogue.mod","Lady Tanaka recalls the Red Rebellion\n\nThe drought came south in the Year of the Harvest. We trusted the Silk Road caravans to bring grain. Riders stopped them on the road. When help finally came, each House took its share and barred its gates.\n\nOur sword instructor asked to let his pupils in. Father refused. By dusk I could hear them counting the strokes of his own gate-breaking form. I knew every voice."),
        ("53656-Dialogue.mod","Lord Inaba of the Inner Circle\n\nA disciple in cheap cotton comes to my door to condemn the slave farms. I ask where he bought his robe. Once he has paid a free man's price for cloth, I shall hear him out. Until then, may the Court protect our fields.\n\nA Black Ledger account is folded inside the cover. One household, three workers. Charges for grain, two lengths of chain and the wages of the men who guard them. Balance carried to the next harvest."),
        ("65002-Dialogue.mod","From a farmer's torn diary\n\nEviction day. The slave farm sells grain for less than I pay for seed. The missus gave the last handful to our little girl. By morning the house belongs to the Court.\n\nSeveral pages are gone.\n\nFound a caravan picked clean by skimmers. Enough flour to last the season. If only I'd found it sooner.\n\nThe children here call me Uncle. I showed 'em how to turn a hoe in the hand and catch a sword at the guard. Tomorrow we try it on the road."),
        ("53673-Dialogue.mod","At fourteen, Luquin watched a clerk press six seals onto a warrant. His family had lost their home outside Catun. The Chain Hounds took them to the mines.\n\nHis father lasted a year. The night his mother opened the cage, she caught a guard's sword in her body and held him long enough for the boy to run.\n\nA copyist has traced the six seals along the bottom of the page."),
        ("53674-Dialogue.mod","For seven years the boy studied under assassins in the wastes. At twenty-two he came back to Catun.\n\nLord Kurusaga of the Inner Circle was found pinned by his own sword. A scrap of a slave warrant hung from the blade. One of six seals had been cut away.\n\nThat winter, five noble houses hired new sword masters."),
        ("53652-Dialogue.mod","His Majesty sees the smallest detail. A single stroke of his brush can give an entire family a roof, work and a lifetime under guard.\n\nLuquin was made to write this tribute in Tengu's Vault. A censor has carefully scraped away the last two words."),
        ("53677-Dialogue.mod","To my apprentice,\n\nThe bread turned and the jerky went with it. I borrowed against the shop. This morning the lender brought two Chain Hounds to measure me for irons. I got out through the yard.\n\nSell my sword before the Court takes it. Buy seed. Keep the receipt in your shoe. They ask for proof of work on the road now.")
    };

    internal static void Edit(ModDataContext c) {
        foreach(var (id,line) in Lines)
            if(c.Data.Find(id)?.GetString("text0") is {Length:>0}) c.Edit(id).Strings["text0"]=line;
        foreach(var (id,account) in Papers)
            if(c.Data.Find(id)?.GetString("description") is {Length:>0}) c.Edit(id).Strings["description"]=account;
    }
}
