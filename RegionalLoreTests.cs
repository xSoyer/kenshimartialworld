using System;
using Meitou.Data.Fcs;
using System.Linq;
using Meitou.Data;

namespace FourGates;

static class RegionalLoreTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var lines=RegionalLore.Lines;
        check(lines.Select(x=>x.Id).Distinct().Count()==lines.Length,"distinct regional conversations");
        foreach(var (id,text) in lines)
            check(db.Find(id)?.GetString("text0")==text,"regional testimony "+id);
        string Line(string id)=>db.Find(id)!.GetString("text0");
        check(Line("98457-__March 18.mod").Contains("3000 Cats per day") &&
            Line("48636-Dialogue.mod").Contains("6000 Cats"),"regional hiring quotes preserve prices");
        check(Line("58934-Dialogue.mod").Contains("profits") && Line("58935-Dialogue.mod").Contains("week") &&
            Line("58944-Dialogue.mod").Contains("4000 Cats"),"Shark task keeps delivery, deadline and reward demand");
        check(db.Find("6279-Dialogue.mod")!.GetString("text1").Length>0,
            "other native bounty advice still available");
        var textBody=db.Find(RegionalLore.Plains)!.GetString("description");
        check(textBody.Contains("Finch") && textBody.Length>RegionalLore.Marginalia.Length+100 &&
            textBody.Split(RegionalLore.Marginalia).Length==2,"northern field notes retain original article and a single objection");
    }
}
