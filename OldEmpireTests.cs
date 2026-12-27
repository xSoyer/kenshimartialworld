using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;

namespace FourGates;
static class OldEmpireTests
{
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        bool Link(string from,string list,string to)=>db.Find(from)?.GetReferences(list).Any(l=>l.TargetStringId==to)==true;
        foreach(var (id,text) in OldEmpire.Lines)
            check(db.Find(id)?.GetString("text0")==text,"Second Empire speech "+id);
        foreach(var (id,text) in OldEmpire.Records)
            check(db.Find(id)?.GetString("description")==text,"Second Empire evidence "+id);
        foreach(var (owner,cpu) in new[]{(1533509,1533516),(1533511,1533517),(1533664,1533665),(1533668,1533669),(1533858,1533859)}) {
            var id=cpu+"-rebirth.mod";
            check(Link(owner+"-rebirth.mod","death items",id),"original CPU still carried by "+owner);
            check(db.Find(id)!.GetString("description").Contains(cpu==1533859?"Tinfist":"White Heron"),"canal evidence on carried CPU "+cpu);
        }
        check(Link("1533858-rebirth.mod","dialogue package","1533860-rebirth.mod") &&
            Link("1533860-rebirth.mod","dialogs","1533861-rebirth.mod") &&
            Link("1533861-rebirth.mod","lines","1533862-rebirth.mod") &&
            Link("1533862-rebirth.mod","lines","1533864-rebirth.mod") &&
            Link("1533867-rebirth.mod","lines","1533868-rebirth.mod"),"Cat-Lon native speech to battle cry");
        check(Link("1534019-Dialogue.mod","lines","1534020-Dialogue.mod") &&
            Link("1534022-Dialogue.mod","lines","1534023-Dialogue.mod"),"Black Desert memory keeps closing question");
        check(Link("50919-Dialogue.mod","dialogue","50889-Dialogue.mod") &&
            Link("50897-Dialogue.mod","lines","50898-Dialogue.mod"),"Finch directs visitors to Iyo");
        check(Link("50954-Dialogue.mod","dialogue","50920-Dialogue.mod") &&
            Link("50923-Dialogue.mod","lines","50926-Dialogue.mod") &&
            Link("50923-Dialogue.mod","lines","50928-Dialogue.mod") &&
            Link("50928-Dialogue.mod","target race","17946-stick_people.mod") &&
            Link("50928-Dialogue.mod","conditions","50937-Dialogue.mod"),"Iyo retains public and private Skeleton alternatives");
        check(Link("51332-rebirth.mod","special map items","1533877-rebirth.mod") &&
            Link("1533877-rebirth.mod","towns","1532824-rebirth.mod"),"Bugmaster still holds map to Cat-Lon's Exile");
        check(Link("51316-Dialogue.mod","items","1533966-Dialogue.mod") &&
            Link("95869-rebirth.mod","items",OldEmpire.Ashlands),"two independent archival sources");
        var margins=db.Find(OldEmpire.Ashlands)!.GetString("description");
        check(margins.Contains("Trepp") && margins.Contains("Zed") && margins.Split(OldEmpire.Marginalia).Length==2,
            "Ashlands note preserves original travel advice and one field copy");
    }
}
