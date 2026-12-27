using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Combat;

namespace FourGates;

// Like the combat slot, these windows are local to a live encounter. No item,
// anatomical damage, AI order or persistent save field represents a restraint.
sealed partial class Disciple {
    internal long GripUntil, ThrowUntil, PressureUntil, SuppressionUntil;
    internal bool FreshControl;
    internal long ControlEnd=>Math.Max(Math.Max(GripUntil,ThrowUntil),Math.Max(PressureUntil,SuppressionUntil));
    internal void Impair(string kind,long tick,float dt,float seconds) {
        if(!float.IsFinite(seconds) || !float.IsFinite(dt) || dt<=0 || seconds<=0) return;
        // Repeated contacts cannot refresh an active hold.
        long End(float limit)=>tick+Math.Max(1,(long)Math.Ceiling(Math.Min(limit,seconds)/dt));
        switch(kind) {
            case "disarm" when tick>=GripUntil: GripUntil=End(4); break;
            case "throw" when tick>=ThrowUntil: ThrowUntil=End(1.6f); break;
            case "pressure" when tick>=PressureUntil: PressureUntil=End(3); break;
            case "suppress" when tick>=SuppressionUntil: SuppressionUntil=End(4); break;
            default: return;
        }
        FreshControl=true;
        NextTechnique=Math.Max(NextTechnique,Math.Max(PressureUntil,SuppressionUntil));
    }
    internal float ImpairmentRate(long now,bool attack) {
        float held=now<PressureUntil?(attack?.75f:.85f):1;
        return now<SuppressionUntil?Math.Min(held,attack?.85f:.72f):held;
    }
    internal void ClearControl() {
        FreshControl=false;
        GripUntil=ThrowUntil=PressureUntil=SuppressionUntil=0;
    }
}

// The stock fighter is a derived view of the inventory. Copy it to retain
// armour, backpack penalties and native fists exactly. Never mutate the source
// fighter or the inventory. A later stock equipment refresh always wins.
sealed class GripLoss {
    static readonly MethodInfo Copy=AccessTools.Method(typeof(object),"MemberwiseClone");
    static readonly FieldInfo Hip=AccessTools.Field(typeof(Fighter),"_hip");
    static readonly FieldInfo Back=AccessTools.Field(typeof(Fighter),"<BackWeapon>k__BackingField");
    static readonly Func<Fighter,Meitou.Data.Gameplay.WeaponKinds> Draw=
        AccessTools.Method(typeof(CombatSystem),"MeleeDrawn").CreateDelegate<Func<Fighter,Meitou.Data.Gameplay.WeaponKinds>>();
    readonly CharacterCold owner;
    readonly Fighter saved,empty;
    internal GripLoss(CharacterCold c,Fighter armed) {
        owner=c; saved=armed;
        empty=(Fighter)Copy.Invoke(armed,null)!;
        Hip.SetValue(empty,null);
        Back.SetValue(empty,null);
        c.Fighter=empty;
        c.DrawnWeapon=default;
        c.FistsDrawn=c.InCombat;
    }
    internal bool Restore() {
        if(owner.Fighter!=empty) return false;
        saved.EncumbranceFactor=empty.EncumbranceFactor;
        saved.Guarding=empty.Guarding;
        if(owner.Medical is {} body) saved.SetArms(body.ArmWorks(false),body.ArmWorks(true));
        owner.Fighter=saved;
        owner.DrawnWeapon=owner.InCombat?Draw(saved):default;
        owner.FistsDrawn=owner.InCombat && saved.Unarmed;
        return true;
    }
}

sealed partial class Path {
    sealed class Restraint(Disciple student) {
        internal readonly Disciple D=student;
        internal GripLoss? Grip;
        internal long AppliedThrow;
        internal void Release() { Grip?.Restore(); D.ClearControl(); }
    }
    readonly Dictionary<CharacterId,Restraint> affected=new();
    void TrackImpairment(CharacterId id,Disciple? d) {
        if(d is not {FreshControl:true}) return;
        d.FreshControl=false;
        if(!affected.ContainsKey(id)) affected.Add(id,new(d));
    }
    void ResetImpairments() {
        foreach(var entry in affected.Values) entry.Release();
        affected.Clear();
    }
    void HashImpairments(ref StateHasher h) {
        foreach(var (id,state) in affected) {
            var d=state.D;
            h.Add(id); h.Add(d.GripUntil); h.Add(d.ThrowUntil); h.Add(d.PressureUntil); h.Add(d.SuppressionUntil);
            h.Add(state.AppliedThrow); h.Add(state.Grip!=null);
        }
    }
    // Live() selects the correct buffer on either side of CombatSystem's
    // SlowWorld swap. StateOf() alone gives a copy of last tick's slot.
    static readonly Func<CombatSystem,World,CombatSlot[]> LiveFight=
        AccessTools.Method(typeof(CombatSystem),"Live").CreateDelegate<Func<CombatSystem,World,CombatSlot[]>>();
    internal static void Stagger(ref CombatSlot slot,int now,int until) {
        slot.AttackTech=slot.ReactTech=-1;
        slot.NextBlow=slot.PauseUntil=0;
        slot.CancelTick=now;
        slot.StunUntil=Math.Max(slot.StunUntil,until);
        slot.ReadyTick=Math.Max(slot.ReadyTick,slot.StunUntil);
    }
    void ImpairmentTick(World w) {
        if(affected.Count==0) return;
        var combat=w.SystemOf<CombatSystem>();
        var slots=combat==null?null:LiveFight(combat,w);
        foreach(var (id,state) in affected) {
            var d=state.D;
            if(!w.Characters.IsAlive(id) || w.Characters.Previous[id.Slot].Dormant ||
               w.Characters.Cold(id.Slot) is not {Animal:null,Fighter:{IsAnimal:false} fighter} c ||
               c.Medical is {Incapacitated:true} or {Prone:true} || !c.CarriedBy.IsNone ||
               c.Gunning!=null || InEncounter(id)) {
                state.Release();
                affected.Remove(id);
                continue;
            }
            if(w.Tick>=d.GripUntil && state.Grip!=null) {
                // A punch already in flight must never land with a newly
                // recovered weapon's damage. Cancel only that pending move.
                if(state.Grip.Restore() && slots!=null && (uint)id.Slot<slots.Length &&
                   slots[id.Slot].Generation==id.Generation && slots[id.Slot].AttackTech>=0)
                    Stagger(ref slots[id.Slot],(int)w.Tick,(int)w.Tick+1);
                state.Grip=null;
                fighter=c.Fighter!;
            }
            if(w.Tick>=d.ControlEnd) {
                state.Release();
                affected.Remove(id);
                continue;
            }
            if(slots==null || (uint)id.Slot>=slots.Length) continue;
            ref var slot=ref slots[id.Slot];
            if(slot.Generation!=id.Generation || slot.Down || slot.Ranged) continue;
            int now=(int)w.Tick;
            if(w.Tick<d.GripUntil && state.Grip==null && !fighter.Unarmed && fighter.Crossbow==null) {
                state.Grip=new GripLoss(c,fighter);
                Stagger(ref slot,now,now+1);
            }
            if(w.Tick>=d.ThrowUntil || d.ThrowUntil==state.AppliedThrow) continue;
            state.AppliedThrow=d.ThrowUntil;
            // A throw is a heavy stumble. Never put a fighter into a lootable
            // KO, clear another hit's longer stun or move a body through walls.
            if(slot.StunUntil<=now && c.Medical is {} body && body.Parts.Count>0) {
                var part=body.Parts[Math.Clamp(slot.HitPart,0,body.Parts.Count-1)].Template.StringId;
                if(combat!.StumbleChooser?.Invoke(c,part,true,0,.5f) is {} clip) {
                    slot.StumbleClip=clip.Clip;
                    slot.StumbleStart=now;
                    slot.BreakOutTick=now+Math.Max(1,(int)Math.Ceiling(.5f/w.TickSeconds));
                }
            }
            Stagger(ref slot,now,(int)d.ThrowUntil);
            c.StaggeredUntil=Math.Max(c.StaggeredUntil,slot.StunUntil);
        }
    }
}
