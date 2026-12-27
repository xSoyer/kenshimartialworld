using System.Collections.Generic;
using System.Linq;
using System;
using System.IO;
using Meitou.Simulation;
using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;

namespace FourGates;

sealed partial record Order
{
    // The old Art index only selects a supplemental library manual.
    public Design Signature=>Code switch {
        "court"=>new("Jade Edict",8,4,3),
        "sun"=>new("Noonday Cleaver",10,4,5),
        "iron"=>new("Mountain Anvil",11,4,4),
        "scroll"=>new("Scholar's Measure",12,4,3),
        "shadow"=>new("Veiled Needle",7,4,0),
        "reed"=>new("Reed in Rain",9,4,2),
        "chain"=>new("Chainbreaker Palm",5,4,1),
        "wheel"=>new("Turning Axle",12,4,4),
        "mist"=>new("Mist Crossing",7,4,2),
        "eclipse"=>new("Dusk Crescent",8,4,0),
        _=>throw new InvalidOperationException(Code)
    };
}

// Immutable, per-school definition. No modification of the shared NPC catalogue.
sealed record Design(string Name,int Focus,int Power,int Form)
{
    public const int Slot=6;
    public static readonly Design Default=new("Rising Crane",0,1,0);
    internal static readonly string[] Labels={"Melee attack","Melee defence","Strength","Dexterity","Toughness","Martial arts","Dodge","Katanas","Sabres","Polearms","Hackers","Heavy weapons","Blunt","Attack speed","Block speed"};
    static readonly S[] Targets={S.MeleeAttack,S.MeleeDefence,S.Strength,S.Dexterity,S.Toughness,S.MartialArts,S.Dodge,S.Katanas,S.Sabres,S.Polearms,S.Hackers,S.HeavyWeapons,S.Blunt};
    public bool Valid=>Name is {Length:>0 and <=24} && !string.IsNullOrWhiteSpace(Name) &&
        !Array.Exists(Name.ToCharArray(),c=>char.IsControl(c)||char.IsSurrogate(c)||c=='#') &&
        (uint)Focus<Labels.Length && (uint)Power<5 && (uint)Form<Art.All.Length;
    // The same percentage buys very different leverage in native melee combat.
    // Keep the saved training tier and drills independent of the balance table.
    public int EffectiveForm=>Focus switch {
        5 when Form is 0 or 5 => 1,
        >=10 and <=12 when Form==0 => 3,
        >=7 and <=12 when Form==1 => 3,
        _ => Form
    };
    public string Core(int level) {
        var (a,b,t)=Build().Foundation(level);
        return Focus==5 ? $"Dodge +{b}%   Toughness +{t}%" : $"Attack +{a}%   Defence +{b}%   Toughness +{t}%";
    }
    public S Target=>Focus<Targets.Length?Targets[Focus]:S.MeleeAttack;
    public int Cap=>Focus switch {
        5 => 8+Power*4,
        0 => 6+Power,
        1 => 6+Power*3,
        4 => 6+Power*3,
        13 => 8+Power*6,
        7 or 8 or 9 => 14+Power*8,
        10 or 11 or 12 => 18+Power*8,
        _ => (Power+1)*10
    };
    public int Goal(int level)=>(new[]{0,12,55,140,300}[level]*(Power+1)+1)/2;
    public Art Build()=>new(Name,Target,Labels[Focus],
        Focus<Targets.Length?Cap:0,S.Strength,"",0,Focus==13?Cap:0,Focus==14?Cap:0,Art.Book,0,Power+1){SchoolGrade=Disciplines.Grade(this),Support=Disciplines.Find(this)?.Style is "Medical" or "Poison"};
    public int Percent(int level) {
        var a=Build();
        return Focus==13?a.AttackSpeed(level):Focus==14?a.BlockSpeed(level):a.Primary(level);
    }
    public void Write(BinaryWriter b) { b.Write(Name); b.Write(Focus); b.Write(Power); b.Write(Form); }
    public static Design Read(BinaryReader b) {
        var spec=new Design(b.ReadString(),b.ReadInt32(),b.ReadInt32(),b.ReadInt32());
        if(!spec.Valid) throw new InvalidDataException("Invalid school art");
        return spec;
    }
}

sealed partial class Disciple
{
    public Design? Signature;
    public int Drills;
    public int Pages=4;
    public bool PersonalTask;
    public bool Personal;
    public void BeginLineage(Design spec) {
        Lineage=spec;
        PersonalTask=Personal=false;
    }
    internal bool WrongWeapon;
    public int Form=>DantianDamage==3?-1:Equipped==Design.Slot?(WrongWeapon?-1:Signature!.EffectiveForm):Equipped;
    public Art ActiveArt=>Equipped==Design.Slot?Signature!.Build():Art.All[Equipped];
    public void PracticeEquipped(int points,bool drill=false) {
        foreach(var art in Loadout()) PracticeOne(art,points,drill);
    }
    public void LearnSignature(Design spec) {
        if(Signature==spec) return;
        LearnPage(spec,4);
        Select(spec);
        if(Equipped==Design.Slot) { Equipped=-1; MirrorUntil=0; }
    }
    public void HashDesign(ref StateHasher h) {
        HashLibrary(ref h); h.Add(Personal); h.Add(Pages); h.Add(PersonalTask); h.Add(Drills); h.Add(Signature!=null);
        if(Signature is not {} a) return;
        h.Add(a.Focus); h.Add(a.Power); h.Add(a.Form);
        h.Add(a.Name.Length); foreach(char c in a.Name) h.Add((int)c);
    }
}
sealed partial class Path
{
    string SchoolArt(World w,CharacterId id,Disciple d,Intent cmd) {
        if(cmd.Action==Move.EquipSignature) {
            if(cmd.Design is {} chosen) {
                if(d.Progress(chosen).pages==0) return "Study this art first.";

            }
            if((cmd.Design??d.Signature) is not {} specToEquip) return "No school art learned.";
            if(!d.ToggleArt(Design.Slot,specToEquip)) return "Realm limit reached. Remove an equipped art first.";
            d.MirrorUntil=0;
            Art.Apply(w,id,d);
            return Art.Equipped(d);
        }
        if(!d.HomeSchool || d.Standing!=4) return "Select your school leader.";
        if(cmd.Design is not {Valid:true} spec) return "Choose a valid name, focus, benefit and form.";
        if(Disciplines.Find(spec)!=null || Afterfall.Tales.Any(t=>t.Lost==spec) || Order.All.Any(o=>o.Signature==spec))
            return "Choose a distinct school design. That discipline already exists.";
        if(spec==d.Lineage) return "This is already the school art.";
        foreach(var (key,student) in students) {
            if(!student.HomeSchool || student.SectId!=d.SectId) continue;
            student.Lineage=spec;
            if(student==d && d.CanLearn(spec)) d.LearnPage(spec,4);
            var who=w.LastingIds.Find(new LastingId(key));
            if(Player(w,who)) {
                IssuePages(w,w.Characters.Cold(who.Slot)?.Inventory,student);
                Art.Apply(w,who,student);
            }
        }
        return spec.Name+" issued. Open ARTS to equip it.";
    }
}

// The first equipped art retains the legacy save fields. Others refer to the
// same knowledge records so studying a higher page never creates a second copy.
readonly record struct EquippedArt(Art Art,int Form,int Level,int Pages,Design? Design);
sealed partial class Disciple {
    readonly List<(int index,Design? spec)> others=new();
    (int index,Design? spec) First => (Equipped,Equipped==Design.Slot?Signature:null);
    internal int Worn=>Equipped<0?0:1+others.Count;
    internal bool HasArt(int index,Design? spec=null)=>First==(index,spec) || others.Contains((index,spec));
    void Prioritize(int index,Design? spec){
        if(spec!=null) Select(spec);
        Equipped=index;
        MirrorUntil=0;
    }
    internal bool ToggleArt(int index,Design? spec=null){
        if(index==Design.Slot ? spec==null || Progress(spec).pages==0 :
            spec!=null || (uint)index>=Art.All.Length || (Learned&(1<<index))==0) return false;
        if(First==(index,spec)){
            if(others.Count==0) Prioritize(-1,null);
            else {var next=others[0]; others.RemoveAt(0); Prioritize(next.index,next.spec);}
        } else if(!others.Remove((index,spec))){
            if(Worn>=Rank) return false;
            if(Equipped>=0) others.Insert(0,First);
            Prioritize(index,spec);
        }
        MirrorUntil=0;
        return true;
    }
    internal bool FillArts(){
        int old=Worn;
        if(old>=Rank) return false;
        void Add(int i,Design? a=null){
            if(Worn>=Rank || HasArt(i,a)) return;
            if(Equipped<0) Prioritize(i,a); else others.Add((i,a));
        }
        if(Signature!=null) Add(Design.Slot,Signature);
        foreach(var a in Archive.Keys) Add(Design.Slot,a);
        for(int i=0;i<Art.All.Length;i++) if((Learned&(1<<i))!=0) Add(i);
        return old!=Worn;
    }
    internal long IronUntil;
    internal bool MasteryChanged;
    internal S? HeldSkill;
    internal IEnumerable<EquippedArt> Loadout(bool all=false){
        if(DantianDamage>=3 || Equipped<0) yield break;
        for(int n=0;n<Math.Min(Math.Max(1,Rank),Worn);n++){
            var (i,s)=n==0?First:others[n-1];
            if(s==null){
                if((uint)i<Art.All.Length) yield return new(Art.All[i],i,Level(i),CommonLimit(i),null);
                continue;
            }
            var art=s.Build();
            if(!all && (n==0?WrongWeapon:art.WeaponArt && HeldSkill!=art.Stat)) continue;
            var (pages,drills)=Progress(s);
            int level=pages;
            while(level>0 && drills<s.Goal(level)) level--;
            yield return new(art,s.EffectiveForm,level,pages,s);
        }
    }
    internal bool HasMastery(int level)=>Loadout(true).Any(x=>x.Level>=level);
    internal void PracticeOne(EquippedArt art,int points,bool drill=false){
        if(art.Design is {} s){
            var (pages,prior)=Progress(s);
            int cap=s.Goal(Math.Min(pages,drill?2:4));
            if(prior>=cap) return;
            int updated=Math.Min(cap,prior+points);
            if(s==Signature) Drills=updated; else Archive[s]=(pages,updated);
            if(art.Level<pages && updated>=s.Goal(art.Level+1)) MasteryChanged=true;
        } else {
            int i=art.Form,cap=Manuals.Goals[Math.Min(CommonLimit(art.Form),drill?2:4)];
            if(Uses[i]<cap) Uses[i]=Math.Min(cap,Uses[i]+points);
            if(Level(i)!=art.Level) MasteryChanged=true;
        }
    }
    internal void WriteOthers(BinaryWriter b){
        int count=Math.Min(others.Count,Equipped<0?0:Math.Max(0,Rank-1));
        b.Write(count);
        for(int n=0;n<count;n++){ var (i,s)=others[n]; b.Write(i); s?.Write(b); }
    }
    internal void ReadOthers(BinaryReader b){
        int count=b.ReadInt32();
        if(count<0 || count>7 || (count>0 && (Equipped<0 || count>=Rank))) throw new InvalidDataException("Invalid equipped count");
        for(int n=0;n<count;n++){
            int i=b.ReadInt32(); Design? s=i==Design.Slot?Design.Read(b):null;
            if(HasArt(i,s) || (s!=null?Progress(s).pages==0:(uint)i>=Art.All.Length || (Learned&(1<<i))==0))
                throw new InvalidDataException("Invalid equipped art");
            others.Add((i,s));
        }
    }
    internal void HashOthers(ref StateHasher h){
        h.Add(others.Count);
        foreach(var (i,s) in others){h.Add(i); Folios.Hash(ref h,s);}
    }
}
