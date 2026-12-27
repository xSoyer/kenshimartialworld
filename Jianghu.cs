using System;
using System.IO;
using System.Collections.Generic;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Crime;
using Meitou.Data.Gameplay.Ai;

namespace FourGates;

sealed partial class Disciple
{
    internal int Fame,Notoriety,Grudge,BoutWins;
    internal bool Concealed,ExpertSeeded,Vengeance;
    internal double RevengeAfter;
    internal ulong Oath,Rival;
    internal string OathName="",RivalName="";
    internal double FameAfter;
    internal long WitnessTick=-1;

    // Identify existing independent experts without spawning or rerouting residents.
    internal void SeedExpert(CharacterCold c) {
        if(ExpertSeeded || c.IsPlayer) return;
        ExpertSeeded=true;
        if(Standing==0 && (c.RecordId=="murim-road-elder" ||
            Rank>=3 && c.Name.Length>0 && (Nature%8==0 || c.RecordId?.StartsWith("murim-hermit-",StringComparison.Ordinal)==true)))
            Concealed=true;
    }

    internal void EarnFame(int n)=>Fame=Math.Min(1000000,Fame+n);
    internal string Reputation=>Wanted?"Red Notice":
        BoutWins>=10?"Veteran of Ten Duels":Fame>=100?"Legend of the Roads":
        Fame>=40?"Hero of the Pass":Fame>=15?"Rising Star":Fame>=5?"Known Fighter":"Unknown";
    internal void RememberRival(ulong key,string name,int severity) {
        if(key==0 || key==Oath) return;
        if(key!=Rival) { Grudge=0; Vengeance=false; }
        Rival=key; RivalName=name; Grudge=Math.Min(1000,Grudge+severity);
    }
    internal void WriteJianghu(BinaryWriter b) {
        b.Write(Fame); b.Write(Notoriety); b.Write(Grudge); b.Write(BoutWins);
        b.Write(Concealed); b.Write(ExpertSeeded);
        b.Write(Oath); b.Write(Rival); b.Write(OathName); b.Write(RivalName);
        b.Write(Vengeance); b.Write(RevengeAfter); b.Write(FameAfter); b.Write(WitnessTick);
    }
    internal void ReadJianghu(BinaryReader b) {
        Fame=b.ReadInt32(); Notoriety=b.ReadInt32(); Grudge=b.ReadInt32(); BoutWins=b.ReadInt32();
        Concealed=b.ReadBoolean(); ExpertSeeded=b.ReadBoolean();
        Oath=b.ReadUInt64(); Rival=b.ReadUInt64(); OathName=b.ReadString(); RivalName=b.ReadString();
        Vengeance=b.ReadBoolean(); RevengeAfter=b.ReadDouble(); FameAfter=b.ReadDouble(); WitnessTick=b.ReadInt64();
        if(Fame is <0 or >1000000 || Notoriety is <0 or >1000000 || Grudge is <0 or >1000 ||
           BoutWins is <0 or >1000000 || !double.IsFinite(RevengeAfter) || !double.IsFinite(FameAfter) || (Rival==0 && Grudge!=0))
            throw new InvalidDataException("Invalid Jianghu record");
    }
    internal void HashJianghu(ref StateHasher h) {
        h.Add(Fame); h.Add(Notoriety); h.Add(Grudge); h.Add(BoutWins);
        h.Add(Concealed); h.Add(ExpertSeeded); h.Add(Oath); h.Add(Rival);
        h.Add(OathName.Length); foreach(char c in OathName) h.Add((int)c);
        h.Add(RivalName.Length); foreach(char c in RivalName) h.Add((int)c);
        h.Add(Vengeance); h.Add(RevengeAfter); h.Add(FameAfter); h.Add(WitnessTick);
    }
}

sealed partial class Path
{
    void JianghuCrime(World w,in CrimeEvent e) {
        if(e.Kind!=CrimeEventKind.Witnessed || e.Culprit.IsNone || !w.Characters.IsAlive(e.Culprit) ||
            Trained(w,e.Culprit) is not {} d || d.WitnessTick==e.Tick) return;
        int n=e.Code switch {
            CrimeCode.Murder=>5, CrimeCode.Kidnapping=>3, CrimeCode.Assault=>2,
            CrimeCode.Theft or CrimeCode.UniformTheft=>1, _=>0
        };
        if(n==0) return;
        d.WitnessTick=e.Tick;
        d.Notoriety=Math.Min(1000000,d.Notoriety+n);
    }

    // A bounded record of the last serious rival; no AI orders or faction changes.
    void JianghuHit(World w,in CombatHit h,Disciple? a,Disciple? v) {
        if(a==null || v==null || InEncounter(h.Attacker) || InEncounter(h.Victim) || h.Attacker==h.Victim || h.Damage.Cut+h.Damage.Blunt+h.Damage.Pierce<=0 ||
            Places(w) is not {} p || w.Characters.Cold(h.Attacker.Slot) is not {} attacker ||
            w.Characters.Cold(h.Victim.Slot) is not {} victim ||
            ((uint)attacker.Faction>=p.Factions.Count && !p.Relations.IsClan(attacker.Faction)) || ((uint)victim.Faction>=p.Factions.Count && !p.Relations.IsClan(victim.Faction)) ||
            !p.Relations.IsHostile(attacker.Faction,victim.Faction)) return;
        if(w.GameHours>=a.FameAfter && v.Rank>=Math.Max(1,a.Rank)) {
            a.EarnFame(1); a.FameAfter=w.GameHours+6;
        }
        if(h.Damage.Cut+h.Damage.Blunt+h.Damage.Pierce>=20 && !attacker.LastingId.IsNone && attacker.LastingId.Value!=v.Oath) {
            v.RememberRival(attacker.LastingId.Value,w.Characters.NameOf(h.Attacker),1);
            if(v.Grudge>=3 && w.GameHours>=v.RevengeAfter) v.Vengeance=true;
        }
    }

    internal static bool StoneHonour(CharacterCold winner,int rank,int opponent)=>opponent>rank && Shek(winner);
    internal void JianghuBout(World w,CharacterId winner,CharacterId loser) {
        if(winner==loser || winner.IsNone || loser.IsNone || !w.Characters.IsAlive(winner) || !w.Characters.IsAlive(loser) ||
            Trained(w,winner) is not {} won || Trained(w,loser) is not {} lost) return;
        var wk=w.Characters.Cold(winner.Slot)!.LastingId.Value;
        var lk=w.Characters.Cold(loser.Slot)!.LastingId.Value;
        bool rematch=won.Rival==lk && won.Grudge>0;
        won.Victory(lost,w.Characters.Cold(winner.Slot)!.Fighter?.Unarmed==true);
        won.BoutWins=Math.Min(1000000,won.BoutWins+1);
        won.EarnFame((rematch?4:2)+Math.Clamp(lost.Rank-won.Rank,0,3));
        if(StoneHonour(w.Characters.Cold(winner.Slot)!,won.Rank,lost.Rank)) {
            won.EarnFame(3);
            if(Player(w,winner)) Note(winner,"Stone Shoulder / Defeated a higher realm. Extra fame +3.");
        }
        if(won.Oath!=lk) {
            // An unrelated friendly bout cannot erase a feud or an outstanding
            // rematch. Beating that rival settles the score.
            if(won.Rival==lk || !won.Vengeance && won.Grudge==0) {
                won.Rival=lk; won.RivalName=w.Characters.NameOf(loser); won.Grudge=0; won.Vengeance=false;
            }
            if(lost.Rival==wk || !lost.Vengeance && lost.Grudge==0) {
                lost.Vengeance=false;
                lost.RememberRival(wk,w.Characters.NameOf(winner),2);
            }
        }
    }

    bool RoadSpeaker(World w,CharacterId who,Disciple d,CharacterCold c)=>
        !c.IsPlayer && c.SlaveState==0 && (
            !c.LastingId.IsNone && c.LastingId.Value==d.Teacher ||
            !ProtectedStaff(c) && (Trained(w,who) is {Standing:0,Rank:>0,Concealed:false} ||
                Places(w)?.FactionId(c.Faction)=="51707-rebirth.mod"));

    // Sightings describe only the loaded world. Asking does not spawn or unlock anything.
    string NewsFromRoad(World w,CharacterId id,Disciple d,CharacterId source) {
        var actor=w.Characters.Cold(id.Slot)!;
        var origin=At(w,source);
        var map=Places(w)!;
        int best=0;
        float range=0;
        string news="";
        foreach(var (other,r) in residents) {
            if(other==source || other==id || r.D.Concealed || r.D.Rank<1 || !Fit(w,other) ||
               w.Characters.Cold(other.Slot) is not {IsPlayer:false} c || c.Name.Length==0 ||
               c.LastingId!=r.Key || map.Relations.IsHostile(c.Faction,actor.Faction) ||
               map.Relations.IsHostile(actor.Faction,c.Faction)) continue;
            var delta=At(w,other)-origin;
            float distance=delta.LengthSquared();
            if(distance>1200*1200) continue;
            int weight=r.Key.Value==d.Rival?5:r.Key.Value==d.Teacher?4:r.D.Legend?3:
                r.D.Standing==0 && Coach(actor,d,c,r.D).Guidance>0 && !ProtectedStaff(c)?2:r.D.Honoured?1:0;
            if(weight<best || weight==0 || weight==best && distance>=range) continue;
            string description=weight switch {
                5=>"your rival ",4=>"your teacher ",2=>"an independent fighter named ",_=>r.D.Epithet+" "
            };
            if(weight==2 && TraditionOf(c) is {} tradition && Keeper(c,tradition))
                description="the "+tradition.TitleOfTeacher+", ";
            best=weight; range=distance;
            news="I saw "+description+c.Name+" "+Bearing(delta)+" of here.";
        }
        if(best>=4) return news;
        // Independent informants remember different things. No new discovery state.
        if(best==0 || (w.Characters.Cold(source.Slot)!.LastingId.Value&1)==0) {
            var hint=NearbyRoadHint(w,id);
            if(hint!="") return hint;
        }
        if(best!=0) return news;
        var meet=Meet(w);
        return meet.site>=0?"The innkeepers are talking about the tournament. "+meet.text:"All quiet on this stretch of road.";
    }

    internal string[] JianghuView(World w,CharacterId id,Disciple d)=>new[]{
        $"{d.Epithet}    /    Fame {d.Fame}    /    Notoriety {d.Notoriety}",
        $"Duel wins {d.BoutWins}    /    Realm "+(d.Concealed?"concealed":"visible"),
        d.Oath==0?"No sworn companion. Stand beside a squadmate to swear.":"Sworn companion   "+d.OathName+"   /   You can see each other's concealed realm",
        d.Rival==0?"No rival recorded.":"Rival   "+d.RivalName+(d.Grudge>0?$"   /   Grudge {d.Grudge}":"   /   Settled"),
        $"Tournaments    /    Gold {d.Medals}    Silver {d.Silver}    Bronze {d.Bronze}",
        "Find master locates local experts who can teach your current style."
    };

    internal string JianghuAction(World w,CharacterId id,Disciple d,int action,int seat=0) {
        var self=w.Characters.Cold(id.Slot)!;
        if(action==10) return AcceptPupil(w,id,d);
        if(action==7) {
            do { d.Chosen=(d.Chosen+1)%Disciple.Names.Length; } while(d.Chosen!=0 && !d.HasTitle(d.Chosen));
            return "Displaying "+d.Epithet;
        }
        if(action==8) return AcceptInvitation(w,id,d);
        if(action==9) {d.Challenger=0; return "Challenge declined.";}
        if(action==0) {
            if(d.Rank==0) return "Reach Third-rate to mask your realm.";
            d.Concealed=!d.Concealed; book=null;
            return d.Concealed?"Realm concealed. Your own record still shows it.":"Realm revealed.";
        }
        if(action==3) {
            if(d.Oath==0) return "No sworn companion.";
            if(students.TryGetValue(d.Oath,out var ally) && ally.Oath==self.LastingId.Value) {
                ally.Oath=0; ally.OathName="";
            }
            d.Oath=0; d.OathName="";
            return "Oath released.";
        }
        if(action is 4 or 6) {
            if(d.Rival==0) return "No recorded rival.";
            var enemy=w.LastingIds.Find(new LastingId(d.Rival));
            if(!w.Characters.IsAlive(enemy) || w.Characters.Cold(enemy.Slot) is not {Departed:false} foe ||
                foe.Medical?.Dead==true) return "Rival unavailable in the loaded area.";
            if(action==6) return Challenge(w,id,d,enemy);
            return d.RivalName+" / "+Bearing(At(w,enemy)-At(w,id));
        }
        if(action is not (1 or 2 or 5)) return "Unknown Jianghu action.";
        var target=CharacterId.None;
        var inspected=w.Players.Seat(seat)?.Inspected??CharacterId.None;
        float best=action==5?500*500:100*100;
        var data=Places(w);
        for(int i=0;i<w.Characters.HighWater;i++) {
            if(i==id.Slot || !w.Characters.Previous[i].Alive ||
                w.Characters.Cold(i) is not {Departed:false,Stats:not null,Animal:null} c ||
                c.Medical?.Dead==true || c.Fighter?.IsAnimal==true) continue;
            var who=w.Characters.IdOf(i);
            float gap=Vector3.DistanceSquared(At(w,id),At(w,who));
            if(gap>best && (action==5 || who!=inspected)) continue;
            if(action==2 && (!c.IsPlayer || Multiplayer.On(w) && !NetworkCommands.Controls(w,seat,who) || c.Medical?.Incapacitated==true || !Quiet(w,who))) continue;
            if(action==5 && (c.IsPlayer || Trained(w,who) is not {Rank:>=3,Standing:0} expert ||
                (!d.Welcome(expert.SectId) && !expert.Wanted) || expert.Rank<d.Rank || Coach(self,d,c,expert).Guidance==0 || c.Medical?.Incapacitated==true || c.InCombat ||
                c.Name.Length==0 || expert.Teacher==self.LastingId.Value || data?.Relations.IsHostile(c.Faction,self.Faction)==true)) continue;
            if(action!=5 && who==inspected && gap<=10000) {target=who;break;}
            if(gap<=best) { best=gap; target=who; }
        }
        if(target.IsNone) return action switch {2=>"Stand beside a free squadmate.",5=>"No independent expert within 500 units.",_=>"No fighter within 100 units."};
        string name=w.Characters.NameOf(target);
        if(action==5) return name+" / "+Bearing(At(w,target)-At(w,id))+" / Right-click nearby to ask for instruction.";
        var key=w.LastingIds.GetOrGive(target).Value;
        if(key==0) return "No lasting identity.";
        if(!students.TryGetValue(key,out var other)) {
            students[key]=other=Create(w,target);
            RestoreFighter(w,target,other);
        }
        if(action==2) {
            if(d.Oath!=0 || other.Oath!=0) return "One of you is already sworn.";
            d.Oath=key; d.OathName=name; other.Oath=self.LastingId.Value; other.OathName=w.Characters.NameOf(id);
            return "Sworn companions / "+name+" and "+other.OathName;
        }
        string realm=other.Concealed && !Player(w,target) && other.Rank>d.Rank && d.Oath!=key?"Concealed":other.Realm;
        string art=other.Equipped<0?"No active art":other.ActiveArt.Name;
        return $"{name} / {realm} / {other.Epithet} / Fame {other.Fame} / Notoriety {other.Notoriety} / {art}";
    }

    // The two households share the Drifters faction. Their feud is personal.
    static int RoadHouse(CharacterCold? c)=>c?.RecordId switch {
        "murim-road-lin" or "murim-road-lin-student"=>1,
        "murim-road-qiao" or "murim-road-qiao-student"=>2,
        _=>0
    };

    void RecognizeHouse(World w,CharacterId id,Disciple d,int house) {
        // A settled rivalry is still remembered. Seeing someone at the inn
        // must never reset a settlement, replace a rival or stack grievances.
        if(d.Rival!=0 || w.Characters.Cold(id.Slot) is not {Departed:false,IsPlayer:false,IsImprisoned:false} c ||
           c.Medical?.Incapacitated==true || c.SlaveState==1 || !c.CarriedBy.IsNone) return;
        var pos=At(w,id);
        nearby.Clear();
        var slots=nearby;
        w.Grid.Query(pos.X,pos.Z,20,ref slots,static(int i,ref List<int> list)=>list.Add(i));
        float best=20*20;
        CharacterId rival=CharacterId.None;
        ulong key=0;
        foreach(int slot in slots) {
            if(!w.Characters.Previous[slot].Alive || w.Characters.Previous[slot].Dormant ||
               w.Characters.Cold(slot) is not {Departed:false,IsPlayer:false,IsImprisoned:false} other ||
               RoadHouse(other)!=3-house || other.Medical?.Incapacitated==true || other.SlaveState==1 ||
               !other.CarriedBy.IsNone || other.LastingId.IsNone || d.Oath==other.LastingId.Value) continue;
            var who=w.Characters.IdOf(slot);
            if(!residents.ContainsKey(who)) continue;
            float distance=Vector3.DistanceSquared(pos,At(w,who));
            if(distance>best || (distance==best && key!=0 && other.LastingId.Value>=key) ||
               !w.Walkability.LineOfSight(pos,At(w,who))) continue;
            best=distance; rival=who; key=other.LastingId.Value;
        }
        if(key!=0) d.RememberRival(key,w.Characters.NameOf(rival),1);
    }

    // A prominent death or a witnessed family loss binds one nearby survivor.
    internal void JianghuDeath(World w,in CharacterDeath death) {
        if(death.Victim.IsNone || death.Killer.IsNone || !death.Blow ||
            Trained(w,death.Victim) is not {} fallen || !w.Characters.IsAlive(death.Killer) ||
            w.Characters.Cold(death.Killer.Slot) is not {} killer || killer.LastingId.IsNone ||
            Places(w) is not {} p || ((uint)killer.Faction>=p.Factions.Count && !p.Relations.IsClan(killer.Faction)) ||
            ((uint)death.Faction>=p.Factions.Count && !p.Relations.IsClan(death.Faction)) || p.Relations.IsAlly(killer.Faction,death.Faction) || p.Relations.IsAlly(death.Faction,killer.Faction)) return;
        int house=RoadHouse(w.Characters.Cold(death.Victim.Slot));
        bool prominent=fallen.NpcGrade>=5 || fallen.Fame>=15;
        if(!prominent && house==0) return;
        if(prominent && Trained(w,death.Killer) is {} murderer) {
            murderer.Notoriety=Math.Min(1000000,murderer.Notoriety+10);
            if(fallen.NpcGrade==5) murderer.SlayElder();
        }
        Disciple? avenger=null;
        float best=120*120;
        foreach(var (id,r) in residents) {
            if(id==death.Victim || id==death.Killer || !w.Characters.IsAlive(id) ||
               w.Characters.Cold(id.Slot) is not {IsPlayer:false,Departed:false} c || c.Faction!=death.Faction ||
               RoadHouse(c)!=house || w.Characters.Previous[id.Slot].Dormant ||
               c.Medical?.Incapacitated==true || r.D.Rank==0 || r.D.Oath==killer.LastingId.Value) continue;
            float distance=Vector3.DistanceSquared(At(w,id),At(w,death.Victim));
            if(distance>=best || !w.Walkability.LineOfSight(At(w,id),At(w,death.Victim))) continue;
            best=distance; avenger=r.D;
        }
        if(avenger==null) return;
        avenger.RememberRival(killer.LastingId.Value,w.Characters.NameOf(death.Killer),5);
        avenger.Vengeance=true;
        if(killer.IsPlayer) w.Notify(death.Killer,"A survivor swore vengeance for "+w.Characters.NameOf(death.Victim)+".");
    }

    internal void JianghuTick(World w) {
        if(w.Tick%30!=0 || Places(w) is not {} p) return;
        foreach(var (id,r) in residents) {
            var d=r.D;
            if(!w.Characters.IsAlive(id) || w.Characters.Previous[id.Slot].Dormant) continue;
            if(w.Characters.Cold(id.Slot) is {RecordId:"murim-road-lot"} vendor) CallLot(w,p,id,vendor);
            int house=RoadHouse(w.Characters.Cold(id.Slot));
            if(house!=0) RecognizeHouse(w,id,d,house);
            if(!d.Vengeance || d.Rival==0 || d.Rival==d.Oath || d.RevengeAfter>w.GameHours ||
               w.Characters.Cold(id.Slot) is not {IsPlayer:false,Departed:false} c ||
               c.IsImprisoned || c.SlaveState==1 || !Quiet(w,id) || InEncounter(id)) continue;
            var rival=w.LastingIds.Find(new LastingId(d.Rival));
            if(rival.IsNone || !w.Characters.IsAlive(rival) || w.Characters.Previous[rival.Slot].Dormant || w.Characters.Cold(rival.Slot) is not {Departed:false} target ||
               target.Medical?.Incapacitated==true || target.IsImprisoned || !target.CarriedBy.IsNone || InEncounter(rival) ||
               ((uint)c.Faction>=p.Factions.Count && !p.Relations.IsClan(c.Faction)) || ((uint)target.Faction>=p.Factions.Count && !p.Relations.IsClan(target.Faction)) ||
               (house!=0 && !p.Relations.IsHostile(c.Faction,target.Faction)) ||
               p.Relations.IsAlly(c.Faction,target.Faction) || p.Relations.IsAlly(target.Faction,c.Faction) || Vector3.DistanceSquared(At(w,id),At(w,rival))>45*45 ||
               !w.Walkability.LineOfSight(At(w,id),At(w,rival))) continue;
            w.Defer(new AttackOrder(new[]{id},rival){Tick=w.Tick+1});
            d.Vengeance=false; d.RevengeAfter=w.GameHours+24;
            if(target.IsPlayer) w.Notify(rival,w.Characters.NameOf(id)+" seeks revenge against "+d.RivalName+"!");
        }
    }
}


