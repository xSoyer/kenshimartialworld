using System;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation.Combat;

namespace FourGates;

// Physical habits learned from a text. One applicable habit per side of a
// direct melee contact. Never adds an attack, hit roll or independent timer.
static class Styles78 {
    internal static string Description(Design? design)=>Disciplines.Find(design)?.Style switch {
        "Medical"=>"Stronger tonics and salves",
        "Poison"=>"Stronger coatings and poison resistance",
        "Grappling"=>"Catch and soften blunt blows unarmed",
        "Finger"=>"Pressure strike drains qi",
        "Leg"=>"Stronger kicks on healthy legs",
        "Hidden Weapons"=>"Concealed needle adds piercing at contact",
        "Sword"=>"Cuts find gaps in armour",
        "Saber"=>"Turn aside cuts",
        "Heavy"=>"Heavy blows add blunt force",
        "Staff"=>"Deflect thrusts and blunt blows",
        "Spear"=>"Drive the point deeper",
        "Fist"=>"Punch harder against depleted foes",
        "Lightness"=>"Sidestep cuts and thrusts on sound legs",
        _=>""
    };

    internal static int Strength(int grade,int level)=>2+grade+2*level;
    internal static int Benefit(Disciple d,string style) {
        int best=0;
        if(d.Equipped>=0) foreach(var art in d.Loadout())
            if(Disciplines.Find(art.Design) is {} text && text.Style==style)
                best=Math.Max(best,Strength(text.Grade,art.Level));
        return best;
    }
    internal static int PoisonLoss(Disciple? applier,Disciple victim)=>
        8+(applier==null?0:Benefit(applier,"Poison")/2)-Benefit(victim,"Poison")/2;

    internal static void Contact(Disciple d,Disciple? foe,ref DamagePacket p,bool attack,bool mobile,Motion motion=Motion.Native) {
        if(d.Equipped<0 || p.Blunt+p.Pierce+p.Cut<=0) return;
        int best=0;
        string? style=null;
        foreach(var art in d.Loadout()) {
            if(Disciplines.Find(art.Design) is not {} text) continue;
            int power=Strength(text.Grade,art.Level);
            if(power<=best) continue;
            bool ready=text.Style switch {
                "Grappling"=>!attack && p.Blunt>0,
                "Finger"=>attack && foe is {Qi:>0} && p.Blunt>0,
                "Leg"=>attack && motion==Motion.Leg && mobile && p.Blunt>0,
                "Hidden Weapons"=>attack,
                "Sword"=>attack && p.Cut>0 && p.ArmourPenetration<.95f,
                "Saber"=>!attack && p.Cut>0,
                "Heavy"=>attack && p.Cut+p.Blunt>=20,
                "Staff"=>!attack && p.Blunt+p.Pierce>0,
                "Spear"=>attack && p.Cut+p.Pierce>0,
                "Fist"=>attack && motion==Motion.Hand && p.Blunt>0 && foe!=null && foe.Qi*2<=foe.Capacity,
                "Lightness"=>!attack && mobile && p.Cut+p.Pierce>0,
                _=>false
            };
            if(ready) { style=text.Style; best=power; }
        }
        float bonus=best*.01f;
        switch(style) {
            case "Grappling": p=p with{Blunt=p.Blunt*(1-bonus)}; break;
            case "Finger": foe!.Qi=Math.Max(0,foe.Qi-(best+1)/2); break;
            case "Leg": p=p with{Blunt=p.Blunt*(1+bonus)}; break;
            case "Hidden Weapons": p=p with{Pierce=p.Pierce+Math.Min(4f,(p.Cut+p.Pierce+p.Blunt)*bonus*.65f)}; break;
            case "Sword": p=p with{ArmourPenetration=Math.Min(.95f,p.ArmourPenetration+bonus)}; break;
            case "Saber": p=p with{Cut=p.Cut*(1-bonus)}; break;
            case "Heavy": p=p with{Blunt=p.Blunt+(p.Blunt+p.Cut)*bonus*.75f}; break;
            case "Staff": p=p with{Blunt=p.Blunt*(1-bonus*.75f),Pierce=p.Pierce*(1-bonus)}; break;
            case "Spear": p=p with{Pierce=p.Pierce+(p.Cut+p.Pierce)*bonus}; break;
            case "Fist": p=p with{Blunt=p.Blunt*(1+1.25f*bonus)}; break;
            case "Lightness": p=p with{Cut=p.Cut*(1-bonus*.65f),Pierce=p.Pierce*(1-bonus*.85f)}; break;
        }
    }

    // Names and openings are keyed by stable book identities. Historical
    // manuscripts are validated against the full lost design before lookup.
    enum Effect {
        Slice, Puncture, Bleed, Crush, Pin, Toss, Sweep, Bind, Stifle,
        Nerve, Needle, Drain, Rush, Feint, Exhaust, Palm, Shear, Jab,
        Parry, Catch, Brace, Roll, Slip, Turn, Fold, Clamp, Shift, Shield,
        Check, Absorb, SetBone, Staunch, Weave, RobGrip, ThrowBack
    }
    sealed record Move(string Name,Effect Kind);
    sealed record Pair(Move Attack,Move Guard,bool GuardFirst=false,bool Legs=false) {
        internal int Level(bool attack)=>attack==GuardFirst?2:1;
    }
    static Pair Kit(string strike,Effect a,string defence,Effect b,bool guard=false,bool legs=false)=>
        new(new(strike,a),new(defence,b),guard,legs);
    static readonly System.Collections.Generic.Dictionary<string,Pair> Pairs=new() {
        ["seal"]=Kit("Seal the Wrist",Effect.Bind,"Bronze Rim",Effect.Parry,true),
        ["pulse"]=Kit("Find the Artery",Effect.Nerve,"Close the Vein",Effect.Staunch,true),
        ["cinder"]=Kit("Coal Hammer",Effect.Exhaust,"Cover the Coals",Effect.Brace),
        ["anvil"]=Kit("Break the Slab",Effect.Crush,"Stone Apron",Effect.Absorb),
        ["scree"]=Kit("Loose Shale",Effect.Sweep,"Lift the Knee",Effect.Roll,false,true),
        ["quarry"]=Kit("Rift Stroke",Effect.Shear,"Catch the Wedge",Effect.Catch),
        ["brush"]=Kit("Cross Stroke",Effect.Pin,"Dry Brush",Effect.Turn,true),
        ["ink"]=Kit("Blot the Pulse",Effect.Nerve,"Ink on Silk",Effect.Check),
        ["sleeve"]=Kit("Slip the Dart",Effect.Needle,"Gather Silk",Effect.Weave),
        ["venom"]=Kit("Thorn at Dusk",Effect.Bleed,"Bitter Sap",Effect.Check),
        ["skiff"]=Kit("Cross the Wake",Effect.Rush,"Rock the Boat",Effect.Slip,true,true),
        ["pole"]=Kit("Pierce the Eddy",Effect.Puncture,"Stem the Flow",Effect.Fold),
        ["chainlock"]=Kit("Unwind the Fist",Effect.Bind,"Lock the Elbow",Effect.Clamp,true),
        ["heel"]=Kit("Split the Post",Effect.Toss,"Heel Pivot",Effect.Turn,false,true),
        ["peg"]=Kit("Drive the Peg",Effect.Jab,"Peg the Hilt",Effect.RobGrip,true),
        ["spring"]=Kit("Loose Spring",Effect.Pin,"Bent Wire",Effect.Shift),
        ["ridge"]=Kit("Thread the Mist",Effect.Slice,"Veil the Ridge",Effect.Parry),
        ["vale"]=Kit("Trace the Tendon",Effect.Pin,"Close the Cut",Effect.Staunch,true),
        ["gall"]=Kit("Bitter Mouth",Effect.Drain,"Seal the Breath",Effect.Shield,true),
        ["moon"]=Kit("Crescent Nick",Effect.Bleed,"Moon Hook",Effect.RobGrip,true),
        ["splint"]=Kit("Test the Joint",Effect.Stifle,"Set the Bone",Effect.SetBone,true),
        ["worm"]=Kit("Adder Fang",Effect.Needle,"Shed the Skin",Effect.Staunch),
        ["rope"]=Kit("Tighten the Knot",Effect.Toss,"Bridge Reversal",Effect.ThrowBack,false,true),
        ["coin"]=Kit("Skim the Rim",Effect.Feint,"Catch the Coin",Effect.Fold),
        ["joint"]=Kit("Close the Gate",Effect.Drain,"Still the Arm",Effect.Clamp),
        ["crane"]=Kit("Crane Reaps",Effect.Sweep,"Stand on Reed",Effect.Shift,true,true),
        ["dust"]=Kit("Cut the Corner",Effect.Feint,"Leave No Track",Effect.Slip,true,true),
        ["reedstaff"]=Kit("Hook the Ankle",Effect.Sweep,"Bar the Herd",Effect.Catch,true,true),
        ["Lintel Turn"]=Kit("Drop the Beam",Effect.Crush,"Turn the Bar",Effect.RobGrip,true),
        ["Ferryman's Palm"]=Kit("Push from Shore",Effect.Palm,"Pull the Oar",Effect.ThrowBack),
        ["Ratchet Guard"]=Kit("Strip the Cog",Effect.Bind,"One Tooth Back",Effect.Catch,true),
        ["Shoulder of Stone"]=Kit("Ram the Shield",Effect.Stifle,"Set the Horn",Effect.Absorb,true),
        ["Shearing Tooth"]=Kit("Bite the Seam",Effect.Shear,"Tong Grip",Effect.Clamp),
        ["Winter Sparrow"]=Kit("Peck the Snow",Effect.Slice,"Fold the Wing",Effect.Weave),
        ["Sunblind Step"]=Kit("Inside the Point",Effect.Rush,"False Signal",Effect.Shift,true,true),
        ["Gleaner's Reach"]=Kit("Sow the Row",Effect.Puncture,"Gather the Levy",Effect.ThrowBack)
    };
    static Pair? Lookup(Design? art) {
        if(art==null) return null;
        if(Disciplines.Find(art) is {} book) return Pairs[book.Key];
        if(Pairs.TryGetValue(art.Name,out var kit))
            foreach(var site in Afterfall.Tales) if(site.Lost==art) return kit;
        return null;
    }
    internal static string Preview(Design? art)=>Lookup(art) is {} kit?
        $"{kit.Level(true)} {kit.Attack.Name} / {kit.Level(false)} {kit.Guard.Name}":"";
    static string Explain(Effect effect)=>effect switch {
        Effect.Slice=>"cut bypasses armour",
        Effect.Puncture=>"point adds pierce",
        Effect.Bleed=>"deeper bleeding cuts",
        Effect.Crush=>"heavy blow stuns",
        Effect.Pin=>"needle, pressure",
        Effect.Toss=>"blunt throw",
        Effect.Sweep=>"reap legs on impact",
        Effect.Bind=>"disarm on contact",
        Effect.Stifle=>"heavy hit suppresses",
        Effect.Nerve=>"pressure drains Qi",
        Effect.Needle=>"needle pierces",
        Effect.Drain=>"drain Qi, suppress",
        Effect.Rush=>"fast light strike",
        Effect.Feint=>"breach light guard",
        Effect.Exhaust=>"punish low Qi",
        Effect.Palm=>"palm suppresses",
        Effect.Shear=>"cleave armour",
        Effect.Jab=>"blunt pressure",
        Effect.Parry=>"deflect cut",
        Effect.Catch=>"soften heavy hit",
        Effect.Brace=>"brace vs blunt",
        Effect.Roll=>"roll with impact",
        Effect.Slip=>"evade sharp edges",
        Effect.Turn=>"redirect blunt",
        Effect.Fold=>"deflect point",
        Effect.Clamp=>"blunt counter, pressure",
        Effect.Shift=>"evade light blows",
        Effect.Shield=>"reduce stun and force",
        Effect.Check=>"counter, drain Qi",
        Effect.Absorb=>"brace heavy, suppress",
        Effect.SetBone=>"reduce blunt and stun",
        Effect.Staunch=>"cut bleeds less",
        Effect.Weave=>"redirect cut",
        Effect.RobGrip=>"turn cut, disarm",
        _=>"blunt counter throw"
    };
    internal static string Detail(Design? art,bool attack) {
        if(Lookup(art) is not {} kit) return "";
        var move=attack?kit.Attack:kit.Guard;
        int level=kit.Level(attack);
        return $"{level} {move.Name} / {Explain(move.Kind)} / {(level==1?5:8)} Qi";
    }

    static bool Ready(Effect e,DamagePacket p,float force,Disciple? foe) => e switch {
        Effect.Slice or Effect.Bleed or Effect.Parry or Effect.Staunch or Effect.Weave=>p.Cut>0,
        Effect.RobGrip=>foe!=null && p.Cut>0,
        Effect.Puncture or Effect.Slip or Effect.Fold=>p.Cut+p.Pierce>0,
        Effect.Crush or Effect.Catch=>force>=18,
        Effect.Stifle or Effect.Absorb=>foe!=null && force>=18,
        Effect.Rush or Effect.Feint or Effect.Shift=>force<=35,
        Effect.Exhaust=>p.Blunt>0 && foe!=null && foe.Qi*2<=foe.Capacity,
        Effect.Nerve or Effect.Drain or Effect.Check=>foe is {Qi:>0},
        Effect.Jab or Effect.Toss or Effect.Palm or Effect.Clamp or Effect.ThrowBack=>foe!=null && p.Blunt>0,
        Effect.Brace or Effect.SetBone or Effect.Roll or Effect.Turn=>p.Blunt>0,
        Effect.Shear=>force>=15 && p.ArmourPenetration<.95f,
        Effect.Bind or Effect.Pin or Effect.Sweep=>foe!=null,
        _=>true
    };

    // Only test what is known before impact. Packet and victim checks remain in Special.
    internal static EquippedArt? Windup(Disciple d,Motion motion,bool fists,bool mobile,long tick) {
        if(d.Equipped<0 || tick<d.NextTechnique || d.Concealed) return null;
        EquippedArt? second=null,special=null;
        int best=-1;
        foreach(var art in d.Loadout()) {
            if(!MotionPreference.Fits(art.Design,motion)) continue;
            if(second==null && (art.Form==4 || art.Form==(fists?1:0)) && d.CanSecond(art,tick))
                second=art;
            if(art.Design is not {} design || Lookup(design) is not {} kit ||
               !d.AllowsSpecial(art,true) || kit.Legs && !mobile || design.Focus==5 && !fists ||
               design.Focus is >=7 and <=12 && fists) continue;
            int level=kit.Level(true);
            if(art.Pages<level || art.Level<level || !d.CanSpend(level==1?5:8)) continue;
            int power=Strength(Disciplines.Grade(design),art.Level);
            if(power>best) { best=power; special=art; }
        }
        return special??second;
    }
    internal static bool KickReady(Disciple d,long tick) {
        if(tick<d.NextTechnique || !d.CanSpend(5)) return false;
        foreach(var art in d.Loadout()) {
            if(Disciplines.Find(art.Design)?.Style!="Leg" || !d.AllowsSpecial(art,true) || Lookup(art.Design) is not {} kit) continue;
            int level=kit.Level(true);
            if(art.Level>=level && art.Pages>=level && d.CanSpend(level==1?5:8)) return true;
        }
        return false;
    }
    internal static bool Special(Disciple d,Disciple? foe,ref DamagePacket p,bool attack,bool fists,bool mobile,long tick,float dt,Motion motion=Motion.Native,Exchange? situation=null) {
        float force=p.Cut+p.Blunt+p.Pierce;
        if(!d.Favour(attack) || force<=0 || dt<=0 || tick<d.NextTechnique || !d.CanSpend(5)) return false;
        EquippedArt source=default;
        Move? chosen=null;
        int cost=0,score=-1,best=int.MinValue;
        bool quick=false;
        foreach(var art in d.Loadout()) {
            if(art.Design is not {} design || Lookup(design) is not {} kit || !d.AllowsSpecial(art,attack) ||
               attack && !MotionPreference.Fits(design,motion) || kit.Legs && !mobile || design.Focus==5 && !fists || design.Focus is >=7 and <=12 && fists) continue;
            var move=attack?kit.Attack:kit.Guard;
            int level=kit.Level(attack),price=level==1?5:8;
            if(art.Pages<level || art.Level<level || !d.CanSpend(price) || !Ready(move.Kind,p,force,foe)) continue;
            // Holds cannot refresh. Leave the opening for another move instead.
            if(foe!=null && (move.Kind switch {
                Effect.Bind or Effect.RobGrip=>situation is {Armed:false} || tick<foe.GripUntil,
                Effect.Sweep or Effect.Toss or Effect.ThrowBack=>tick<foe.ThrowUntil,
                Effect.Nerve or Effect.Pin or Effect.Clamp or Effect.Jab=>tick<foe.PressureUntil,
                Effect.Stifle or Effect.Drain or Effect.Palm or Effect.Absorb=>tick<foe.SuppressionUntil,
                _=>false
            })) continue;
            int power=Strength(Disciplines.Grade(design),art.Level);
            bool opening=situation?.Opening(Disciplines.Find(design)?.Sect,attack,mobile,force)==true;
            int priority=power+(opening?6:0)-(d.Qi*3<d.Capacity?price:0);
            if(priority<=best) continue;
            best=priority; quick=opening;
            source=art; chosen=move; score=power; cost=price;
        }
        if(chosen==null || !d.Spend(cost)) return false;
        float k=.09f+.007f*score;
        float pierce=p.ArmourPenetration>=.95f?p.ArmourPenetration:Math.Min(.95f,p.ArmourPenetration+k);
        DamagePacket Scale(DamagePacket hit,float amount)=>hit with {
            Cut=hit.Cut*amount,Pierce=hit.Pierce*amount,Blunt=hit.Blunt*amount};
        void Affect(string kind)=>foe!.Impair(kind,tick,dt,.6f+k*4);
        void Drain()=>foe!.Qi=Math.Max(0,foe.Qi-3-score/3);
        switch(chosen.Kind) {
            case Effect.Slice: p=p with{Cut=p.Cut*(1+k*.5f),ArmourPenetration=pierce}; break;
            case Effect.Puncture: p=p with{Pierce=p.Pierce+k*(p.Cut+p.Pierce),ArmourPenetration=pierce}; break;
            case Effect.Bleed: p=p with{Cut=p.Cut*(1+.4f*k),BleedMultiplier=p.BleedMultiplier*(1+2*k)}; break;
            case Effect.Crush: p=p with{Blunt=p.Blunt+force*k,Stun=p.Stun+force*k}; break;
            case Effect.Pin: p=p with{Pierce=p.Pierce+Math.Min(3,force*k*.6f)}; Affect("pressure"); break;
            case Effect.Toss: p=p with{Stun=p.Stun+p.Blunt*k}; Affect("throw"); break;
            case Effect.Sweep: p=p with{Blunt=p.Blunt+force*k*.5f}; Affect("throw"); break;
            case Effect.Bind: p=Scale(p,1+k*.25f); Affect("disarm"); break;
            case Effect.Stifle: p=p with{Stun=p.Stun+force*k}; Affect("suppress"); break;
            case Effect.Nerve: Drain(); Affect("pressure"); break;
            case Effect.Needle: p=p with{Pierce=p.Pierce+Math.Min(5,force*k),BleedMultiplier=p.BleedMultiplier*(1+k)}; break;
            case Effect.Drain: Drain(); Affect("suppress"); break;
            case Effect.Rush: p=Scale(p,1+k); break;
            case Effect.Feint: p=p with{Pierce=p.Pierce+force*k*.5f,ArmourPenetration=pierce}; break;
            case Effect.Exhaust: p=p with{Blunt=p.Blunt*(1+1.5f*k)}; break;
            case Effect.Palm: p=p with{Blunt=p.Blunt*(1+k*.6f)}; Affect("suppress"); break;
            case Effect.Shear: p=p with{ArmourPenetration=pierce,Blunt=p.Blunt+.5f*force*k}; break;
            case Effect.Jab: p=p with{Stun=p.Stun+p.Blunt*k}; Affect("pressure"); break;
            case Effect.Parry: p=p with{Cut=p.Cut*(1-1.6f*k)}; break;
            case Effect.Catch: p=Scale(p,1-1.25f*k); break;
            case Effect.Brace: p=p with{Blunt=p.Blunt*(1-1.8f*k)}; break;
            case Effect.Roll: p=Scale(p,1-k); break;
            case Effect.Slip: p=p with{Cut=p.Cut*(1-k),Pierce=p.Pierce*(1-1.5f*k)}; break;
            case Effect.Turn: p=p with{Blunt=p.Blunt*(1-1.5f*k),Stun=p.Stun*.5f}; break;
            case Effect.Fold: p=p with{Cut=p.Cut*(1-.7f*k),Pierce=p.Pierce*(1-2*k)}; break;
            case Effect.Clamp: p=p with{Blunt=p.Blunt*(1-k)}; Affect("pressure"); break;
            case Effect.Shift: p=Scale(p,1-1.4f*k); break;
            case Effect.Shield: p=Scale(p,1-.6f*k) with{Stun=p.Stun*.5f}; break;
            case Effect.Check: p=Scale(p,1-.5f*k); Drain(); break;
            case Effect.Absorb: p=Scale(p,1-.8f*k); Affect("suppress"); break;
            case Effect.SetBone: p=p with{Blunt=p.Blunt*(1-k),Stun=p.Stun*.25f}; break;
            case Effect.Staunch: p=p with{Cut=p.Cut*(1-k),BleedMultiplier=p.BleedMultiplier*(1-2*k)}; break;
            case Effect.Weave: p=p with{Cut=p.Cut*(1-1.3f*k),Pierce=p.Pierce*(1-k)}; break;
            case Effect.RobGrip: p=p with{Cut=p.Cut*(1-.75f*k)}; Affect("disarm"); break;
            case Effect.ThrowBack: p=p with{Blunt=p.Blunt*(1-.7f*k)}; Affect("throw"); break;
        }
        d.NextTechnique=tick+(long)Math.Ceiling(d.Recovery((cost==5?4:5)-(quick?1:0))/dt);
        d.CueArt=source;
        d.ShowForm(tick,dt,chosen.Name,Explain(chosen.Kind));
        d.FollowUp=false;
        return true;
    }

}
