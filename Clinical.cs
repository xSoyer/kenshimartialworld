using System;
using System.IO;
using HarmonyLib;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Factions;

namespace FourGates;

sealed partial class Disciple {
    // The first two timers are legacy save fields. Only the common medicine limit applies.
    double qiUntil, injuryUntil, dressingUntil;
    internal bool HasClinical=>qiUntil>0 || injuryUntil>0 || dressingUntil>0;
    internal void WriteClinical(BinaryWriter b) {
        b.Write(qiUntil); b.Write(injuryUntil); b.Write(dressingUntil);
    }
    internal void ReadClinical(BinaryReader b) {
        static double Clock(BinaryReader b) {
            double t=b.ReadDouble();
            return double.IsFinite(t) && t>=0?t:throw new InvalidDataException("Invalid medicine clock");
        }
        qiUntil=Clock(b); injuryUntil=Clock(b); dressingUntil=Clock(b);
    }
    internal void HashClinical(ref StateHasher h) {
        if(HasClinical) { h.Add(qiUntil); h.Add(injuryUntil); h.Add(dressingUntil); }
    }
    internal string ClinicalStatus(double now) {
        double hours=Math.Max(0,ClearAt-now);
        if(hours>=8) return $"Rest {(int)Math.Floor(hours-8)+1}h or take a Clear blood pill.";
        return $"Medicine doses available   {(int)Math.Ceiling((8-hours)/2)} / 4";
    }
    internal static int MedicTier(float level)=>Math.Clamp((int)level/25,0,4);
    internal bool Dress(double now,int skill) {
        if(Injury<=0 || skill<=0 || now<dressingUntil) return false;
        Injury=Math.Max(0,Injury-skill);
        dressingUntil=now+4;
        return true;
    }
}

sealed partial class Path {
    // The engine reports actual bandaging here before testing diplomatic
    // relevance. A treatment order or merely carrying a kit never qualifies.
    [HarmonyPatch(typeof(FactionDeeds),nameof(FactionDeeds.FirstAid))]
    static class BandageCare {
        static void Postfix(World __0,int __1,int __2,float __3) {
            if(__3<=0 || __0.SystemOf<Path>() is not {} path) return;
            var patient=__0.Characters.IdOf(__2);
            if(__1!=__2 && path.Trained(__0,__0.Characters.IdOf(__1)) is {Field.Kind:FieldDuty.Rescue} healer &&
                __0.Characters.Cold(__2) is {Animal:null,Race.IsRobot:false})
                healer.Field.Aid(__0.LastingIds.GetOrGive(patient).Value);
            if(path.Trained(__0,patient) is not {Injury:>0} d ||
                __0.Characters.Cold(__1)?.Stats is not {} stats) return;
            bool machine=__0.Characters.Cold(__2)?.Race?.IsRobot==true;
            if(!machine && __1==__2)return;
            var medic=path.Trained(__0,__0.Characters.IdOf(__1));
            int art=medic==null?0:Styles78.Benefit(medic,"Medical");
            int before=d.Injury;
            int relief=machine?Disciple.MedicTier(stats[StatsEnumerated.Robotics]):Disciple.MedicTier(stats[StatsEnumerated.Medic])+(art+2)/3;
            if(d.Dress(__0.GameHours,relief)
               && Player(__0,patient)) path.Note(patient,(machine?"Repairs":"First aid")+$" eased internal injury by {before-d.Injury}.");
        }
    }

    // Only from the loaded, free, off-duty branch. No inventories are
    // borrowed, no jobs are issued, and emergency antidotes bypass load.
    internal void SelfCare(World w,CharacterId id,Disciple d) {
        if(w.Characters.Cold(id.Slot)?.Inventory is not {} bag || !Quiet(w,id)) return;
        bool toxic=d.ClearAt-w.GameHours>=8, poison=d.PoisonEnd>w.GameHours;
        bool need=d.Qi<=d.Capacity/4 && d.Capacity>d.Qi;
        if(!poison && !toxic && d.Injury<=0 && !need) return;
        bool machine=w.Characters.Cold(id.Slot)?.Race?.IsRobot==true;
        bool Has(int n)=>Units(bag,n)>0 && !(machine && n is 3 or 15);
        int use=poison && Has(6)?6:(toxic || poison) && Has(16)?16:
            toxic?0:
            d.Injury>=6 && Has(15)?15:d.Injury>0 && need && Has(14)?14:
            d.Injury>0 && Has(3)?3:d.Injury>=3 && Has(15)?15:
            need && Has(2)?2:need && Has(10)?10:need && Has(14)?14:0;
        if(use!=0) EconomyAction(w,id,d,use+4);
    }
}
