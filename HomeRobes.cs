using System;
using System.Globalization;
using System.Linq;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;

namespace FourGates;

readonly record struct RobeColours(int Cloth,int Trim)
{
    internal static readonly RobeColours Default=new(0x215951,0xE1B968);
    internal const string Trousers="murim-home-trousers";
    internal const string Record="murim-home-robe";
    internal static bool Valid(int n)=>(uint)n<=0xffffff;
    internal static bool Parse(string input,out int rgb) {
        rgb=0;
        var s=input.AsSpan();
        if(s.Length==7 && s[0]=='#') s=s[1..];
        return s.Length==6 && int.TryParse(s,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out rgb);
    }
    internal static int Grade(Disciple d)=>d.Standing==4?6:d.NpcOffice==7?5:d.NpcOffice>0?d.NpcOffice:d.Instructor?4:d.Standing;
    internal int Accent(int rank)=>Order.AccentFor(Cloth,Trim,rank);
    internal string Dye(Disciple d)=>ItemColours.CustomId(Cloth,Accent(Grade(d)));
    internal static void Register(ModDataContext context) {
        var robe=context.Data.Find("51707-Dialogue.mod")!.ToFcsRecord();
        robe.StringId=Record;
        robe.Name="School Robes";
        robe.Strings["description"]="The cloth bears your school's colours. The trim marks the wearer's rank.";
        robe.Bools["dont colorise"]=false;
        robe.References.Remove("color");
        robe.Ints["value"]=1;
        context.Apply(robe);
        var pair=context.Data.Find("51746-Dialogue.mod")!.ToFcsRecord();
        pair.StringId=Trousers;
        pair.Name="School Trousers";
        pair.Strings["description"]="Training trousers dyed in the school colours.";
        pair.Bools["dont colorise"]=false;
        pair.References.Remove("color");
        pair.Ints["value"]=1;
        context.Apply(pair);
    }
}

sealed partial class Disciple { public bool ReceivedRobe; }

sealed partial class Path
{
    RobeColours colours=RobeColours.Default;
    // Only change the dye on existing school equipment. Never change a personal armour choice on load.
    void Redye(World w,CharacterId id,Disciple d) {
        if(!d.HomeSchool || !SchoolBody(w,id) || Places(w) is not {} data ||
           w.Characters.Cold(id.Slot) is not {Inventory:{} bag} c) return;
        string dye=Palette(d).Dye(d);
        bool worn=false;
        foreach(var item in bag.All()) {
            if(item.Record==RobeColours.Trousers)d.Issued|=Disciple.PantsIssued;
            else if(item.Record==RobeColours.Record)d.ReceivedRobe=true;
            else continue;
            if(item.ColourId==dye) continue;
            item.ColourId=dye;
            worn|=item.Section is "armour" or "legs";
        }
        if(worn) CharacterRefresh.Refresh(data,c,CharacterRefreshKind.Look);
    }
    string DressMember(World w,CharacterId id,Disciple d,bool manual=false) {
        if(!d.HomeSchool || !SchoolBody(w,id) || Places(w) is not {} data ||
           w.Characters.Cold(id.Slot) is not {Inventory:{} bag,Animal:null} c || c.Fighter?.IsAnimal==true)
            return "School robes unavailable.";
        Redye(w,id,d);
        var result=Wear("armour",RobeColours.Record,d.ReceivedRobe,"robe");
        if(result!="")return result;
        result=Wear("legs",RobeColours.Trousers,(d.Issued&Disciple.PantsIssued)!=0,"trousers");
        return result==""?"School robes and trousers equipped.":result;

        string Wear(string slot,string record,bool issued,string label){
            var old=bag.Items.FirstOrDefault(x=>x.Section==slot);
            if(old?.Record==record) return "";
            if(slot=="legs" && old!=null && !manual && !issued){
                var pair=data.Items.Create(record,1,15);
                if(pair==null || !bag.Add(pair)) return "Make space and choose Wear robes for trousers.";
                pair.ColourId=Palette(d).Dye(d);
                d.Issued|=Disciple.PantsIssued;
                return "School trousers packed.";
            }
            if(!Quiet(w,id) || c.IsImprisoned || c.SlaveState==1) return "Use Wear robes when free and at rest.";
            if(old is {LockedOn:true} or {IsLocked:true} or {Contents:not null}) return "Remove locked equipment first.";
            var source=bag;
            var piece=source.Items.FirstOrDefault(x=>x.Record==record);
            if(piece==null && bag.Backpack?.Contents is {} pack) {
                piece=pack.Items.FirstOrDefault(x=>x.Record==record);
                if(piece!=null) source=pack;
            }
            bool replacement=piece==null && issued && d.Standing!=4;
            if(replacement && (!manual || d.Deeds<5)) return "Recover your "+label+" or spend 5 merit to replace it.";
            piece??=data.Items.Create(record,1,15);
            if(piece==null || piece.IsLocked || piece.LockedOn) return "Uniform unavailable.";
            int index=source.Items.IndexOf(piece);
            int x=piece.X,y=piece.Y;
            string section=piece.Section;
            bool rotated=piece.Rotated;
            if(index>=0) source.Items.RemoveAt(index);
            int oldIndex=old==null?-1:bag.Items.IndexOf(old);
            if(oldIndex>=0) bag.Items.RemoveAt(oldIndex);
            bool equipped=InventoryCommands.TryEquip(bag,piece,c);
            if(!equipped || (old!=null && !bag.Add(old))) {
                if(equipped) bag.Items.Remove(piece);
                if(old!=null) bag.Items.Insert(oldIndex,old);
                if(index>=0) {
                    piece.Section=section; piece.X=x; piece.Y=y; piece.Rotated=rotated;
                    source.Items.Insert(index,piece);
                }
                return equipped?"Make space for the old clothing, then select Wear robes.":"Cannot wear "+label+".";
            }
            if(replacement) d.SpendMerit(5);
            if(slot=="legs") d.Issued|=Disciple.PantsIssued; else d.ReceivedRobe=true;
            piece.ColourId=Palette(d).Dye(d);
            CharacterRefresh.Refresh(data,c,CharacterRefreshKind.Equipment);
            return "";
        }
    }
    string ChooseColours(World w,Disciple d,Intent cmd) {
        if(cmd.Page==1) {
            if(!ItemColours.TryParseCustom(d.SectId=="player"?w.Player.FactionColour:w.Players.Of(HomeFaction(w,d))?.FactionColour,out int main,out int trim))
                return "Choose both faction colours and press Apply before dyeing robes.";
            cmd=cmd with {Cloth=main,Trim=trim};
        }
        if(!RobeColours.Valid(cmd.Cloth) || !RobeColours.Valid(cmd.Trim)) return "Enter two six-digit hex colours.";
        if(!d.HomeSchool || d.Standing!=4) return "Only the sect leader can change the colours.";
        SetPalette(d.SectId,new(cmd.Cloth,cmd.Trim));
        int waiting=0;
        foreach(var (key,member) in students) {
            if(!member.HomeSchool || member.SectId!=d.SectId) continue;
            var id=w.LastingIds.Find(new LastingId(key));
            if(!SchoolBody(w,id)) continue;
            if(!member.ReceivedRobe) {
                DressMember(w,id,member);
                if(!member.ReceivedRobe) waiting++;
            } else Redye(w,id,member);
        }
        return waiting==0?"Sect colours updated.":$"Colours saved. {waiting} need Wear robes when ready.";
    }
}
