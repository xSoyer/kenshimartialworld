using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;

namespace FourGates;
static class LiberationTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var lines=db.OfType(FcsRecordType.DialogueLine).ToDictionary(x=>x.StringId);
        var books=db.OfType(FcsRecordType.Item).ToDictionary(x=>x.StringId);
        foreach(var (id,line) in Liberation.Lines)
            check(lines.TryGetValue(id,out var row) && row.GetString("text0")==line,"native liberation dialogue "+id);
        foreach(var (id,text) in Liberation.Papers)
            check(books.TryGetValue(id,out var book) && book.GetString("description")==text,"native political book "+id);
        string Read(string id)=>lines[id].GetString("text0");
        check(Read("1534028-rebirth.mod").Contains("Gatwood") && Read("1534029-rebirth.mod").Contains("canal gate"),
            "Gatwood vow and two-person drill");
        check(Read("56294-Dialogue.mod").Contains("/MAN/") && Read("59135-Dialogue.mod").Contains("/YOURNAME/") &&
            Read("64989-Dialogue.mod").Contains("/BROTHER/") && Read("62413-Dialogue.mod").Contains("/BROTHER/"),
            "native address substitutions");
        check(Read("60536-Dialogue.mod").Contains("1500 Cats") && Read("1533910-Dialogue.mod").Contains("South Stone Camp"),
            "tax and supply details remain actionable");
    }
}
