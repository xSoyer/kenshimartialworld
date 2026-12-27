using System;
using System.Numerics;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Data.Gameplay.Combat;
using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;

namespace FourGates;

// One simulation-owned action per directly controlled character. No attack task,
// pursuit order or camera state is required for a swing. Animation and impact
// both read the same native slot. Only the combat worker for Owner writes it.
sealed partial class Path
{
    // ApplyBlow already handles damage, crime consequences, and XP. Only the
    // serial retaliation notification normally sent by the attack task is missing.
    static readonly Action<RetaliationSystem,World,int,int> AlertBlow=
        AccessTools.Method(typeof(RetaliationSystem),"ModBlow").CreateDelegate<Action<RetaliationSystem,World,int,int>>();
    internal void AlertContact(World w,in CombatHit hit) {
        if(hit.Source!=CombatHitSource.Melee || Owner.IsNone || hit.Attacker!=Owner ||
           hit.Victim.IsNone || !hit.VictimWasAlive || InEncounter(Owner) ||
           w.SystemOf<CombatSystem>() is not {} combat || w.Characters.Cold(hit.Victim.Slot) is not {} c) return;
        int victim=hit.Victim.Slot;
        if(!CharacterFacts.HostileToPlayer(combat.Relations,w.Player.Faction,c.Faction,w.Players.Of(w.Player.Faction) is {} player && combat.FightsFaction(w,victim,c,player)))
            combat.Crimes?.Assault(w,Owner.Slot,victim,c.InCombat);
        if(w.SystemOf<RetaliationSystem>() is {} system) AlertBlow(system,w,Owner.Slot,victim);
        if(!c.IsPlayer && !c.IsImprisoned && c.CarriedBy.IsNone &&
           c.Medical is {Incapacitated:false} && w.Characters.Next[victim].Task==(byte)CharacterTask.Idle &&
           w.SystemOf<RetaliationSystem>()!=null) replies[hit.Victim]=(Owner,w.Tick+1);
    }
    readonly System.Collections.Generic.Dictionary<CharacterId,(CharacterId Target,long After)> replies=new();
    void ReplyAfterStagger(World w) {
        if(replies.Count==0 || w.SystemOf<CombatSystem>() is not {} combat) return;
        foreach(var (id,reply) in replies) {
            var attacker=reply.Target;
            if(w.Characters.IsAlive(id) && w.Characters.IsAlive(attacker) && !InEncounter(id) &&
               w.Characters.Cold(id.Slot) is {IsPlayer:false,InCombat:false,IsImprisoned:false,Medical.Incapacitated:false} &&
               w.Characters.Next[id.Slot].Task==(byte)CharacterTask.Idle) {
                // Idle NPCs can end Task_Stumble on the next AI pass. Preserve the
                // reaction duration published when this blow was resolved.
                long after=Math.Max(reply.After,combat.StateOf(id).StunUntil);
                if(after>w.Tick+1) { replies[id]=(attacker,after); continue; }
                w.Defer(new AttackOrder([id],attacker){Tick=w.Tick+1,Defensive=true,Picked=true});
            }
            replies.Remove(id);
        }
    }
    internal Vector3 aim=Vector3.UnitZ;
    internal Gate committed,dodge;
    internal long guardUp,recover,evadeStart;
    internal int evadeTicks;
    bool heldDodge,wasFists;
    internal bool stoodThrust;
    int armedSequence;
    string? poseClip;
    internal bool Evading(long tick)=>dodge!=0 && tick>=evadeStart && tick<evadeStart+evadeTicks;
    internal bool Avoids(long tick)=>Evading(tick) && (tick-evadeStart)/(float)evadeTicks is >=.15f and <=.65f;
    internal bool Blocking(long tick)=>Guard!=0 && tick>=guardUp && committed==0 && !Evading(tick);
    internal Vector2 stride;
    internal long strideUntil;
    void ResetRC() {
        stride=default; strideUntil=0;
        committed=dodge=0; guardUp=recover=evadeStart=0; evadeTicks=armedSequence=0;
        aim=Vector3.UnitZ; heldDodge=wasFists=stoodThrust=false; poseClip=null;
    }
    void FaceCamera(Intent cmd) {
        if(cmd.Field is {} v && float.IsFinite(v.X) && float.IsFinite(v.Z) && v.X*v.X+v.Z*v.Z is >.5f and <1.5f)
            aim=Vector3.Normalize(new(v.X,0,v.Z));
    }
    void ManualOrder(World w,Intent cmd) {
        if(committed!=0 || Evading(w.Tick) || w.Tick<recover) return;
        FaceCamera(cmd);
        if(cmd.Action==FourGates.Move.Guard && w.Characters.Cold(Owner.Slot)?.Fighter?.Unarmed==true) {
            if(heldDodge) return;
            heldDodge=true;
            dodge=cmd.Side; evadeStart=w.Tick;
            evadeTicks=Math.Max(6,(int)Math.Ceiling(.72/w.TickSeconds));
            recover=w.Tick+evadeTicks+(long)Math.Ceiling(.15/w.TickSeconds);
            Guard=Attack=0;
            return;
        }
        if(cmd.Action==FourGates.Move.Guard) {
            if(Guard!=cmd.Side) guardUp=w.Tick+(long)Math.Ceiling(.12/w.TickSeconds);
            Guard=cmd.Side; Attack=0;
        } else {
            Attack=cmd.Side; Guard=0;
        }
        expires=w.Tick+(long)Math.Ceiling(.45/w.TickSeconds);
    }
    static int ChooseRC(CombatSystem combat,World w,CharacterCold c,Disciple? d,Gate side) {
        var f=c.Fighter!; var body=c.Medical!; var stats=c.Stats!;
        var q=new AttackQuery{Category=f.TechniqueCategory,Skill=stats[f.WeaponSkill],
            UnarmedSkill=stats[S.MartialArts],Previous=-1,LeftArm=body.ArmWorks(true),
            RightArm=body.ArmWorks(false),WeaponLength=f.WeaponLength,Prone=body.Prone,
            Scale=body.ScaleK,Encumbrance=f.EncumbranceFactor};
        var all=combat.Techniques;
        int art=Techniques.Candidate(d,Strikes.Impact(side),f.Unarmed,w.Tick);
        if(art>=0) {
            int special=Techniques.Pick(all,art,q,.5f);
            if(special>=0) return special;
        }
        if(!f.Unarmed) return TechniqueChooser.ChooseAttack(Selection.For(all,Strikes.Impact(side)),q,.5f,out _);
        int choice=-1;
        for(int i=0;i<all.Count;i++) {
            var t=all[i];
            if(t.Disabled || t.IsBlock || t.IsDodge || t.IsProne || q.UnarmedSkill<t.MinSkill ||
               q.UnarmedSkill>t.MaxSkill || q.Encumbrance>t.MaxEncumbrance) continue;
            bool ok=side switch {
                Gate.Overhead=>q.UnarmedSkill>=30 && (t.AnimName=="flykick" || t.AnimName=="megakick" && q.UnarmedSkill>=45),
                Gate.Thrust=>q.UnarmedSkill>=5 && t.AnimName=="kicklow",
                _=>body.ArmWorks(side==Gate.Left) && t.AnimName is "badpunch" or "shoteiL" or "ma 2strike" or "ma chudan"
            };
            if(ok && (choice<0 || all[choice].MinSkill<t.MinSkill)) choice=i;
        }
        if(choice>=0 && side==Gate.Right) {
            var mirror="rc2-right-"+all[choice].StringId;
            for(int i=0;i<all.Count;i++) if(all[i].StringId==mirror) return i;
        }
        return choice;
    }
    // Scan again for each impact point, so a target can move in or out during windup.
    // The nearest eligible victim is the primary for native skill/quest credit.
    int Contacts(World w,int self,ref CombatSlot s,float reach,EffectBuffer? effects) {
        var table=w.Characters; var prev=table.Previous; var from=prev[self].Position;
        var us=table.Cold(self)!; int count=0;
        float nearest=float.PositiveInfinity;
        s.TargetSlot=-1; s.TargetGeneration=0;
        var partner=PairOf(Owner) is {} match ? (match.A==Owner?match.B:match.A) : CharacterId.None;
        for(int i=0;i<prev.Length;i++) {
            if(!partner.IsNone && partner.Slot!=i) continue;
            if(i==self || !prev[i].Alive || prev[i].Dormant) continue;
            var delta=prev[i].Position-from;
            if(Math.Abs(delta.Y)>12) continue;
            delta.Y=0; float sq=delta.LengthSquared();
            if(sq<.01f || sq>reach*reach || Vector3.Dot(aim,delta)<.65f*MathF.Sqrt(sq)) continue;
            if(table.Cold(i) is not {Departed:false,Medical:{Dead:false,Incapacitated:false},Fighter:not null} other ||
                (partner.IsNone && (other.IsPlayer ||
                us.SquadId>=0 && us.SquadId==other.SquadId || !other.CarriedBy.IsNone ||
                InEncounter(table.IdOf(i)))) || CombatSystem.OtherFloor(w,self,from,i,prev[i].Position) ||
                !w.Walkability.LineOfSight(from,prev[i].Position)) continue;
            if(sq<nearest) {
                nearest=sq; s.TargetSlot=i; s.TargetGeneration=prev[i].Generation;
            }
            effects?.Emit(self,i,CombatSystem.BlowEffect,s.AttackSeq,new Vector3(s.AttackTech,0,0),s.NextBlow);
            count++;
        }
        return count;
    }
    internal bool ManualAct(CombatSystem combat,World w,int i,CharacterCold c,ref CombatSlot s,EffectBuffer effects) {
        long tick=w.Tick;
        if(!Drawn || InEncounter(Owner) && !ReferenceEquals(effects,PairOf(Owner)!.Blows)) return false;
        if(s.Down || tick<s.StunUntil || CharacterFacts.GettingUp(c,tick) ||
           c.Medical is not {Incapacitated:false,Prone:false} || !c.CarriedBy.IsNone ||
           c.Fighter is not {CanAttack:true,IsAnimal:false} f) {
            Attack=Guard=committed=dodge=0;
            return false;
        }
        int now=(int)tick;
        if(dodge!=0) {
            if(Evading(tick)) {
                s.ReactTech=TechniqueChooser.ChooseReaction(combat.Techniques,f.TechniqueCategory,false,false,4,0,100,0,.5f,false);
                s.ReactStart=(int)evadeStart; s.ReactTicks=evadeTicks;
                return true;
            }
            dodge=0; s.ReactTech=-1;
        }
        if(committed!=0 && (s.AttackSeq!=armedSequence || s.AttackTech<0 || wasFists!=f.Unarmed || now>=s.AttackEnd)) {
            if(s.AttackSeq==armedSequence) { s.AttackTech=-1; s.NextBlow=0; s.TargetSlot=-1; }
            committed=0; poseClip=null;
            recover=tick+(long)Math.Ceiling(.15/w.TickSeconds);
            return true;
        }
        if(committed==0 && Attack!=0 && tick>=recover) {
            var side=Attack; Attack=0;
            int pick=ChooseRC(combat,w,c,Trained(w,Owner),side);
            if(pick<0) {
                ShowContact(w,f.Unarmed && side==Gate.Overhead?"HIGH KICK  30":f.Unarmed && side==Gate.Thrust?"LOW KICK  5":"UNAVAILABLE");
                return true;
            }
            var t=combat.Techniques[pick];
            committed=side; wasFists=f.Unarmed;
            stoodThrust=!f.Unarmed && side==Gate.Thrust && t.StringId.StartsWith("four-gates-");
            poseClip=stoodThrust?"thrust":t.StringId.StartsWith("rc2-right-")?t.AnimName:null;
            s.ReactTech=-1; s.Ranged=false;
            armedSequence=++s.AttackSeq; s.AttackTech=s.LastTech=pick;
            s.AttackStart=now; s.AttackFrom=w.Characters.Previous[i].Position;
            float rate=Math.Max(.05f,combat.AttackRate(w,i,c));
            float tuned=stoodThrust?.95f:t.AnimName switch {"heavy swing" or "bigchopv2"=>1.2f,"chop left-3"=>.8f,_=>0};
            s.AttackTicks=tuned>0?Math.Max(2,(int)Math.Ceiling(tuned/(rate*Math.Max(.1f,t.AnimSpeedMult)*w.TickSeconds))):
                RC2Act.Length(combat,t,rate,w.TickSeconds,c);
            s.AttackEnd=now+s.AttackTicks+1; s.NextBlow=1; s.LastOutcome=BlowOutcome.Missed;
            s.AttackSkill=CombatSystem.AttackSkill(w,i)??c.Stats![f.WeaponSkill];
            Contacts(w,i,ref s,Math.Max(f.WeaponLength,20),null);
        }
        if(committed==0) return false;
        var tech=combat.Techniques[s.AttackTech];
        while(s.NextBlow>0 && now-s.AttackStart>=MathF.Ceiling((stoodThrust?.48f/.95f:tech.StrikeProgress(s.NextBlow))*s.AttackTicks)) {
            float reach=f.Unarmed?(committed is Gate.Left or Gate.Right?11.5f:17f)*c.Medical.ScaleK:f.WeaponLength;
            if(Contacts(w,i,ref s,reach,effects)==0) ShowContact(w,"MISS");
            s.Thrown++;
            s.NextBlow=s.NextBlow<tech.Blows?s.NextBlow+1:0;
        }
        return true;
    }
}

#if COMBAT_LAB
[HarmonyPatch(typeof(CombatSystem),"ActOne")]
static class RC2Act
{
    internal delegate int ClipTicks(CombatSystem combat,CombatTechnique tech,float rate,float dt,CharacterCold c);
    internal static readonly ClipTicks Length=AccessTools.Method(typeof(CombatSystem),"Ticks").CreateDelegate<ClipTicks>();
    static bool Prefix(CombatSystem __instance,World __0,int __1,CharacterCold __2,ref CombatSlot __3,EffectBuffer __6) =>
        !ManualFeet.Owns(__0,__1) || !__0.SystemOf<Path>()!.ManualAct(__instance,__0,__1,__2,ref __3,__6);
}

// Borrow the nav agent's direct steering for this step only. Giving an actual
// move task disengages a target and erases the attack slot. The agent still
// handles acceleration, speed caps, water, body collision and terrain.
[HarmonyPatch(typeof(MovementSystem),"MoveCharacter")]
static class RC2Walk {
    readonly record struct Saved(bool Active,byte Task,ushort Flags,Vector2 Goal,float Time,float Speed,bool Direct);
    static void Prefix(World __0,int __1,ref CharacterHot __4,CharacterCold __5,out Saved __state) {
        __state=default;
        if(__0.SystemOf<Path>() is not {} p) return;
        bool closing=p.Approach(__0,__1,out var approach);
        if(!closing && (!p.Drawn || p.Owner.Slot!=__1 || p.Owner.IsNone || !__0.Characters.IsAlive(p.Owner))) return;
        if(__5.Medical is not {Incapacitated:false,Prone:false} ||
           __5.IsImprisoned || !__5.CarriedBy.IsNone || __5.StaggeredUntil>__0.Tick || CharacterFacts.GettingUp(__5,__0.Tick) ||
           __0.SystemOf<CombatSystem>()?.StateOf(__0.Characters.IdOf(__1)).StunUntil>__0.Tick) return;
        var dir=closing?approach:__0.Tick<p.strideUntil && !p.Evading(__0.Tick)?p.stride:default;
        if(dir==default && p.committed==0 && p.Guard==0 && !p.Evading(__0.Tick)) return;
        if(__4.Task!=(byte)CharacterTask.Idle && __4.Task!=(byte)CharacterTask.Attack) return;
        __state=new(true,__4.Task,__4.Flags,__4.Goal,__5.FollowPathTime,__5.FollowSpeed,__5.FollowDirect);
        __4.Task=(byte)CharacterTask.Follow;
        __4.Flags=(ushort)(__4.Flags & ~(ushort)MoveFlags.AnyPath);
        __4.Goal=new Vector2(__4.Position.X,__4.Position.Z)+dir*28;
        // Short combat steps. Keep injury and equipment limits and allow normal running after R.
        __5.FollowPathTime=0;
        __5.FollowSpeed=Math.Min(__4.MaxSpeed,__4.WalkSpeed>0?__4.WalkSpeed:15f);
        __5.FollowDirect=true;
    }
    static void Postfix(ref CharacterHot __4,CharacterCold __5,Saved __state) {
        if(!__state.Active) return;
        __4.Task=__state.Task; __4.Flags=__state.Flags; __4.Goal=__state.Goal;
        __5.FollowPathTime=__state.Time; __5.FollowSpeed=__state.Speed; __5.FollowDirect=__state.Direct;
    }
}

[HarmonyPatch(typeof(CombatSystem),nameof(CombatSystem.Move))]
static class RC2Feet {
    static void Postfix(World __0,Partition __1) {
        if(__0.SystemOf<Path>() is not {Drawn:true} p || p.Owner.IsNone) return;
        int i=p.Owner.Slot;
        if(i<__1.Start || i>=__1.End || !__0.Characters.IsAlive(p.Owner)) return;
        bool dodge=p.Evading(__0.Tick);
        if(__0.Characters.Cold(i) is not {Medical:{Incapacitated:false,Prone:false}} c ||
           c.StaggeredUntil>__0.Tick || CharacterFacts.GettingUp(c,__0.Tick)) return;
        ref var body=ref __0.Characters.Next[i];
        body.Yaw=MathF.Atan2(p.aim.X,p.aim.Z);
        if(!dodge) return;
        var dir=new Vector2(p.aim.X,p.aim.Z);
        var right=new Vector2(-dir.Y,dir.X);
        dir=p.dodge switch {Gate.Left=>-right,Gate.Right=>right,Gate.Thrust=>-dir,_=>dir};
        float progress=(__0.Tick-p.evadeStart)/(float)p.evadeTicks;
        float travel=MathF.Sin(progress*MathF.PI)*15/p.evadeTicks;
        var walk=__0.Walkability;
        var delta=walk.Slide(body.Position,dir*travel,CombatSteering.Radius(__0.Characters.Cold(i)));
        float x=body.Position.X+delta.X,z=body.Position.Z+delta.Y;
        if(walk.IsWalkable(x,z,body.Position.Y)) body.Position=new(x,walk.GroundHeight(x,z,body.Position.Y),z);
    }
}

#else
static class RC2Act {
    internal delegate int ClipTicks(CombatSystem combat,CombatTechnique tech,float rate,float dt,CharacterCold c);
    internal static readonly ClipTicks Length=AccessTools.Method(typeof(CombatSystem),"Ticks").CreateDelegate<ClipTicks>();
}
#endif
