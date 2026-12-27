using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
namespace FourGates;

// Snapshot only at serial contact/defence. Read the stock combat index rather
// than scanning a town or maintaining a separate list of nearby opponents.
readonly record struct Exchange(bool Pressed,bool Hurt,bool Exposed,bool Spent,bool Armed) {
    internal static Exchange Read(World w,CharacterId self,CharacterId other,Disciple? foe) {
        static bool Wounded(CharacterCold? c)=>c?.Medical is {WorstPart:<.65f} or {Bleeding:>0};
        var target=w.Characters.Cold(other.Slot);
        return new(w.SystemOf<CombatSystem>()?.AttackerCount(w,self.Slot)>1,
            Wounded(w.Characters.Cold(self.Slot)),Wounded(target),foe!=null && foe.Qi*2<=foe.Capacity,
            target?.Fighter is {Unarmed:false,IsAnimal:false});
    }

    // A school follows its equipped text even after defection. An opening
    // changes priority and recovery, never the damage multiplier or Qi cost.
    internal bool Opening(string? school,bool attack,bool mobile,float force)=>school switch {
        "court"=>!attack && !Pressed && Armed,
        "sun"=>attack && !Hurt && force>=25,
        "iron"=>!attack && force>=30,
        "scroll"=>!attack && !Spent && Armed,
        "shadow"=>attack && Exposed,
        "reed"=>!attack && mobile && Pressed,
        "chain"=>attack && !Spent && Armed,
        "wheel"=>attack && Armed && !Pressed,
        "mist"=>mobile && (attack ? Spent : Hurt),
        "eclipse"=>attack && Hurt,
        _=>false
    };
}

sealed record ArtPlan(int Slot,Design? Book,int Mode,int Level,int Pages,bool Fits,int Affinity);
static class Tactics {
    internal static readonly string[] Names={"Use Methods","Automatic","Primary","Second","Specialty","Passive","Hit only","Guard only"};
    internal static bool Valid(int slot,Design? book)=>book==null?(uint)slot<Art.All.Length:slot==Design.Slot && book.Valid;
    internal static bool HasSpecial(Design? book)=>book!=null && Styles78.Preview(book).Length>0;
    internal static int Affinity(int method,int form) {
        // River flows, Lamp focuses on close exchanges, Mountain favours a rooted stance.
        int family=form switch {0 or 2=>1,1 or 3=>2,_=>3};
        return method==0?0:method==family?-2:method+family==4?2:0;
    }
}

sealed partial class Disciple {
    // Bind preferences to the learned text, never to the mutable position in the loadout.
    Dictionary<(int slot,Design? book),int>? plans;
    internal bool HasTactics=>plans is {Count:>0};
    internal void ClearTactic(int slot,Design? book)=>plans?.Remove((slot,book));
    int Preference(EquippedArt a)=>plans?.GetValueOrDefault((a.Design==null?a.Form:Design.Slot,a.Design))??0;
    internal int Rule(EquippedArt a) {
        int mode=Preference(a);
        return mode==0?(TechniqueMode>=3?1:TechniqueMode+1):mode;
    }
    // Below half reserve, favour one side of the exchange. Passive benefits remain.
    internal bool Favour(bool attack)=>Qi*2>=Capacity || TechniqueMode!=(attack?4:3);
    internal string SetPolicy(int choice) {
        if(choice is >=5 and <=7) {
            TechniqueMode=choice==5?0:choice-3;
            return Depth.Priorities[TechniqueMode]+" technique priority.";
        }
        if(choice is <0 or >4) return "Choose a Qi policy.";
        Policy=choice==0?(Policy+1)%4:choice-1;
        return "Qi use: "+Flow;
    }
    internal bool AllowsPrimary(EquippedArt a)=>Rule(a) is 1 or 2 || (Rule(a)==3 && a.Level<2 && Preference(a)==0);
    internal bool AllowsSpecial(EquippedArt a)=>Rule(a) is 1 or 4;
    internal bool AllowsSpecial(EquippedArt a,bool attack)=>AllowsSpecial(a) || Rule(a)==(attack?6:7);
    internal int FinisherCost(int form,int cost)=>cost+Tactics.Affinity(Method,form);
    internal string ConfigureArt(int slot,Design? book,int mode) {
        if(!Tactics.Valid(slot,book) || (uint)mode>=Tactics.Names.Length || mode is 4 or 6 or 7 && !Tactics.HasSpecial(book) ||
           !HasArt(slot,book) || DantianDamage>=3) return "Equip an eligible art first.";
        if(mode==0) ClearTactic(slot,book);
        else (plans??=new())[(slot,book)]=mode;
        if(!Loadout().Any(a=>a.Form==3 && AllowsPrimary(a))) MirrorUntil=0;
        return (book?.Name??Art.All[slot].Name)+" / "+Tactics.Names[mode];
    }
    internal ArtPlan[] ArtPlans()=>Loadout(true).Select(a=>new ArtPlan(a.Design==null?a.Form:Design.Slot,
        a.Design,Preference(a),a.Level,a.Pages,!a.Art.WeaponArt || a.Art.Stat==HeldSkill,Tactics.Affinity(Method,a.Form))).ToArray();
    internal void WriteTactics(BinaryWriter b) {
        b.Write(plans?.Count??0);
        if(plans!=null) foreach(var (key,mode) in plans) {
            b.Write(key.slot); key.book?.Write(b); b.Write(mode);
        }
    }
    internal void ReadTactics(BinaryReader b) {
        int n=b.ReadInt32();
        if((uint)n>256) throw new InvalidDataException("Invalid tactics count");
        for(int i=0;i<n;i++){
            int slot=b.ReadInt32(); Design? book=slot==Design.Slot?Design.Read(b):null;
            int mode=b.ReadInt32();
            if(!Tactics.Valid(slot,book) || mode<=0 || mode>=Tactics.Names.Length ||
                mode is 4 or 6 or 7 && !Tactics.HasSpecial(book) || !(plans??=new()).TryAdd((slot,book),mode))
                throw new InvalidDataException("Invalid art preference");
        }
    }
    internal void HashTactics(ref StateHasher h) {
        h.Add(plans?.Count??0);
        if(plans!=null) foreach(var (key,mode) in plans) {h.Add(key.slot);Folios.Hash(ref h,key.book);h.Add(mode);}
    }
}
