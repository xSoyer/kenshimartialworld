using System;
using System.Collections.Generic;
using System.Numerics;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Movement;
using Meitou.Data.Gameplay.Combat;
using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;


namespace FourGates;

// Meitou 0.53: run the melee routines with private slots and a private
// effects buffer. Never publish a target to pursuit, crime or faction AI.
// The buffer is consumed locally, never passed to World.Apply.
static class FriendlyCombat {
    delegate DamagePacket PacketFn(CombatSystem c,World w,int i,CharacterCold attacker,CharacterCold defender,Fighter weapon,Fighter target,CombatTechnique tech,int blow);
    delegate void GainFn(CombatSystem c,World w,int a,int d,CharacterCold attacker,CharacterCold defender,XpEvent dealt,XpEvent? received,float damage,float xpScale=1);
    delegate void DodgeFn(CombatSystem c,World w,int d,CharacterCold defender,float attack,bool avoided,float xpScale=1);
    static readonly PacketFn Packet=AccessTools.Method(typeof(CombatSystem),"BlowPacket").CreateDelegate<PacketFn>();
    static readonly GainFn Gain=AccessTools.Method(typeof(CombatSystem),"GainCombatXp").CreateDelegate<GainFn>();
    static readonly DodgeFn Dodge=AccessTools.Method(typeof(CombatSystem),"DodgeXp").CreateDelegate<DodgeFn>();
    // Use the same incoming force as LandBlow for the Toughness comparison.
    // Never apply the packet to a body, armour, faction memory or crime system.
    internal static void Train(CombatSystem combat,World w,int a,int d,CombatTechnique tech,int blow,BlowOutcome outcome,float skill) {
        var ac=w.Characters.Cold(a)!;
        var dc=w.Characters.Cold(d)!;
        if(outcome==BlowOutcome.Hit) {
            var packet=Packet(combat,w,a,ac,dc,ac.Fighter!,dc.Fighter!,tech,blow);
            Gain(combat,w,a,d,ac,dc,XpEvent.HitDealt,XpEvent.HitTaken,packet.Cut+packet.Blunt+packet.Pierce+packet.Stun);
            if(dc.Fighter!.Unarmed) Dodge(combat,w,d,dc,skill,false);
        } else if(outcome==BlowOutcome.Blocked)
            Gain(combat,w,a,d,ac,dc,XpEvent.GlancingHit,XpEvent.Defended,0);
        else if(outcome==BlowOutcome.Dodged) {
            Gain(combat,w,a,d,ac,dc,XpEvent.GlancingHit,null,0);
            Dodge(combat,w,d,dc,skill,true);
        }
    }
    // Only this match sees its sparring slots. Never replace the live combat
    // read buffer or submit its reaction XP effects a second time.
    static readonly AccessTools.FieldRef<CombatSystem,CombatSlot[]> Read=AccessTools.FieldRefAccess<CombatSystem,CombatSlot[]>("_read");
    static readonly System.Reflection.MethodInfo CloneSystem=AccessTools.Method(typeof(object),"MemberwiseClone");
    static readonly System.Reflection.MethodInfo React=AccessTools.Method(typeof(CombatSystem),"StartDefence");
    static readonly System.Reflection.ConstructorInfo Incoming=AccessTools.Constructor(AccessTools.Inner(typeof(CombatSystem),"IncomingBlow"),
        new[]{typeof(int),typeof(int),typeof(int),typeof(float),typeof(int)});
    internal delegate float ProgressFn(CombatSystem c,in CombatSlot s,int now);
    internal static readonly ProgressFn Progress=AccessTools.Method(typeof(CombatSystem),"SwingProgress").CreateDelegate<ProgressFn>();
    internal static CombatSystem Isolate(CombatSystem system,int last) {
        var copy=(CombatSystem)CloneSystem.Invoke(system,null)!;
        Read(copy)=new CombatSlot[last+1];
        return copy;
    }
    internal static void Reaction(CombatSystem local,World w,CharacterId id,CharacterId foe,ref CombatSlot slot,
        CombatSlot attack,float progress,int impact,EffectBuffer effects) {
        Read(local)[foe.Slot]=attack;
        Read(local)[id.Slot]=slot;
        var incoming=Incoming.Invoke([foe.Slot,attack.AttackSeq,attack.NextBlow,progress,impact]);
        object?[] args=[w,id.Slot,slot,w.Characters.Cold(id.Slot),Rng.Key(id),(int)w.Tick,w.TickSeconds,effects,incoming,false,false];
        React.Invoke(local,args);
        slot=(CombatSlot)args[2]!;
    }
    internal delegate void StartFn(CombatSystem c,World w,int i,ref CombatSlot slot,CharacterCold cold,ulong key,int now,float dt,EffectBuffer effects,bool given,float incoming);
    internal delegate bool SwingFn(CombatSystem c,World w,int i,ref CombatSlot slot,CharacterCold cold,int now,float incoming,bool fighting,EffectBuffer effects);
    internal delegate void EndFn(CombatSystem c,ref CombatSlot slot,int now,float dt);
    internal delegate void HashFn(ref CombatSlot slot,ref StateHasher hash);
    internal static readonly StartFn Start=AccessTools.Method(typeof(CombatSystem),"StartAttack").CreateDelegate<StartFn>();
    internal static readonly SwingFn Swing=AccessTools.Method(typeof(CombatSystem),"SwingOn").CreateDelegate<SwingFn>();
    internal static readonly EndFn End=AccessTools.Method(typeof(CombatSystem),"SwingEnd").CreateDelegate<EndFn>();
    internal static readonly HashFn Hash=AccessTools.Method(typeof(CombatSlot),"Hash").CreateDelegate<HashFn>();
    internal static readonly AccessTools.FieldRef<EffectBuffer,List<Effect>> Items=AccessTools.FieldRefAccess<EffectBuffer,List<Effect>>("_items");
}

sealed partial class Path : IExperienceFilter {
    // Only scale the native contact awards while resolving this practice blow.
    // Movement, real injuries and attacks from outsiders retain their own rates.
    PointMatch? trainingContact;
    // Snapshot just the two participants' combat skills for this contact. The
    // filter reads earlier gains in the same native award without mutating state.
    static float ContactDelta(PointMatch m,CharacterId id,CharacterStats stats,bool capture=false) {
        var skills=Realm.CombatStats;
        int offset=id==m.A?0:skills.Length;
        float total=0;
        for(int i=0;i<skills.Length;i++) {
            float value=stats.Stored(skills[i]);
            if(!float.IsFinite(value))continue;
            if(capture)m.ContactBase[offset+i]=value;
            else total+=Math.Max(0,value-m.ContactBase[offset+i]);
        }
        return total;
    }
    float IExperienceFilter.Gain(World w,in ExperienceGain gain) {
        if(trainingContact is not {} m || (gain.Character!=m.A && gain.Character!=m.B)) return gain.Amount;
        bool focus=m.Kind==0 ?
            gain.Skill is S.MeleeDefence or S.Dodge :
            gain.Skill is S.MeleeAttack or S.MartialArts or S.Toughness;
        float left=Math.Min(m.ContactLimit,m.Budget-(gain.Character==m.A?m.EarnedA:m.EarnedB))-
            ContactDelta(m,gain.Character,w.Characters.Cold(gain.Character.Slot)!.Stats!);
        float rate=(gain.Cap-gain.Level)/gain.Cap;
        if(left<=0 || !float.IsFinite(rate) || rate<=0)return 0;
        return Math.Min(gain.Amount*(m.Kind==2 ? 1f : focus ? .2f : .1f),Math.Min(left,m.ContactLimit*.35f)/(rate*rate));
    }

    internal bool Approach(World w,int i,out Vector2 direction) {
        direction=default;
        if(bouts.Count==0 || PairOf(w.Characters.IdOf(i)) is not {Staging:false} m) return false;
        var id=w.Characters.IdOf(i);
        if(!InEncounter(id) || id==Owner || !Fit(w,id,true)) return false;
        var target=id==m.A?m.B:m.A;
        if(!w.Characters.IsAlive(target)) return false;
        var diff=At(w,target)-At(w,id);
        var planar=new Vector2(diff.X,diff.Z);
        if(w.Tick<m.End) {
            // During the opening salute, move the pair off the partner's seat.
            if(!m.StepFromSeat || m.End-w.Tick<1.6f/w.TickSeconds || planar.LengthSquared()<.01f)return false;
            direction=Vector2.Normalize(planar)*(id==m.B?1:-1);
            return id==m.B ? planar.LengthSquared()>6*6 : planar.LengthSquared()<13*13;
        }
        var s=m.Slot(id);
        if(s.AttackTech>=0 || s.ReactTech>=0 || planar.LengthSquared()<.01f)return false;
        if(w.Tick<m.BreakUntil) {
            // One measured step apart, then circle using the native nav agent.
            var forward=Vector2.Normalize(planar);
            var side=new Vector2(-forward.Y,forward.X)*((m.Left+m.Right)%2==0?1:-1);
            direction=planar.LengthSquared()<13*13?Vector2.Normalize(side-forward):side;
            return planar.LengthSquared()<17*17 && m.BreakUntil-w.Tick>.92f/w.TickSeconds;
        }
        if(planar.LengthSquared()<=9*9 || (m.Seconds>0 && w.Tick-m.Start>=m.Seconds/w.TickSeconds && m.Left!=m.Right))return false;
        direction=Vector2.Normalize(planar);
        return true;
    }
    void Fight(World w,CombatSystem combat,PointMatch m) {
        int now=(int)w.Tick;
        if(now-m.Start>120/w.TickSeconds) { EndMatch(w,m,true); return; }
        var delta=At(w,m.B)-At(w,m.A);
        delta.Y=0;
        if(delta.LengthSquared()<.001f) delta=Vector3.UnitZ;
        void Face(CharacterId id,Vector3 to) {
            if(id!=Owner || !Drawn) w.Characters.Next[id.Slot].Yaw=MathF.Atan2(to.X,to.Z);
        }
        Face(m.A,delta); Face(m.B,-delta);
        if(now<m.End) return;
        bool elapsed=m.Seconds>0 && now-m.Start>=m.Seconds/w.TickSeconds;
        if(elapsed && m.Left!=m.Right && m.One.AttackTech<0 && m.Two.AttackTech<0) {
            EndMatch(w,m,false);return;
        }
        var blows=FriendlyCombat.Items(m.Blows);
        blows.Clear();
        // Both participants advance every tick. A blocked or missed swing
        // uses the normal recovery time and never grants a free turn.
        void Step(CharacterId id,CharacterId foe) {
            ref var s=ref m.Slot(id);
            var c=w.Characters.Cold(id.Slot)!;
            if(s.ReactTech>=0 && now>=s.ReactStart+s.ReactTicks) s.ReactTech=-1;
            if(now<s.StunUntil) return;
            int seq=s.AttackSeq;
            if(id==Owner) {
                if(Drawn) ManualAct(combat,w,id.Slot,c,ref s,m.Blows);
            } else {
                var f=c.Fighter!;
                c.FistsDrawn=f.Unarmed;
                if(s.AttackTech>=0) {
                    FriendlyCombat.Swing(combat,w,id.Slot,ref s,c,now,-1,true,m.Blows);
                    FriendlyCombat.End(combat,ref s,now,w.TickSeconds);
                }
                if(s.AttackTech>=0 || s.ReactTech>=0 || now<m.BreakUntil) return;
                var other=m.Slot(foe);
                if(other.AttackTech>=0 && other.NextBlow>0) {
                    Defend(w,combat,m,id,foe,ref s,other);
                    return;
                }
                if(now<s.ReadyTick || elapsed && m.Left!=m.Right ||
                   delta.LengthSquared()>11*11 && (f.Unarmed || m.Seconds>0)) return;
                // Give the partner a chance to answer after recovery, even at low skill.
                // Bound the wait so a blocked approach cannot freeze both students.
                if(m.Kind<2 && !InOwner(m) && s.AttackSeq>other.AttackSeq &&
                   now-s.AttackEnd<2/w.TickSeconds) return;
                s.TargetSlot=foe.Slot; s.TargetGeneration=foe.Generation;
                s.Engaged=true;
                // A consensual practice swing may go on offense even with BLOCK
                // selected. Restore the player's order before returning to world AI.
                var orders=c.Orders;
                try {
                    if(m.Kind<2) c.Orders&=~Meitou.Simulation.Player.CharacterOrders.Block;
                    FriendlyCombat.Start(combat,w,id.Slot,ref s,c,Rng.Key(id),now,w.TickSeconds,m.Blows,given:false,incoming:-1);
                } finally { c.Orders=orders; }
                if(s.AttackTech<0) return;
            }
            if(seq!=s.AttackSeq) m.Exchange++;
        }
        // Initiative when both are ready is weighted by current attack skill.
        float SkillOf(CharacterId id)=>Math.Max(1,CombatSystem.AttackSkill(w,id.Slot)??1);
        float left=SkillOf(m.A),right=SkillOf(m.B);
        bool first=Owner==m.A || Owner!=m.B && Roll(w,m,31)<left/(left+right);
        if(m.Seconds>0 && !InOwner(m) && m.One.AttackSeq!=m.Two.AttackSeq)
            first=m.One.AttackSeq<m.Two.AttackSeq;
        Step(first?m.A:m.B,first?m.B:m.A);
        Step(first?m.B:m.A,first?m.A:m.B);
        foreach(var hit in blows) {
            if(hit.Kind!=CombatSystem.BlowEffect) continue;
            var a=hit.Source==m.A.Slot?m.A:m.B;
            var d=a==m.A?m.B:m.A;
            if(hit.Source!=a.Slot || hit.Target!=d.Slot) continue;
            if(m.Kind<2 && m.Exam=="" && !m.Paid) {
                // Collect immediately before the first XP-bearing contact. A cancelled
                // walk costs nothing and stopping after a blow cannot refund practice.
                if(Trained(w,m.A) is not {} firstStudent || Trained(w,m.B) is not {} secondStudent) {
                    EndMatch(w,m,true); return;
                }
                if(SparBlocked(w,m.A,firstStudent,m.B,secondStudent,m.Kind) is {} shortage) {
                    EndMatch(w,m,true); w.BoutNews(m.A,m.B,shortage); return;
                }
                int cost=SparCost(m.Kind);
                firstStudent.Qi-=cost; secondStudent.Qi-=cost; m.Paid=true;
            }
            Touch(w,combat,m,a,d,hit);
            if(m.Seconds==0 && (m.Left>=m.Goal || m.Right>=m.Goal)) { EndMatch(w,m,false);return; }
        }
    }
    void Defend(World w,CombatSystem combat,PointMatch m,CharacterId id,CharacterId foe,ref CombatSlot s,CombatSlot attack) {
        if(s.ReactedSlot==foe.Slot && s.ReactedSeq==attack.AttackSeq && s.ReactedBlow==attack.NextBlow) return;
        var tech=combat.Techniques[attack.AttackTech];
        int impact=attack.AttackStart+(int)MathF.Ceiling(tech.StrikeProgress(attack.NextBlow)*attack.AttackTicks);
        if(w.Tick<s.DefendReadyTick || attack.AttackTicks<=0) return;
        float progress=FriendlyCombat.Progress(combat,in attack,(int)w.Tick);
        if(progress<CombatTuning.DefenceStartProgress || progress>=1) return;
        m.Reactions??=FriendlyCombat.Isolate(combat,Math.Max(id.Slot,foe.Slot));
        FriendlyCombat.Reaction(m.Reactions,w,id,foe,ref s,attack,progress,impact,m.Blows);
        // A fast block can finish before the sword lands. Time the animation
        // already chosen by Meitou so the contact falls in its guarding half.
        if(s.ReactTech>=0 && combat.Techniques[s.ReactTech].IsBlock && s.ReactTicks>=3)
            s.ReactStart=impact-((int)(HitOutcomes.BlockProgress*s.ReactTicks)+1);
    }
    void Touch(World w,CombatSystem combat,PointMatch m,CharacterId a,CharacterId d,Effect e) {
        ref var s=ref m.Slot(a);
        ref var r=ref m.Slot(d);
        var t=combat.Techniques[(int)e.Position.X];
        var prev=w.Characters.Previous;
        var delta=At(w,a)-At(w,d); delta.Y=0;
        int side=HitOutcomes.Facing(t.DirectionOf(e.Arg),HitOutcomes.Behind(At(w,a),At(w,d),prev[d.Slot].Yaw));
        var defender=w.Characters.Cold(d.Slot)!.Fighter!;
        var outcome=BlowOutcome.Hit;
        if(d==Owner) {
            if(Drawn && Avoids(w.Tick)) outcome=BlowOutcome.Dodged;
            else if(Drawn && Blocking(w.Tick) && defender.CanBlock && (int)Guard==side &&
                Vector3.Dot(delta,aim)>=.5f*delta.Length()) outcome=BlowOutcome.Blocked;
        } else if(r.ReactTech>=0)
            outcome=HitOutcomes.Decide(combat.Techniques[r.ReactTech],(w.Tick-r.ReactStart)/(float)r.ReactTicks,side);
        if(m.Kind==2 && outcome is BlowOutcome.Dodged or BlowOutcome.Blocked) {
            if(d==m.A) m.DefendedA++; else m.DefendedB++;
        }
        s.LastOutcome=outcome;
        if(m.Exam=="") {
            var left=w.Characters.Cold(m.A.Slot)!.Stats!;
            var right=w.Characters.Cold(m.B.Slot)!.Stats!;
            if(m.Seconds>0) {
                ContactDelta(m,m.A,left,true);ContactDelta(m,m.B,right,true);
                trainingContact=m;
            }
            try { FriendlyCombat.Train(combat,w,a.Slot,d.Slot,t,e.Arg,outcome,s.AttackSkill); }
            finally { trainingContact=null; }
            if(m.Seconds>0) {
                m.EarnedA+=ContactDelta(m,m.A,left);
                m.EarnedB+=ContactDelta(m,m.B,right);
            }
        }
        if(outcome==BlowOutcome.Hit) {
            s.Landed++; r.Taken++;
            // One point per technique in practice. Practice contacts use reduced native XP.
            if(m.Seconds>0 || m.Kind<2) {
                ref int scored=ref (a==m.A?ref m.LeftScored:ref m.RightScored);
                if(scored==s.AttackSeq) return;
                scored=s.AttackSeq;
            }
            if(a==m.A) m.Left++; else m.Right++;
            if(m.Seconds>0)m.BreakUntil=Math.Max(s.AttackEnd,w.Tick)+(long)Math.Ceiling(1.2/w.TickSeconds);
            // Only tournament points need individual announcements. Timed bouts report the final score.
            if(m.Kind==3) w.BoutNews(m.A,m.B,m.Score);
        } else if(d==Owner) lastBlock=w.Tick+1;
        if(InOwner(m)) ShowContact(w,outcome==BlowOutcome.Hit?(a==Owner?"HIT":"TOUCHED"):
            outcome==BlowOutcome.Blocked?"BLOCK":"DODGE");
        if(outcome!=BlowOutcome.Dodged) w.Sounds?.Enqueue(new SoundEvent(
            outcome==BlowOutcome.Hit?SoundKind.Hit:SoundKind.Blocked,d,a,At(w,d),
            AttackerUnarmed:w.Characters.Cold(a.Slot)!.Fighter!.Unarmed));
    }
    CombatMove? EncounterPose(World w,CharacterId id,long tick) {
        if(PairOf(id) is not {Staging:false} m || w.SystemOf<CombatSystem>() is not {} c) return null;
        var s=m.Slot(id);
        if(s.AttackTech>=0 && tick<s.AttackEnd) return new CombatMove(c.Techniques[s.AttackTech],
            Math.Clamp((tick-s.AttackStart)/(float)s.AttackTicks,0,1));
        if(s.ReactTech>=0 && tick>=s.ReactStart && tick<s.ReactStart+s.ReactTicks) return new CombatMove(c.Techniques[s.ReactTech],
            Math.Clamp((tick-s.ReactStart)/(float)s.ReactTicks,0,1));
        return null;
    }
    Feedback? EncounterMarkers(World w) {
        if(PairOf(Owner) is not {} m || w.SystemOf<CombatSystem>() is not {} c) return null;
        var foe=Owner==m.A?m.B:m.A;
        var s=m.Slot(Owner);
        var incoming=Incoming(c,m.Slot(foe),Owner,w.Tick,false);
        var progress=s.AttackTech<0?0:Math.Clamp((w.Tick-s.AttackStart)/(float)s.AttackTicks,0,1);
        return new Feedback(Owner,committed,lastBlock,incoming==0?[]:[new Threat(foe,incoming)],true,
            w.Tick<contactUntil?contact:"",poseClip,progress);
    }
}
