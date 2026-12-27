using System;
using Meitou.Data.Fcs;
using Meitou.Modding;

namespace FourGates;

// Short remarks inside native conversations. Keep the original speakers, responses,
// chance variants, prices, checks and world-state gates. No incident needs a flag.
static class RegionalLore {
    internal static readonly (string Id,string Text)[] Lines={
        // The same exposed side, seen by a salesman, an exile and a soldier.
        ("47101-Dialogue.mod","North of Vain, in the Deathyard! Ancient treasures! Our caravan guards march in pairs. Each covers the other's left. Who covers yours, no-hive? You need a lantern..."),
        ("20020-Dialogue.mod","I miss the crowds. In the Hive we slept together, ate together, even breathed together. I still leave my left side open for the next worker to guard. Had to learn a little turn to cover it myself. Anyway, I'm looking for work."),
        ("56583-Dialogue.mod","They got him from the southern hives. Saw their spear drill once. One soldier broke ranks to finish a wounded man. His own file dragged him back for leaving a shoulder bare..."),

        // Mongrel's rumours stay rumours. The second account is advice from a local.
        ("47023-Dialogue.mod","Nobody knows. Folk say every lost drone ends up in a Deathyard. A Hiver at the gate asked how long he'd got. Been standing watch there eleven years."),
        ("47025-Dialogue.mod","Welcome to Mongrel. First lesson in Mist Valley. If they tie someone to a pole, one of you cuts the ropes and one guards the cutter. Last time we sent two swordsmen, both went for the ropes."),

        // A fisher, a survivor and a hireling. Keep the rescue fee in the offer.
        ("50632-Dialogue.mod","That scholar thinks the cannibals came out of the old workshops. Pa said the workshops had bars on the windows to keep 'em OUT. I'm fishing here either way."),
        ("50777-Dialogue.mod","Defence Captain Mani, second in command of Drifting Reed. I hunted cannibals after I escaped their cages ten years ago. My first pupils learned how to break a grip before they ever drew steel. My comrades never got the chance."),
        ("98457-__March 18.mod","If they're still alive, I can help. First lesson comes free. Get your wrist loose before you reach for your blade. The rest costs 3000 Cats per day."),

        // Keep Shark's smuggling market, gang hierarchy and the player's actual job.
        ("48731-Dialogue.mod","The Hounds run Shark. Best hemp in the swamp. One boat brings bandages to the schools and hashish to the smugglers. Same buyer's seal on both bundles. Grim keeps the receipts. That's how smart she is."),
        ("58934-Dialogue.mod","Alright, pup. These packages go to the Golden Court. Mind the wax. I want the buyers to know who sent 'em. Sell the lot, keep out of jail and bring me back my profits."),

        ("59408-Dialogue.mod","Sleep? First you hold the front while an Ironclad drills behind you. Earn his coat and the next whelp takes your place. THEN you eat and sleep."),
        ("59552-Dialogue.mod","Welcome to Broken Chain. A lad from the Ark brought us his shackles. Said Valamon called 'em his first lesson. We showed him how to open the lock."),
        ("63612-Dialogue.mod","Strong, smart and loyal. Sidestep when your crab raises a claw. You guard its soft side, it guards your knees. Takes a while to work out who's training who."),

        // Two mutually incompatible claims. Neither speaker has witnessed the awakening.
        ("63147-Dialogue.mod","Great Stobe died in the human war so we could purge the land. The first puppet became a person when it silenced the human voice inside it. Put on the mask. Practise until you can't hear yours."),
        ("62963-Dialogue.mod","Of course I can cure you! What made the first puppet a person? The touch of a warm hand. All that Qi, and it still needed something to feel with. A little surgery and I'll give you skin!"),

        // Three sides of a theft. The only actual offers are the normal ones.
        ("51849-Dialogue.mod","Allies. Shadow Hand has hideouts in the big towns. A thief walked in with a stolen slave contract and a bounty on her head. We hid her. Didn't even ask what she'd sold it for."),
        ("51722-rebirth.mod","Allies. Our towers shelter Shadow Hand. A thief brought us a stolen slave contract with her own name on it. We hid her upstairs while the hunters searched the bar."),
        ("48636-Dialogue.mod","Sorry. Last time I crossed the swamp I guarded a caravan. Every chest arrived, every lock intact. A slave contract went missing from the captain's sleeve. Still owe him for that. Need a mercenary? 6000 Cats."),
        ("6279-Dialogue.mod","Try the police station for bounties. Heard a hunter spent a month chasing a thief over one slave contract. Paid twice the bounty in bar tabs.")
    };
    internal const string Marginalia="A fisher has pencilled a question beside Finch's sketch. If the raiders came from these halls, why do the oldest walls have arrow slits facing the plains?";
    internal const string Plains="51300-Dialogue.mod";
    internal static void Edit(ModDataContext c) {
        foreach(var (id,text) in Lines) {
            // Only these token-free takes are recast. Do not replace a modded
            // variant that supplies a pronoun, name, gesture or other macro.
            var current=c.Data.Find(id)?.GetString("text0");
            if(!string.IsNullOrWhiteSpace(current) && !current.Contains('/'))
                c.Edit(id).Strings["text0"]=text;
        }
        string? article=c.Data.Find(Plains)?.GetString("description");
        if(!string.IsNullOrWhiteSpace(article) && !article.EndsWith(Marginalia,StringComparison.Ordinal))
            c.Edit(Plains).Strings["description"]=article+"\n\n"+Marginalia;
    }
}
