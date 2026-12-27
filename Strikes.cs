using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Simulation.Movement;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Combat;

namespace FourGates;

// Leave target tracking, contact, stagger and body separation in Meitou.
// Only the controlled fighter loses the AI's approach, orbit and path chase.
#if COMBAT_LAB
static class ManualFeet
{
    internal static bool Owns(World world,int slot) =>
        world.SystemOf<Path>() is { } path && !path.Owner.IsNone &&
        path.Owner.Slot==slot && world.Characters.IdOf(slot)==path.Owner;

    [HarmonyPatch(typeof(CombatSteering),nameof(CombatSteering.Velocity))]
    static class Circle
    {
        static void Postfix(World __0,int __2,ref Vector2 __result)
        {
            if(Owns(__0,__2)) __result=Vector2.Zero;
        }
    }

    // RC2 uses the walker for translation and the clip for the attack pose.
    [HarmonyPatch(typeof(AnimationSystem),"Relocate")]
    static class StepIn
    {
        static void Prefix(World __0,int __1,ref CharacterHot __2,ref Vector2 __3)
        {
            if(!Owns(__0,__1) || __0.SystemOf<Path>() is not {Drawn:true} p) return;
            if(p.Evading(__0.Tick) || p.committed!=0) __3=default;
        }
    }

    [HarmonyPatch(typeof(MovementSystem),"WalkPath")]
    static class Chase
    {
        static bool Prefix(World __0,int __1,ref CharacterHot __3) =>
            __3.Task!=(byte)CharacterTask.Attack || !Owns(__0,__1);
    }

    [HarmonyPatch(typeof(CombatSystem),"ChooseMode")]
    static class Shooting
    {
        delegate void Stop(ref CombatSlot slot,CharacterCold cold,Fighter fighter);
        static readonly Stop Sheathe=AccessTools.Method(typeof(CombatSystem),"StopShooting").CreateDelegate<Stop>();
        static void Postfix(World __0,int __1,ref CombatSlot __2,CharacterCold __3)
        {
            if(__2.Ranged && Owns(__0,__1)) Sheathe(ref __2,__3,__3.Fighter!);
        }
    }
}

// The native defence query can precede the visible arrow. Recheck the held
// direction at contact and let ApplyBlow resolve the real block or dodge.
[HarmonyPatch(typeof(CombatSystem),"ApplyBlow")]
static class DirectGuard
{
    static void Prefix(CombatSystem __instance,World __0,in Effect __1,CombatSlot[] ____write) {
        int d=__1.Target,a=__1.Source;
        if(!ManualFeet.Owns(__0,d) || __0.SystemOf<Path>() is not {Drawn:true} path ||
           ____write[a].CancelTick==__0.Tick ||
           __0.Characters.Cold(d) is not { Fighter:{} f, Medical:{Incapacitated:false,Prone:false} }) return;
        ref var slot=ref ____write[d];
        if(slot.Down || slot.StunUntil>__0.Tick || slot.AttackTech>=0) return;
        var prev=__0.Characters.Previous;
        var tech=__instance.Techniques[(int)__1.Position.X];
        int side=HitOutcomes.Facing(tech.DirectionOf(__1.Arg),
            HitOutcomes.Behind(prev[a].Position,prev[d].Position,prev[d].Yaw));
        if(path.Evading(__0.Tick)) {
            if(!path.Avoids(__0.Tick)) slot.ReactTech=-1;
            return;
        }
        var delta=prev[a].Position-prev[d].Position; delta.Y=0;
        if(!path.Blocking(__0.Tick) || !f.CanBlock || side!=(int)path.Guard ||
           Vector3.Dot(delta,path.aim)<.5f*delta.Length()) { slot.ReactTech=-1; return; }
        int pick=TechniqueChooser.ChooseReaction(__instance.Techniques,f.TechniqueCategory,false,
            f.CanBlock,side,100,100,0,.5f,false);
        if(pick<0) return;
        slot.ReactTech=pick;
        slot.ReactTicks=Math.Max(4,(int)Math.Ceiling(.4/__0.TickSeconds));
        slot.ReactStart=(int)__0.Tick-slot.ReactTicks*2/3;
    }
}

// Limit the selection override to the controlled fighter's StartAttack on this worker.
#endif
[HarmonyPatch(typeof(CombatSystem), "StartAttack")]
static class Strikes
{
    [ThreadStatic] internal static Gate Requested;
    [ThreadStatic] internal static bool BeyondReach;
    [ThreadStatic] internal static int Fallback;
    [ThreadStatic] internal static Motion Style;
    [ThreadStatic] internal static int Special; // one-based, zero is ordinary combat
    internal static Gate Impact(Gate side) => side switch {
        Gate.Left => Gate.Right, Gate.Right => Gate.Left, _ => side
    };
    static bool Prefix(World __0, int __1, ref CombatSlot __2, out (Path? path, int sequence) __state)
    {
        __state = default;
        Requested = Gate.None;
        BeyondReach=false;
        Special=0;
        Style=Motion.Native;
        var path=__0.SystemOf<Path>();
        if(path==null || __2.Ranged) return true;
        var id=__0.Characters.IdOf(__1);
        if(!path.Owner.IsNone && path.Owner==id) {
            if(!path.Drawn || path.Attack==Gate.None) return false;
            __state=(path,__2.AttackSeq);
            Requested=Impact(path.Attack);
        }
        var student=path.Trained(__0,id);
        var actor=__0.Characters.Cold(__1);
        bool fists=actor?.Fighter?.Unarmed==true;
        Special=1+Techniques.Candidate(student,Requested,fists,__0.Tick,out Fallback);
        if(student is {Equipped:>=0,Concealed:false}) __state=(path,__2.AttackSeq);
        if(Requested==0 && actor?.Fighter is {IsAnimal:false} && actor.Medical is {Prone:false})
        {
            bool mobile=!actor.Medical.LegsMessedUp;
            bool ready=fists && mobile && student!=null && Styles78.KickReady(student,__0.Tick);
            // Reserve alternating committed openings for ordinary attacks when a
            // palm primary and a leg art compete. No new cooldown or RNG state.
            if(ready && Special==2 && (__2.AttackSeq&1)==0) Special=0;
            if(Special==0) {
                Style=MotionPreference.Pick(student,fists,mobile,__2.AttackSeq,ready);
            }
        }
        return true;
    }
    static void Postfix(World __0,int __1,ref CombatSlot __2, (Path? path, int sequence) __state)
    {
        if(__state.path==null) return;
        var id=__0.Characters.IdOf(__1);
        if(__state.path.Owner==id) {
            if(__state.sequence!=__2.AttackSeq) __state.path.Attack=Gate.None;
            else if(BeyondReach) __state.path.MissedSwing=true;
        }
        // StartAttack has committed to a specific animation. No damage or Qi is resolved here.
        if(__state.sequence==__2.AttackSeq || __2.AttackTech<0 ||
            __0.SystemOf<CombatSystem>() is not {} combat || __state.path.Trained(__0,id) is not {} d) return;
        var move=combat.Techniques[__2.AttackTech];
        var actor=__0.Characters.Cold(__1);
        bool fists=actor?.Fighter?.Unarmed==true;
        if(fists && move.Limb1 is not (0 or 1 or 2 or 3)) return;
        EquippedArt? selected=null;
        if(Special!=0) foreach(var art in d.Loadout())
            if(art.Form is 0 or 1 or 5 && move.StringId==Techniques.Id(art.Form) && d.CanTrigger(art,__0.Tick)) {
                selected=art;
                break;
            }
        selected??=Styles78.Windup(d,fists?MotionPreference.Contact(move,1):Motion.Native,
            fists,actor?.Medical?.LegsMessedUp!=true,__0.Tick);
        if(selected is {} source)
            __state.path.Flash(__0,id,d,ArtMotion.Strike,limb:fists?move.Limb1:-1,windup:source);
    }
    static void Finalizer() { Requested=0; Special=0; Style=Motion.Native; BeyondReach=false; }
}

// Modify weights only for ordinary attacks by practitioners. Meitou keeps
// ownership of reach, limb, armour, skill, clip timing and hit resolution.
enum Motion {Native,Leg,Hand,Palm,Arc,Drop,Draw}
static class MotionPreference {
    static readonly ConditionalWeakTable<IReadOnlyList<CombatTechnique>,CombatTechnique[][]> cache=new();
    // PendingHit.Blow is one-based. A combo may switch limbs mid-animation.
    internal static Motion Contact(CombatTechnique t,int blow) =>
        blow<1 || blow>t.Blows ? Motion.Native : t.LimbOf(blow) switch {
            2 or 3=>Motion.Leg, 0 or 1=>Motion.Hand, _=>Motion.Native
        };
    internal static bool Fits(Design? design,Motion motion)=>Disciplines.Find(design)?.Style switch {
        "Leg"=>motion==Motion.Leg, "Fist"=>motion==Motion.Hand, _=>true
    };
    internal static Motion Pick(Disciple? d,bool fists,bool mobile,int sequence=0,bool ready=true) {
        if(d==null || d.Equipped<0) return Motion.Native;
        int options=0;
        foreach(var a in d.Loadout()) {
            if(a.Level<1 || !d.AllowsSpecial(a,true) || a.Design is not {} art) continue;
            var motion=Disciplines.Find(art)?.Style switch {
                "Leg" when fists && mobile=>Motion.Leg,
                "Fist" when fists=>Motion.Hand,
                "Grappling" or "Finger" when fists=>Motion.Palm,
                _ when fists && art.Focus==5 && Disciplines.Find(art)?.Style!="Leg"=>Motion.Palm,
                _ when !fists=>art.Focus switch {
                    7 or 8=>Motion.Draw,
                    9 or 12=>Motion.Arc,
                    10 or 11=>Motion.Drop,
                    _=>Motion.Native},
                _=>Motion.Native};
            if(motion!=Motion.Native && (motion!=Motion.Leg || ready)) options|=1<<(int)motion;
        }
        // Unique available motions, stable across loadout order. Several arts
        // sharing a motion do not buy it more weight in the rotation.
        if(options==0) return Motion.Native;
        int index=(int)((uint)sequence%(uint)BitOperations.PopCount((uint)options));
        while(index-->0) options&=options-1;
        return (Motion)BitOperations.TrailingZeroCount((uint)options);
    }
    static bool Matches(CombatTechnique t,Motion style)=>style switch {
        Motion.Leg=>t.Blows>0 && Contact(t,1)==Motion.Leg,
        Motion.Hand=>t.AnimName=="ma chudan",
        Motion.Palm=>t.AnimName=="shoteiL",
        Motion.Arc=>t.AnimName=="heavy swing",
        Motion.Drop=>t.AnimName=="bigchopv2",
        Motion.Draw=>t.AnimName=="chop left",
        _=>false
    };
    static readonly ConditionalWeakTable<IReadOnlyList<CombatTechnique>,CombatTechnique[]> kicks=new();
    internal static int Kick(IReadOnlyList<CombatTechnique> all,in AttackQuery query,float roll) {
        if(query.Prone || query.LegDown || query.Animal) return -1;
        var pool=kicks.GetValue(all,list=>list.Select(t=>Contact(t,1)==Motion.Leg ? t : t with {Disabled=true}).ToArray());
        return TechniqueChooser.ChooseAttack(pool,query with {ArmOutKick=false},roll,out _);
    }
    static CombatTechnique[][] Build(IReadOnlyList<CombatTechnique> all)=>
        Enum.GetValues<Motion>().Select(style=>all.Select(t=>
            !t.Disabled && !t.IsBlock && !t.IsDodge && Matches(t,style)
                ? t with {Chance=t.Chance*(style==Motion.Leg?12f:style is Motion.Hand or Motion.Palm?1.35f:2f)}:t).ToArray()).ToArray();
    internal static IReadOnlyList<CombatTechnique> For(IReadOnlyList<CombatTechnique> all,Motion style)=>
        style==Motion.Native?all:cache.GetValue(all,Build)[(int)style];
}

[HarmonyPatch(typeof(TechniqueChooser), nameof(TechniqueChooser.ChooseAttack))]
static class Selection
{
    // Keep native indices and every ordinary skill, reach, limb and animation check.
    static readonly ConditionalWeakTable<IReadOnlyList<CombatTechnique>, CombatTechnique[][]> cache = new();
    static CombatTechnique[][] Build(IReadOnlyList<CombatTechnique> all) =>
        Enumerable.Range(1,4).Select(d => all.Select(t => t.AttackDirection1 == d ? Forms.Enable(t) :
            t with { Disabled = true }).ToArray()).ToArray();

    internal static IReadOnlyList<CombatTechnique> For(IReadOnlyList<CombatTechnique> all,Gate side) =>
        cache.GetValue(all, Build)[(int)side - 1];

    static void Postfix(IReadOnlyList<CombatTechnique> __0,in AttackQuery __1,float __2,float __3,ref int __result)
    {
        // Leave a small gap for the target to close during the normal input buffer.
        // The engine still decides whether a blow can connect at its actual reach.
        if(Strikes.Requested!=Gate.None && __result<0 && __1.Gap>__3+5f) Strikes.BeyondReach=true;
        // Respect the native weighted result even if it chose a different limb.
        if(Strikes.Special==0) return;
        var art=Strikes.Special-1;
        var side=Strikes.Requested;
        // Re-enter the engine chooser for eligible forms, preserving the original
        // reach calculation and keeping its choice if the special is out of range.
        Strikes.Special=0;
        Strikes.Requested=0;
        try {
            int chosen=Techniques.Pick(__0,art,__1,__2);
            if(chosen<0 && Strikes.Fallback>=0) chosen=Techniques.Pick(__0,Strikes.Fallback,__1,__2);
            if(chosen>=0) __result=chosen;
        } finally { Strikes.Requested=side; Strikes.Special=art+1; }
    }
    static void Prefix(ref IReadOnlyList<CombatTechnique> __0)
    {
        if (Strikes.Requested != Gate.None)
            __0 = For(__0,Strikes.Requested);
        else if(Strikes.Style!=Motion.Native) __0=MotionPreference.For(__0,Strikes.Style);
    }
}


// Stock Kenshi lacks a standing sword thrust and some lateral attacks. Add dormant
// variants only to the live database. Native AI and ordinary combat skip them.
static class Forms
{
    const string Prefix = "four-gates-";
    public static IEnumerable<FcsRecord> Create(GameDatabase data)
    {
        foreach (var row in data.OfType(FcsRecordType.CombatTechnique)) {
            var t = CombatTechnique.From(row);
            if (t.Disabled || t.IsProne || t.IsBlock || t.IsDodge) continue;
            if(t.AnimName is "badpunch" or "shoteiL" or "ma 2strike" or "ma chudan") {
                var r=row.ToFcsRecord();
                r.StringId="rc2-right-"+row.StringId;
                r.Name="RC2 right "+row.BaseName;
                r.Bools["disabled"]=true;
                for(int n=1;n<=t.Blows;n++) {
                    int limb=t.LimbOf(n);
                    r.Ints["limb "+n]=limb is >=0 and <=3 ? limb^1 : limb;
                    r.Ints["attack direction "+n]=(int)Strikes.Impact((Gate)t.DirectionOf(n));
                }
                yield return r;
            }
            int[] sides = row.BaseName switch {
                "Cut left" => new[]{2,4},
                "heavy swing" => new[]{3},
                "ma badpunch" or "ma shotei L" => new[]{1,2,3},
                _ => Array.Empty<int>()
            };
            foreach (int side in sides) {
                var r = row.ToFcsRecord();
                r.StringId = Prefix + side + "-" + row.StringId;
                r.Name = "Four Gates " + side + " " + row.BaseName;
                r.Bools["disabled"] = true;
                r.Ints["attack direction 1"] = side;
                if (t.Animal != 5) {
                    foreach (string kind in new[]{"katanas","sabre","polearm","blunt","heavy weapons","hackers"})
                        r.Bools[kind] = side == 4 || (side == 2 ? kind is "blunt" or "heavy weapons" or "hackers" : kind is "katanas" or "sabre");
                    if (side == 4) r.Ints["max simultaneous hits"] = 1;
                }
                yield return r;
            }
        }
    }

    public static CombatTechnique Enable(CombatTechnique t) =>
        t.StringId.StartsWith(Prefix,StringComparison.Ordinal) ? t with { Disabled = false } : t;
}



