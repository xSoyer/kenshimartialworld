using System;
using System.Linq;
using System.IO;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Data.Gameplay.Ai;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Data.Gameplay.Combat;
using Meitou.Data.Gameplay;

namespace FourGates;

// Never enqueue an attack on a friendly character. Even a zero-damage attack can
// generate an assault, collateral hits or fist damage in the normal combat loop.
sealed partial class Path
{
    internal const int LightCost=6,HardCost=12;
    static int SparCost(int kind)=>kind==0?LightCost:kind==1?HardCost:0;
    static string? SparBlocked(World w,CharacterId a,Disciple first,CharacterId b,Disciple second,int kind) {
        int cost=SparCost(kind);
        if(cost==0 || first.Qi>=cost && second.Qi>=cost)return null;
        bool low=first.Qi<cost;
        return $"{w.Characters.NameOf(low?a:b)} has {(low?first:second).Qi}/{cost} Qi. Both partners need {cost} Qi each.";
    }
    static int RoundSeconds(int kind)=>kind switch {0=>18,1=>36,2=>42,_=>0};
    const int InvitationRadius=100;
    const int BoutReach=20;
    sealed class PointMatch(CharacterId a,CharacterId b,int kind,int goal,long now) {
        public readonly CharacterId A=a,B=b;
        public readonly int Kind=kind,Goal=goal;
        public TrainingRecord? BeforeA,BeforeB;
        public int Left,Right,Exchange,Regroups,StrengthEdge,DefendedA,DefendedB;
        public int LeftScored=-1,RightScored=-1;
        public long Start=now,End=now;
        public bool Staging,Paid;
        public int Seconds=>Exam!="" || Kind==3 ? 0 : RoundSeconds(Kind);
        public long BreakUntil;
        public bool StepFromSeat;
        public float EarnedA,EarnedB;
        public float Budget=>Kind switch {0=>.05f,1=>.15f,_=>.30f};
        public float ContactLimit=>Kind switch {0=>.015f,1=>.025f,_=>.04f};
        public readonly float[] ContactBase=new float[2*Realm.CombatStats.Length];
        public RunningTask? Approach;
        public Meeting? WalkOut;
        public CombatSlot One=CombatSlot.Fresh(a.Generation), Two=CombatSlot.Fresh(b.Generation);
        public readonly EffectBuffer Blows=new();
        public CombatSystem? Reactions;
        public ref CombatSlot Slot(CharacterId id) {
            if(id==A) return ref One;
            return ref Two;
        }
        public string Exam="";

        public string Name=>Exam!=""?"Examination spar":Kind switch {0=>"Light spar",1=>"Hard spar",2=>"Challenge",_=>"Tournament"};
        public string Score=>$"{Name}   {Left} - {Right}   /   "+(Seconds>0?$"{Seconds}s round":$"First to {Goal}");
    }
    // Only the tournament has a shared ring. Ordinary pairs own independent
    // slots and buffers. Simulation and hashing always follow creation order.
    PointMatch? match;
    readonly List<PointMatch> bouts=new();
    readonly Dictionary<CharacterId,PointMatch> byFighter=new();
    PointMatch? PairOf(CharacterId who)=>byFighter.GetValueOrDefault(who);
    void StartPair(PointMatch pair) {
        bouts.Add(pair);
        byFighter.Add(pair.A,pair);
        byFighter.Add(pair.B,pair);
        if(pair.Kind==3) match=pair;
    }
    bool FreeForBout(World w,CharacterId id,bool examApproach=false) {
        if(draw is {} tree && w.Characters.IsAlive(id) && w.Characters.Cold(id.Slot) is {} entrant &&
           !entrant.LastingId.IsNone && Array.IndexOf(tree.Slots,entrant.LastingId.Value,tree.Index*2)>=0) return false;
        if(Player(w,id)) return true;
        if(!w.Characters.IsAlive(id) || w.Characters.Cold(id.Slot) is not {} c ||
           c.Guarding || c.Fleeing || c.ActionWork!=null || AssignedWork(c) || c.Ai?.Behaviour==AiBehaviour.Sleep) return false;
        if(residents.TryGetValue(id,out var sentry) && !sentry.WatchCover.IsNone)
            return WatchSafe(w,id,c,sentry);
        return c.Running is not {} job || job.Source==TaskSource.Goal &&
            (RestRow(job.Row) || job.Row==DrillRow || examApproach && job.Row==TaskType.MoveCusOrdered ||
             job.Row==TaskType.StandAtGuardNodeHomebuilding && IsHallTutor(c.RecordId));
    }
    // Native lunges and dodges otherwise accumulate metres of displacement on
    // stationary point fighters. Never suppress walking, a real hit or pursuit.
    [HarmonyLib.HarmonyPatch(typeof(AnimationSystem),"Relocate")]
    static class RingFooting {
        static bool Prefix(World __0,int __1)=>__0.SystemOf<Path>()?.RingPose(__0,__1)!=true;
    }
    internal bool RingPose(World w,int slot) {
        if(PracticeFooting(w,slot)) return true;
        if(bouts.Count==0) return false;
        var id=w.Characters.IdOf(slot);
        if(PairOf(id) is not {Staging:false} || !Fit(w,id,true) ||
           (CharacterTask)w.Characters.Previous[slot].Task!=CharacterTask.Idle) return false;
        return EncounterPose(w,id,w.Tick)!=null;
    }
    CharacterId lethalSelf=CharacterId.None,lethalTarget=CharacterId.None;
    long lethalUntil;
    string Lethal(World w,CharacterId id,CharacterId? target) {
        if(InEncounter(id) || !Player(w,id) || !Fit(w,id)) return "Finish any training first.";
        var foe=target??Nearby(w,id,2);
        if(foe.IsNone || !Eligible(w,id,foe,2)) {
            lethalSelf=CharacterId.None;return "Choose an available martial rival in sight.";
        }
        if(Vector3.DistanceSquared(At(w,id),At(w,foe))>BoutReach*BoutReach) {
            lethalSelf=CharacterId.None;return "Stand beside your rival to confirm a lethal duel.";
        }
        string name=w.Characters.NameOf(foe);
        if(string.IsNullOrWhiteSpace(name)) return "Choose a named rival.";
        if(lethalSelf!=id || lethalTarget!=foe || w.Tick>lethalUntil) {
            lethalSelf=id; lethalTarget=foe; lethalUntil=w.Tick+(long)Math.Ceiling(10/w.TickSeconds);
            return $"Lethal challenge against {name}. Assault and death possible. Confirm within 10 seconds.";
        }
        lethalSelf=CharacterId.None;
        w.Defer(new AttackOrder([id],foe){Tick=w.Tick+1,Picked=true,Unprovoked=true});
        return "Real combat ordered against "+name;
    }
    readonly Dictionary<ulong,(int Meet,ulong First,ulong Second)> opponents=new();
    internal bool InEncounter(CharacterId id)=>byFighter.ContainsKey(id);
    void ResetEncounter() {invitations.Clear(); serial=0; ResetCircuit(); Ground=null; nextSurvey=0; welcomed.Clear(); match=null;bouts.Clear();byFighter.Clear();opponents.Clear();lethalSelf=lethalTarget=CharacterId.None;lethalUntil=0;}
    internal void WriteEncounter(BinaryWriter b) {
        b.Write(opponents.Count);
        foreach(var (k,v) in opponents) { b.Write(k); b.Write(v.Meet); b.Write(v.First); b.Write(v.Second); }
    }
    internal void ReadEncounter(BinaryReader b) {
        int count=b.ReadInt32();
        if(count<0 || count>100000) throw new InvalidDataException("Invalid tournament history.");
        opponents.Clear();
        for(int i=0;i<count;i++) {
            ulong id=b.ReadUInt64(); int meet=b.ReadInt32(); ulong first=b.ReadUInt64(),second=b.ReadUInt64();
            if(id==0 || first==0 || meet<0 || first==second || !opponents.TryAdd(id,(meet,first,second)))
                throw new InvalidDataException("Invalid tournament opponent.");
        }
    }
    void HashEncounter(ref StateHasher h) {
        HashCircuit(ref h); InvitationHash(ref h);
        foreach(var (k,v) in opponents) { h.Add(k); h.Add(v.Meet); h.Add(v.First); h.Add(v.Second); }
        h.Add(lethalSelf);h.Add(lethalTarget);h.Add(lethalUntil);h.Add(bouts.Count);
        foreach(var pair in bouts) HashPair(pair,ref h);
    }
    static void HashPair(PointMatch m,ref StateHasher h) {
        h.Add(m.Exam.Length); foreach(char c in m.Exam) h.Add((int)c);
        h.Add(m.A);h.Add(m.B);h.Add(m.Kind);h.Add(m.Goal);h.Add(m.Left);h.Add(m.Right);h.Add(m.Exchange);h.Add(m.LeftScored);h.Add(m.RightScored);h.Add(m.Regroups);
        h.Add(m.DefendedA); h.Add(m.DefendedB); h.Add(m.StrengthEdge); h.Add(m.StepFromSeat); h.Add(m.BreakUntil); h.Add(m.EarnedA); h.Add(m.EarnedB); h.Add(m.Start);h.Add(m.End);FriendlyCombat.Hash(ref m.One,ref h); FriendlyCombat.Hash(ref m.Two,ref h);
        h.Add(m.Paid); h.Add(m.Staging); h.Add(m.Approach!=null);
        h.Add(m.WalkOut!=null);
        if(m.WalkOut is {} spot) {
            h.Add(spot.A.X); h.Add(spot.A.Y); h.Add(spot.A.Z);
            h.Add(spot.B.X); h.Add(spot.B.Y); h.Add(spot.B.Z);
        }
    }
    bool Fit(World w,CharacterId id,bool live=false)=>w.Characters.IsAlive(id) && !w.Characters.Previous[id.Slot].Dormant &&
        w.Characters.Cold(id.Slot) is {Stats:not null,Fighter:{IsAnimal:false},Animal:null,Departed:false,
            IsImprisoned:false,SlaveState:not 1,Medical:{Incapacitated:false,Prone:false},OperateSite:null} &&
        (live ? !w.Characters.Cold(id.Slot)!.InCombat && w.Characters.Cold(id.Slot)!.CarriedBy.IsNone : Quiet(w,id)) && !instruction.ContainsKey(id) && !gathering.ContainsKey(id) && !lessons.ContainsKey(id) && !practice.ContainsKey(id);
    // Guarding alone covers an active bodyguard task, not a town watchman between patrols.
    static bool ProtectedStaff(CharacterCold c)=>!c.IsPlayer && (c.Guarding ||
        c.NpcClass is FundamentalType.LawEnforcement or FundamentalType.Military or FundamentalType.Trader or FundamentalType.Diplomat);
    bool Eligible(World w,CharacterId id,CharacterId foe,int kind,bool accepted=false,bool approaching=false) {
        if(id==foe || InEncounter(id) || InEncounter(foe) || !Fit(w,foe) || kind<3 && !FreeForBout(w,foe) || CrossClan(w,id,foe) && !accepted) return false;
        var target=w.Characters.Cold(foe.Slot)!;
        if(kind<2 && !Player(w,foe)) {
            if(target.Guarding || Trained(w,id) is not {Standing:>0,DantianDamage:<3,Injury:0} student ||
               Trained(w,foe) is not {Standing:>0,DantianDamage:<3,Injury:0} partner || student.SectId!=partner.SectId) return false;
        } else if(!accepted && Player(w,foe)!=(kind<2) || kind==3 && (ProtectedStaff(target) || ProtectedStaff(w.Characters.Cold(id.Slot)!))) return false;
        if(kind>=2 && (Places(w)?.Relations.IsHostile(target.Faction,w.Characters.Cold(id.Slot)!.Faction)==true ||
            Trained(w,foe) is not {Rank:>0})) return false;
        if(kind==3) {
            var meet=Meet(w);
            var host=InternalHost(w,meet.number);
            if(!MayCompete(w,Trained(w,id),host) || !MayCompete(w,Trained(w,foe),host)) return false;
            var entrant=w.Characters.Cold(id.Slot)!;
            if(!CanFace(entrant.LastingId.Value,target.LastingId.Value,meet.number) ||
               !CanFace(target.LastingId.Value,entrant.LastingId.Value,meet.number) ||
               Trained(w,foe) is {} rival && rival.Event==meet.number && rival.Round is <0 or 3) return false;
        }
        return kind==3 && Vector3.DistanceSquared(At(w,id),At(w,foe))>400 ?
            (CharacterTask)w.Characters.Previous[foe.Slot].Task==CharacterTask.Idle :
            approaching || w.Walkability.LineOfSight(At(w,id),At(w,foe));
    }
    bool CanFace(ulong fighter,ulong rival,int meet)=>!opponents.TryGetValue(fighter,out var prior) ||
        prior.Meet!=meet || (rival!=prior.First && rival!=prior.Second);
    CharacterId Nearby(World w,CharacterId id,int kind,int seat=0) {
        CharacterId best=CharacterId.None;
        float gap=kind==3?400*400:120*120;
        for(int i=0;i<w.Characters.HighWater;i++) {
            ref readonly var at=ref w.Characters.Previous[i];
            if(!at.Alive || i==id.Slot) continue;
            float dist=Vector3.DistanceSquared(at.Position,At(w,id));
            if(dist>=gap) continue;
            var other=w.Characters.IdOf(i);
            if(Player(w,other) && !NetworkCommands.Controls(w,seat,other)) continue;
            if(!Eligible(w,id,other,kind)) continue;
            gap=dist; best=other;
        }
        return best;
    }
    internal string[] EncounterView(World w,CharacterId id,Disciple d) {
        var meet=Meet(w);
        string round=d.Event!=meet.number || d.Event<0?"Three rounds / one entry":d.Round switch {
            -1=>"Eliminated",-2=>"2nd place",-3=>"3rd place",3=>"Champion",_=>$"Round {d.Round+1} of 3"};
        if(PairOf(id) is {} m) {
            return new[]{w.Characters.NameOf(m.A)+" vs "+w.Characters.NameOf(m.B),m.Score,meet.text,round};
        }
        return new[]{"Choose an idle fighter. You will walk into reach.","Right-click a squadmate, sect peer or practitioner.",meet.text,round};
    }
    string Challenge(World w,CharacterId id,Disciple d,CharacterId foe)=>BeginMatch(w,id,d,2,foe);
    internal string EncounterAction(World w,CharacterId id,Disciple d,int action,CharacterId? target=null,int seat=0) {
        if(action!=4 && target is {} who && Player(w,who) && !NetworkCommands.Controls(w,seat,who)) return "Choose a squadmate you control.";
        if(action==5) return Lethal(w,id,target);
        lethalSelf=CharacterId.None;
        if(action==4) {
            if(!InEncounter(id) && match==null && draw is {} tree && FindGuest(w,tree.Left)==id) {
                CloseDraw(w);
                return "Released the draw.";
            }
            if(!InEncounter(id)) return "No active bout.";
            EndMatch(w,PairOf(id)!,true);
            return "Bout stopped.";
        }
        if(action is <0 or >3) return "Unknown bout.";
        if(InEncounter(id)) return "Finish the current bout first.";
        if(action==3) return EnterCircuit(w,id,d);
        return BeginMatch(w,id,d,action,target??Nearby(w,id,action,seat));
    }
    bool ExaminationPair(World w,CharacterId id,CharacterId other,string sect) {
        if(!w.Characters.IsAlive(id) || !w.Characters.IsAlive(other) || !Player(w,id) || Player(w,other) ||
            Trained(w,id) is not {Standing:0,DantianDamage:<3,Injury:0} a || a.ApplicantSect!=sect ||
            Trained(w,other) is not {NpcGrade:1,DantianDamage:<3,Injury:0} b || b.SectId!=sect ||
            w.Characters.Cold(other.Slot) is not {} junior || ProtectedStaff(junior) ||
            Places(w) is not {} map || map.Relations.IndexOf(sect)!=junior.Faction) return false;
        int player=w.Characters.Cold(id.Slot)!.Faction;
        return !map.Relations.IsHostile(junior.Faction,player) && !map.Relations.IsHostile(player,junior.Faction);
    }
    string ExaminationSpar(World w,CharacterId id,Disciple d,CharacterId officer,int faction) {
        if(!Fit(w,id)) return "Stand still and recover before sparring.";
        if(InEncounter(id)) return "A bout is underway. Wait or request supervised training.";
        CharacterId partner=CharacterId.None;
        float closest=float.PositiveInfinity;
        foreach(var (other,r) in residents) {
            if(other==officer || InEncounter(other) || !FreeForBout(w,other,true) || r.Faction!=faction || r.D.NpcGrade!=1 ||
               !ExaminationPair(w,id,other,d.ApplicantSect) || !Fit(w,other) ||
               !IdleAt(w,other,At(w,officer),100) || !w.Walkability.LineOfSight(At(w,id),At(w,other))) continue;
            float gap=Vector3.DistanceSquared(At(w,id),At(w,other));
            if(gap<closest) { closest=gap; partner=other; }
        }
        if(partner.IsNone) return "No Outer Disciple is free nearby. Request supervised training instead.";
        return BeginMatch(w,id,d,0,partner,d.ApplicantSect);
    }
    string BeginMatch(World w,CharacterId id,Disciple d,int kind,CharacterId foe,string exam="",bool accepted=false) {
        if(InEncounter(id) || InEncounter(foe) || kind==3 && this.match!=null) return "Finish the current bout first.";
        if(kind<3 && !FreeForBout(w,id)) return "Finish current work first.";
        if(!Fit(w,id) || w.SystemOf<CombatSystem>()==null) return "Stand still, healthy and out of combat.";
        var meet=Meet(w);
        Vector3 site=default;
        if(kind==3) {
            var host=InternalHost(w,meet.number);
            if(!MayCompete(w,d,host)) return host!.Name+" competition. Members in good standing only.";
            if(!meet.open || !TournamentSite(w,out site)) return "Visit the host city. "+meet.text;
            if(Vector3.DistanceSquared(At(w,id),site)>625) return "Approach tournament ground / "+Bearing(site-At(w,id));
            if(d.Event==meet.number && d.Round is <0 or 3) return "Already competed in this meet.";
            if(completedMeet==meet.number) return "This meet is complete.";
            if(draw is {} tree && tree.Meet==meet.number &&
               (id!=FindGuest(w,tree.Left) || foe!=FindGuest(w,tree.Right))) return CallPair(w,tree);
        }
        if(exam!="" && (kind!=0 || !ExaminationPair(w,id,foe,exam) || !Fit(w,foe)))
            return "Your partner is unavailable. Request supervised training.";
        bool detour=false;
        if(kind<3 && exam=="" && !foe.IsNone && w.Characters.IsAlive(foe) && Player(w,id)) {
            var name=w.Characters.NameOf(foe);
            if(!Fit(w,foe)) return name+" must be stationary, awake and free of other training.";
            if(!FreeForBout(w,foe)) return name+(w.Characters.Cold(foe.Slot)?.Running?.Row==TaskType.StandAtGuardNodeHomebuilding
                ?" is on guard duty.":" is unavailable. Try during a break.");
            if(kind<2 && !Player(w,foe)) {
                if(d.Injury>0 || d.DantianDamage>=3) return "Recover from internal injury before sparring with sect members.";
                if(Trained(w,foe) is {Injury:>0} or {DantianDamage:>=3})return name+" needs to recover before sparring.";
            }
            // Let native pathfinding negotiate benches. The bout itself still
            // requires clear sight after the approach and on every exchange.
            detour=!w.Walkability.LineOfSight(At(w,id),At(w,foe));
        }
        if(foe.IsNone || (exam=="" && !Eligible(w,id,foe,kind,accepted,detour)))
            return kind<2?"Choose a free squadmate or healthy sect peer.":kind==3?"No eligible contestant nearby. Try later while the meet is open. Guards cannot enter.":"Find a peaceful, idle martial rival nearby.";
        var delta=At(w,foe)-At(w,id);
        bool staging=kind==3 && (delta.LengthSquared()>400 || Vector3.DistanceSquared(At(w,foe),site)>625) || exam!="" && delta.LengthSquared()>400;
        bool walkIn=detour || kind<3 && exam=="" && delta.LengthSquared()>BoutReach*BoutReach;
        if(walkIn && (!Player(w,id) || delta.LengthSquared()>InvitationRadius*InvitationRadius))
            return "Approach "+w.Characters.NameOf(foe)+" / "+Bearing(delta);
        if(staging && Player(w,foe)) return "Both entrants must approach the ring.";
        if(staging) {
            var towardCentre=exam!=""?delta:site-At(w,id);
            var goal=At(w,id)+Vector3.Normalize(towardCentre.LengthSquared()>16?towardCentre:delta)*
                (towardCentre.LengthSquared()>225?9:4);
            if(w.SystemOf<MovementSystem>()==null || TaskStart.Walk(w,foe.Slot,new Vector2(goal.X,goal.Z),
                SpeedMode.Run,TaskType.MoveCusOrdered,TaskSource.Goal)!=StartResult.Started) return exam!=""?"Cannot reach you. Request supervised training.":"Rival cannot approach. Check the route.";
        }
        var rival=Trained(w,foe);
        if(rival==null) {
            var key=w.LastingIds.GetOrGive(foe);
            if(key.IsNone) return "No eligible opponent.";
            students[key.Value]=rival=Create(w,foe);
        }
        if(exam=="" && SparBlocked(w,id,d,foe,rival,kind) is {} shortage)return shortage;
        Meeting? meeting=null;
        if(kind<3 && exam=="" && NeedsGround(w,id,foe)) {
            meeting=Outside(w,id,foe,out string obstacle);
            if(meeting==null) return obstacle;
            walkIn=false;
        }
        RunningTask? approach=null;
        if(walkIn) {
            // Walk the initiator, never displace a partner or give a native attack order.
            var flat=new Vector2(delta.X,delta.Z);
            if(flat.LengthSquared()<1 || Math.Abs(delta.Y)>=BoutReach) return "Meet on the same floor.";
            var goal=detour?At(w,foe):At(w,foe)-new Vector3(flat.X,0,flat.Y)*(Math.Min(9,flat.Length()*.5f)/flat.Length());
            if(w.SystemOf<MovementSystem>()==null || TaskStart.Walk(w,id.Slot,goal,SpeedMode.Run,
                TaskType.MoveCusOrdered,TaskSource.Order)!=StartResult.Started ||
                (approach=w.Characters.Cold(id.Slot)!.Running)==null) return "No clear route to your partner.";
        }
        if(kind==3 && rival.Event!=meet.number) { rival.Event=meet.number; rival.Round=0; rival.Counter=false; }
        if(kind==3 && d.Event!=meet.number) { d.Event=meet.number;d.Round=0;d.Counter=false; }
        if(kind==2 && d.Challenger==w.Characters.Cold(foe.Slot)!.LastingId.Value) d.Challenger=0;
        var match=new PointMatch(id,foe,kind,kind switch {0=>2,1=>4,2=>3,_=>3+d.Round},w.Tick);
        // Lock relative quality at the bell. Native skill gains during this bout
        // must never turn an even match into a zero-credit win.
        match.StrengthEdge=CombatLevel(w.Characters.Cold(id.Slot),d)-CombatLevel(w.Characters.Cold(foe.Slot),rival);
        StartPair(match);
        match.Exam=exam;
        if(Player(w,id)) match.BeforeA=new(w,id,d);
        if(Player(w,foe)) match.BeforeB=new(w,foe,rival);
        if(InOwner(match)) { Attack=Guard=0; committed=dodge=0; poseClip=null; }
        match.End=w.Tick+(long)Math.Ceiling(2/w.TickSeconds);
        sitting.Remove(id); sitting.Remove(foe);
        if(meeting!=null) {
            match.WalkOut=meeting;
            match.Staging=true;
            match.End=w.Tick+(long)Math.Ceiling(75/w.TickSeconds);
            return "Walking to open ground with "+w.Characters.NameOf(foe)+". The round starts when both arrive.";
        }
        if(approach!=null) {
            match.Approach=approach;
            match.Staging=true;
            match.End=w.Tick+(long)Math.Ceiling(20/w.TickSeconds);
            return "Approaching "+w.Characters.NameOf(foe)+" for "+(kind==2?"a challenge.":"practice.");
        }
        if(staging) {
            match.Staging=true;
            match.End=w.Tick+(long)Math.Ceiling(45/w.TickSeconds);
            return w.Characters.NameOf(foe)+(exam!=""?" approaches for your exam. Stay here.":" approaches / stay at the tournament ground.");
        }
        return match.Score+" / "+w.Characters.NameOf(foe);
    }
    // 0..2 are active rounds. Terminal states are 3 (gold), -2 (silver),
    // -3 (bronze), and -1 (no prize, including all forfeits).
    internal static string SettleRound(World w,CharacterId entrant,Disciple d,bool won) {
        if(d.Round is <0 or >=3) return "";
        if(!won) d.GoldRun=0;
        if(won) { d.Contact(); d.Round++; }
        else d.Round=d.Round switch {2=>-2,1=>-3,_=>-1};
        var (place,cats,fame)=d.Round switch {
            3=>("1st",10000,15), -2=>("2nd",5000,8), -3=>("3rd",2500,4), _=>("",0,0)
        };
        if(cats==0) return "";
        if(w.SystemOf<Path>() is {} path && path.InternalHost(w,d.Event) is {} order && MayCompete(w,d,order)) {
            int merit=d.Round==3?12:d.Round==-2?8:4;
            d.Deeds+=merit; d.TermMerit+=merit;
            w.Notify(entrant,order.Name+" competition / +"+merit+" merit.");
        }
        if(d.Round==3) { d.Medals++; d.Champion(); }
        else if(d.Round==-2) d.Silver++;
        else d.Bronze++;
        d.EarnFame(fame);
        if(!Player(w,entrant)) {
            if(w.Characters.Cold(entrant.Slot)?.Inventory is {} bag && Places(w)?.Items is {} items)
                foreach(var stack in items.MoneyStacks(cats)) if(!bag.Add(stack)) break;
            return "";
        }
        var faction=w.Players.Of(w.Characters.Cold(entrant.Slot)!.Faction);
        if(faction!=null) faction.Money+=cats;
        else if(w.Players.Seats.Count==1) w.Player.Money+=cats;
        return $"{w.Characters.NameOf(entrant)} placed {place}  /  +{cats} cats  /  +{fame} fame";
    }
    void EndMatch(World w,PointMatch m,bool cancel) {
        if(!bouts.Remove(m)) return;
        m.WalkOut?.Stop(w,m.A,m.B);
        if(m.Approach!=null && w.Characters.IsAlive(m.A) &&
           ReferenceEquals(w.Characters.Cold(m.A.Slot)?.Running,m.Approach)) TaskStart.End(w,m.A.Slot,TaskEnd.Done);
        if(residents.TryGetValue(m.A,out var leftWatch))leftWatch.WatchCover=CharacterId.None;
        if(residents.TryGetValue(m.B,out var rightWatch))rightWatch.WatchCover=CharacterId.None;
        byFighter.Remove(m.A); byFighter.Remove(m.B);
        if(match==m) match=null;
        if(InOwner(m)) {
            // A buffered follow-up must not turn into an open-world assault.
            var facing=aim;
            Attack=Guard=0; ResetRC(); aim=facing;
            recover=w.Tick+(long)Math.Ceiling(.55/w.TickSeconds);
        }
        foreach(var id in new[]{m.A,m.B})
            if(w.Characters.IsAlive(id) && w.Characters.Cold(id.Slot) is {InCombat:false} c && id!=Owner) {
                c.DrawnWeapon=default; c.FistsDrawn=false;
            }
        if(cancel && m.WalkOut!=null) return; // No round began. The caller reports the obstruction.
        if(cancel || !w.Characters.IsAlive(m.A) || !w.Characters.IsAlive(m.B) ||
           Trained(w,m.A) is not {} a || Trained(w,m.B) is not {} b) {
            void Partial(CharacterId who,TrainingRecord? record) {
                if(record==null || !Player(w,who) || Trained(w,who) is not {} student) return;
                var delta=record.Gains(w,who,student);
                if(delta!="No gains at current limits.") w.Notify(who,w.Characters.NameOf(who)+" / Before interruption / "+delta);
            }
            Partial(m.A,m.BeforeA); Partial(m.B,m.BeforeB);
            if(m.Kind==3 && CrossClan(w,m.A,m.B)) {
                // A disconnect cannot forfeit the other player's entry or award prizes.
                if(draw!=null) CloseDraw(w);
                w.BoutNews(m.A,m.B,"Tournament pairing interrupted. Return to the ring to try again.");
            } else if(m.Kind==3 && m.Exchange>0 && w.Characters.IsAlive(m.A) && Trained(w,m.A) is {} entrant) {
                entrant.Round=-1; entrant.GoldRun=0;
                opponents.Remove(w.Characters.Cold(m.A.Slot)!.LastingId.Value);
                w.BoutNews(m.A,m.B,Player(w,m.A)?"Tournament forfeit. Return for the next meet.":"Tournament pairing interrupted.");
                if(draw!=null) CloseDraw(w);
            } else {
                if(m.Exam!="") w.BoutNews(m.A,m.B,"Exam interrupted. Try again or request supervised training.");
                else if(m.Kind==2 && (Player(w,m.A) || Player(w,m.B))) {
                    const string stopped="Challenge interrupted. No completion bonus. Stay close until the bout ends.";
                    if(Player(w,m.A)) Note(m.A,stopped);
                    if(Player(w,m.B)) Note(m.B,stopped);
                    w.BoutNews(m.A,m.B,stopped);
                } else if(m.Kind>=2 || Player(w,m.A) || Player(w,m.B)) w.BoutNews(m.A,m.B,"Bout interrupted.");
                if(m.Kind==3 && draw!=null && !Player(w,m.A)) CloseDraw(w);
            }
            return;
        }
        float priorA=a.CombatProgress, priorB=b.CombatProgress;
        a.ExamSpar(); b.ExamSpar();
        bool won=m.Left>m.Right;
        string prize="";
        if(m.Kind<=1) {
            // A free entry exam is a qualification, not a repeatable source of skill XP.
            if(m.Exam=="" && m.Paid) {
                int practice=m.Kind==1?2:1;
                Fundamentals(w,m.A,a,practice,restoreQi:false,worthy:m.StrengthEdge<=0);
                Fundamentals(w,m.B,b,practice,restoreQi:false,worthy:m.StrengthEdge>=0);
                if(a.Standing>0 && b.SectId==a.SectId && b.Standing>0 && a.DantianDamage<3 && b.DantianDamage<3) {
                    CreditService(w,m.A,a,0,true); CreditService(w,m.B,b,0,true);
                }
            }
        } else {
            // Full, scored bouts count as live practice for both fighters.
            // They are not hostile mission contacts or a source of extra risk relief.
            a.LearnFromBout(w.Characters.Cold(m.B.Slot)!.LastingId.Value,w.GameHours,m.StrengthEdge<=0,m.Kind==3,m.Kind==3?20:Disciple.ChallengeCredit(m.Left,m.Right,m.DefendedA,-m.StrengthEdge));
            b.LearnFromBout(w.Characters.Cold(m.A.Slot)!.LastingId.Value,w.GameHours,m.StrengthEdge>=0,m.Kind==3,m.Kind==3?20:Disciple.ChallengeCredit(m.Right,m.Left,m.DefendedB,m.StrengthEdge));
            if(m.Kind==2 && m.Exchange>0 && (won?a:b).Field.Kind==FieldDuty.Champion && (won?a:b).Rank<=(won?b:a).Rank)
                (won?a:b).Field.Count=1;
            JianghuBout(w,won?m.A:m.B,won?m.B:m.A);
            if(m.Kind==3) {
                var key=w.Characters.Cold(m.A.Slot)!.LastingId.Value;
                ulong rival=w.Characters.Cold(m.B.Slot)!.LastingId.Value;
                SettleRound(w,m.B,b,!won);
                if(b.Round==1) opponents[rival]=(b.Event,key,0);
                else if(b.Round==2) opponents[rival]=(b.Event,opponents.GetValueOrDefault(rival).First,key);
                else opponents.Remove(rival);
                prize=SettleRound(w,m.A,a,won);
                if(won) {
                    if(a.Round==1) opponents[key]=(a.Event,rival,0);
                    if(a.Round==2) opponents[key]=(a.Event,opponents.GetValueOrDefault(key).First,rival);
                }
                if(a.Round is <0 or 3) opponents.Remove(key);
                RecordWin(w,won?m.A:m.B,won?m.B:m.A);
            }
        }
        string result=m.Score+" / "+w.Characters.NameOf(won?m.A:m.B)+" wins"+
            (m.Kind==3 && (a.Round==3 || b.Round==3)?" the tournament!":"");
        if(m.Exam!="") result+=" / Practical exam passed. "+a.ExamStatus;
        if(m.Kind>=2 || Player(w,m.A)) w.BoutNews(m.A,m.B,result);
        if(prize!="") w.BoutNews(m.A,m.B,prize);
        void Report(CharacterId who,Disciple student,TrainingRecord? priorRecord) {
            if(priorRecord==null || !Player(w,who)) return;
            var gains=priorRecord.Gains(w,who,student);
            float prior=who==m.A?priorA:priorB;
            if(m.Exam=="" && student.NeedsPracticePoints && student.CombatProgress==prior) {
                if((who==m.A?m.StrengthEdge:-m.StrengthEdge)>0) gains+=" / Weaker opponent. No combat XP.";
                else if(m.Kind<=1) gains+=" / "+student.PracticeTip;
                else gains+=" / No more combat XP from this rival yet. Try another.";
            }
            Note(who,(who==m.A && prize!=""?prize:result)+" / "+gains);
            w.Notify(who,w.Characters.NameOf(who)+" / "+gains);
        }
        Report(m.A,a,m.BeforeA); Report(m.B,b,m.BeforeB);
    }
    bool InOwner(PointMatch m)=>Owner==m.A || Owner==m.B;
    static float Roll(World w,PointMatch m,int salt)=>
        (Rng.Mix(w.Seed^(ulong)(m.Start*131+m.Exchange*11+salt))&0xffffff)/16777216f;
    void EncounterTick(World w) {
        InvitationTick(w);
        // EndMatch removes exactly its own pair. Advance only if still present.
        for(int i=0;i<bouts.Count;) {
            var pair=bouts[i];
            TickPair(w,pair);
            if(i<bouts.Count && bouts[i]==pair) i++;
        }
    }
    // A tavern visitor otherwise reclaims their chair half-way to the door.
    // Pause only leisure seating while a willing participant is walking or fighting.
    [HarmonyLib.HarmonyPatch(typeof(AiSystem),"ActSeated")]
    static class LeaveChair {
        static bool Prefix(World __0,int __1,TaskType __4) =>
            !RestRow(__4) || __0.SystemOf<Path>() is not {} path ||
            !path.InEncounter(__0.Characters.IdOf(__1));
    }
    sealed record Meeting(Vector3 A,Vector3 B,RunningTask First,RunningTask Second) {
        static bool Owns(World w,CharacterId id,RunningTask task) =>
            w.Characters.Cold(id.Slot)?.Running is not {} current || ReferenceEquals(current,task);
        internal bool Valid(World w,CharacterId a,CharacterId b)=>Owns(w,a,First) && Owns(w,b,Second);
        internal bool Arrived(World w,CharacterId a,CharacterId b)=>
            Vector3.DistanceSquared(At(w,a),A)<=25 && Vector3.DistanceSquared(At(w,b),B)<=25;
        internal void Stop(World w,CharacterId a,CharacterId b) {
            void Release(CharacterId id,RunningTask task) {
                if(w.Characters.IsAlive(id) && ReferenceEquals(w.Characters.Cold(id.Slot)?.Running,task))
                    TaskStart.End(w,id.Slot,TaskEnd.Done);
            }
            Release(a,First); Release(b,Second);
        }
    }
    // Test the space between the two bodies as well as both feet. Only
    // query loaded actors. The native movement system owns route finding.
    static bool Occupied(World w,CharacterId a,CharacterId b,Vector3 x,Vector3 y) {
        var line=y-x;
        float len=Math.Max(.01f,line.LengthSquared());
        for(int i=0;i<w.Characters.HighWater;i++) {
            if(i==a.Slot || i==b.Slot || w.Characters.Previous[i].Dormant ||
               w.Characters.Cold(i) is not {Departed:false}) continue;
            var offset=w.Characters.Previous[i].Position-x;
            if((offset-line*Math.Clamp(Vector3.Dot(offset,line)/len,0,1)).LengthSquared()<36)return true;
        }
        return false;
    }
    static bool Indoors(World w,CharacterId id)=>!string.IsNullOrEmpty(w.Sight.BuildingOf(id.Slot));
    static bool NeedsGround(World w,CharacterId a,CharacterId b) =>
        Indoors(w,a) || Indoors(w,b) || Occupied(w,a,b,At(w,a),At(w,b));
    static bool OpenPair(World w,CharacterId a,CharacterId b) =>
        !NeedsGround(w,a,b) && Vector3.DistanceSquared(At(w,a),At(w,b)) is >=16 and <=121 &&
        Math.Abs(At(w,a).Y-At(w,b).Y)<=4 && w.Walkability.LineOfSight(At(w,a),At(w,b));
    static Meeting? Outside(World w,CharacterId a,CharacterId b,out string obstacle) {
        obstacle="No open practice space nearby. Try outside on level ground.";
        if(w.SystemOf<MovementSystem>()==null)return null;
        var nav=w.Walkability;
        var center=(At(w,a)+At(w,b))*.5f;
        bool GroundAt(Vector3 p,out Vector3 point) {
            point=p;
            float terrain=nav.TerrainHeight(p.X,p.Z);
            if(nav.AwaitsMesh(p.X,p.Z) || !nav.TryStand(p.X,p.Z,terrain,out float y) || Math.Abs(y-terrain)>2 ||
               !float.IsFinite(y) || Math.Abs(y-p.Y)>30 || y<=Meitou.Data.World.WorldWater.Height) return false;
            point.Y=y;
            return nav.InteriorNear(point,2)==null;
        }
        RunningTask? Walk(CharacterId id,Vector3 target)=>
            TaskStart.Walk(w,id.Slot,new Vector2(target.X,target.Z),SpeedMode.Run,TaskType.MoveCusOrdered,
                Player(w,id)?TaskSource.Order:TaskSource.Goal)==StartResult.Started?w.Characters.Cold(id.Slot)?.Running:null;
        for(int radius=16;radius<=144;radius+=16)
        for(int i=0;i<12;i++) {
            var dir=new Vector3(MathF.Cos(i*MathF.PI/6),0,MathF.Sin(i*MathF.PI/6));
            var across=new Vector3(-dir.Z,0,dir.X)*4;
            if(!GroundAt(center+dir*radius,out var mid) ||
               !GroundAt(mid-across,out var x) || !GroundAt(mid+across,out var y) ||
               !GroundAt(mid-dir*8,out var edge) || !GroundAt(mid+dir*8,out var far) ||
               !GroundAt(x-dir*7,out _) || !GroundAt(y-dir*7,out _) ||
               !GroundAt(x+dir*7,out _) || !GroundAt(y+dir*7,out _) ||
               Math.Abs(x.Y-y.Y)>3 || Math.Abs(mid.Y-x.Y)>2 || Math.Abs(mid.Y-y.Y)>2 ||
               Math.Abs(edge.Y-mid.Y)>2 || Math.Abs(far.Y-mid.Y)>2 ||
               !nav.LineOfSight(x,y) || !nav.LineOfSight(edge,far) || Occupied(w,a,b,x,y))continue;
            if(Vector3.DistanceSquared(At(w,a),x)>Vector3.DistanceSquared(At(w,a),y)) (x,y)=(y,x);
            obstacle=w.Characters.NameOf(a)+" cannot walk to the practice ground.";
            if(Walk(a,x) is not {} first) return null;
            obstacle=w.Characters.NameOf(b)+" cannot walk to the practice ground.";
            if(Walk(b,y) is {} second)return new(x,y,first,second);
            TaskStart.End(w,a.Slot,TaskEnd.Done);
            return null;
        }
        return null;
    }
    void TickPair(World w,PointMatch m) {
        if(!w.Characters.IsAlive(m.A) || !w.Characters.IsAlive(m.B) || w.Characters.Previous[m.A.Slot].Dormant ||
           w.Characters.Previous[m.B.Slot].Dormant || m.Kind<3 && !m.Staging &&
           (!FreeForBout(w,m.A) || !FreeForBout(w,m.B,m.Exam!=""))) { EndMatch(w,m,true);return; }
        if(CrossClan(w,m.A,m.B) && (!w.Players.Seats.Any(s=>!s.Away && s.Faction.Index==w.Characters.Cold(m.A.Slot)!.Faction) ||
           !w.Players.Seats.Any(s=>!s.Away && s.Faction.Index==w.Characters.Cold(m.B.Slot)!.Faction))) {
            EndMatch(w,m,true); return;
        }
        if(m.Exam!="" && !ExaminationPair(w,m.A,m.B,m.Exam)) { EndMatch(w,m,true);return; }
        Vector3 centre=default;
        if(m.Kind==3 && (!TournamentSite(w,out centre) || !w.Characters.IsAlive(m.A) || !w.Characters.IsAlive(m.B) || ProtectedStaff(w.Characters.Cold(m.A.Slot)!) || ProtectedStaff(w.Characters.Cold(m.B.Slot)!) || Vector3.DistanceSquared(At(w,m.A),centre)>625)) {
            EndMatch(w,m,true);return;
        }
        // Bystanders can push even idle fighters apart. Call the NPC back via
        // ordinary navigation. Keep earned points and never pull the player.
        if(m.Kind==3 && !m.Staging && m.Regroups<3 && Fit(w,m.A) && Fit(w,m.B) &&
           !Player(w,m.B) && (CharacterTask)w.Characters.Previous[m.B.Slot].Task==CharacterTask.Idle &&
           Vector3.DistanceSquared(At(w,m.B),centre)<=40*40 &&
           (Vector3.DistanceSquared(At(w,m.A),At(w,m.B))>400 ||
            Vector3.DistanceSquared(At(w,m.B),centre)>625)) {
            var offset=centre-At(w,m.A);
            if(offset.LengthSquared()<25) offset=At(w,m.B)-At(w,m.A);
            var mark=At(w,m.A)+Vector3.Normalize(offset)*9;
            if(TaskStart.Walk(w,m.B.Slot,new Vector2(mark.X,mark.Z),SpeedMode.Run,
                TaskType.MoveCusOrdered,TaskSource.Goal)==StartResult.Started) {
                m.Staging=true; m.Regroups++; m.One=CombatSlot.Fresh(m.A.Generation); m.Two=CombatSlot.Fresh(m.B.Generation);
                m.End=w.Tick+(long)Math.Ceiling(15/w.TickSeconds);
            }
        }
        if(m.WalkOut is {} walk) {
            if(w.Tick>=m.End || !Fit(w,m.A,true) || !Fit(w,m.B,true) || !walk.Valid(w,m.A,m.B) ||
               !FreeForBout(w,m.A,true) || !FreeForBout(w,m.B,true)) {
                EndMatch(w,m,true);
                w.BoutNews(m.A,m.B,"Practice cancelled. Both fighters must reach open ground.");
                return;
            }
            if(!walk.Arrived(w,m.A,m.B) || !Quiet(w,m.A) || !Quiet(w,m.B)) return;
            walk.Stop(w,m.A,m.B);
            if(!OpenPair(w,m.A,m.B)) {
                EndMatch(w,m,true);
                w.BoutNews(m.A,m.B,"Practice space blocked. Try a quieter place.");
                return;
            }
            m.WalkOut=null;
        }
        if(m.Approach!=null) {
            var running=w.Characters.Cold(m.A.Slot)!.Running;
            if(w.Tick>=m.End || !Fit(w,m.A,true) || !Fit(w,m.B) || !FreeForBout(w,m.B) ||
               running!=null && !ReferenceEquals(running,m.Approach)) {
                EndMatch(w,m,true); return;
            }
            if(!Quiet(w,m.A)) return;
            if(running!=null) {
                if((CharacterTask)w.Characters.Previous[m.A.Slot].Task!=CharacterTask.Idle ||
                    Vector3.DistanceSquared(At(w,m.A),At(w,m.B))>BoutReach*BoutReach) return;
                TaskStart.End(w,m.A.Slot,TaskEnd.Done);
            }
            if(Vector3.DistanceSquared(At(w,m.A),At(w,m.B))>BoutReach*BoutReach ||
               !w.Walkability.LineOfSight(At(w,m.A),At(w,m.B))) {
                EndMatch(w,m,true); w.Notify(m.A,"Couldn't reach your partner. Check the route."); return;
            }
            m.Approach=null;
        }
        if(m.Staging) {
            if(!Fit(w,m.A) || !w.Characters.IsAlive(m.B) || w.Characters.Cold(m.B.Slot)?.InCombat==true || w.Tick>=m.End) {
                EndMatch(w,m,true);return;
            }
            if(Vector3.DistanceSquared(At(w,m.A),At(w,m.B))>400 || !Fit(w,m.B) ||
               (m.Kind==3 && (Ground==null || Vector3.DistanceSquared(At(w,m.B),Ground.Centre)>625))) return;
            m.Staging=false; m.Start=w.Tick; m.End=w.Tick+(long)Math.Ceiling(2/w.TickSeconds);
            w.BoutNews(m.A,m.B,"Opponent ready / "+m.Score);
        }
        if(!Fit(w,m.A,true) || !Fit(w,m.B,true) || (m.Kind==3 && Vector3.DistanceSquared(At(w,m.B),Ground!.Centre)>625) || w.SystemOf<CombatSystem>() is not {} combat ||
            !w.Walkability.LineOfSight(At(w,m.A),At(w,m.B)) ||
            Vector3.DistanceSquared(At(w,m.A),At(w,m.B))>35*35 ||
            (m.Kind==3 && !Meet(w).open)) { EndMatch(w,m,true); return; }
        // Yield only a leisure seat. Do not replace a job, a guard post or sleep.
        if(m.Seconds>0) {
            void Stand(CharacterId id) {
                if(!Player(w,id) && (CharacterTask)w.Characters.Next[id.Slot].Task==CharacterTask.Rest &&
                   w.Characters.Cold(id.Slot)?.Running is {Source:TaskSource.Goal} task && RestRow(task.Row)) {
                    if(id==m.B && w.Tick<m.End)m.StepFromSeat=true;
                    TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.Idle,TaskType.Idle,TaskSource.Goal));
                }
            }
            Stand(m.A);Stand(m.B);
        }
        Fight(w,combat,m);
    }
}
