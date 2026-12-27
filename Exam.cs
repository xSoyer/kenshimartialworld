using System;
using System.IO;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;
namespace FourGates;

// The job and the skill are evidence of service and training, never a source of authority.
// No extra progress bars or saved fields. The exam records prior learning only on application.
sealed record SchoolCustom(S Skill,string Name,int Mission,string Duty,Path.Labour Work,string Shift,string Greeting,string Salute) {
    internal const int Threshold=20;
    internal string Invitation=>$"{Greeting} With {Name} {Threshold} or higher, you can skip the practical test. Third-rate practitioners and above can take the oath straight away.";
    internal string Trial=>$"Earn 3 trial points for {Duty}. Every 4 hours of {Shift} earns 1 trial point and 2 council points (up to 12). Sparring counts toward your trial.";
}
sealed partial record Order {
    internal SchoolCustom Custom=>customs[Code];
    static readonly System.Collections.Generic.Dictionary<string,SchoolCustom> customs=new() {
        ["court"]=new(S.MeleeDefence,"Melee Defence",FieldDuty.Escort,"a caravan escort",Path.Labour.Counter,"shop duty",
            "A grain cart lost on the salt road costs a village its winter.",
            "The Court takes its toll. We owe the road our shields."),
        ["sun"]=new(S.MeleeAttack,"Melee Attack",FieldDuty.Hunt,"a bandit hunt",Path.Labour.Patrol,"patrol",
            "The Mountain clans still test our passes. We hold them in the First Master's name.",
            "The lamps at Stack still burn, senior."),
        ["iron"]=new(S.Toughness,"Toughness",FieldDuty.Hunt,"a bandit hunt",Path.Labour.Haul,"hauling",
            "At Admag we count the times you rise. Ask the Sun wardens how often we fell.",
            "I carry my own iron, senior."),
        ["scroll"]=new(S.Science,"Science",FieldDuty.Escort,"a caravan escort",Path.Labour.Craft,"workshop duty",
            "A single page came back from the burned archive. We made a hundred copies.",
            "One copy for the archive and one for the road."),
        ["shadow"]=new(S.Stealth,"Stealth",FieldDuty.Hunt,"a bandit hunt",Path.Labour.Patrol,"patrol",
            "The Court counts every blade at Stoat. They have yet to count ours.",
            "The watch has passed. Speak softly."),
        ["reed"]=new(S.Farming,"Farming",FieldDuty.Herbs,"a herb delivery",Path.Labour.Haul,"hauling",
            "We gave the Sun's runaways a field and a roof. They taught us to bend before a blade.",
            "A bed for the fugitive. No names asked."),
        ["chain"]=new(S.MartialArts,"Martial Arts",FieldDuty.Escort,"a caravan escort",Path.Labour.Care,"first aid",
            "Slavers take a captive's sword. Tinfist taught us what two empty hands can do.",
            "No one walks back to the pens."),
        ["wheel"]=new(S.Engineering,"Engineering",FieldDuty.Tonic,"a tonic delivery",Path.Labour.Craft,"workshop duty",
            "The Sun would bury every thinking machine. We ask the old ones how they woke.",
            "The joint turns freely again, senior."),
        ["mist"]=new(S.Medic,"Field Medic",FieldDuty.Tonic,"a tonic delivery",Path.Labour.Care,"first aid",
            "We keep the lantern lit until the last stretcher clears the fog.",
            "Keep a lamp for the stragglers."),
        ["eclipse"]=new(S.Lockpicking,"Lockpicking",FieldDuty.Herbs,"a herb delivery",Path.Labour.Counter,"shop duty",
            "The Sun locked away our records. The Reed hid the people who could read them.",
            "The pages are safe, senior. The seals are intact.")
    };
}


sealed partial class Disciple
{
    public string ApplicantSect="";
    public int BreathTest, SkillTest;
    // Withdrawal confirmation is short-lived and is never restored from a save.
    internal CharacterId WithdrawOfficer=CharacterId.None;
    internal long WithdrawUntil;
    public void ClearExam() {
        ApplicantSect=""; BreathTest=SkillTest=0;
        WithdrawOfficer=CharacterId.None; WithdrawUntil=0;
    }
    public void ExamBreath() { if(ApplicantSect!="") BreathTest=Math.Min(3,BreathTest+1); }
    public void ExamContact() { if(ApplicantSect!="") SkillTest=Math.Min(3,SkillTest+1); }
    public void ExamSpar() { if(ApplicantSect!="") SkillTest=3; }
    int RequiredBreaths(Order s)=>(Trait(s.Trait)>=2?2:3)-(Wanted?Underworld(s.Id)?1:0:Fame>=5?1:0);
    bool NeedsExamBreaths=>ApplicantSect!="" && Rank==0 &&
        BreathTest<RequiredBreaths(IsHome(ApplicantSect)?Path.HomeFor(ApplicantSect):Order.All.First(o=>o.Id==ApplicantSect));
    internal Order ExamSchool=>IsHome(ApplicantSect)?Path.HomeFor(ApplicantSect):Order.All.First(o=>o.Id==ApplicantSect);
    internal string ExamName(string? household=null)=>IsHome(ApplicantSect) && !string.IsNullOrWhiteSpace(household)?household:ExamSchool.Name;
    internal string ExamProgress {
        get {
            var school=ExamSchool;
            if(Rank>0) return "Your realm qualifies you for the oath";
            int need=RequiredBreaths(school);
            return $"Meditation {Math.Min(BreathTest,need)}/{need} half-hours, practical {SkillTest}/3"+(Passed(school)?" (passed)":"");
        }
    }
    public string ExamStatus=>ExamDetails();
    internal string ExamDetails(string? household=null) {
        if(ApplicantSect=="") return "";
        var school=ExamSchool;
        string next=Passed(school)?(IsHome(school.Id)?"Return to your leader.":$"Return to {school.Seat.city}'s registrar."):
            SkillTest<3?"Ask the registrar for an examination spar or supervised lessons.":"Meditate for the remaining half-hours, then ask to take the oath.";
        return $"{ExamName(household)} / {ExamProgress}. {next}";
    }
    public bool Passed(Order s)=>Rank>0 || (ApplicantSect==s.Id && SkillTest>=3 && BreathTest>=RequiredBreaths(s));
    internal void StartExam(Order s,CharacterStats? stats) {
        if(ApplicantSect!="") return;
        ApplicantSect=s.Id;
        if(!IsHome(s.Id) && stats?.Stored(s.Custom.Skill)>=SchoolCustom.Threshold) ExamSpar();
    }
    public string Entrance(Order s,string? household=null,CharacterStats? stats=null) {
        if(!Welcome(s.Id)) return s.Name+" refuses applicants on Red Notice.";
        if(ApplicantSect!="" && ApplicantSect!=s.Id) return $"You applied to {ExamName(household)}. {ExamProgress}. Finish that exam or choose Withdraw here.";
        if(Passed(s)) return "";
        StartExam(s,stats);
        return ExamDetails(household);
    }
    internal void HashExam(ref StateHasher hash) {
        hash.Add(WithdrawOfficer); hash.Add(WithdrawUntil);
        hash.Add(ApplicantSect.Length); foreach(char c in ApplicantSect) hash.Add((int)c);
        hash.Add(BreathTest); hash.Add(SkillTest);
    }
    internal void WriteExam(BinaryWriter b) { b.Write(ApplicantSect); b.Write(BreathTest); b.Write(SkillTest); }
    internal void ReadExam(BinaryReader b) {
        ApplicantSect=b.ReadString(); BreathTest=b.ReadInt32(); SkillTest=b.ReadInt32();
        if((ApplicantSect!="" && !IsHome(ApplicantSect) && !Order.All.Any(s=>s.Id==ApplicantSect)) || BreathTest is <0 or >3 || SkillTest is <0 or >3)
            throw new InvalidDataException("Invalid entrance exam");
    }
}
