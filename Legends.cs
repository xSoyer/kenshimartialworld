using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Bodies;
using Meitou.Data.Gameplay.Bodies;
using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;

namespace FourGates;

sealed partial class Disciple {
    internal int FistWins,EldersSlain,GoldRun,LastGold=-1,Honours,Chosen;
    internal double NextOffer,NextPursuit;
    internal int Invited=-1,Audiences;
    internal ulong Challenger;
    internal static readonly string[] Names={"","Iron Fist","The Undefeated","Sect Slayer","Heaven's Equal","Sword Saint"};
    internal bool Wanted=>Notoriety>=15 && Notoriety>Fame;
    internal bool Honoured=>!Wanted && Fame>=40;
    internal bool Veteran=>BoutWins>=10;
    internal bool Legend=>!Wanted && Fame>=100;
    internal bool HasTitle(int n)=>n is >=1 and <=5 && (Honours & (1<<n))!=0;
    internal string Epithet=>Chosen==0?Reputation:Names[Chosen];
    internal void Unlock(int n) {
        if(HasTitle(n)) return;
        Honours|=1<<n;
        Chosen=n;
    }
    internal void Victory(Disciple lost,bool unarmed) {
        if(unarmed && FistWins<50 && ++FistWins==50) Unlock(1);
        if(lost.Rank>=Rank+2) Unlock(4);
    }
    internal void Champion() {
        GoldRun=LastGold==Event-1?Math.Min(3,GoldRun+1):1;
        LastGold=Event;
        if(GoldRun==3) Unlock(2);
    }
    internal void SlayElder() {
        if(EldersSlain<3 && ++EldersSlain==3) Unlock(3);
    }
    internal void CheckSword(CharacterStats stats) {
        if(HasTitle(5)) return;
        bool Supreme(Design art,int pages,int drills)=>art.Focus is 7 or 8 && art.Power==4 &&
            pages==4 && drills>=art.Goal(4) && stats.Stored(art.Target)>=90;
        if(Signature is {} a && Supreme(a,Pages,Drills)) { Unlock(5); return; }
        foreach(var (art,p) in Archive)
            if(Supreme(art,p.pages,p.drills)) { Unlock(5); return; }
    }
    internal static bool Underworld(string id)=>id is "14491-rebirth.mod" or "42022-rebirth.mod";
    internal bool Welcome(string id)=>!Wanted || Underworld(id);
    internal bool Respected(string id)=>Wanted?Underworld(id):Fame>=15;
    internal int MeritReward=>Goal+(Honoured?Goal/2:Wanted && Underworld(SectId)?2:0);
    internal void WriteLegends(BinaryWriter b) {
        b.Write(FistWins); b.Write(EldersSlain); b.Write(GoldRun); b.Write(LastGold);
        b.Write(Honours); b.Write(Chosen); b.Write(NextOffer); b.Write(NextPursuit);
        b.Write(Invited); b.Write(Challenger); b.Write(Audiences);
    }
    internal void ReadLegends(BinaryReader b) {
        FistWins=b.ReadInt32(); EldersSlain=b.ReadInt32(); GoldRun=b.ReadInt32(); LastGold=b.ReadInt32();
        Honours=b.ReadInt32(); Chosen=b.ReadInt32(); NextOffer=b.ReadDouble(); NextPursuit=b.ReadDouble();
        Invited=b.ReadInt32(); Challenger=b.ReadUInt64(); Audiences=b.ReadInt32();
        if(FistWins is <0 or >50 || EldersSlain is <0 or >3 || GoldRun is <0 or >3 || LastGold< -1 ||
           (Honours & ~62)!=0 || Chosen!=0 && !HasTitle(Chosen) || Invited< -1 || Audiences<0 ||
           !double.IsFinite(NextOffer) || !double.IsFinite(NextPursuit)) throw new InvalidDataException("Invalid Jianghu honours");
    }
    internal void HashLegends(ref StateHasher h) {
        h.Add(FistWins); h.Add(EldersSlain); h.Add(GoldRun); h.Add(LastGold); h.Add(Honours); h.Add(Chosen);
        h.Add(NextOffer); h.Add(NextPursuit); h.Add(Invited); h.Add(Challenger); h.Add(Audiences);
    }
}

sealed partial class Path {
    internal void CheckLegends(World w,CharacterId who,Disciple d) {
        if(!d.HasTitle(5) && w.Characters.Cold(who.Slot)?.Stats is {} stats) d.CheckSword(stats);
    }
    string[] LegendView(World w,Disciple d) {
        string Mark(int n)=>d.HasTitle(n)?"Earned": "Locked";
        var meet=Meet(w);
        return new[]{
            d.Reputation+"   /   Displaying "+d.Epithet,
            $"{Mark(1)}   /   Iron Fist    {d.FistWins}/50 unarmed victories",
            $"{Mark(2)}   /   The Undefeated    {(d.LastGold<meet.number-1?0:d.GoldRun)}/3 consecutive golds",
            $"{Mark(3)}   /   Sect Slayer    {d.EldersSlain}/3 elder kills",
            $"{Mark(4)}   /   Heaven's Equal    Win two realms up",
            $"{Mark(5)}   /   Sword Saint    Master a Supreme sword art",
            "Supreme sword art = power 5, page 4, mastery 4, weapon skill 90.",
            d.Wanted?"Red Notice    /    Shadow Hand and Eclipsed Sun welcome you.":
            d.Legend?"Sect leaders recognize you. Watch for tournament invitations.":
            d.Honoured?"Better commissions. Offer to teach weaker independents.":
            d.Fame>=15?"Masters offer instruction from farther away.":
            d.Fame>=5?"Registrars shorten your breathing examination.":"Earn fame through contests, combat and sect service.",
            d.Challenger==0?"":w.Characters.IsAlive(w.LastingIds.Find(new LastingId(d.Challenger)))?
                "Challenge from "+w.Characters.NameOf(w.LastingIds.Find(new LastingId(d.Challenger))):"Challenger away"
        };
    }
    internal string AcceptPupil(World w,CharacterId who,Disciple teacher,CharacterId? requested=null) {
        if(!teacher.Honoured) return "Reach 40 fame and clear Red Notice to attract disciples.";
        if(Places(w) is not {} map) return "No nearby practitioners.";
        var mentor=w.Characters.Cold(who.Slot)!;
        float best=10000;
        CharacterId selected=CharacterId.None;
        foreach(var (id,r) in residents) {
            var pupil=r.D;
            if(requested.HasValue && requested.Value!=id || id==who || pupil.Standing!=0 || pupil.Teacher!=0 || pupil.Rank>teacher.Rank ||
               pupil.Wanted || r.Key.Value==teacher.Teacher || !Fit(w,id) || InEncounter(id) ||
               w.Characters.Cold(id.Slot) is not {IsPlayer:false,Guarding:false} c ||
               ProtectedStaff(c) || c.LastingId!=r.Key || Coach(c,pupil,mentor,teacher).Guidance==0 ||
               map.Relations.IsHostile(c.Faction,mentor.Faction) || map.Relations.IsHostile(mentor.Faction,c.Faction)) continue;
            float dist=Vector3.DistanceSquared(At(w,id),At(w,who));
            if(dist>best || !w.Walkability.LineOfSight(At(w,id),At(w,who))) continue;
            best=dist; selected=id;
        }
        if(selected.IsNone) return "No eligible independent pupil within 100 units.";
        var student=residents[selected].D;
        student.Teacher=mentor.LastingId.Value; student.Master=w.Characters.NameOf(who);
        return w.Characters.NameOf(selected)+" accepts your teaching and remains independent.";
    }
    string AcceptInvitation(World w,CharacterId who,Disciple d) {
        if(d.Challenger==0) return "No outstanding challenge.";
        var rival=w.LastingIds.Find(new LastingId(d.Challenger));
        if(!w.Characters.IsAlive(rival)) return "Challenger away.";
        var msg=BeginMatch(w,who,d,2,rival);
        if(InEncounter(who)) d.Challenger=0;
        return msg;
    }
}
sealed partial class Path {
    // Base-game character records survive translated names and disguises.
    static bool Hunter(CharacterCold c)=>c.RecordId is "14506-gamedata.base" or "10777-Dialogue (10).mod" or
        "18400-Dialogue.mod" or "18474-Dialogue.mod" or "51760-rebirth.mod";
    // Returning rivals remember a settled score even before a fighter becomes famous.
    // Other challengers approach only visible peers with a public reputation.
    internal static int ChallengePriority(Disciple pupil,ulong key,Disciple npc,ulong other) {
        if(other==0 || npc.Concealed || npc.Wanted || npc.Vengeance || npc.Oath==key ||
           npc.Teacher==key || pupil.Teacher==other || pupil.Oath==other || pupil.Vengeance ||
           npc.Injury>0 || npc.DantianDamage>=3 || npc.Rank<1) return 0;
        if(pupil.Rival==other && npc.Rival==key) return 3;
        if(pupil.Veteran) return 2;
        return !pupil.Concealed && pupil.Fame>=5 && pupil.Rank>0 &&
            Math.Abs(pupil.Rank-npc.Rank)<=1 && (npc.Standing==0 || npc.SectId!=pupil.SectId)?1:0;
    }
    internal void SocietyReactions(World w) {
        if(w.Tick%90!=0 || Places(w) is not {} map) return;
        var meet=Meet(w);
        bool occupied=false;
        for(int i=0;i<w.Characters.HighWater;i++) {
            if(!w.Characters.Previous[i].Alive || w.Characters.Cold(i) is not {Departed:false} c ||
               c.Medical?.Dead==true) continue;
            var id=w.Characters.IdOf(i);
            if(c.IsPlayer && Ground is {} g && Vector3.DistanceSquared(g.Centre,At(w,id))<3600) occupied=true;
            if(Trained(w,id) is not {} d) continue;
            CheckLegends(w,id,d);
            if(c.IsPlayer && d.Challenger!=0 && (d.NextOffer-w.GameHours<=18 ||
                !w.Characters.IsAlive(w.LastingIds.Find(new LastingId(d.Challenger))))) d.Challenger=0;
            bool invited=c.IsPlayer && !d.Wanted && !d.Npc && d.Injury==0 && d.DantianDamage<3 &&
                d.Challenger==0 && w.GameHours>=d.NextOffer && (d.Veteran || d.Rank>0 && (d.Rival!=0 || d.Fame>=5)) &&
                SelectedFighters(w).Contains(id);
            if(!d.Wanted && !d.Legend && !d.Veteran && !invited) continue;
            if(c.IsPlayer && d.Legend && meet.site>=0 && meet.days<=2 && d.Invited!=meet.number) {
                d.Invited=meet.number;
                w.Notify(id,$"{c.Name}, {d.Epithet} / The hosts invite you to compete. {meet.text}");
            }
            if(!Fit(w,id) || InEncounter(id) || ((uint)c.Faction>=map.Factions.Count && !map.Relations.IsClan(c.Faction))) continue;
            bool pursuit=d.Wanted && !c.Guarding && w.GameHours>=d.NextPursuit && map.TownAt(At(w,id))<0;
            bool challenge=(invited || !c.IsPlayer && d.Veteran && w.GameHours>=d.NextOffer) && match==null && w.SystemOf<CombatSystem>()!=null;
            if(!pursuit && !challenge && !d.Legend) continue;
            nearby.Clear();
            var p=At(w,id);
            var slots=nearby;
            w.Grid.Query(p.X,p.Z,100,ref slots,static (int index,ref System.Collections.Generic.List<int> list)=>list.Add(index));
            int priority=0;
            CharacterId challenger=CharacterId.None;
            foreach(int slot in slots) {
                if(slot==i || !w.Characters.Previous[slot].Alive) continue;
                var other=w.Characters.IdOf(slot);
                if(!residents.TryGetValue(other,out var r) || r.D.Rank<1 || !Fit(w,other) || InEncounter(other) ||
                   w.Characters.Cold(slot) is not {IsPlayer:false} npc || npc.LastingId.Value==d.Oath ||
                   (uint)npc.Faction>=map.Factions.Count || !w.Walkability.LineOfSight(p,At(w,other))) continue;
                var distance=Vector3.DistanceSquared(p,At(w,other));
                if(d.Legend && distance<=10000 && r.D.NpcGrade==6 &&
                   !map.Relations.IsHostile(npc.Faction,c.Faction)) {
                    int chapter=Array.FindIndex(Order.All,s=>s.Id==r.D.SectId);
                    if(chapter>=0 && (d.Audiences&(1<<chapter))==0) {
                        d.Audiences|=1<<chapter;
                        d.Train(10);
                        if(c.IsPlayer) w.Notify(id,$"{npc.Name} recognizes {d.Epithet} and shares a lesson at {r.D.Sect}.");
                    }
                }
                if(pursuit && distance<=10000 && Hunter(npc) && npc.Faction!=c.Faction && !npc.Guarding &&
                   map.TownAt(At(w,other))<0 && !map.Relations.IsAlly(c.Faction,npc.Faction) &&
                   !map.Relations.IsAlly(npc.Faction,c.Faction) && !Disciple.Underworld(r.D.SectId)) {
                    d.NextPursuit=w.GameHours+24;
                    w.Defer(new AttackOrder(new[]{other},id){Tick=w.Tick+1});
                    if(c.IsPlayer) w.Notify(id,$"{npc.Name} is hunting {c.Name} for Red Notice.");
                    break;
                }
                if(!challenge || distance>400 || Hunter(npc) || npc.Guarding || !Eligible(w,id,other,2)) continue;
                if(c.IsPlayer) {
                    if(ProtectedStaff(npc) || map.Relations.IsHostile(c.Faction,npc.Faction) ||
                       r.D.NextOffer>w.GameHours || r.D.Censured(w)) continue;
                    int score=ChallengePriority(d,c.LastingId.Value,r.D,r.Key.Value);
                    if(score>priority) { priority=score; challenger=other; }
                    continue;
                } else if(!occupied && Ground==null && !npc.Guarding && !c.Guarding) {
                    if(!residents.TryGetValue(id,out var local) || !MayPractise(w,id,local) || !MayPractise(w,other,r) ||
                       !ReadyForScore(d) || !ReadyForScore(r.D) || d.Censured(w) || r.D.Censured(w))continue;
                    BeginMatch(w,id,d,2,other);
                    if(InEncounter(id))RestPair(d,r.D,true);
                } else continue;
                d.NextOffer=w.GameHours+24;
                break;
            }
            if(!challenger.IsNone) {
                var offer=residents[challenger];
                d.Challenger=offer.Key.Value;
                d.NextOffer=offer.D.NextOffer=w.GameHours+24;
                string name=w.Characters.NameOf(challenger);
                string request=priority==3?"asks for a rematch with":"challenges";
                w.Notify(id,$"{name} {request} {c.Name}. Right-click {name} within six game hours to accept or decline.");
                w.SystemOf<Meitou.Simulation.Dialogue.DialogueSystem>()?.Say(w,challenger,
                    priority==3?"Another round? Let us settle the score.":"A friendly contest, if you are willing?",5f);
            }
        }
        // One pair at a time. Players have priority before an NPC match starts.
        if(!occupied && match==null && !CircuitRunning(w) && meet.open && Ground is {} ring && w.Tick%450==0)
            LocalContest(w,ring);
    }
    internal void LocalContest(World w,TournamentGround ring) {
        if(TryNpcDraw(w,ring)) return;
        CharacterId first=CharacterId.None;
        foreach(var (id,r) in residents) {
            if(!w.Characters.IsAlive(id) || r.D.Rank==0 || !Fit(w,id) ||
               r.D.Event==ring.Meet && r.D.Round is <0 or 3 ||
               Vector3.DistanceSquared(At(w,id),ring.Centre)>625 ||
               w.Characters.Cold(id.Slot) is not {IsPlayer:false} volunteer || ProtectedStaff(volunteer)) continue;
            if(first.IsNone) {first=id;continue;}
            if(Vector3.DistanceSquared(At(w,id),At(w,first))>400 || !Eligible(w,first,id,3)) continue;
            BeginMatch(w,first,Trained(w,first)!,3,id);
            return;
        }
    }
}
