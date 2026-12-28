using System;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Population;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Crime;
using Meitou.Data.Fcs;
using Meitou.Simulation.Production;
using Meitou.Data.Gameplay.Ai;

namespace FourGates;

sealed partial class Disciple
{
    // Bits 0..2 track robes, bit 3 the seal and bit 4 the single pair of trousers.
    public const int PantsIssued=16;
    public int Issued,MasterGoal;
    // Belongs to the person, even on resignation or a change of school.
    public int MealDay=-1;
    internal string MealRecord=>Standing==4 || NpcOffice>=5 ? "42337-changes_otto.mod" :
        Instructor || NpcOffice==4 ? "43957-rebirth.mod" :
        Personal ? "43961-rebirth.mod" : Standing switch {
            3=>"43960-rebirth.mod", 2=>"1016-gamedata.base", _=>"42334-changes_otto.mod"
        };
    public double Joined;
    public string Drill="";
}

sealed partial class Path : IEquipObserver, ICrimeObserver
{
    string MealStatus(World w,CharacterId id,Disciple d) {
        string status=d.StandingStatus(w);
        if(d.Standing==0 || d.Censured(w) || w.Characters.Cold(id.Slot)?.Race?.IsRobot==true) return status;
        if(d.MealDay>=(int)Math.Floor(w.GameHours/24)) return status+" / Ration collected today";
        return status+" / "+Places(w)?.Db.Find(d.MealRecord)?.Name+(d.HomeSchool?" at HQ":" at Sect Hall");
    }
    internal void HallMeal(World w,CharacterId id,Disciple d) {
        int day=(int)Math.Floor(w.GameHours/24);
        if(d.Standing<1 || d.MealDay>=day || d.Censured(w) ||
           w.Sight.BuildingOf(id.Slot) is not {Length:>0} room ||
           w.Characters.Cold(id.Slot) is not {Departed:false,IsImprisoned:false,Inventory:{} bag} c ||
           c.Race?.IsRobot==true || c.Medical is {Dead:true} or {Incapacitated:true} ||
           c.InCombat || !c.CarriedBy.IsNone || Places(w) is not {} data) return;
        if(d.HomeSchool) {
            if(d.SectId!=SchoolKey(w,id) || LocalHall(w,id,d,data) is not {} hall || hall.Building!=room || !OwnDummy(data,hall,Clan(w,id))) return;
        } else {
            int owner=w.Fixtures.OwnerOf(room);
            if(SunProperty(w,room,owner) is {} campus) {
                if(!w.Fixtures.ResidentsTemplate(campus).EndsWith("-dining",StringComparison.Ordinal)) return;
            } else owner=HallOwner(w,room);
            if(owner<0 || owner>=data.Factions.Count || data.Factions[owner].Id!=d.SectId ||
               (d.Npc ? c.Faction!=owner : !Member(w,id,owner))) return;
        }
        if(data.Items.Create(d.MealRecord) is not {} food || !bag.Add(food)) return;
        d.MealDay=day;
        if(Player(w,id)) w.Feedback(id,$"Daily sect ration received. {food.Name}.");
    }
    static void Resign(Disciple d) {
        d.ClearCouncil();
        d.NpcOffice=0; d.CensureUntil=0;
        d.Field.Clear();
        d.PersonalTask=d.Personal=false; d.Lineage=null; d.ClearOffice(); d.Deeds=0; d.Issued=0; d.Joined=0;
        d.Sect=d.SectId=""; d.Standing=0; d.Mission=false; d.Contacts=d.Sessions=0;
    }
    public void CrimeNoted(World w,in CrimeEvent e)
    {
        // A defender can be reported first if their counter lands before the
        // initiating swing. Leave native crime handling untouched.
        if(e.Code==CrimeCode.Assault && !e.Victim.IsNone && w.Characters.IsAlive(e.Victim) &&
           w.Characters.IsAlive(e.Culprit) && w.Characters.Cold(e.Victim.Slot)?.Running is {} attacker &&
           attacker.Row is TaskType.FocusedMeleeAttack or TaskType.UnprovokedFocusedMeleeAttack &&
           attacker.Source==Meitou.Simulation.Ai.TaskSource.Order && attacker.Target==e.Culprit &&
           w.Characters.Cold(e.Culprit.Slot)?.Running?.Source!=Meitou.Simulation.Ai.TaskSource.Order) return;
        JianghuCrime(w,e);
        if(e.Kind!=CrimeEventKind.Witnessed || !w.Characters.IsAlive(e.Culprit) ||
           Trained(w,e.Culprit) is not {Standing:>0} d || Places(w) is not {} map) return;
        var id=e.Culprit;
        var c=w.Characters.Cold(id.Slot)!;
        bool fellow=!e.Victim.IsNone && w.Characters.IsAlive(e.Victim) &&
            Trained(w,e.Victim) is {Standing:>0} peer && peer.SectId==d.SectId;
        bool own=fellow || (e.VictimFaction>=0 && (d.HomeSchool?
            e.VictimFaction==c.Faction:map.FactionId(e.VictimFaction)==d.SectId));
        bool theft=e.Code is CrimeCode.Theft or CrimeCode.UniformTheft or CrimeCode.CropTheft or CrimeCode.Looting;
        bool assault=e.Code==CrimeCode.Assault;
        bool severe=e.Code is CrimeCode.Murder or CrimeCode.Kidnapping;
        if(!own || !(theft || assault || severe)) {
            EnforceCode(w,e);
            return;
        }
        // One sanction per incident even when a uniform theft is also reported as theft.
        int flag=theft?1:assault?2:4;
        if(d.DisciplineTick!=e.Tick) { d.DisciplineTick=e.Tick; d.Reported=0; }
        if((d.Reported&flag)!=0) return;
        d.Reported|=flag;
        int bit=Disciple.SchoolBit(d.SectId);
        bool repeat=(d.TheftWarnings&bit)!=0;
        if(theft) d.TheftWarnings|=bit;
        string reason=theft?(repeat?"repeated theft from the sect":"theft from the sect"):
            assault?"assaulting a sect member":e.Code==CrimeCode.Murder?"murdering a sect member":"kidnapping a sect member";
        if(theft && !repeat) {
            Suspend(w,id,d,reason);
            return;
        }
        string sect=d.Sect;
        if(d.Drill!="") HallJob(w,id,d);
        if(severe || d.Standing==1) {
            if(d.NpcOffice==6) vacancies.Add(d.SectId);
            TransferHead(w,d);
            EndField(w,c.LastingId.Value,d,0);
            if(d.Teacher!=0 && !e.Victim.IsNone && w.LastingIds.Find(new LastingId(d.Teacher))==e.Victim) {
                d.Teacher=0; d.Master=""; d.MasterGoal=0;
            }
            d.Expulsions|=bit;
            Resign(d);
            NotifyDiscipline(w,id,d,sect,"Expelled for "+reason);
        } else {
            if(d.NpcOffice==6) vacancies.Add(d.SectId);
            d.Acting=d.Captive=false; d.BranchSeat=d.GovernedSeat=-1;
            if(d.Standing==4) { TransferHead(w,d); d.Standing=3; d.Headquarters=""; }
            else if(d.NpcOffice>0) d.NpcOffice=d.NpcOffice==4?0:d.NpcOffice==7?5:d.NpcOffice-1;
            else if(d.Instructor) d.Instructor=false;
            else if(!d.Personal) d.Standing--;
            d.Personal=d.PersonalTask=d.Mission=d.Heir=false;
            d.MasterGoal=d.Contacts=d.Sessions=0;
            d.Joined=d.Npc?d.ServiceHours:w.GameHours;
            if(d.HomeSchool) Redye(w,id,d);
            else if(d.Npc) RefreshDress(w,id,d);
            NotifyDiscipline(w,id,d,sect,"Demoted to "+d.Office+" for "+reason);
        }
        if(Player(w,id)) uniforms.Add(id);
    }
    void Suspend(World w,CharacterId id,Disciple d,string reason) {
        int loss=Math.Clamp(d.Deeds,0,5);
        d.SpendMerit(loss);
        d.CensureUntil=w.GameHours+24;
        if(d.Drill!="") HallJob(w,id,d);
        NotifyDiscipline(w,id,d,d.Sect,$"Suspended 24h for {reason} / -{loss} merit");
    }
    void NotifyDiscipline(World w,CharacterId id,Disciple d,string sect,string result) {
        d.LastDiscipline=sect+" / "+result;
        if(Player(w,id)) Note(id,d.LastDiscipline);
        if(Player(w,id) || d.HomeSchool || students.Values.Any(x=>!x.Npc && x.Standing>0 && x.Sect==sect))
            w.Notify(id,w.Characters.NameOf(id)+" / "+d.LastDiscipline);
    }
    readonly Dictionary<CharacterId,(string Sect,long End)> offers=new();
    bool Promised(World w,CharacterId id,string? sect=null)=>offers.TryGetValue(id,out var p) &&
        w.Tick<p.End && (sect==null || p.Sect==sect);

    readonly HashSet<CharacterId> uniforms=new();
    public void EquipChanged(World w,in EquipChange e) {
        if(e.Equipped && e.ItemRecord.StartsWith("murim-",StringComparison.Ordinal)) uniforms.Add(e.Character);
    }
    internal void Recognize(World w,CharacterId id)
    {
        if(!Player(w,id) || w.Characters.Cold(id.Slot)?.Inventory is not {} bag || Places(w)==null) return;
        var d=Trained(w,id);
        if(d is {HomeSchool:true}) Redye(w,id,d);
        foreach(var item in bag.Items) {
            if(!item.Record.StartsWith("murim-",StringComparison.Ordinal) || !InventoryCommands.IsEquipmentSection(item.Section)) continue;
            foreach(var s in Order.All) {
                if(item.Record!=s.Trousers && !item.Record.StartsWith("murim-"+s.Code+"-robe-",StringComparison.Ordinal)) continue;
                item.Uniform=d is {Standing:>0} && d.SectId==s.Id?"":s.Id;
                break;
            }
        }
    }
    static Order? School(World w,Disciple d)=>Places(w) is {} p?Order.Find(p.Db,d.SectId):null;
    static bool Campaign(PopulationData data)=>data.Db.Find(Order.All[0].Token)!=null;
    bool NearOfficer(World w,CharacterId id,int faction,out CharacterId officer,List<int>? local=null,bool supervision=false)
    {
        officer=CharacterId.None;
        float range=10000;
        bool registrar=false;
        var factionOrder=Places(w) is {} map && (uint)faction<map.Factions.Count ?
            Order.Find(map.Db,map.Factions[faction].Id):null;
        for(int j=0;j<(local?.Count??w.Characters.HighWater);j++) {
            int i=local?[j]??j;
            if(i==id.Slot) continue;
            if(!w.Characters.Previous[i].Alive || w.Characters.Previous[i].Dormant || w.Characters.Cold(i) is not {IsPlayer:false,Stats:not null,Animal:null} c ||
               c.Faction!=faction || c.Departed || c.InCombat || c.Medical?.Incapacitated==true ||
               c.IsImprisoned || c.SlaveState==1 || !c.CarriedBy.IsNone) continue;
            if(c.RecordId.StartsWith(Convoy,StringComparison.Ordinal)) continue;
            bool official=c.RecordId.StartsWith("murim-",StringComparison.Ordinal) && c.RecordId.EndsWith("-registrar",StringComparison.Ordinal);
            if(!official && (registrar || (Trained(w,w.Characters.IdOf(i)) is {Npc:true} n?n.NpcGrade<3:SectDress.Grade(factionOrder,c)<3))) continue;
            float delta=Vector3.DistanceSquared(At(w,id),w.Characters.Previous[i].Position);
            if(delta<=10000 && (delta<=range || (official && !registrar)) && InSpeakingRange(w,id,w.Characters.IdOf(i)) &&
               (!supervision || CanSupervisePost(w,id,w.Characters.IdOf(i),c))) { officer=w.Characters.IdOf(i);range=delta; registrar=official; }
        }
        return !officer.IsNone;
    }
    static int Sponsor(World w,CharacterId id,PopulationData data)
    {
        // A local chapter (including the Shadow Hand in somebody else's town) takes priority.
        int town=data.TownAt(At(w,id));
        int faction=town<0?-1:data.FactionOfSite(town);
        float distance=10000;
        // A visiting chapter's registrar can enroll disciples even in another sect's town.
        for(int i=0;i<w.Characters.HighWater;i++) {
            ref readonly var hot=ref w.Characters.Previous[i];
            if(!hot.Alive || Vector3.DistanceSquared(At(w,id),hot.Position)>10000 ||
                w.Characters.Cold(i) is not {IsPlayer:false,Departed:false,InCombat:false} c ||
                (uint)c.Faction>=data.Factions.Count || c.Medical?.Incapacitated==true || c.IsImprisoned ||
                !c.RecordId.StartsWith("murim-",StringComparison.Ordinal)) continue;
            if(Order.Find(data.Db,data.Factions[c.Faction].Id)?.Registrar==c.RecordId &&
                w.Walkability.LineOfSight(At(w,id),hot.Position)) return c.Faction;
        }
        foreach(var f in w.Fixtures.All) {
            if(Tier(f)==0 || f.Owner<0 || f.Owner>=data.Factions.Count) continue;
            float gap=Vector3.DistanceSquared(At(w,id),f.Position);
            if(gap<distance && Order.Find(data.Db,data.Factions[f.Owner].Id)!=null && HallOwner(w,f.Building)==f.Owner) {
                distance=gap; faction=f.Owner;
            }
        }
        return faction;
    }
    string Issue(World w,CharacterId id,Disciple d,bool replacement=false)
    {
        var data=Places(w);
        if(data==null || School(w,d) is not {} s || d.Standing is <1 or >3) return "No sect uniform due.";
        int faction=data.Relations.IndexOf(s.Id);
        if(!Member(w,id,faction)) return "No standing at this hall.";
        var bag=w.Characters.Cold(id.Slot)?.Inventory;
        if(bag==null) return "No inventory. Collect kit later.";
        var pants=bag.All().FirstOrDefault(x=>x.Record==s.Trousers);
        if(pants!=null){
            d.Issued|=Disciple.PantsIssued;
            var dye=s.Dye(RobeColours.Grade(d));
            if(pants.ColourId!=dye){
                pants.ColourId=dye;
                if(pants.Section=="legs") CharacterRefresh.Refresh(data,w.Characters.Cold(id.Slot)!,CharacterRefreshKind.Look);
            }
        }
        // A full pack can defer the manuscript independently of the uniform.
        // The saved distribution mask excludes pages already issued, even if lost.
        bool pages=d.Lineage is {} art && d.Due(art)!=0;
        if(pages && !IssuePages(w,bag,d)) return "Make space for the manual and choose Collect kit again.";
        if(bag.All().Any(x=>x.Record==s.Token)) d.Issued|=8;
        if((d.Issued&8)==0) {
            if(data.Items.Create(s.Token) is not {} token || !bag.Add(token)) return "Make space and collect the seal and robes.";
            d.Issued|=8;
        }
        bool given=false;
        for(int rank=d.Standing;rank>=1;rank--) {
            int bit=1<<(rank-1);
            if(bag.All().Any(x=>x.Record==s.Robe(rank))) d.Issued|=bit;
            if((d.Issued&bit)!=0) continue;
            if(data.Items.Create(s.Robe(rank),1,rank*15) is not {} robe) return "Robe unavailable.";
            robe.Uniform=s.Id; robe.ColourId=s.Dye(rank);
            if(!bag.Add(robe)) return "Free a 4 x 6 space and collect robes.";
            d.Issued|=bit;given=true;
        }
        bool due=(d.Issued&Disciple.PantsIssued)==0;
        if(due || (replacement && !given && pants==null)){
            if(!due && (d.Deeds<5 || !NearOfficer(w,id,faction,out _))) return "Replacement needs 5 merit near a sect officer.";
            var c=w.Characters.Cold(id.Slot)!;
            if(data.Items.Create(s.Trousers,1,d.Standing*15) is not {} pair) return "Trousers unavailable.";
            pair.ColourId=s.Dye(RobeColours.Grade(d));
            bool worn=!bag.Items.Any(i=>i.Section=="legs") && Quiet(w,id) && !c.IsImprisoned && c.SlaveState!=1 &&
                InventoryCommands.TryEquip(bag,pair,c);
            if(worn) CharacterRefresh.Refresh(data,c,CharacterRefreshKind.Equipment);
            else {
                pair.Uniform=s.Id;
                if(!bag.Add(pair)) return "Make space for trousers. Equip the robe, then choose Collect kit again.";
            }
            d.Issued|=Disciple.PantsIssued;
            if(!due){d.SpendMerit(5);return "Replacement trousers issued for 5 merit.";}
            return given?"Seal, robes and trousers issued.":"Sect trousers issued.";
        }
        if(given) return "Sect robes issued.";
        if(!replacement) return pages?"Outstanding manuals issued.":"Kit already issued.";
        if(d.Deeds<5 || !NearOfficer(w,id,faction,out _)) return "Replacement needs 5 merit near a sect officer.";
        if(data.Items.Create(s.Robe(d.Standing),1,d.Standing*15) is not {} copy) return "No stock.";
        copy.Uniform=s.Id; copy.ColourId=s.Dye(d.Standing);
        if(!bag.Add(copy)) return "Free a 4 x 6 space.";
        d.SpendMerit(5);return "Replacement robes issued for 5 merit.";
    }
    static string Promotion(World w,Disciple d) {
        if(d.Standing is not (1 or 2)) return d.Standing==3?"Core disciple   /   All training tiers":"Outer   /   Mk I      Inner   /   Mk II and library      Core   /   Mk III";
        var hours=Math.Max(0,Math.Ceiling(24*d.Standing-(w.GameHours-d.Joined)));
        return $"Promotion requires {Disciple.Ranks[d.Standing]}   /   {hours}h of service left"+(d.Standing==2?"   /   Minor Accomplishment":"");
    }
    string Report(World w,CharacterId id,Disciple d)
    {
        var s=School(w,d);
        if(d.Censured(w)) return "Censured. Return in "+Math.Ceiling(d.CensureUntil-w.GameHours)+" hours.";
        if(d.Standing is not (1 or 2)) return d.Job;
        if(s==null && !d.HomeSchool) return Places(w) is {} p && Campaign(p)?"This is not a recognized sect.":d.MissionAction();
        int faction=s==null?-1:Places(w)!.Relations.IndexOf(s.Id);
        if(d.HomeSchool?!AtSchool(w,id,d):(!Member(w,id,faction)||!NearOfficer(w,id,faction,out _))) return "Report to your registrar, senior fighter, leader or headquarters.";
        int before=d.Standing;
        string result=Submit(d,w.GameHours);
        if(before!=d.Standing) IssuePages(w,w.Characters.Cold(id.Slot)?.Inventory,d);
        if(before!=d.Standing && d.HomeSchool) Redye(w,id,d);
        return before!=d.Standing && !d.HomeSchool ? result+". "+Issue(w,id,d)+(d.Outstanding?" Collect pages at ARTS / Sect / Sect Library.":"") : result;
    }
    static string Submit(Disciple d,double now) {
        if(d.Mission && d.Contacts>=(d.Standing==1?6:15) && d.Sessions>=(d.Standing==1?2:6)) {
            if(now-d.Joined<24*d.Standing) return "You can report for promotion in "+Math.Ceiling(24*d.Standing-(now-d.Joined))+" game hours.";
            if(d.Rank<d.Standing) return "Reach "+Disciple.Ranks[d.Standing]+" first.";
            if(d.Standing==2 && !d.HasMastery(1)) return "Equip an art at Minor Accomplishment or better.";
        }
        int before=d.Standing;
        string msg=d.MissionAction();
        if(d.Standing==before) return msg;
        d.Joined=now;
        return d.HomeSchool?msg:d.Title;
    }
    readonly HashSet<CharacterId> trainees=new();
    string HallJob(World w,CharacterId id,Disciple d) {
        var c=w.Characters.Cold(id.Slot)!;
        if(d.Drill!="") {
            c.Jobs.RemoveAll(j=>j.Type==TaskType.UseTrainingDummy && j.Site==d.Drill);
            trainees.Remove(id);d.Drill="";
            return "Sect training job removed.";
        }
        if(School(w,d)==null) return "Join a sect first.";
        var here=At(w,id);
        var dummy=w.Fixtures.All.Where(f=>Tier(f)>0 && Vector3.DistanceSquared(here,f.Position)<10000 &&
            Tier(f)<=d.Standing && TrainingAllowed(w,id,f)).MinBy(f=>Vector3.DistanceSquared(here,f.Position));
        if(dummy==null) return "Stand near a dummy allowed by your rank.";
        if(!PermaJobs.Give(c,TaskType.UseTrainingDummy,new PermaJob(TaskType.UseTrainingDummy,dummy.Id)))
            return "Could not add training. Check Jobs.";
        trainees.Add(id);d.Drill=dummy.Id;
        return $"Added Mk {Tier(dummy)} training. Press again to remove.";
    }
    void CheckTrainees(World w) {
        foreach(var id in trainees) {
            if(!w.Characters.IsAlive(id) || Trained(w,id) is not {} d || w.Characters.Cold(id.Slot) is not {} c) {
                trainees.Remove(id);continue;
            }
            if(!c.Jobs.Any(j=>j.Type==TaskType.UseTrainingDummy && j.Site==d.Drill)) {
                trainees.Remove(id);d.Drill="";continue;
            }
            var dummy=w.Fixtures.Find(d.Drill);
            if(d.Standing==0 || (dummy!=null && !TrainingAllowed(w,id,dummy))) HallJob(w,id,d);
        }
    }
    string HallGuide(World w,CharacterId id,Disciple d)
    {
        if(Places(w) is not {} data) return "Town information unavailable.";
        int faction=d.Standing==0?Sponsor(w,id,data):data.Relations.IndexOf(d.SectId);
        if(faction<0 || faction>=data.Factions.Count || Order.Find(data.Db,data.Factions[faction].Id) is not {} s)
            return "No designated sect here.";
        var here=At(w,id);
        var nearest=w.Fixtures.All.Where(f=>f.Owner==faction && Tier(f)>0 && HallOwner(w,f.Building)==faction &&
            (d.Standing==0 || TrainingAllowed(w,id,f))).MinBy(f=>Vector3.DistanceSquared(here,f.Position));
        if(nearest==null) return s.Name+" / No eligible dummy loaded.";
        var delta=nearest.Position-here;
        int i=((int)Math.Round(Math.Atan2(delta.X,-delta.Z)*4/Math.PI)+8)%8;
        return $"{s.Name} / Mk {Tier(nearest)} / {delta.Length():0} units "+new[]{"N","NE","E","SE","S","SW","W","NW"}[i];
    }
    string Assignment(World w,CharacterId id,Disciple d,bool briefing=false)
    {
        if(d.Censured(w) && d.Standing>0) return d.StandingStatus(w);
        if(!Guided(w,id,d,briefing)) return "Stand near your personal master.";
        bool sectTask=d.Standing==3 && d.Lineage!=null && !d.Personal && d.NpcOffice<5 &&
            students.TryGetValue(d.Teacher,out var mentor) &&
            (d.HomeSchool?mentor.SectId==d.SectId: w.Characters.Cold(w.LastingIds.Find(new LastingId(d.Teacher)).Slot) is {IsPlayer:false} teacher &&
                Places(w)?.FactionId(teacher.Faction)==d.SectId);
        if(d.MasterGoal==0) {
            d.MasterGoal=9;
            d.PersonalTask=sectTask;
            return (sectTask?"Page 4 trial":"Master's task")+" / Hit, block or dodge 8 times in real melee combat, then return.";
        }
        if(d.MasterGoal>1) return $"{d.MasterGoal-1} more melee hits, blocks or dodges in real combat.";
        d.MasterGoal=0; d.Deeds+=5; d.Train(8);
        bool transmit=d.PersonalTask && sectTask;
        d.PersonalTask=false;
        if(transmit) {
            d.Personal=true;
            bool delivered=IssuePages(w,w.Characters.Cold(id.Slot)?.Inventory,d);
            if(d.Equipped==Design.Slot) Art.Apply(w,id,d);
            return "Personal Disciple / "+d.Lineage!.Name+" page 4"+(delivered?".":" pending. Free space and "+(d.HomeSchool?"collect authorized pages at your hall.":"choose Collect kit."));
        }
        return "Master's instruction / 5 merit and up to 16 Qi.";
    }
}

// Change the initial loadout before the first appearance snapshot. On later loads
// the saved realm wins and existing pieces must fit in the owner's inventory.
[HarmonyPatch]
static class SectDress
{
    static readonly Type Assembly=typeof(World).Assembly.GetType("Meitou.Simulation.Bodies.CharacterAssembly",true)!;
    static readonly FieldInfo Data=Assembly.GetFields(BindingFlags.NonPublic|BindingFlags.Instance).Single(f=>f.FieldType==typeof(PopulationData));
    static readonly MethodInfo Refresh=AccessTools.Method(Assembly,"RefreshEquipment");
    static MethodBase TargetMethod()=>AccessTools.Method(Assembly,"Attach");
    static void Postfix(object __instance,CharacterCold __1) {
        if(__1.IsPlayer || __1.Animal!=null || __1.Inventory==null || __1.Stats==null) return;
        var data=(PopulationData)Data.GetValue(__instance)!;
        if(Dress(data,__1,Path.InitialRank(__1),true)) Refresh.Invoke(__instance,new object[]{__1});
    }
    // Some named faction heads have very low native faction importance.
    internal static int Grade(Order? sect,CharacterCold c) {
        if(sect!=null && c.RecordId==sect.Junior) return 1;
        if(sect?.Principal(c.RecordId)==true) return 6;
        if(sect==null) return 1;
        if(c.RecordId==sect.Registrar || c.RecordId==sect.Senior || Path.LocalLord(sect,c.RecordId)>=0) return 5;
        if(c.RecordId==sect.Tutor) return 4;
        if(c.RecordId==sect.Peer) return 2;
        if(c.RecordId==sect.Dispatch || c.RecordId==Grounds.Template(sect.Code,"core-student")) return 3;
        // Native authority is not a teaching qualification. Civilians retain their native kit.
        return c.NpcClass switch {
            Meitou.Data.Gameplay.FundamentalType.Civilian or Meitou.Data.Gameplay.FundamentalType.Trader or
                Meitou.Data.Gameplay.FundamentalType.Diplomat=>0,
            _=>1
        };
    }
    internal static bool Dress(PopulationData data,CharacterCold c,int realm,bool fresh=false,int grade=0) {
        if(realm<1 || c.IsPlayer || c.Faction==data.PlayerFaction || c.Inventory is not {} bag ||
           c.Animal!=null || c.Fighter?.IsAnimal==true || c.Stats==null || c.SlaveState==1 || c.IsImprisoned ||
           c.Medical is {Dead:true} or {Incapacitated:true} || (uint)c.Faction>=data.Factions.Count) return false;
        var sect=Order.Find(data.Db,data.Factions[c.Faction].Id);
        int rank=grade>0?grade:Grade(sect,c);
        if(rank==0)return false;
        bool fists=c.Stats.Stored(Meitou.Data.Gameplay.Bodies.StatsEnumerated.MartialArts)>
            c.Stats.Stored(Meitou.Data.Gameplay.Bodies.StatsEnumerated.MeleeAttack);
        string top=sect?.Robe(rank)??(fists?"564-gamedata.base":"2189-gamedata.base");
        bool changed=false;
        void Replace(string slot,string record,bool fill=false) {
            var old=bag.Items.FirstOrDefault(x=>x.Section==slot);
            if(old==null && !(fresh && fill)) return;
            if(old!=null) {
                if(old.LockedOn || old.IsLocked || old.Contents!=null) return;
                if(old.Record==record) {
                    if(sect!=null && old.Uniform==sect.Id && slot=="legs" && old.ColourId!=sect.Dye(rank)) {
                        old.ColourId=sect.Dye(rank); changed=true;
                    }
                    return;
                }
                var def=data.Db.Find(old.Record);
                if(def==null || old.Type!=FcsRecordType.Armour) return;
                // Keep ordinary cloth, weather gear and cosmetic items already worn.
                bool standardKit=fresh && (slot=="armour" || (slot=="legs" && sect!=null));
                bool olderRobe=sect!=null && slot=="armour" && old.Record.StartsWith("murim-"+sect.Code+"-robe-",StringComparison.Ordinal);
                // Some registrars only qualify after their martial profile is loaded.
                // Do not leave them in civilian trousers when the old pair fits in their pack.
                bool registrarLegs=slot=="legs" && sect!=null && c.RecordId==sect.Registrar;
                if(!standardKit && !olderRobe && !registrarLegs && def.GetInt("class")==0 && def.GetInt("material type")==0) return;
                if(slot=="head" && def.GetInt("class")<2 && def.GetInt("material type")<2) return;
                if(!fresh && !bag.HasRoomFor(old)) return;
            }
            var cloth=data.Items.Create(record,1,Math.Min(80,rank*15));
            if(cloth==null || cloth.EquipmentSection!=slot) return;
            if(sect!=null && (slot=="armour" || slot=="legs")) {
                cloth.ColourId=sect.Dye(rank);
                cloth.Uniform=sect.Id;
            }
            int index=old==null?-1:bag.Items.IndexOf(old);
            if(old!=null) bag.Items.RemoveAt(index);
            if(!InventoryCommands.TryEquip(bag,cloth,c)) {
                if(old!=null) bag.Items.Insert(index,old);
                return;
            }
            if(!fresh && old!=null && !bag.Add(old)) {
                bag.Items.Remove(cloth);
                bag.Items.Insert(index,old);
                return;
            }
            changed=true;
        }
        Replace("armour",top,true);
        Replace("legs",sect?.Trousers??(fists?"2193-gamedata.base":"2188-gamedata.base"),true);
        Replace("shirt","1168-gamedata.base");
        Replace("head","575-gamedata.base");
        Replace("boots","557-gamedata.base");
        return changed;
    }
}
