using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Population;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Items;

namespace FourGates;

// Independent Meitou implementation of chapter service and succession.
// Design reference: Murim Overhaul, made by Roboticmadness.
sealed partial class Disciple
{
    public bool Instructor,Heir;
    public string Headquarters="";
    public int Duty,Goal;
    public double NextDuty;
    public bool HomeSchool=>IsHome(SectId) && Standing>0;
    public string Office=>(Appointment==""?"":Appointment+" / ")+(NpcOffice>0?OfficeName(NpcOffice):Standing==4?"Sect Leader":Title+(Instructor?" / Instructor":"")+(Heir?" / Heir":""));
    public string Service=>Goal>0?$"Border watch   {Duty}/{Goal} hits, blocks or dodges against enemies   /   {MeritReward} merit": "Border watch   /   Ask for a commission";
    public void ClearOffice() {
        Acting=Captive=false; BranchSeat=-1; ClearMuster(); Instructor=Heir=false; Headquarters=""; Duty=Goal=0; NextDuty=0; GovernedSeat=-1;
    }
    public void WriteChapter(BinaryWriter b) {
        b.Write(Instructor); b.Write(Heir); b.Write(Headquarters); b.Write(Duty); b.Write(Goal); b.Write(NextDuty);
    }
    public void ReadChapter(BinaryReader b) {
        Instructor=b.ReadBoolean(); Heir=b.ReadBoolean(); Headquarters=b.ReadString();
        Duty=b.ReadInt32(); Goal=b.ReadInt32(); NextDuty=b.ReadDouble();
        if(!double.IsFinite(NextDuty) || Goal is not (0 or 3 or 5 or 7) || Duty<0 || Duty>Goal ||
            ((Instructor||Heir) && (!HomeSchool || Standing is not (2 or 3))) ||
            (Headquarters!="" && (!HomeSchool || Standing!=4))) throw new InvalidDataException("Invalid chapter record");
    }
}

sealed partial class Path : ICharacterDeathObserver
{
    static string Bearing(Vector3 delta) {
        int i=((int)Math.Round(Math.Atan2(delta.X,-delta.Z)*4/Math.PI)+8)%8;
        return $"{delta.Length():0} units "+new[]{"N","NE","E","SE","S","SW","W","NW"}[i];
    }
    string Visit(World w,CharacterId id,int index) {
        if((uint)index>=Order.All.Length || Places(w) is not {} p || !Campaign(p)) return "No chapter information.";
        var s=Order.All[index];
        var site=p.Sites.FirstOrDefault(x=>x.Record.Id==s.Seat.town);
        if(site==null) return "Chapter not on this map.";
        var building=site.Buildings.FirstOrDefault(x=>w.Fixtures.ResidentsTemplate(x)==s.Chapter && !x.Destroyed);
        return s.Name+"   /   "+site.Town.Name+(building==null?" town centre":" hall")+"   /   "+
            Bearing((building?.Position??site.Position)-At(w,id))+"   /   "+s.Signature.Name;
    }
    string OfficeText(World w,Disciple d)=>OfficeText(w,d,out _);
    string OfficeText(World w,Disciple d,out ulong heirKey) {
        heirKey=0;
        if(d.Standing==4) {
            var heir=students.FirstOrDefault(x=>x.Value.SectId==d.SectId && x.Value.Heir);
            heirKey=heir.Key;
            string next="None";
            if(heir.Value!=null) {
                var id=w.LastingIds.Find(new LastingId(heir.Key));
                next=Player(w,id)?w.Characters.NameOf(id):"Away";
            }
            return $"Leader   /   Heir   {next}   /   Hall   "+(d.Headquarters==""?"Unregistered":"Registered");
        }
        if(d.Teacher==0 || d.Standing==0) return d.Office;
        var teacher=w.LastingIds.Find(new LastingId(d.Teacher));
        if(!w.Characters.IsAlive(teacher) || w.Characters.Cold(teacher.Slot) is not {} c) return d.Office;
        bool same=d.HomeSchool?Trained(w,teacher)?.SectId==d.SectId:!c.IsPlayer && Places(w)?.FactionId(c.Faction)==d.SectId;
        return d.Office+(same?"   /   Master "+d.Master:"");
    }
    string DirectoryEntry(World w,CharacterId id,Disciple d) {
        if(Places(w) is not {} data) return "No settlement data.";
        if(d.HomeSchool) {
            var head=HomeHead(d);
            if(head==null) return "No leader recorded.";
            if(head.Headquarters=="") return "Select the founder beside a player-owned indoor dummy to register a hall.";
            var f=w.Fixtures.Find(head.Headquarters);
            return f==null?"Headquarters outside loaded area.":!OwnDummy(data,f,Clan(w,id))?"Hall no longer controlled. Register a new one.":
                d.Sect+" headquarters   /   "+Bearing(f.Position-At(w,id));
        }
        var order=School(w,d);
        if(order!=null && NearOfficer(w,id,data.Relations.IndexOf(order.Id),out var official))
            return order.Name+"   /   "+w.Characters.NameOf(official)+"   /   "+Bearing(At(w,official)-At(w,id));
        var nearest=data.Sites.Where(t=>Order.All.Any(s=>(order==null||s==order) && s.Seat.town==t.Record.Id))
            .MinBy(t=>Vector3.DistanceSquared(t.Position,At(w,id)));
        if(nearest==null) return "No sect headquarters found.";
        var seat=Order.All.First(s=>s.Seat.town==nearest.Record.Id);
        return seat.Name+"   /   "+nearest.Town.Name+"   /   "+Bearing(nearest.Position-At(w,id));
    }
    static bool OwnDummy(PopulationData data,Fixture f,int owner=-1)=>Tier(f)>0 && f.Owner==(owner<0?data.PlayerFaction:owner) && !string.IsNullOrEmpty(f.Building);
    bool NearHead(World w,CharacterId id,out Disciple? head) {
        var key=SchoolKey(w,id);
        var leader=students.FirstOrDefault(p=>p.Value.SectId==key && p.Value.Standing==4);
        head=leader.Value;
        if(head==null) return false;
        var who=w.LastingIds.Find(new LastingId(leader.Key));
        return Player(w,who) && w.Characters.Cold(who.Slot)?.Medical?.Incapacitated!=true &&
            Quiet(w,who) && Vector3.DistanceSquared(At(w,id),At(w,who))<=10000;
    }
    bool AtSchool(World w,CharacterId id,Disciple d) {
        if(!d.HomeSchool || d.SectId!=SchoolKey(w,id)) return false;
        if(NearHead(w,id,out var head)) return true;
        return head!=null && Places(w) is {} p && LocalHall(w,id,d,p) is {} f && OwnDummy(p,f,Clan(w,id)) && Vector3.DistanceSquared(At(w,id),f.Position)<=10000;
    }
    string OfficeAction(World w,CharacterId id,Disciple d,Move action,string? expectedHeir) {
        if(!d.HomeSchool) return "Join your squad's school first.";
        if(d.Captive) return "You cannot issue leadership orders while imprisoned.";
        if(action==Move.Headquarters) {
            if(d.Standing!=4 || Places(w) is not {} data) return "Select your sect leader.";
            var dummy=w.Fixtures.All.Where(f=>OwnDummy(data,f,Clan(w,id)) && Vector3.DistanceSquared(f.Position,At(w,id))<=10000)
                .MinBy(f=>Vector3.DistanceSquared(f.Position,At(w,id)));
            if(dummy==null) return "Stand within 100 units of an indoor training dummy your faction owns.";
            if(BranchHalls(w,data,d).Any(x=>x.Building==dummy.Building))return "Already a branch hall.";
            d.Headquarters=dummy.Id;localSurvey=null;
            return "Headquarters registered. Members can report and train here.";
        }
        if(!NearHead(w,id,out var head)) return "Stand beside the current leader while both are at rest.";
        if(action==Move.Retire) {
            if(d.Standing!=4) return "Select your leader to hand over the school.";
            var heir=students.FirstOrDefault(p=>p.Value.SectId==d.SectId && p.Value.Heir);
            if(heir.Value==null || !Player(w,w.LastingIds.Find(new LastingId(heir.Key)))) return "Name a living heir first.";
            // A second co-op seat can replace the nominee while confirmation is in flight.
            if(!ulong.TryParse(expectedHeir,out var approved) || approved!=heir.Key)
                return "The heir changed. Check the successor and confirm retirement again.";
            Succeed(w,d,heir.Key,heir.Value);
            d.Standing=3; d.Instructor=true;
            Redye(w,id,d);
            return "Leadership transferred. The former leader is now a Core instructor.";
        }
        if(d.Standing is not (2 or 3)) return "Select an Inner or Core disciple beside the leader.";
        if(action==Move.Appoint) {
            d.Instructor=!d.Instructor;
            Redye(w,id,d);
            return d.Instructor?"Instructor appointed. Guide nearby disciples at headquarters.":"Instructor relieved.";
        }
        bool appoint=!d.Heir;
        foreach(var x in students.Values) if(x.SectId==d.SectId) x.Heir=false;
        d.Heir=appoint;
        return appoint?"Successor named. The seal passes on death or retirement.":"Heir designation removed.";
    }
    void Succeed(World w,Disciple former,ulong key,Disciple next) {
        next.Closed=former.Closed; next.NextIntake=former.NextIntake; next.Headquarters=former.Headquarters; former.Headquarters="";
        former.Captive=false;
        foreach(var member in students.Values)if(member.SectId==former.SectId)member.Acting=false;
        next.Acting=false; next.GovernedSeat=-1; next.NpcOffice=0;
        next.Field.Clear(); next.Standing=4; if(next.Lineage is {} art && next.CanLearn(art)) next.LearnPage(art,4);
        var heirId=w.LastingIds.Find(new LastingId(key));
        if(Player(w,heirId)) IssuePages(w,w.Characters.Cold(heirId.Slot)?.Inventory,next);
         next.PersonalTask=next.Personal=false; next.Heir=next.Instructor=next.Mission=false;
        next.Contacts=next.Sessions=next.Goal=next.Duty=0;
        Redye(w,w.LastingIds.Find(new LastingId(key)),next);
    }
    public void Died(World w,in CharacterDeath death) {
        if(death.Blow && !death.OffScreen) HuntCredit(w,death.Killer,death.Victim);
        if(!death.Victim.IsNone && w.Characters.Cold(death.Victim.Slot) is {IsPlayer:true} fallen &&
           students.TryGetValue(fallen.LastingId.Value,out var student)) student.Field.Clear();
        if(!death.Victim.IsNone && Trained(w,death.Victim) is {} dead) {
            dead.GovernedSeat=dead.BranchSeat=-1;
            dead.Captive=dead.Acting=false;
            if(dead.Reigning) foreach(var d0 in students.Values)if(d0.SectId==dead.SectId)d0.Acting=false;
        }
        FrontierDeath(w,death);
        JianghuDeath(w,death);
        // Witnesses must see the original office before the post becomes vacant.
        if(!death.Victim.IsNone && Trained(w,death.Victim) is {NpcOffice:4 or 5 or 7} fallenOfficer)
            fallenOfficer.NpcOffice=0;
        if(!death.Victim.IsNone && Trained(w,death.Victim) is {NpcOffice:6} head) {
            vacancies.Add(head.SectId); head.NpcOffice=0;
            int seat=District(head.SectId);
            if(seat>=0) districts[seat].Leader="Vacant";
        }
        if(death.Victim.IsNone || Trained(w,death.Victim) is not {HomeSchool:true} d) return;
        TransferHead(w,d);
        Resign(d);
    }
    void TransferHead(World w,Disciple d) {
        if(d.Standing==4) {
            bool EligibleSuccessor(System.Collections.Generic.KeyValuePair<ulong,Disciple> p) {
                if(p.Value==d || p.Value.Npc || !p.Value.HomeSchool || p.Value.SectId!=d.SectId) return false;
                if(w.Players.Factions.Count==1) return true;
                var who=w.LastingIds.Find(new LastingId(p.Key));
                return Player(w,who) && SchoolKey(w,who)==d.SectId;
            }
            var next=students.FirstOrDefault(p=>p.Value.Heir && EligibleSuccessor(p));
            if(next.Value==null) next=students.Where(EligibleSuccessor)
                .OrderByDescending(p=>p.Value.Standing).ThenByDescending(p=>p.Value.Contribution).ThenBy(p=>p.Key).FirstOrDefault();
            if(next.Value!=null) Succeed(w,d,next.Key,next.Value);
        }
    }
    bool Instructed(World w,CharacterId id,Disciple d) {
        if(!d.HomeSchool || Places(w) is not {} data) return false;
        var leader=HomeHead(d);
        if(leader==null || LocalHall(w,id,d,data) is not {} hall ||
            !OwnDummy(data,hall,Clan(w,id)) || Vector3.DistanceSquared(At(w,id),hall.Position)>10000) return false;
        foreach(var (key,member) in students) {
            if(!member.HomeSchool || member.SectId!=d.SectId || (!member.Instructor && member.NpcOffice<4) || member==d || member.Rank<d.Rank) continue;
            var who=w.LastingIds.Find(new LastingId(key));
            if(SchoolBody(w,who) && w.Characters.Cold(who.Slot)?.Medical?.Incapacitated!=true &&
                Quiet(w,who) && Vector3.DistanceSquared(At(w,who),hall.Position)<=10000) return true;
        }
        return false;
    }
    string Commission(World w,CharacterId id,Disciple d) {
        if(d.Censured(w)) return d.StandingStatus(w);
        if(d.Standing is not (1 or 2 or 3) || Places(w) is not {} p) return "Only enrolled disciples can take commissions.";
        int faction=p.Relations.IndexOf(d.SectId);
        if(d.HomeSchool?!AtSchool(w,id,d):(!Member(w,id,faction)||!NearOfficer(w,id,faction,out _)))
            return "Report to an officer or your own school.";
        return TakeDuty(d,w.GameHours);
    }
    static string TakeDuty(Disciple d,double now) {
        if(d.Goal==0) {
            if(now<d.NextDuty) return $"Next commission in {Math.Ceiling(d.NextDuty-now)} hours.";
            d.Goal=1+2*d.Standing; d.Duty=0;
            return d.Service;
        }
        if(d.Duty<d.Goal) return d.Service;
        int earned=d.MeritReward;
        d.EarnFame(2); d.Deeds+=earned; d.TermMerit+=earned; d.NextDuty=now+12; d.Duty=d.Goal=0;
        return $"Border watch complete. Earned {earned} merit.";
    }
    void Watch(World w,CharacterId who,CharacterId opponent,Disciple d) {
        if(d.Goal==0 || d.Duty>=d.Goal || (!d.Npc && !Player(w,who)) || !w.Characters.IsAlive(opponent) ||
            w.Characters.Cold(opponent.Slot) is not {} other || (other.IsPlayer && !d.Npc) || Places(w) is not {} p ||
            other.Faction<0 || other.Faction>=p.Factions.Count || p.Factions[other.Faction].Id==d.SectId) return;
        int ally=d.HomeSchool?Clan(w,who):p.Relations.IndexOf(d.SectId);
        if((!d.Npc && p.Relations.IsHostile(other.Faction,Clan(w,who))) || (ally>=0 && p.Relations.IsHostile(other.Faction,ally))) d.Duty++;
    }
}

