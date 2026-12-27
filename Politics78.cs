using System;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace FourGates;

sealed partial class Disciple {
    // A second, explicit answer is bound to the same officer and source sect.
    // Pending conversations expire on reload like admission offers.
    internal CharacterId CouncilWho=CharacterId.None;
    internal int CouncilPage;
    internal long CouncilUntil;
    internal ulong CouncilRival;
    internal string CouncilFrom="";
    internal void ClearCouncil() {
        CouncilWho=CharacterId.None; CouncilPage=0; CouncilUntil=0; CouncilRival=0; CouncilFrom="";
    }
}

sealed partial class Path {
    internal const int DefectionOffer=67, Defect=68, SellWatch=69, Betray=70, Embassy=71, Accord=72,
        Ultimatum=73, OpenWar=74, PeaceOffer=75, RatifyPeace=76, RelationsReport=77, Mediation=94, Reconcile=95, LastCouncil=95;
    static readonly (int page,string line)[] CouncilLines={
        (DefectionOffer,"What would it cost to defect to your sect?"),
        (Defect,"I renounce my old sect. I swear your oath as an Outer Disciple."),
        (SellWatch,"Would you pay for my sect's border patrol routes?"),
        (Betray,"I will betray my patrol and defect for 800 cats."),
        (RelationsReport,"Where do our sects stand?"),
        (Embassy,"I offer a joint training pact. What are your terms?"),
        (Accord,"Sign the pact for 15 merit. Improve relations by up to 25."),
        (Ultimatum,"I bring an ultimatum on behalf of my sect."),
        (OpenWar,"Declare war between our two sects."),
        (PeaceOffer,"Let us discuss ending hostilities between our sects."),
        (RatifyPeace,"Spend 20 merit to conclude the truce."),
        (Mediation,"Will the council mediate my branch dispute?"),
        (Reconcile,"Spend 5 merit to settle this quarrel.")
    };

    static bool CouncilOption(World w,PopulationData map,Disciple d,CharacterId who,Order target,int page) {
        if(d.Standing<1 || d.Captive || d.Censured(w)) return false;
        int pending=d.CouncilWho==who && d.CouncilFrom==d.SectId && w.Tick<d.CouncilUntil ? d.CouncilPage : 0;
        if(page is Mediation or Reconcile)
            return d.SectId==target.Id && d.Rival!=0 && d.Grudge>0 && !d.Vengeance &&
                (page==Reconcile)==(pending==Reconcile && d.CouncilRival==d.Rival);
        if(d.SectId==target.Id) return false;
        if(d.HomeSchool && (d.Standing!=4 && !d.Acting || page is not (RelationsReport or Embassy or Accord))) return false;
        var r=map.Relations;
        int a=d.HomeSchool?HomeFaction(w,d):r.IndexOf(d.SectId),b=r.IndexOf(target.Id);
        if(a<0 || b<0 || a==b || r.IsHuman(b) ||
            !d.HomeSchool && (d.Standing>3 || r.IsHuman(a) || Order.Find(map.Db,d.SectId)==null)) return false;
        if(page==RelationsReport) return true;
        bool war=r.AtWar(a,b) || r.AtWar(b,a) || r.IsHostile(a,b) || r.IsHostile(b,a);
        bool join=d.Rank>0 && d.DantianDamage<3 && d.Welcome(target.Id) && d.AssignmentKind==0;
        bool envoy=d.HomeSchool || d.NpcOffice>=5 || d.Captain(w);
        bool leader=d.NpcOffice==6 && !d.Captive || d.Acting;
        bool pact=!war && (r.Get(a,b)<50 || r.Get(b,a)<50);
        return page switch {
            DefectionOffer or Defect=>join && (page==Defect)==(pending==Defect),
            SellWatch or Betray=>join && d.Goal>0 && d.Duty>0 && war && (page==Betray)==(pending==Betray),
            Embassy or Accord=>envoy && pact && (page==Accord)==(pending==Accord),
            Ultimatum or OpenWar=>leader && !war && (page==OpenWar)==(pending==OpenWar),
            PeaceOffer or RatifyPeace=>envoy && war && (page==RatifyPeace)==(pending==RatifyPeace),
            _=>false
        };
    }

    string Council(World w,PopulationData map,CharacterId id,Disciple d,CharacterId who,Order target,int page) {
        if(!CouncilOption(w,map,d,who,target,page)) return "The terms have changed. Ask again.";
        var r=map.Relations;
        int a=d.HomeSchool?HomeFaction(w,d):r.IndexOf(d.SectId),b=r.IndexOf(target.Id);
        if(d.HomeSchool && (a!=Clan(w,id) || d.SectId!=SchoolKey(w,id))) return "Only your own school can sign.";
        if(page is Mediation or Reconcile) {
            var rival=FindGuest(w,d.Rival);
            ulong key=w.Characters.Cold(id.Slot)!.LastingId.Value;
            if(!w.Characters.IsAlive(rival) || w.Characters.Previous[rival.Slot].Dormant ||
               w.Characters.Cold(rival.Slot) is not {IsPlayer:false,Departed:false,InCombat:false} c ||
               c.Medical is {Dead:true} or {Incapacitated:true} || Range(At(w,id),At(w,rival))>10000 ||
               Trained(w,rival) is not {Npc:true,Standing:>0,Vengeance:false} other ||
               other.SectId!=d.SectId || other.Branch==d.Branch || other.Rival!=key || other.Grudge<=0)
                return "Bring your rival within 100. Only mutual branch quarrels can be mediated.";
            if(page==Reconcile) {
                d.ClearCouncil();
                if(d.Deeds<5) return "You need 5 merit.";
                d.SpendMerit(5);
                d.Rival=other.Rival=0; d.RivalName=other.RivalName=""; d.Grudge=other.Grudge=0;
                return "Both branches set aside their quarrel. Spent 5 merit.";
            }
            d.CouncilRival=d.Rival;
        }
        string pair=d.Sect+" / "+target.Name;
        if(page==RelationsReport) {
            string status=r.AtWar(a,b)||r.AtWar(b,a)?"War":r.IsHostile(a,b)||r.IsHostile(b,a)?"Hostile":
                r.IsAlly(a,b)&&r.IsAlly(b,a)?"Allied":"At peace";
            return $"{pair} / {status} ({r.Get(a,b):0}, {r.Get(b,a):0}). Elders can negotiate. Only the leader may declare war.";
        }
        if(page is DefectionOffer or SellWatch or Embassy or Ultimatum or PeaceOffer or Mediation) {
            d.CouncilWho=who; d.CouncilFrom=d.SectId; d.CouncilPage=page+1;
            d.CouncilUntil=w.Tick+(long)Math.Ceiling(45/w.TickSeconds);
            return page switch {
                Mediation=>"The council will settle your quarrel with "+d.RivalName+" for 5 merit. Confirm within 45 seconds.",
                DefectionOffer=>"Lose office, merit and duties. Keep learned arts. +5 notoriety. Your personal teacher may hold a grudge. Confirm within 45 seconds.",
                SellWatch=>"Lose rank, merit and duties. +20 notoriety and a grudge. We pay 800 cats. Confirm within 45 seconds.",
                Ultimatum=>pair+" / Both factions will fight across the world. Confirm within 45 seconds.",
                Embassy=>pair+" / 15 merit improves both sides by 25, up to alliance at 50. Confirm within 45 seconds.",
                _=>pair+" / 20 merit ends hostilities on both sides. Confirm within 45 seconds."
            };
        }
        d.ClearCouncil();
        if(page is Defect or Betray) return ChangeSect(w,id,d,target,page==Betray);
        int cost=page==Accord?15:page==RatifyPeace?20:0;
        if(d.Deeds<cost) return $"You need {cost} merit.";
        d.SpendMerit(cost);
        if(page==OpenWar) {
            r.DeclareWar(a,b); r.DeclareWar(b,a);
            return pair+" / War declared.";
        }
        if(page==RatifyPeace) {
            r.EndWar(a,b); r.EndWar(b,a);
            return pair+" / Truce agreed.";
        }
        r.Add(a,b,Math.Clamp(50-r.Get(a,b),0,25));
        r.Add(b,a,Math.Clamp(50-r.Get(b,a),0,25));
        return pair+(r.IsAlly(a,b)&&r.IsAlly(b,a)?" / Alliance sworn.":" / Joint training pact signed.");
    }

    string ChangeSect(World w,CharacterId id,Disciple d,Order target,bool betrayal) {
        var actor=w.Characters.Cold(id.Slot)!;
        var payer=w.Players.Of(actor.Faction);
        if(betrayal && payer==null) return "No faction to receive payment.";
        string former=d.Sect;
        ulong key=actor.LastingId.Value;
        if(key==0) return "No registered member.";
        if(d.Drill!="") HallJob(w,id,d);
        EndField(w,key,d,0);
        if(d.NpcOffice==6) vacancies.Add(d.SectId);
        if(d.Personal || d.Teacher!=0 && students.TryGetValue(d.Teacher,out var mentor) && mentor.SectId==d.SectId) {
            if(d.Teacher!=0 && students.TryGetValue(d.Teacher,out var tutor))
                tutor.RememberRival(key,actor.Name,5);
            d.Teacher=0; d.Master=""; d.MasterGoal=0;
        }
        if(betrayal) {
            payer!.Money+=800;
            foreach(var member in students.Values)
                if(member.Npc && member.SectId==d.SectId && member.NpcOffice>=5 && member.Rival==0)
                    member.RememberRival(key,actor.Name,5);
        }
        d.Notoriety=Math.Min(1000000,d.Notoriety+(betrayal?20:5));
        offers.Remove(id);
        Resign(d); d.ClearExam();
        d.Sect=target.Name; d.SectId=target.Id; d.Standing=1; d.Joined=w.GameHours;
        d.BeginLineage(target.Signature);
        Art.Apply(w,id,d);
        IssuePages(w,actor.Inventory,d);
        Recognize(w,id);
        NotifyDiscipline(w,id,d,former,betrayal?"Betrayed the watch (+20 notoriety, +800 cats)":"Defected to "+target.Name+" (+5 notoriety)");
        return "Outer Disciple / "+target.Name+" / "+Issue(w,id,d);
    }
}
