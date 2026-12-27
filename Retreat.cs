using System;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Movement;

namespace FourGates;

sealed partial class Disciple {
    internal int Revelations;
    internal bool Enlightened=>(Revelations & (1<<Rank))!=0;
    // One exceptional encounter per realm also provides a margin against deviation.
    internal bool Realize(int opponentRank) {
        if(DantianDamage>=3 || Experience<Required || opponentRank<=Rank || Enlightened) return false;
        Revelations|=1<<Rank;
        Experience++;
        Purity=Math.Min(100,Purity+3);
        return true;
    }
    internal bool SpendFinish(int form,int cost) {
        // Capture the method before spending. Automatic breathing may change
        // as soon as the practitioner crosses half their reserve.
        int adjusted=FinisherCost(form,cost);
        if(!Spend(adjusted)) return false;
        if(Policy==2 && adjusted>cost && Qi*10<=Capacity) {
            Injury=2;
            Purity=Math.Max(0,Purity-3);
        }
        return true;
    }

    internal string NatureEffect=>Special switch {
        1=>"Take 4% less damage",2=>"+8 capacity, +2 Qi per half hour",
        3=>"-4 breakthrough risk",4=>"+2 medicine potency",
        5=>"+35% practice under open sky",6=>"+35% practice in closed retreat",
        _=>Trait(2)<2?"+15% practice with guidance":Trait(2)>4?"+15% unguided practice":"No special training needs"
    };

    // Continuity is local to a single loaded session, like the seat reservation.
    // Interrupted practice retains every point earned but ends seclusion.
    string? room;
    double seatedHours;
    double seatEnd=-2;
    int gainPercent;
    string location="";
    internal bool CanRefinePurity=>DantianDamage<3 && Purity<100 && seatedHours<4-1e-9;
    internal string RetreatSummary=>seatEnd<0?"Meditate indoors for 2h to enter retreat.":
        gainPercent>0?$"{location} / {seatedHours:0.00} h / +{gainPercent}% Qi":$"Meditating / {seatedHours:0.00} h";
    internal void LeaveSeat() {
        seatEnd=-2; room=null; seatedHours=0; gainPercent=0; location="";
    }
    internal void Settle(double end,double hours,bool guided,bool impaired,string? building,bool cushion,bool night,int guidance=0,bool bells=false,int seatBonus=15) {
        if(hours<=0 || !double.IsFinite(hours)) return;
        if(impaired || Injury>0 || DantianDamage>=3) {
            LeaveSeat();
            Breathe(hours,guided,impaired);
            return;
        }
        if(string.IsNullOrEmpty(building)) building=null;
        if(Math.Abs(end-hours-seatEnd)>1e-8 || room!=building) seatedHours=0;
        seatEnd=end; room=building;
        bool indoors=room!=null;
        int rate=(night && bells?5:0)+(cushion?seatBonus:0)+(indoors || night?10:0)+(guided?5*Math.Clamp(guidance,0,18):0);
        rate+=Special switch {
            5 when !indoors=>35,
            0 when Trait(2)<2 && guided || Trait(2)>4 && !guided=>15,
            _=>0
        };
        double before=seatedHours;
        seatedHours+=hours;
        double ordinary=indoors?Math.Clamp(2-before,0,hours):hours;
        Breathe(ordinary,guided,false,1+rate/100.0);
        bool retreat=indoors && seatedHours>=2-1e-9;
        gainPercent=rate+(retreat?(Special==6?60:25):0);
        Breathe(hours-ordinary,guided,false,1+gainPercent/100.0);
        if(indoors && before<4-1e-9 && seatedHours>=4-1e-9) Purity=Math.Min(100,Purity+5);
        location=retreat?"Closed retreat":cushion?(seatBonus switch {75=>"Chamber",50=>"Qi platform",35=>"Refined platform",25=>"Platform",_=>"Cushion"}):indoors?"Shelter":night?"Night sky":"Open sky";
    }
}

sealed partial class Path {
    // Full reserves may still benefit from one uninterrupted indoor session.
    // Never keep a hungry or bleeding character seated solely for purity.
    static bool CanPurify(World w,CharacterId id,Disciple d)=>
        d.CanRefinePurity && w.Characters.Cold(id.Slot)?.Medical is not ({Hunger:<1.5f} or {Bleeding:>0}) &&
        w.Sight.BuildingOf(id.Slot) is {Length:>0};
    static string RetreatHint(World w,CharacterId id,Disciple d) {
        if(d.DantianDamage>=3) return "Shattered Dantian";
        if(d.Injury>0) return "Recover from internal injury before retreat.";
        var body=w.Characters.Cold(id.Slot)?.Medical;
        if(body is {Bleeding:>0}) return "Stop bleeding before retreat.";
        if(body is {Hunger:<1.5f}) return "Eat before entering retreat.";
        return d.RetreatSummary;
    }
    void Cultivate(World w,CharacterId id,Disciple d,double hours,bool guided,bool impaired) {
        var task=w.Characters.Cold(id.Slot)?.Running;
        bool seat=task is {Row:MeditationJob.Type,Task:CharacterTask.Idle,Site:not null};
        // Revalidate ownership and rank even during a long meditation.
        int bonus=0;
        if(seat && w.Buildings.Find(task!.Site!) is {} site) {
            bonus=Workshop.SeatBonus(site.Record);
            seat=bonus>0 && site.Complete && !site.Destroyed && !site.Stowed &&
                site.Owner==w.Characters.Cold(id.Slot)!.Faction &&
                System.Numerics.Vector3.DistanceSquared(At(w,id),site.Position)<=25;
        }
        else if(seat) {
            foreach(var candidate in HallSeats(w,id,d))
                if(candidate.Key==task!.Site && System.Numerics.Vector3.DistanceSquared(At(w,id),candidate.Position)<=25) {
                    bonus=candidate.Bonus;
                    break;
                }
            seat=bonus>0;
        }
        int guidance=0;
        if(guided && students.TryGetValue(d.Teacher,out var mentor))
            guidance=Guidance(w,id,d,w.LastingIds.Find(new LastingId(d.Teacher)),mentor);
        d.Settle(w.GameHours,hours,guided || Instructed(w,id,d),impaired,w.Sight.BuildingOf(id.Slot),seat,w.GameHours%24 is >=20 or <6,guidance,CarryBells(),bonus);
        bool CarryBells()=> (w.GameHours%24 is >=20 or <6) && Carries(w.Characters.Cold(id.Slot),Heirlooms.Breath);
    }
}
