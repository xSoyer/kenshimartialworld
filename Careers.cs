using System;
using System.Linq;
using System.Collections.Generic;
using Meitou.Simulation;

namespace FourGates;

sealed partial class Disciple {
    // Stable across save, load and faction changes. Branches are schools of
    // thought within a sect, and never create hostile factions.
    internal string Branch=>(Nature&1)==0?"Courtyard":"Frontier";
    internal bool Reigning=>HomeSchool?Standing==4:NpcOffice==6;
    internal bool Captive,Acting;
    internal int BranchSeat=-1;
    internal string Appointment=>Acting?"Acting Sect Leader":BranchSeat>=0?"Branch Master / "+Path.Branches[BranchSeat].City:
        GovernedSeat>=0?"Branch Master / "+Order.All[GovernedSeat].Seat.city:"";
    internal bool HasAppointment=>Captive || Acting || BranchSeat>=0;
    internal static string OfficeName(int office)=>office==7?"Grand Elder":Order.Ranks[office];
    internal int CouncilGrade=>NpcOffice==0?Standing:NpcOffice;
    // Only the school's own trade earns an endorsement. Work counters are
    // accumulated during native actions and cleared on departure.
    internal int TradeSupport {
        get {
            double hours=Array.Find(Order.All,s=>s.Id==SectId)?.Custom.Work switch {
                Path.Labour.Counter=>CounterHours,Path.Labour.Patrol=>PatrolHours,
                Path.Labour.Craft=>CraftHours,Path.Labour.Haul=>HaulHours,
                Path.Labour.Care=>CareHours,_=>0
            };
            return 2*(int)Math.Min(6,Math.Floor(hours/4));
        }
    }
    internal bool Sponsored=>TermMerit>=12 || TermMerit>=6 && TradeSupport>0;
    internal int CouncilMerit=>Contribution+TradeSupport+Rank*10+Stage+(Personal?10:0)-Math.Min(30,Notoriety)
        +(Branch=="Courtyard"?Math.Min(30,Fame):Math.Min(10,BoutWins)*3);
    internal double Seniority(World w)=>(Npc?ServiceHours:w.GameHours)-Joined;
    // A sitting Instructor defends against the Instructor standard, not the
    // Elder standard they would need to advance. Keep both paths in sync.
    internal bool MeetsOfficeStandard(int fromGrade)=>Standing==3 && !HomeSchool &&
        fromGrade is 3 or 4 or 5 && DantianDamage<3 && Rank>=fromGrade &&
        Contribution>=fromGrade*20 && HasMastery(fromGrade-1);
    internal bool ReadyForOffice(World w)=>!Censured(w) && Seniority(w)>=24*CouncilGrade && MeetsOfficeStandard(CouncilGrade);
    internal string Career(World w) {
        int g=CouncilGrade;
        if(Censured(w)) return "Suspended from the council.";
        if(Acting) return "Acting Sect Leader / Holding office until the leader returns";
        if(g==6) return Branch+" / Leading the sect";
        if(g==7) return Branch+" / Priority in the next succession contest";
        if(ReadyForOffice(w)) {
            string office=OfficeName(g==5?7:g+1);
            return Captain(w) || Sponsored?$"{office} / Nominated by service. Trade support +{TradeSupport}.":
                $"{office} / Attend council near an officer or earn {(TradeSupport>0?6:12)} merit this term.";
        }
        if(g==5) return
            $"Grand Elder / Transcendent, {Contribution}/100 contribution, Transcendence art, {Math.Ceiling(Math.Max(0,120-Seniority(w)))}h left";
        if(g!=3 && g!=4) return "";
        int hours=(int)Math.Ceiling(Math.Max(0,24*g-Seniority(w)));
        return $"{Order.Ranks[g+1]} / {Ranks[g]}, {Contribution}/{g*20} contribution, {(g==3?"Major":"Perfection")} art, {hours}h left";
    }
}

sealed partial class Path {
    readonly record struct OfficeCandidate(CharacterId Id,Disciple D,ulong Key);
    // Unloaded incumbents keep their places. Branch heads have their own local seats.
    internal bool CouncilFull(string sect,int grade) {
        int limit=grade switch {4=>4,5=>2,6 or 7=>1,_=>0};
        return students.Values.Count(d=>d.SectId==sect && d.NpcOffice==grade &&
            (grade!=5 || d.BranchSeat<0))>=limit;
    }
    internal string CareerStatus(World w,Disciple d) {
        int next=d.CouncilGrade==5?7:d.CouncilGrade+1;
        if(d.ReadyForOffice(w) && CouncilFull(d.SectId,next))
            return next==7?"Grand Elder chosen. Await a vacancy.":
                d.Career(w)+" Full council. Incumbents can be challenged after nine days in office.";
        return d.Career(w);
    }
    // Deliver one result per represented clan, including members who were on
    // duty elsewhere when the vote took place. Never broadcast minor votes globally.
    void CouncilNews(World w,OfficeCandidate winner,string office,OfficeCandidate? runner) {
        var sent=new HashSet<int>();
        var name=w.Characters.NameOf(winner.Id);
        string result=$"{winner.D.Sect} chose {name} as {office}."+
            (runner is {} second?$" Runner-up was {w.Characters.NameOf(second.Id)}.":"");
        for(int slot=0;slot<w.Characters.HighWater;slot++) {
            if(!w.Characters.Previous[slot].Alive || w.Characters.Previous[slot].Dormant ||
               w.Characters.Cold(slot) is not {IsPlayer:true})continue;
            var id=w.Characters.IdOf(slot);
            if(Player(w,id) && Trained(w,id)?.SectId==winner.D.SectId && sent.Add(Clan(w,id)))w.Notify(id,result);
        }
    }
    // A full or over-cap legacy council can change by a one-for-one contest.
    // Never vacate a seat just because its holder is absent or a term elapsed.
    internal const int DefenceHours=3*72;
    static int CouncilScore(World w,Disciple d)=>d.CouncilMerit+(d.Captain(w)?10:0);
    static bool CanDefend(World w,CharacterCold c,Disciple d) =>
        d.NpcOffice is 4 or 5 && !d.HasAppointment && d.Seniority(w)>=DefenceHours &&
        !c.Guarding && c.Carrying.IsNone && c.ActionWork==null && c.OperateSite==null &&
        !AssignedWork(c) && c.Ai?.Behaviour!=Meitou.Simulation.Ai.AiBehaviour.Sleep &&
        School(w,d) is {} school && (!d.Npc || c.RecordId!=school.Registrar && !school.Principal(c.RecordId));
    internal static bool RetainsOffice(World w,Disciple incumbent,Disciple challenger)=>
        incumbent.MeetsOfficeStandard(incumbent.NpcOffice-1) && CouncilScore(w,incumbent)>=CouncilScore(w,challenger);
    bool ContestOffice(World w,OfficeCandidate winner,int office,List<OfficeCandidate> incumbents,
        HashSet<ulong> changed,out OfficeCandidate? retired) {
        retired=null;
        var holder=incumbents.Where(x=>x.D.SectId==winner.D.SectId && x.D.NpcOffice==office && !changed.Contains(x.Key))
            .OrderBy(x=>x.D.MeetsOfficeStandard(office-1)).ThenBy(x=>CouncilScore(w,x.D))
            .ThenBy(x=>x.D.Seniority(w)).ThenByDescending(x=>x.Key).FirstOrDefault();
        if(holder.D==null)return false;
        string title=Disciple.OfficeName(office);
        if(RetainsOffice(w,holder.D,winner.D)) {
            Contest(w,holder,winner);
            if(!winner.D.Npc)w.Notify(winner.Id,$"{w.Characters.NameOf(holder.Id)} kept the {title} post. Your contribution and service carry over.");
            return false;
        }
        Contest(w,winner,holder);
        var former=holder.D;
        string reason=former.MeetsOfficeStandard(office-1)?"won on council merit":"met the requirements you no longer meet";
        former.NpcOffice=office==5?4:0;
        former.Joined=former.Npc?former.ServiceHours:w.GameHours;
        changed.Add(holder.Key);
        retired=holder;
        RestoreFighter(w,holder.Id,former);
        if(!former.Npc)w.Notify(holder.Id,$"{w.Characters.NameOf(winner.Id)} {reason} and took your {title} post. You now serve as {(office==5?"Instructor":former.Title)}. Your contribution is unchanged.");
        return true;
    }
    internal void CareerReview(World w,bool vacanciesOnly=false) {
        if(Places(w) is not {} data) return;
        if(!vacanciesOnly) ReviewOffices(w,true);
        List<OfficeCandidate>? eligible=null;
        List<OfficeCandidate>? incumbents=null;
        for(int i=0;i<w.Characters.HighWater;i++) {
            if(!w.Characters.Previous[i].Alive || w.Characters.Previous[i].Dormant ||
               w.Characters.Cold(i) is not {Animal:null,Departed:false,IsImprisoned:false,SlaveState:not 1} c ||
               c.LastingId.IsNone || !students.TryGetValue(c.LastingId.Value,out var d) ||
               d.Standing!=3 || d.HomeSchool || c.Medical?.Dead==true || d.Censured(w)) continue;
            var id=w.Characters.IdOf(i);
            if(c.InCombat || c.Fleeing || c.Medical?.Incapacitated==true || !c.CarriedBy.IsNone || InEncounter(id)) continue;
            if(!vacanciesOnly && CanDefend(w,c,d))
                (incumbents??=new()).Add(new(id,d,c.LastingId.Value));
            if(d.NpcOffice>=5 && vacancies.Contains(d.SectId)) {
                if(d.DantianDamage>=3 && d.NpcOffice!=6) continue;
            } else {
                if(vacanciesOnly || !d.ReadyForOffice(w) || School(w,d) is not {} school) continue;
                int faction=data.Relations.IndexOf(school.Id);
                // An elected captain can stand on a service record while on a route.
                if(faction<0 || !d.Captain(w) && !d.Sponsored && !NearOfficer(w,id,faction,out _)) continue;
            }
            (eligible??=new()).Add(new(id,d,c.LastingId.Value));
        }
        if(eligible==null) return;
        var changed=new HashSet<ulong>();
        // Snapshot every slate first. An instructor cannot become an elder
        // and inherit a vacancy in the same review.
        foreach(var slate in eligible.GroupBy(x=>(x.D.SectId,Grade:x.D.CouncilGrade>=5 && vacancies.Contains(x.D.SectId)?6:x.D.CouncilGrade)).OrderByDescending(g=>g.Key.Grade)) {
            var field=slate.Where(x=>!changed.Contains(x.Key)).OrderByDescending(x=>x.D.NpcOffice==6).ThenByDescending(x=>x.D.CouncilGrade).ThenByDescending(x=>CouncilScore(w,x.D))
                .ThenByDescending(x=>x.D.Seniority(w)).ThenBy(x=>x.Key).ToArray();
            if(field.Length==0)continue;
            var winner=field[0];
            int office=slate.Key.Grade switch {6=>6,5=>7,_=>slate.Key.Grade+1};
            var senior=winner.D;
            OfficeCandidate? retired=null;
            if(CouncilFull(slate.Key.SectId,office)) {
                if(office==6) vacancies.Remove(slate.Key.SectId);
                if(office is not (4 or 5) || incumbents==null ||
                   !ContestOffice(w,winner,office,incumbents,changed,out retired))continue;
            }
            if(retired==null && field.Length>1) Contest(w,winner,field[1]);
            if(office==6) {
                vacancies.Remove(slate.Key.SectId);
                if(senior.NpcOffice==6) continue;
                senior.BranchSeat=-1;
                senior.Acting=senior.Captive=false;
                FrontierSuccession(w,slate.Key.SectId,winner.Id);
            }
            changed.Add(winner.Key);
            senior.NpcOffice=office;
            senior.Joined=senior.Npc?senior.ServiceHours:w.GameHours;
            IssuePages(w,w.Characters.Cold(winner.Id.Slot)!.Inventory,senior);
            RestoreFighter(w,winner.Id,senior);
            if(office==7) w.Announce($"{senior.Sect} / {w.Characters.NameOf(winner.Id)} became {Disciple.OfficeName(office)} of the {senior.Branch} branch.");
            else if(office!=6) CouncilNews(w,winner,Disciple.OfficeName(office),retired??(field.Length>1?field[1]:null));
        }
    }

    // Append only. Native resident identity and settlement are separate from martial rank.
    internal static readonly (string School,string Actor,string Town,string City)[] Branches={
        ("sun","59164-Dialogue.mod","18925-Newwworld.mod","Stack"),
        ("sun","59165-Dialogue.mod","55657-rebirth.mod","Sun Shield"),
        ("court","51710-Dialogue.mod","1076-gamedata.base","Bark"),
        ("court","51649-Dialogue.mod","962-gamedata.base","Brink"),
        ("court","51709-Dialogue.mod","1078-gamedata.base","Heft"),
        ("court","51712-Dialogue.mod","2601-gamedata.base","Stoat"),
        ("court","1533707-__world reactions Slavers.mod","33-gamedata.quack","Catun"),
        ("court","51711-Dialogue.mod","1074-gamedata.base","Heng"),
        ("court","51713-Dialogue.mod","55651-rebirth.mod","Sho-Battai")
    };
    internal static int LocalLord(Order? order,string record)=>Array.FindIndex(Branches,b=>b.School==order?.Code && b.Actor==record);
    int establishedBranches;
    bool BranchOwned(World w,int branch,out int site) {
        site=-1;
        if(Places(w) is not {} map)return false;
        var b=Branches[branch];
        var town=map.Sites.FirstOrDefault(t=>t.Record.Id==b.Town);
        if(town==null)return false;
        site=town.Index;
        return map.FactionId(map.FactionOfSite(site))==Order.All.First(o=>o.Code==b.School).Id;
    }
    void WelcomeOfficer(World w,CharacterCold c,Disciple d,Order sect) {
        if(d.NpcOffice==6 && (vacancies.Contains(sect.Id) ||
            students.Values.Any(x=>x!=d && x.SectId==sect.Id && x.Reigning))) d.NpcOffice=5;
        int seat=LocalLord(sect,c.RecordId);
        if(seat<0 || (establishedBranches&(1<<seat))!=0 || !BranchOwned(w,seat,out _))return;
        establishedBranches|=1<<seat;
        d.BranchSeat=seat;
    }
    // The saved student roster is keyed by permanent ID, including unloaded incumbents.
    // Reconcile legacy duplicates once in stable ID order without granting another office.
    internal void RepairOffices() {
        var heads=new Dictionary<string,Disciple>(StringComparer.Ordinal);
        var elders=new HashSet<string>(StringComparer.Ordinal);
        var branches=new HashSet<string>(StringComparer.Ordinal);
        var acting=new HashSet<string>(StringComparer.Ordinal);
        foreach(var d in students.Values) {
            if(d.Reigning) {
                if(!heads.TryAdd(d.SectId,d)) {
                    if(d.HomeSchool) {
                        var head=heads[d.SectId];
                        if(head.Headquarters=="")head.Headquarters=d.Headquarters;
                        d.Headquarters="";d.Standing=3;d.Instructor=true;
                    } else d.NpcOffice=5;
                } else vacancies.Remove(d.SectId);
            }
            if(d.NpcOffice==7 && !elders.Add(d.SectId))d.NpcOffice=5;
            if(!d.Reigning)d.Captive=false;
            if(d.Reigning || d.Standing==0){d.GovernedSeat=d.BranchSeat=-1;d.Acting=false;}
            if(d.GovernedSeat>=0 && (!d.HomeSchool || !branches.Add(Order.All[d.GovernedSeat].Seat.town)))d.GovernedSeat=-1;
            if(d.BranchSeat>=0 && (d.HomeSchool || !branches.Add(Branches[d.BranchSeat].Town)))d.BranchSeat=-1;
        }
        foreach(var d in students.Values)
            if(d.Acting && (heads.GetValueOrDefault(d.SectId)?.Captive!=true || !acting.Add(d.SectId)))d.Acting=false;
    }
    internal void ReviewOffices(World w,bool council=false) {
        if(Places(w) is not {} map)return;
        CharacterCold? Loaded(ulong key) {
            var id=w.LastingIds.Find(new LastingId(key));
            return w.Characters.IsAlive(id) && !w.Characters.Previous[id.Slot].Dormant?w.Characters.Cold(id.Slot):null;
        }
        bool Fit(KeyValuePair<ulong,Disciple> p)=>!p.Value.Censured(w) && p.Value.DantianDamage<3 &&
            Loaded(p.Key) is {IsImprisoned:false,Departed:false,SlaveState:not 1,Medical:not {Dead:true} and not {Incapacitated:true}};
        foreach(var (key,d) in students) {
            if(d.BranchSeat>=0 && (!BranchOwned(w,d.BranchSeat,out _) || d.NpcOffice is not (5 or 7)))d.BranchSeat=-1;
            if(d.GovernedSeat>=0 && (SeatOf(map,d.GovernedSeat) is not {} seat ||
                map.FactionOfSite(seat.Index)!=HomeFaction(w,d)))d.GovernedSeat=-1;
            if(!d.Reigning) {d.Captive=false;continue;}
            if(Loaded(key) is {} leader)d.Captive=leader.IsImprisoned;
        }
        foreach(var d in students.Values.Where(x=>x.Acting))
            if(!students.Values.Any(h=>h.SectId==d.SectId && h.Reigning && h.Captive))d.Acting=false;
        foreach(var head in students.Values.Where(x=>x.Reigning && x.Captive)) {
            var members=students.Where(p=>p.Value.SectId==head.SectId && p.Value!=head);
            var current=members.FirstOrDefault(p=>p.Value.Acting);
            if(current.Value!=null && Loaded(current.Key)==null && !current.Value.Censured(w))continue;
            var proxy=members.Where(p=>(p.Value.NpcOffice is 5 or 7 || head.HomeSchool && (p.Value.Heir || p.Value.Instructor)) && Fit(p))
                .OrderByDescending(p=>p.Value.NpcOffice==7).ThenByDescending(p=>p.Value.Heir)
                .ThenByDescending(p=>p.Value.Acting).ThenByDescending(p=>p.Value.CouncilMerit).ThenBy(p=>p.Key).FirstOrDefault();
            if(current.Value!=null) current.Value.Acting=false;
            if(proxy.Value!=null)proxy.Value.Acting=true;
        }
        if(!council)return;
        foreach(var group in students.Where(p=>p.Value is {HomeSchool:true,NpcOffice:5,Standing:3,Rank:>=5,Contribution:>=100} &&
            p.Value.Seniority(w)>=120 && p.Value.HasMastery(4) && Fit(p)).GroupBy(p=>p.Value.SectId)) {
            if(HeadFor(group.Key)==null || students.Values.Any(x=>x.SectId==group.Key && x.NpcOffice==7)) continue;
            var elder=group.OrderByDescending(p=>p.Value.CouncilMerit).ThenBy(p=>p.Key).First();
            elder.Value.NpcOffice=7;
            elder.Value.Joined=elder.Value.Npc?elder.Value.ServiceHours:w.GameHours;
            w.Announce(w.Characters.NameOf(w.LastingIds.Find(new LastingId(elder.Key)))+" became Grand Elder of "+elder.Value.Sect+".");
        }
        for(int i=0;i<Branches.Length;i++) {
            if((establishedBranches&(1<<i))==0 || !BranchOwned(w,i,out int site) || students.Values.Any(x=>x.BranchSeat==i))continue;
            var seat=Branches[i];
            var sect=Order.All.First(o=>o.Code==seat.School);
            var chosen=students.Where(p=>p.Value.SectId==sect.Id && p.Value.BranchSeat<0 && p.Value.NpcOffice is 5 or 7 &&
                Fit(p) && map.TownAt(At(w,w.LastingIds.Find(new LastingId(p.Key))))==site)
                .OrderByDescending(p=>p.Value.CouncilMerit).ThenBy(p=>p.Key).FirstOrDefault();
            if(chosen.Value==null)continue;
            chosen.Value.BranchSeat=i;
            w.Announce(w.Characters.NameOf(w.LastingIds.Find(new LastingId(chosen.Key)))+" now leads the "+seat.City+" branch.");
        }
    }
}
