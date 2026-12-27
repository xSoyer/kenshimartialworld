using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
namespace FourGates;

sealed partial record Order(string Id,string Name,string Code,int Main,int Trim,int Art,int Trait)
{
    internal int ChapterPriority=>Code switch {"court" or "shadow" or "wheel" or "scroll"=>0,_=>2};
    internal static readonly Order[] All={
        new("defaultEmpireFactionSID","Golden Court Sect","court",0x234487,0xEABB50,0,3),
        new("1083-gamedata.base","Blazing Sun Sect","sun",0xCF791D,0x512D21,1,2),
        new("11624-Dialogue (10).mod","Iron Mountain Sect","iron",0x25374D,0xE0ECEB,4,2),
        new("1233-gamedata.base","Lost Scroll Sect","scroll",0xA9CEE1,0x586E83,3,3),
        new("14491-rebirth.mod","Shadow Hand Sect","shadow",0x201F29,0xAE1E37,2,4),
        new("49377-rebirth.mod","Drifting Reed Sect","reed",0xEEEAD6,0x78A67F,2,1),
        new("58229-Dialogue.mod","Broken Chain Sect","chain",0x9C2834,0x19191F,1,0),
        new("50358-rebirth.mod","Heavenly Mechanism Sect","wheel",0x196055,0xD3B67F,5,5),
        new("18891-rebirth.mod","Mist Valley Sect","mist",0xF2EFF0,0x782249,0,1),
        new("42022-rebirth.mod","Eclipsed Sun Sect","eclipse",0x72482D,0x94A275,5,4)
    };
    public string Dispatch=>"murim-"+Code+"-courier";
    public string Tutor=>Junior+"-tutor";
    public string Senior=>Junior+"-elder";
    public string Peer=>Junior+"-peer";
    public string Junior=>"murim-"+Code+"-junior";
    public string Registrar=>"murim-"+Code+"-registrar";
    public string Chapter=>"murim-"+Code+"-chapter";
    // Town and character IDs stay stable across language changes.
    public (string town,string officer,string city) Seat=>Code switch {
        "court"=>("1078-gamedata.base","2161-gamedata.base","Heft"),
        "sun"=>("12628-Newwworld.mod","1411-gamedata.base","Blister Hill"),
        "iron"=>("2608-gamedata.base","11623-Dialogue (10).mod","Admag"),
        "scroll"=>("49386-rebirth.mod","98560-rebirth.mod","World's End"),
        "shadow"=>("2601-gamedata.base","44861-rebirth.mod","Stoat"),
        "reed"=>("49368-rebirth.mod","49768-rebirth.mod","Drifting Reed Village"),
        "chain"=>("52160-Newwworld.mod","62176-rebirth.mod","Spring"),
        "wheel"=>("963-gamedata.base","50389-rebirth.mod","Mourn"),
        "mist"=>("18022-Newwworld.mod","42051-rebirth.mod","Mongrel"),
        "eclipse"=>("18919-Newwworld.mod","16238-Dialogue.mod","The Hub"),
        _=>throw new InvalidOperationException(Code)
    };
    public string Trousers=>$"murim-{Code}-trousers";
    public string Robe(int rank)=>$"murim-{Code}-robe-{rank}";
    public string Dye(int rank)=>$"murim-{Code}-dye-{rank}";
    public string Token=>"murim-"+Code+"-seal";
    public static Order? Find(GameDatabase db,string id) {
        foreach(var s in All) if(s.Id==id && db.Find(s.Token)?.Type==FcsRecordType.Item) return s;
        return null;
    }
    public static string[] Ranks={"","Outer","Inner","Core","Instructor","Elder","Sect Leader"};
    public int Accent(int rank)=>AccentFor(Main,Trim,rank);
    internal static int AccentFor(int Main,int Trim,int rank)=>rank switch {
        1=>((Main&0xFEFEFE)>>1)+((Trim&0xFEFEFE)>>1),3=>((Trim&0xFEFEFE)>>1)+0x766430,
        4=>0xC5CCD5,5=>0xD9B870,6=>0xF8DF99,_=>Trim};
}
