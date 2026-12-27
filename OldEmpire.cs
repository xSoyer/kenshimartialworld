using System;
using Meitou.Data.Fcs;
using Meitou.Modding;

namespace FourGates;

// The dossier is distributed among existing speakers, personal CPUs, books and
// a working map. Read each clue in isolation. No ordering, flags or unlocks.
static class OldEmpire
{
    internal static readonly (string Id,string Text)[] Lines={
        // Black Desert City. Keep the original patron conditions and last question.
        ("1534020-Dialogue.mod","I saw Tinfist and Cat-Lon teach together once. First canal we got running after the Puppet War."),
        ("1534021-Dialogue.mod","Two Hands Lift the Beam. One shoulder each under the sluice beam. They taught it to the freed workers guarding the gates."),
        ("1534022-Dialogue.mod","Now Tinfist fights for humans who put a price on his head. And Cat-Lon... vanished."),

        // The order in the exile's monologue is 62, 64, 65, 63, 66, 67.
        // Keep his opening, final denial, cry and combat trigger intact.
        ("1533864-rebirth.mod","My own Hydraulic Knights sided with the humans! Opened the gates against my orders! I had to thrall them all!"),
        ("1533865-rebirth.mod","I taught those hands to lift the beam. Now they wait for me to tell them when to move."),
        ("1533863-rebirth.mod","Have you ever had to feed a city? Have you counted the mouths outside its walls?"),
        ("1533866-rebirth.mod","Let one family through and a thousand follow. Watch what they do to one another for a handful of grain!"),

        // World's End. Finch points to his assistant. Iyo has a public answer
        // and a separate pre-existing reply conditioned on a Skeleton listener.
        ("50894-Dialogue.mod","The presses, the ink, that fellow asleep in a stack of proofs... Welcome to the Wheel Academy. Lost Scroll seekers bring us the old plans. We try to get the machines running."),
        ("50897-Dialogue.mod","See this sluice? Generations after the War of a Thousand Puppets, the Second Empire got it working again. I've spent a year on the hinge alone."),
        ("50898-Dialogue.mod","If you want the whole history, ask my assistant Iyo. He's been checking the field copies against our prints."),
        ("50929-Dialogue.mod","Heavenly Mechanism prints what the Lost Scroll parties recover. A farmer can build a pump from one sheet. A historian needs the whole roll. We rarely get one."),
        ("50948-Dialogue.mod","We publish the useful parts of the old plans. You've seen what a careless reader can do with the others."),
        ("50952-Dialogue.mod","I still examine the Lost Scroll copies before they go to press. If you find a field copy, bring it here. Our stores pay well."),
        ("50928-Dialogue.mod","Lower your voice. No one will learn the truth from Finch's edition. I took the ninth leaf out myself."),
        ("50950-Dialogue.mod","You remember what was on the back. Let's leave it at that."),
        ("50931-Dialogue.mod","Blazing Sun calls it the First Extinction. What actually killed so many people?"),
        ("50933-Dialogue.mod","The giants get the songs. Look at the infirmary rolls. Whole valleys died of fever long after the fighting stopped. Finch blames the storms that fouled the wells."),
        ("50953-Dialogue.mod","Skeletons could carry the sick without falling ill. To a Sun warden, the last one standing must have done the killing."),
        ("50935-Dialogue.mod","Finch thinks the upland families survived because the puppet roads never reached them. Every pupil who comes here swears it was their grandmother's village that saved the old arts."),
        ("50936-Dialogue.mod","I can still feel the weight of a practice staff that rotted away centuries ago. Ask me who taught me the form and I couldn't tell you. Memory wears out sooner than brass.")
    };

    // Only 1533859 is attached to Mad Cat-Lon. The other similarly named
    // record (1533843) is unused. Leave it and ordinary AI Cores alone.
    internal static readonly (string Id,string Text)[] Records={
        ("1533859-rebirth.mod",
            "Cat-Lon founded the Second Empire to rebuild what the War of a Thousand Puppets had destroyed. He hoped to repay a debt most humans had forgotten. His schools recovered lost arts and put the canals back in service. After the explosion at the Grid came famine. By then he ruled by decree.\n\nTwo plates remain inside his artificial Dantian. The first shows the sluice drill, signed by Cat-Lon and Tinfist. On the second, a single seal orders the gates held against the hungry. The duty roster has been scraped clean."),
        ("1533516-rebirth.mod",
            "The Head of Agriculture blamed himself for the famine after the Grid disaster. His broken core still adds the same column of figures.\n\nWhite Heron, relief barge. Forty sacks of millet dispatched. None received. Beneath the sum he has calculated how many bowls a sack would fill."),
        ("1533665-rebirth.mod",
            "General Jang's Hydraulic Knights once held the frontier against pirates and cannibals. By the end they killed more of their own people than raiders.\n\nThe White Heron flew the relief pennant. Jang's clerk entered her as a pirate vessel for attempting the closed sluice. The crew knew the Knights' opening form."),
        ("1533669-rebirth.mod",
            "General Hat-12 commanded the Second Empire's police. Each raid on the new worshippers brought more families into their ranks.\n\nEvidence from the White Heron. Forty grain sacks. A prayer stitched into every hem in the same hand. Forty charges of sedition."),
        ("1533517-rebirth.mod",
            "Rhinobot ran the Second Empire's prisons for children. His eagerness to help survived every order he was given.\n\nIntake from the White Heron. Nine children, eight pairs of shoes. He requisitioned a ninth pair. The request to release them to their mother is still awaiting instructions."),
        ("1533966-Dialogue.mod",
            "A threadbare account from the Second Empire.\n\n'Cat-Lon was our hero. We took back the canal together. Years later I stood on the far bank, begging him to let my daughters through. I never saw him again. A man made like that could still be sitting in his hall.'\n\nThe binding skips from the eighth leaf to the tenth. A thin strip of the ninth survives. A row of names on one side. On the other, a needle entering an artificial meridian."),
        ("1533877-rebirth.mod",
            "The Bugmaster's map points into the Ashlands. A Second Empire survey mark lies beneath the cramped pictograms. Each drawing shows the same thrust, corrected again and again over years of practice.\n\nHe meant to go there to kill someone. He has drawn every step of the approach, down to the last turn of the wrist. The space where his opponent should stand is blank.")
    };

    internal const string Marginalia="A Lost Scroll seeker's note in the margin. The Wheel Academy print leaves out the ninth leaf. My field copy has it. I can make out a list of names through the drawing of a needle.";
    internal const string Ashlands="57728-rebirth.mod";

    internal static void Edit(ModDataContext c) {
        foreach(var (id,text) in Lines)
            if(c.Data.Find(id) is {Type:FcsRecordType.DialogueLine} line && line.GetString("text0").Length>0)
                c.Edit(id).Strings["text0"]=text;
        foreach(var (id,text) in Records)
            if(c.Data.Find(id) is {Type:FcsRecordType.Item or FcsRecordType.MapItem})
                c.Edit(id).Strings["description"]=text;
        if(c.Data.Find(Ashlands) is {Type:FcsRecordType.Item} notes) {
            var original=notes.GetString("description");
            if(!original.Contains(Marginalia,StringComparison.Ordinal))
                c.Edit(Ashlands).Strings["description"]=original+"\n\n"+Marginalia;
        }
    }
}
