using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace FourGates;

sealed partial class Disciple {
    internal static bool IsHome(string key)=>HomeIndex(key)>=0;
    internal static int HomeIndex(string key)=>key=="player"?0:
        key.StartsWith("player:",StringComparison.Ordinal) &&
        int.TryParse(key.AsSpan(7),NumberStyles.None,CultureInfo.InvariantCulture,out int index) &&
        index is >0 and <=100000 && key==HomeKey(index)?index:-1;
    internal static string HomeKey(int index)=>index==0?"player":"player:"+index.ToString(CultureInfo.InvariantCulture);
}

sealed partial class Path {
    // The player roster retains dissolved clans in creation order. A co-op seat
    // shares its clan and an offline seat cannot accidentally become the owner.
    internal static int Clan(World w,CharacterId id)=>w.Characters.IsAlive(id) &&
        w.Characters.Cold(id.Slot) is {} c ? c.Faction:-1;
    static int ClanOrdinal(World w,int faction) {
        var list=w.Players.Factions;
        for(int i=0;i<list.Count;i++) if(list[i].Index==faction) return i;
        return list.Count==1?0:-1;
    }
    static string SchoolKey(World w,CharacterId id)=>Disciple.HomeKey(ClanOrdinal(w,Clan(w,id)));
    static int HomeFaction(World w,Disciple d) {
        int index=Disciple.HomeIndex(d.SectId);
        if(index==0 && !w.Players.Factions[0].Exists) return Places(w)?.PlayerFaction??-1;
        return (uint)index<w.Players.Factions.Count && !w.Players.Factions[index].Dissolved?
            w.Players.Factions[index].Index:-1;
    }
    // The native game can transfer a character into another clan. Never let a
    // former officer issue commands for the old school after the transfer.
    internal void CheckClan(World w,CharacterId id) {
        if(w.Players.Factions.Count<2 || !Player(w,id) || Trained(w,id) is not {} d) return;
        var key=SchoolKey(w,id);
        if(Disciple.IsHome(d.ApplicantSect) && d.ApplicantSect!=key) d.ClearExam();
        if(!d.HomeSchool || d.SectId==key) return;
        TransferHead(w,d);
        Resign(d); // Martial knowledge, aptitude and practice survive a departure.
        d.ReceivedRobe=false;
        Recognize(w,id);
    }
    internal Disciple? HomeHead(Disciple d)=>HeadFor(d.HomeSchool?d.SectId:d.ApplicantSect);
    Disciple? HeadFor(string school)=>students.Values.FirstOrDefault(x=>x.Standing==4 && x.HomeSchool && x.SectId==school);
    internal static Order HomeFor(string key)=>key=="player"?HomeOrder:HomeOrder with { Id=key };
    readonly SortedDictionary<string,RobeColours> palettes=new(StringComparer.Ordinal);
    RobeColours Palette(Disciple d)=>d.HomeSchool && d.SectId!="player"?palettes.GetValueOrDefault(d.SectId,RobeColours.Default):colours;
    void SetPalette(string key,RobeColours value) {
        if(key=="player") colours=value;
        else palettes[key]=value;
    }
    bool HasClanData=>palettes.Count>0 || districts.Any(x=>x.ClanOwner>0 || x.Claim>Order.All.Length || x.Pending>Order.All.Length);
    void WriteClans(BinaryWriter b) {
        foreach(var district in districts) b.Write(district.ClanOwner);
        b.Write(palettes.Count);
        foreach(var (key,v) in palettes) { b.Write(key); b.Write(v.Cloth); b.Write(v.Trim); }
    }
    void ReadClans(BinaryReader b,int version) {
        palettes.Clear();
        if(version<25) return;
        foreach(var district in districts) {
            district.ClanOwner=b.ReadInt32();
            if(district.ClanOwner is <0 or >100000) throw new InvalidDataException("Invalid district owner");
        }
        int count=b.ReadInt32();
        if(count is <0 or >100000) throw new InvalidDataException("Invalid school count");
        for(int i=0;i<count;i++) {
            var key=b.ReadString();
            var value=new RobeColours(b.ReadInt32(),b.ReadInt32());
            if(Disciple.HomeIndex(key)<=0 || !RobeColours.Valid(value.Cloth) || !RobeColours.Valid(value.Trim) ||
               !palettes.TryAdd(key,value)) throw new InvalidDataException("Invalid clan colours");
        }
    }
    void HashClans(ref StateHasher hash) {
        foreach(var (key,v) in palettes) { hash.Add(Disciple.HomeIndex(key)); hash.Add(v.Cloth); hash.Add(v.Trim); }
    }
}
