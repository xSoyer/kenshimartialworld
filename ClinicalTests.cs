using System;
using System.IO;

namespace FourGates;

static class ClinicalTests {
    internal static void Run(Action<bool,string> check) {
        var d=new Disciple {Injury=8};
        check(d.ClinicalStatus(12).Contains("4 / 4"),"fresh patient");
        d.ClearAt=20;
        check(d.ClinicalStatus(12).Contains("Rest") && d.ClinicalStatus(13).Contains("1 / 4"),"one shared limit");
        d.ClearAt=0;
        check(Disciple.MedicTier(24)==0 && Disciple.MedicTier(75)==3 && Disciple.MedicTier(120)==4,"native medic thresholds");
        check(!d.Dress(12,0) && d.Dress(12,3) && !d.Dress(12,3) && d.Injury==5,"bandage work limited per patient");
        using var bytes=new MemoryStream();
        d.WriteClinical(new BinaryWriter(bytes)); bytes.Position=0;
        var loaded=new Disciple {Injury=5};
        loaded.ReadClinical(new BinaryReader(bytes));
        check(loaded.ClinicalStatus(14)==d.ClinicalStatus(14) && !loaded.Dress(15,2) && loaded.Dress(16,2),"patient timers survive reload");
        bytes.Position=0;
        new BinaryWriter(bytes).Write(double.NaN);
        bytes.Position=0;
        bool rejected=false;
        try { loaded.ReadClinical(new BinaryReader(bytes)); } catch(InvalidDataException) { rejected=true; }
        check(rejected,"reject invalid tolerance");
    }
}
