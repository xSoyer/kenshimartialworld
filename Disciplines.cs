using System;
using System.Linq;
namespace FourGates;

// Stable book keys. A rank unlocks a cumulative copy, never free knowledge.
sealed record Discipline(string Key,string Sect,int Standing,string Style,int Grade,Design Art,string Pool="");
static class Disciplines {
    static readonly string[] Grades={"Unranked","Third-rate","Second-rate","First-rate","Peak","Supreme","Divine"};
    internal static string Label(int grade)=>Grades[grade];
    internal static readonly Discipline[] All={
        new("seal","court",2,"Saber",2,new("Bronze Seal",8,1,4)),
        new("pulse","court",3,"Medical",4,new("Court Pulse",14,3,3)),
        new("cinder","sun",2,"Fist",2,new("Cinder Boxing",5,1,4)),
        new("anvil","sun",3,"Heavy",4,new("Red Quarry",10,3,4)),
        new("scree","iron",2,"Leg",1,new("Scree Sweep",5,0,2)),
        new("quarry","iron",3,"Heavy",4,new("Split Ridge",11,3,5)),
        new("brush","scroll",2,"Staff",2,new("Brush Handle",12,1,3)),
        new("ink","scroll",3,"Finger",4,new("One Stroke",5,3,3)),
        new("sleeve","shadow",2,"Hidden Weapons",3,new("Sleeve Dart",3,2,0)),
        new("venom","shadow",3,"Poison",5,new("Black Thorn",7,4,2)),
        new("skiff","reed",2,"Lightness",1,new("Skiff Step",6,0,2)),
        new("pole","reed",3,"Spear",4,new("Part the Current",9,3,3)),
        new("chainlock","chain",2,"Grappling",2,new("Wrist Lock",5,1,1)),
        new("heel","chain",3,"Leg",4,new("Gatepost Heel",5,3,4)),
        new("peg","wheel",2,"Staff",1,new("Iron Peg",12,0,4)),
        new("spring","wheel",3,"Hidden Weapons",4,new("Spring Needle",3,3,3)),
        new("ridge","mist",2,"Sword",2,new("Clouded Edge",7,1,3)),
        new("vale","mist",3,"Medical",5,new("Valley Sutures",14,4,2)),
        new("gall","eclipse",2,"Poison",2,new("Bitter Gall",8,1,0)),
        new("moon","eclipse",3,"Saber",4,new("Waning Moon",8,3,5)),
        new("splint","",0,"Medical",3,new("Field Splint",14,2,4),"49934"),
        new("worm","",0,"Poison",4,new("Sand Adder",3,3,0),"48675"),
        new("rope","",0,"Grappling",5,new("Rope Bridge",5,4,3),"62771"),
        new("coin","",0,"Hidden Weapons",4,new("Skipping Coin",3,3,2),"49934"),
        new("joint","",0,"Finger",6,new("Still the Pulse",5,4,4),"48675"),
        new("crane","",0,"Leg",5,new("Marsh Crane",5,4,2),"62771"),
        new("dust","",0,"Lightness",0,new("Dust Road",6,0,2),"49934"),
        new("reedstaff","",0,"Staff",2,new("Drover's Crook",12,1,2),"62771")
    };
    static readonly System.Collections.Generic.Dictionary<Design,Discipline> Index=All.ToDictionary(a=>a.Art);
    internal static Discipline? Find(Design? art)=>art!=null && Index.TryGetValue(art,out var value)?value:null;
    internal static int Grade(Design art)=>Find(art)?.Grade??art.Power+1;
    internal static readonly Discipline[] Empty={};
    static readonly System.Collections.Generic.Dictionary<string,Discipline[]> BySchool=Order.All.ToDictionary(
        s=>s.Id,s=>All.Where(a=>a.Sect==s.Code).ToArray());
    internal static Discipline[] Curriculum(Disciple d)=>d.Standing>=2 && !d.HomeSchool &&
        BySchool.TryGetValue(d.SectId,out var rows)?rows:Empty;
}
