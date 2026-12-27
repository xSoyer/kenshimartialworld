using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using HarmonyLib;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Population;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Ai;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Dialogue;
using Meitou.Data.Gameplay;

using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;
namespace FourGates;

sealed partial class Disciple {
    public bool Closed;
    public double NextSpar,NextDrill,NextIntake,ExamUntil,VisitAfter;
    public int RosterIndex;
    public void WriteLiving(BinaryWriter b) {
        b.Write(Closed); b.Write(NextSpar); b.Write(NextDrill); b.Write(NextIntake); b.Write(ExamUntil); b.Write(VisitAfter); b.Write(RosterIndex);
    }
    public void ReadLiving(BinaryReader b) {
        Closed=b.ReadBoolean(); NextSpar=b.ReadDouble(); NextDrill=b.ReadDouble(); NextIntake=b.ReadDouble();
        ExamUntil=b.ReadDouble(); VisitAfter=b.ReadDouble(); RosterIndex=b.ReadInt32();
        if(!double.IsFinite(NextSpar) || NextSpar<0 || !double.IsFinite(NextDrill+NextIntake+ExamUntil+VisitAfter) || Math.Min(Math.Min(NextDrill,NextIntake),Math.Min(ExamUntil,VisitAfter))<0 || RosterIndex<0)
            throw new InvalidDataException("Invalid sect service");
    }
    public void HashLiving(ref StateHasher h) {
        h.Add(Closed); h.Add(NextSpar); h.Add(NextDrill); h.Add(NextIntake); h.Add(ExamUntil); h.Add(VisitAfter); h.Add(RosterIndex);
    }
}

sealed partial class Path {
    internal static readonly Order HomeOrder=new("player","Home school","player",0,0,0,3);
    // Meitou checks this against loaded manifest IDs before the world-ready event.
    const string ChapterOwner="fourgates";
    [HarmonyPatch(typeof(Meitou.Simulation.Saving.AutonomySave),"Read")]
    static class RestoreChapterOwner {
        static void Postfix(Squad __1) {
            if(__1 is {Autonomous:true,Independent:true,AutonomyOwner:"fourgates.disciples"})
                __1.AutonomyOwner=ChapterOwner;
        }
    }
    static bool SchoolBody(World w,CharacterId id)=>w.Characters.IsAlive(id) &&
        w.Characters.Cold(id.Slot) is {IsPlayer:true,Departed:false};
    static class NativeAdmission {
        internal static readonly Action<World,PopulationData,int,Squad,int> Join=AccessTools.Method(typeof(DialogueSystem),"Join",
            new[]{typeof(World),typeof(PopulationData),typeof(int),typeof(Squad),typeof(int)})
            .CreateDelegate<Action<World,PopulationData,int,Squad,int>>();
        // 0.53 removed the dialogue check from debug recruitment. Preserve the
        // normal recruitment pool, including leader-only lines for squad heads.
        internal static bool Recruitable(World w,PopulationData data,int slot) {
            if(w.Characters.Cold(slot) is not {} c || data.Dialogue==null) return false;
            var squad=c.SquadId<0?null:w.Squads.Find(c.SquadId);
            var lines=data.Dialogue.SetFor(c.RecordId,squad?.TemplateId,squad?.Leader==w.Characters.IdOf(slot),
                false,SquadRegistry.IsAnimal(c));
            return lines.HasEffect(DialogueActions.JoinSquadFast) || lines.HasEffect(DialogueActions.JoinSquadWithEdit);
        }
    }
    bool AdmitHome(World w,PopulationData data,CharacterId id,Disciple head) {
        int faction=HomeFaction(w,head);
        if(faction<0 && head.SectId=="player") faction=data.PlayerFactionOf(w);
        var clan=w.Players.Of(faction)??w.Players.Factions[0];
        var seat=w.Players.Seats.FirstOrDefault(s=>s.Faction==clan);
        if(seat==null) return false;
        if(faction<0 || clan.Index!=faction || SquadManagement.LedSquads(w,clan).Count==0 ||
           SquadManagement.CappedHeads(w,clan)>=SquadManagement.HeadCap(w,clan,data.Bodies.MaxFactionSize)) return false;
        var building=LocalHall(w,id,head,data)?.Building;
        int size=SquadManagement.SquadSizeCap(w,data.Bodies.MaxSquadSize);
        var squad=w.Squads.All.FirstOrDefault(s=>s.Faction==faction && !s.Dead && s.Independent &&
            s.AutonomyOwner==ChapterOwner && s.AssignedHome==building && s.Members.Count<size);
        var ai=new SquadAutonomy(data);
        if(squad==null) {
            if(size<1 || SquadManagement.PlayerSquads(w,clan).Count>=SquadManagement.MaxSquadsCap(w,data.Bodies.MaxSquads)) return false;
            squad=SquadManagement.NewSquad(w,clan,data.Db,At(w,id),head.Sect);
            squad.Name=head.Sect+" Disciples";
            ai.Apply(w,new SetSquadAutonomy(squad.Id,true,true,ChapterOwner){Seat=seat.Id,Tick=w.Tick},out _);
            if(!squad.Independent) { w.Squads.Remove(squad.Id); return false; }
        }
        if(building!=null)
            ai.Apply(w,new SetSquadHome(squad.Id,building){Seat=seat.Id,Tick=w.Tick},out _);
        NativeAdmission.Join(w,data,id.Slot,squad,faction);
        return true;
    }
    sealed record Host(Order Order,int Faction,Disciple Head,ulong Key,Vector3 Place,int Prestige);
    static int Prestige(Disciple d)=>Math.Clamp(d.Fame+d.Rank*4+d.Contribution/10-d.Notoriety,0,100);
    IEnumerable<Host> Hosts(World w,PopulationData data) {
        foreach(var (key,d) in students) {
            if(!d.HomeSchool || d.Standing!=4 || d.Closed) continue;
            var id=w.LastingIds.Find(new LastingId(key));
            int faction=HomeFaction(w,d);
            if(faction<0 && d.SectId=="player") faction=data.PlayerFactionOf(w);
            if(faction<0) continue;
            if(d.Headquarters!="" && w.Fixtures.Find(d.Headquarters) is {} hall && OwnDummy(data,hall,faction))
                yield return new(HomeFor(d.SectId),faction,d,key,hall.Position,Prestige(d));
            else if(Player(w,id) && Quiet(w,id)) yield return new(HomeFor(d.SectId),faction,d,key,At(w,id),Prestige(d));
            foreach(var branch in BranchHalls(w,data,d))
                yield return new(HomeFor(d.SectId),faction,d,key,branch.Position,Prestige(d));
        }
        foreach(var (id,r) in residents) {
            var d=r.D;
            if(!w.Characters.IsAlive(id) || w.Characters.Previous[id.Slot].Dormant || d.HomeSchool || !Quiet(w,id) || w.Characters.Cold(id.Slot) is not {IsImprisoned:false,SlaveState:0} c) continue;
            if(Order.Find(data.Db,d.SectId) is {} order && (d.NpcGrade>=3 || c.RecordId==order.Registrar) && data.FactionId(c.Faction)==order.Id)
                yield return new(order,c.Faction,d,r.Key.Value,At(w,id),Prestige(d));
        }
    }
    bool Available(World w,CharacterId id,CharacterCold c) {
        if(c.Departed || c.IsImprisoned || c.SlaveState!=0 || c.IsPlayer || c.Animal!=null || c.OperateSite!=null ||
           c.Medical is {Prone:true} or {Dead:true} or {Incapacitated:true} || c.InCombat || c.Fleeing || c.LeavingBed ||
           !c.CarriedBy.IsNone || !c.Carrying.IsNone || InEncounter(id) || ProtectedStaff(c) ||
           c.NpcClass is not (FundamentalType.None or FundamentalType.Civilian or FundamentalType.Adventurer)) return false;
        // Town recruits spend much of the day walking to or sitting in bars. Leave all work,
        // sleep, player orders, rescue, combat and other travel alone, including our own approach.
        var task=(CharacterTask)w.Characters.Previous[id.Slot].Task;
        if(task==CharacterTask.Idle) return Quiet(w,id);
        return (task is CharacterTask.GoTo or CharacterTask.Rest or CharacterTask.Wander) &&
            c.Running is {Source:TaskSource.Goal,Row:TaskType.Wanderer or TaskType.WanderTown or
                TaskType.GoToTheBarAndDrink or TaskType.RelaxInTownPackage or TaskType.SitAround};
    }
    bool Candidate(World w,PopulationData data,CharacterId id,Resident r,Host h) {
        var d=r.D;
        if(d.Standing!=0 || d.Rank>2 || h.Head.Closed || !AcceptsStudent(h.Order.Id,d) || !d.Welcome(h.Order.Id) || d.DantianDamage>=3 ||
           (d.ApplicantSect!="" && d.ApplicantSect!=h.Order.Id) || h.Faction<0 || r.Faction==h.Faction ||
           data.Relations.IsHostile(r.Faction,h.Faction) || data.Relations.IsHostile(h.Faction,r.Faction) || w.Characters.Cold(id.Slot) is not {} c ||
           c.FactionImportance>(c.NpcClass==FundamentalType.Adventurer?.05f:0f) ||
           c.FormerUnique || data.Db.Find(c.RecordId)?.GetBool("unique")==true || !Available(w,id,c) || w.Squads.Find(c.SquadId)?.Shop!=null ||
           Order.Find(data.Db,data.FactionId(r.Faction)??"")!=null) return false;
        if(d.Teacher!=0 && d.Teacher==h.Key && c.FactionImportance<=0) return true;
        return data.Dialogue!=null && NativeAdmission.Recruitable(w,data,id.Slot);
    }
    static void Approach(World w,CharacterId id,Vector3 target) {
        if(w.SystemOf<MovementSystem>()==null) return;
        TaskStart.Walk(w,id.Slot,target,SpeedMode.Run,TaskType.MoveCusOrdered,TaskSource.Goal);
    }
    static bool AtExam(World w,CharacterId id,Host h)=>Vector3.DistanceSquared(At(w,id),h.Place)<=10000 &&
        w.Walkability.LineOfSight(At(w,id),h.Place);
    void AttendExam(World w,CharacterId id,Resident r,CharacterCold c,double dt,bool danger) {
        var d=r.D;
        if(danger || !ModGoals.Holds(w,id.Slot,PetitionRow) || r.Examiner is not {} h ||
           h.Head.Closed || d.ApplicantSect!=h.Order.Id || d.ServiceHours>=d.ExamUntil || c.Fleeing ||
           c.InCombat || InEncounter(id) || c.IsImprisoned || d.Injury>0 || Places(w) is not {} data) {
            r.Examiner=null; FinishTraining(w,id,r); return;
        }
        if(c.Running is not {Source:TaskSource.Goal,Row:PetitionRow} || !Quiet(w,id)) {
            if(c.Running?.Row!=PetitionRow) FinishTraining(w,id,r);
            return;
        }
        if((CharacterTask)w.Characters.Next[id.Slot].Task==CharacterTask.GoTo) return;
        if(!AtExam(w,id,h)) { FinishTraining(w,id,r); return; }
        if(!d.Passed(h.Order)) {
            r.Work+=Math.Min(dt,.5);
            ShowWork(w,id,"Entrance exam",(float)(r.Work*2));
            if(r.Work<.5) return;
        }
        FinishTraining(w,id,r);
        r.Examiner=null;
        var teacher=Hosts(w,data).FirstOrDefault(x=>x.Key==h.Key && x.Order==h.Order && AtExam(w,id,x));
        if(teacher==null || !AtExam(w,id,teacher) || !Candidate(w,data,id,r,teacher)) return;
        if(!d.Passed(teacher.Order)) ExamCredit(w,id,d);
        if(d.Passed(teacher.Order)) Petition(w,data,id,r,teacher,true);
        else r.Examiner=teacher;
    }
    bool Petition(World w,PopulationData data,CharacterId id,Resident r,Host h,bool completed=false) {
        var d=r.D;
        if(d.ApplicantSect=="") {
            d.StartExam(h.Order,w.Characters.Cold(id.Slot)?.Stats); d.ExamUntil=d.ServiceHours+24;
            h.Head.NextIntake=w.GameHours+12;
            if(Disciple.IsHome(h.Order.Id)) w.Notify(w.LastingIds.Find(new LastingId(h.Key)),w.Characters.NameOf(id)+" seeks admission to "+h.Head.Sect+".");
        }
        if(ChooserEnabled && !completed) { r.Examiner=h; return false; }
        if(!AtExam(w,id,h)) {
            Approach(w,id,h.Place);
            return false;
        }
        if(!d.Passed(h.Order)) {
            if(d.Injury>0) return false;
            // Keep a travelling applicant near the examiner between lessons.
            if(!Quiet(w,id)) Approach(w,id,h.Place);
            if(d.ServiceHours<d.NextDrill) return false;
            d.NextDrill=d.ServiceHours+.5; ExamCredit(w,id,d);
            return false;
        }
        bool home=Disciple.IsHome(h.Order.Id);
        if(home?!AdmitHome(w,data,id,h.Head):!Defection.Defect(w,data,id,h.Faction)) return false;
        // Our own exam walk may still hold MoveCusOrdered on admission.
        if(!ChooserEnabled && w.Characters.Cold(id.Slot)?.Running is {Row:TaskType.MoveCusOrdered,Source:TaskSource.Goal})
            TaskStart.End(w,id.Slot,TaskEnd.Done);
        r.Faction=h.Faction;
        d.ClearExam(); d.SectId=h.Order.Id; d.Sect=h.Head.Sect; d.Standing=1; d.Joined=d.ServiceHours;
        d.BeginLineage(home?h.Head.Lineage??Design.Default:h.Order.Signature);
        var c=w.Characters.Cold(id.Slot)!;
        IssuePages(w,c.Inventory,d); SelectLineage(c,d);
        if(home) {
            d.ReceivedRobe=false; DressMember(w,id,d);
            w.Notify(id,c.Name+" joined "+d.Sect+" as an Outer Disciple.");
        }
        RestoreFighter(w,id,d);
        return true;
    }
    int stockedLibraries;
    // Only touch registered, original faction archives. Never force an area to
    // load. An existing collection counts as stocked, even after it is removed.
    void LibraryStock(World w,PopulationData data) {
        if(stockedLibraries==(1<<Order.All.Length)-1) return;
        for(int i=0;i<Order.All.Length;i++) {
            if((stockedLibraries&(1<<i))!=0 || SeatOf(data,i) is not {} town) continue;
            var sect=Order.All[i];
            string instance="murim-"+sect.Code+"-yard-library";
            var b=town.Buildings.FirstOrDefault(x=>x.InstanceId==instance);
            if(b==null) continue;
            int owner=data.FactionIndex(sect.Id);
            var f=w.Fixtures.OfBuilding(b.Key).FirstOrDefault(x=>x.RecordId=="murim-archive");
            if(f?.Contents is not {} shelf || owner<0 || f.Owner!=owner || data.Relations.IsHuman(owner) ||
               SunProperty(w,b.Key,owner)==null) continue;
            if(shelf.Items.Count==0) {
                if(data.Items.Create(Folios.Record(sect.Signature,1)) is not {} page || !shelf.Add(page)) continue;
                w.Machines.Touch();
            }
            stockedLibraries|=1<<i;
        }
    }

    // No theft job or movement order. Only someone already at an unlocked
    // archive during free time can act, and only on items actually present.
    internal static bool Tempted(Disciple d)=>d.Standing is >=1 and <=3 && !d.HomeSchool &&
        d.NpcOffice<4 && (d.Notoriety>=10 || d.Rival!=0 && d.Grudge>=5 && (d.Vengeance || d.CouncilRival==d.Rival));
    delegate void Withdraw(Meitou.Simulation.Production.ProductionSystem system,World w,
        Meitou.Simulation.Locks.Fixture f,CharacterCold c,Meitou.Simulation.Production.TakeFromMachine request);
    static readonly Withdraw WithdrawOne=AccessTools.Method(typeof(Meitou.Simulation.Production.ProductionSystem),"TakeFromContainer").CreateDelegate<Withdraw>();
    internal static int Temptation(Meitou.Simulation.Locks.Fixture f) {
        if(f.Lock?.EffectivelyLocked==true || f.Contents==null || f.Owner<0 ||
           f.Kind!=Meitou.Simulation.Locks.FixtureKind.Container) return -1;
        for(int i=0;i<f.Contents.Items.Count;i++) {
            var item=f.Contents.Items[i];
            if(item.Record is Art.Ancient or Art.Engineering || Manuals.Index.ContainsKey(item.Record) || Folios.Template(item.Record,out _,out _)) return i;
        }
        return -1;
    }
    bool ArchiveOpportunity(World w,PopulationData data,CharacterId id,Resident r) {
        var d=r.D;
        if(!Tempted(d) || d.Censured(w) || d.Mission || d.Field.Kind!=0 || r.Active!=TaskType.None ||
           r.Destination!=null || !r.Visiting.IsNone || !MayPractise(w,id,r) ||
           w.Characters.Cold(id.Slot) is not {Inventory:{} bag,IsPlayer:false} c || ProtectedStaff(c) ||
           !InstructorFree(w,id,c) || !AvailableForPractice(w,id,c) ||
           w.Sight.BuildingOf(id.Slot) is not {} room || !room.EndsWith("-yard-library") ||
           w.SystemOf<Meitou.Simulation.Production.ProductionSystem>() is not {} prod) return false;
        int owner=w.Fixtures.OwnerOf(room);
        if(SunProperty(w,room,owner)==null || data.Relations.IsHuman(owner) || data.FactionId(owner)!=d.SectId ||
           owner!=c.Faction) return false;
        foreach(var f in w.Fixtures.OfBuilding(room)) {
            if(f.Owner!=owner || f.RecordId!="murim-archive" || Vector3.DistanceSquared(f.Position,At(w,id))>12*12 ||
               !w.Walkability.LineOfSight(At(w,id),Vector3.Lerp(At(w,id),f.Position,.75f))) continue;
            int index=Temptation(f);
            if(index<0 || !bag.Copy().Add(f.Contents!.Items[index].Copy())) continue;
            // Same-faction taking is legal to the town. Deal with a witnessed
            // attempt within the school only. Never manufacture a police bounty.
            for(int i=0;i<w.Characters.HighWater;i++) {
                if(i==id.Slot || !w.Characters.Previous[i].Alive || w.Characters.Previous[i].Dormant ||
                   w.Characters.Cold(i) is not {} peer || peer.Faction!=owner || peer.Ai?.Behaviour==AiBehaviour.Sleep ||
                   peer.Medical is {Prone:true} or {Incapacitated:true} or {Dead:true} ||
                   w.Sight.BuildingOf(i)!=room || CharacterFacts.Senses(w,i)?.Sees(id)!=true) continue;
                CrimeNoted(w,new Meitou.Simulation.Crime.CrimeEvent(w.Tick,Meitou.Simulation.Crime.CrimeEventKind.Witnessed,
                    id,Meitou.Simulation.Crime.CrimeCode.Theft,owner,0,w.Characters.IdOf(i)){VictimFaction=owner});
                return true;
            }
            WithdrawOne(prod,w,f,c,new(id,f.Id,-1,index,1){Tick=w.Tick});
            return true;
        }
        return false;
    }
    internal void LivingTick(World w,bool force=false) {
        if(!force && w.Tick%150!=0 || Places(w) is not {} data) return;
        if(w.Players.Factions.Count>1)
            foreach(var squad in w.Squads.All)
                if(!squad.Dead && !squad.Independent && data.IsPlayerFaction(w,squad.Faction))
                    foreach(var who in squad.Members) CheckClan(w,who);
        if(w.Tick%900==0) LibraryStock(w,data);
        AudienceTick(w,data);
        if(residents.Count==0) return;
        if(w.Tick%900==0) SchoolSpar(w);
        var hosts=Hosts(w,data).ToArray();
        foreach(var (id,r) in residents.OrderBy(p=>p.Value.Key.Value)) {
            var d=r.D;
            if(!w.Characters.IsAlive(id) || w.Characters.Previous[id.Slot].Dormant || r.Active==PetitionRow) continue;

            r.Examiner=null;
            if(d.Standing>0) {
                if(InEncounter(id))continue;
                // One staggered opportunity per 144,000 simulation ticks, no offscreen catch-up.
                if(!force && ChooserEnabled && (ulong)(w.Tick/150%960)==r.Key.Value%960 && ArchiveOpportunity(w,data,id,r)) continue;
                if(ChooserEnabled && (ChapterPeriod(w.GameHours)==2
                    ? ChapterRoutine(w,id,r,hosts) || PromotionRound(w,id,r,hosts)
                    : PromotionRound(w,id,r,hosts) || ChapterRoutine(w,id,r,hosts))) continue;
                if(d.HomeSchool && d.GovernedSeat<0 && w.Characters.Cold(id.Slot) is {} member && AvailableMember(w,id,member) &&
                   !AtSchool(w,id,d) && HomeHead(d) is {} head &&
                   LocalHall(w,id,head,data) is {} hall && OwnDummy(data,hall,Clan(w,id)))
                    Approach(w,id,hall.Position);
                continue;
            }
            if(d.ApplicantSect!="" && d.ServiceHours>=d.ExamUntil) { d.ClearExam(); d.ExamUntil=d.ServiceHours+12; }
            if((d.ApplicantSect=="" && d.ServiceHours<d.ExamUntil) || d.Rank>2 || hosts.Length==0 ||
               w.Characters.Cold(id.Slot) is not {} visitor || !Available(w,id,visitor)) continue;
            var pos=At(w,id);
            Host? best=null; float score=float.MaxValue;
            foreach(var h in hosts) {
                if(d.ApplicantSect=="" && h.Head.NextIntake>w.GameHours) continue;
                float reach=1200+6*h.Prestige;
                float distance=Vector3.DistanceSquared(pos,h.Place)/(reach*reach);
                if(distance>1 || distance>=score || !Candidate(w,data,id,r,h)) continue;
                best=h; score=distance;
            }
            if(best==null) continue;
            bool applying=d.ApplicantSect=="";
            Petition(w,data,id,r,best);
            // Multiple officers in one hall share the intake window.
            if(applying) foreach(var peer in hosts)
                if(peer.Faction==best.Faction && Vector3.DistanceSquared(peer.Place,best.Place)<=1800*1800)
                    peer.Head.NextIntake=Math.Max(peer.Head.NextIntake,best.Head.NextIntake);
        }
    }
    // Local time selects opportunities only. No elapsed-time catchup, free supplies
    // or remote instructor credit. All work still goes through the normal goals.
    internal static int ChapterPeriod(double hours) => (hours%24) switch {
        >=6 and <10=>1, >=10 and <16=>2, _=>0
    };
    // Once Qi is full, there may be no reason to stay idle for a
    // half-hour Session. A student can still visit an officer between walks.
    internal static bool NeedsScore(Disciple d)=>d.NeedsPracticePoints && d.Experience>=d.DrillLimit;
    internal static bool ReadyForScore(Disciple d)=>d.Rank>0 && d.Injury==0 && d.DantianDamage<3 &&
        !d.Vengeance && d.HasTime && d.NextSpar<=d.ServiceHours && d.Field.Kind==0;
    internal static bool ScorePair(Disciple a,Disciple b,ulong self,ulong peer)=>
        ReadyForScore(a) && ReadyForScore(b) && b.Teacher!=self && b.Oath!=self &&
        a.Teacher!=peer && a.Oath!=peer && Math.Abs(a.Rank-b.Rank)<=1 &&
        (NeedsScore(a) || NeedsScore(b));
    static int ScoreValue(World w,CharacterId id,Resident r,CharacterId peer,Resident rival) {
        if(!ScorePair(r.D,rival.D,r.Key.Value,rival.Key.Value))return 0;
        int a=CombatLevel(w.Characters.Cold(id.Slot),r.D);
        int b=CombatLevel(w.Characters.Cold(peer.Slot),rival.D);
        if(a<=b && NeedsScore(r.D))return r.D.ChallengeQuarters(rival.Key.Value,w.GameHours);
        // A senior with no pending XP can still offer a junior a match.
        if(!NeedsScore(r.D) && b<=a && NeedsScore(rival.D))return rival.D.ChallengeQuarters(r.Key.Value,w.GameHours);
        return 0;
    }
    internal static void RestPair(Disciple a,Disciple b,bool scored) {
        foreach(var d in new[]{a,b})
            d.NextSpar=d.ServiceHours+(scored?24+6*(3-d.Ambition):6);
    }
    internal static bool WantsForms(Disciple d)=>d.Standing is 1 or 2 && d.Mission &&
        (d.Contacts<(d.Standing==1?6:15) || d.Experience<d.DrillLimit) && d.ServiceHours>=d.NextDrill;
    internal static bool WantsPartner(Disciple d)=>d.NextSpar<=d.ServiceHours &&
        d.Experience>=d.DrillLimit && (d.Experience<d.Required ||
          d.Mission && d.Contacts<(d.Standing==1?6:15));
    bool PromotionRound(World w,CharacterId id,Resident r,Host[] hosts) {
        var d=r.D;
        if(!MayPractise(w,id,r) || r.Supply || d.NpcGrade is not (1 or 2) || r.Reserved || r.Active!=TaskType.None || r.Drill!=0 ||
           !r.Visiting.IsNone || d.Study>=0 || d.Injury>0 || d.DantianDamage>=3 || d.Censured(w) ||
           d.ServiceHours<r.NextReview || w.Characters.Cold(id.Slot) is not {} c ||
           c.Running is {} current && !(Leisure(current.Row) || current.Row is TaskType.None or TaskType.Idle) ||
           !AvailableForPractice(w,id,c,true)) return false;
        r.NextReview=d.ServiceHours+.2;
        if(d.Need.Length==0) {
            r.Drill=6;
            return true;
        }
        bool report=!d.Mission || d.Contacts>=(d.Standing==1?6:15) && d.Sessions>=(d.Standing==1?2:6) &&
            d.ServiceHours-d.Joined>=24*d.Standing && d.Rank>=d.Standing && (d.Standing==1 || d.HasMastery(1));
        if(report || WantsForms(d) && (!NeedsScore(d) || !ReadyForScore(d) || d.ServiceHours>=r.NextReviewForms)) {
            r.NextReviewForms=d.ServiceHours+6;
            if(d.HomeSchool?AtSchool(w,id,d):NearOfficer(w,id,c.Faction,out _)) {
                r.Drill=4;
                return true;
            }
            var officer=hosts.Where(h=>h.Key!=r.Key.Value && h.Order.Id==d.SectId && !h.Head.Censured(w))
                .MinBy(h=>Vector3.DistanceSquared(At(w,id),h.Place));
            if(officer!=null && Vector3.DistanceSquared(At(w,id),officer.Place)<350*350) {
                r.NextRoutine=d.ServiceHours+.5;
                var teacher=w.LastingIds.Find(new LastingId(officer.Key));
                if(!teacher.IsNone) { r.Partner=teacher; r.Drill=7; return true; }
            }
        }
        if(!WantsPartner(d) || InEncounter(id) || d.Field.Kind!=0) return false;
        // The sole junior in a chapter may practise with a free senior,
        // including the registrar at their hall post. Never commandeer a guard or player.
        var here=At(w,id);
        nearby.Clear();
        var slots=nearby;
        w.Grid.Query(here.X,here.Z,350,ref slots,static (int i,ref List<int> list)=>list.Add(i));
        CharacterId partner=CharacterId.None;
        float best=float.MaxValue;
        foreach(int slot in slots) {
            var peer=w.Characters.IdOf(slot);
            if(!FreePartner(w,id,d,peer,true)) continue;
            int value=NeedsScore(d)?ScoreValue(w,id,r,peer,residents[peer]):4;
            if(value==0)continue;
            float dist=Vector3.DistanceSquared(here,At(w,peer))+(4-value)*125000;
            if(dist<best){partner=peer; best=dist;}
        }
        if(partner.IsNone) return false;
        r.Partner=partner;
        // A wall can block sight from the courtyard. Walk to the pupil or
        // teacher before requiring a clear line of sight for a real exchange.
        r.Drill=Vector3.DistanceSquared(here,At(w,partner))>10*10 || !Eligible(w,id,partner,0) ? 8 : 5;
        return true;
    }
    internal static bool IsHallTutor(string record)=>Order.All.Any(o=>o.Registrar==record);
    bool FreePartner(World w,CharacterId id,Disciple d,CharacterId peer,bool approach=false) {
        if(peer==id || InEncounter(peer) || !residents.TryGetValue(peer,out var other) || other.Active!=TaskType.None ||
           other.D.SectId!=d.SectId || other.D.Censured(w) || other.D.NextSpar>other.D.ServiceHours ||
           !other.Visiting.IsNone || !w.Characters.IsAlive(peer) || Player(w,peer) ||
           w.Characters.Cold(peer.Slot) is not {} c || c.Fleeing || c.Guarding || c.Ai?.WorkActive==true ||
           !StudyTime((CharacterTask)w.Characters.Previous[peer.Slot].Task,c.Ai?.Behaviour) ||
           !AvailableForPractice(w,peer,c)) return false;
        // The hall registrar is assigned a permanent home post. Recognize
        // that post as teaching time, never a patrol or a generic watchman.
        bool registrar=IsHallTutor(c.RecordId);
        if(!registrar && !MayPractise(w,peer,other)) return false;
        if(c.Running is {} run && (run.Source!=TaskSource.Goal ||
           !Leisure(run.Row) && run.Row is not (TaskType.Idle or TaskType.None) &&
           !(registrar && run.Row==TaskType.StandAtGuardNodeHomebuilding))) return false;
        return approach ? other.D is {Standing:>0,DantianDamage:<3,Injury:0} && Fit(w,peer) && !CrossClan(w,id,peer) : Eligible(w,id,peer,0);
    }
    void AttendPartner(World w,CharacterId id,Resident r) {
        var peer=r.Partner;
        r.Partner=CharacterId.None;
        bool score=residents.TryGetValue(peer,out var rival) && ScoreValue(w,id,r,peer,rival)>0;
        if((score || !NeedsScore(r.D)) && !InEncounter(id) && WantsPartner(r.D) && !r.D.Censured(w) &&
           FreePartner(w,id,r.D,peer) && Vector3.DistanceSquared(At(w,id),At(w,peer))<=400)
            BeginMatch(w,id,r.D,score?2:0,peer);
        if(PairOf(id) is not {} pair || pair.A!=id || pair.B!=peer) {
            r.Drill=0; FinishTraining(w,id,r); return;
        }
        // Hold the native drill goal during the bout. Releasing it here lets
        // StayInHome send the pupil back to a chair before the first blow.
        r.Drill=9;
        var partner=residents[peer].D;
        RestPair(r.D,partner,score);
    }
    internal static bool CanContest(Disciple d,ulong key,double hour)=>
        d.NpcGrade is >=1 and <=3 || d.NpcOffice is 4 or 5 && d.Npc && !d.HasAppointment && !TutorShift(key,hour);
    bool ChapterRoutine(World w,CharacterId id,Resident r,Host[] hosts) {
        var d=r.D;
        if(!r.Visiting.IsNone) return true;
        int period=NeedsScore(d) && ReadyForScore(d)?3:ChapterPeriod(w.GameHours);
        if(period==0 || r.Reserved || (period!=2 && !d.HasTime) || (period==3?!CanContest(d,r.Key.Value,w.GameHours):d.NpcGrade is <1 or >3) || d.ServiceHours<r.NextRoutine ||
           r.Active!=TaskType.None || r.Supply || d.Study>=0 || r.Drill!=0 || d.Injury>0 || d.DantianDamage>=3 ||
           d.Censured(w) || w.Characters.Cold(id.Slot) is not {} c || c.Fleeing || ProtectedStaff(c) || !OffDuty(c) ||
           (period!=2 && !AvailableMember(w,id,c)) || !AvailableForPractice(w,id,c,period==2) ||
           c.Ai?.Behaviour==AiBehaviour.Sleep || c.Running is {Row:not (TaskType.None or TaskType.Idle or
               TaskType.StayInHome or TaskType.Wanderer or TaskType.WanderTown or TaskType.SitAround or
               TaskType.GoToTheBarAndDrink or TaskType.RelaxInTownPackage)}) return false;
        r.NextRoutine=d.ServiceHours+.5;
        if(d.Field.Kind!=0) return false;
        if(period==2) {
            if((int)d.ServiceHours%2!=(int)(r.Key.Value%2)) return false;
            r.ShiftUntil=d.ServiceHours+1;
            r.NextRoutine=d.ServiceHours+2;
            r.Supply=true;
            return true;
        }
        var here=At(w,id);
        if(period==3) {
            if(d.Rank==0 || d.NextSpar>d.ServiceHours || InEncounter(id) || !Fit(w,id)) return false;
            nearby.Clear();
            var slots=nearby;
            w.Grid.Query(here.X,here.Z,150,ref slots,static (int i,ref List<int> list)=>list.Add(i));
            CharacterId partner=CharacterId.None;
            float best=float.MaxValue;
            foreach(int slot in slots) {
                var peer=w.Characters.IdOf(slot);
                if(peer==id || !residents.TryGetValue(peer,out var rival) || !MayPractise(w,peer,rival) || rival.Active!=TaskType.None ||
                   !rival.Visiting.IsNone || !CanContest(rival.D,rival.Key.Value,w.GameHours) || rival.D.NextSpar>rival.D.ServiceHours ||
                   rival.D.Censured(w) || rival.D.Field.Kind!=0 || !IdleAt(w,peer,here,150) ||
                   !Eligible(w,id,peer,2)) continue;
                int value=ScoreValue(w,id,r,peer,rival);
                if(value==0)continue;
                if(rival.D.Teacher==r.Key.Value || rival.D.Oath==r.Key.Value) continue;
                bool tense=false;
                if(d.SectId!=rival.D.SectId && Places(w) is {} map) {
                    int left=map.Relations.IndexOf(d.SectId), right=map.Relations.IndexOf(rival.D.SectId);
                    if(left>=0 && right>=0) {
                        if(map.Relations.IsHostile(left,right) || map.Relations.IsHostile(right,left))continue;
                        tense=map.Relations.Get(left,right)<0 || map.Relations.Get(right,left)<0;
                    }
                }
                float weight=(4-value)*100000+ChallengePriority(d,rival.D,r.Key.Value,rival.Key.Value,tense)*25000+
                    Vector3.DistanceSquared(here,At(w,peer));
                if(weight<best) { best=weight; partner=peer; }
            }
            if(partner.IsNone) return false;
            if(Vector3.DistanceSquared(here,At(w,partner))>400)
                return Visit(w,id,r,partner);
            BeginMatch(w,id,d,2,partner);
            if(!InEncounter(id)) return false;
            var opponent=residents[partner].D;
            RestPair(d,opponent,true);
            return true;
        }
        if(period!=1) return false;
        var officer=hosts.Where(h=>h.Order.Id==d.SectId && h.Key!=r.Key.Value &&
            !h.Head.Censured(w) && h.Head.Injury==0 && !h.Head.Closed)
            .MinBy(h=>Vector3.DistanceSquared(h.Place,here));
        if(officer==null || Vector3.DistanceSquared(officer.Place,here)>600*600) return false;
        var mentor=w.LastingIds.Find(new LastingId(officer.Key));
        if(!AtExam(w,id,officer)) return Visit(w,id,r,mentor);
        if(d.HomeSchool?!AtSchool(w,id,d):!NearOfficer(w,id,c.Faction,out _)) return false;
        if(d.Standing is 1 or 2) ReportTraining(w,id,c,d);
        if(d.Teacher==0 && !mentor.IsNone) Seek(w,id,d,true,[mentor.Slot],true);
        if(d.ServiceHours>=d.NextDrill) {
            if(Guided(w,id,d)) r.Drill=3;
            else if(d.Mission || d.Standing==3) r.Drill=1;
        }
        return true;
    }
    // A saved personal rivalry comes first. Strained relations and contested
    // branch appointments settle priority among otherwise suitable opponents.
    internal static int ChallengePriority(Disciple a,Disciple b,ulong self,ulong key,bool tense)=>
        a.Rival==key || b.Rival==self?0:tense?1:
        a.SectId==b.SectId && a.Branch!=b.Branch && a.Contests>0 && b.Contests>0?2:3;
    internal static bool FriendlyRival(Disciple a,Disciple b,ulong key)=>
        a.Rank>0 && b.Rank>0 && b.Injury==0 && b.DantianDamage<3 &&
        Math.Abs(a.Rank-b.Rank)<=1 && !a.Vengeance && !b.Vengeance && a.Oath!=key && a.Teacher!=key &&
        (a.SectId!=b.SectId || a.Rival==key || a.Standing==b.Standing && a.Experience>=a.DrillLimit && b.Experience>=b.DrillLimit);
    bool Visit(World w,CharacterId id,Resident r,CharacterId target) {
        if(target.IsNone || !w.Characters.IsAlive(target) || w.SystemOf<MovementSystem>()==null ||
           TaskStart.Walk(w,id.Slot,At(w,target),SpeedMode.Run,TaskType.MoveCusOrdered,TaskSource.Goal)!=StartResult.Started) return false;
        sitting.Remove(id);
        r.Visiting=target;
        return true;
    }
    string Activity(World w,CharacterId id,Disciple d) {
        if(!residents.TryGetValue(id,out var r)) return d.Job;
        if(InEncounter(id)) return "In a bout";
        if(!r.Visiting.IsNone && w.Characters.IsAlive(r.Visiting)) return "Going to "+w.Characters.NameOf(r.Visiting);
        if(r.Bench is {} bench) return r.Work==0?"Going to a workstation":bench.Lesson==1?"Practising Herbalism":"Practising Alchemy";
        if(w.Characters.Cold(id.Slot)?.OperateSite!=null) return "Operating a workstation";
        if(gathering.ContainsKey(id)) return "Gathering or preparing medicine";
        if(r.PauseMode==5)return "Studying a manual";
        if(r.PauseMode==4)return "Supervised forms";
        if(r.PauseMode>0)return r.PauseMode==1?"Break / Meditation":r.PauseMode==2?"Break / Footwork":"Break / Conditioning";
        if(r.Active==DrillRow) return r.Drill switch {2 or 10=>"Practising forms",11=>"Practising footwork",12=>"Conditioning",_=>"Receiving instruction"};
        if(r.Active==WorkOrder.Study) return "Studying a manual";
        if(sitting.Contains(id)) return "Meditating";
        return d.Job;
    }
    void SchoolSpar(World w) {
        // Start independent pairs only while both partners remain off duty.
        foreach(var (id,r) in residents) {
            var d=r.D;
            if(InEncounter(id) || !MayPractise(w,id,r) || !r.Visiting.IsNone || r.Active!=TaskType.None || d.Standing==0 || d.Censured(w) || d.ServiceHours<d.NextSpar || d.Injury>0 || d.DantianDamage==3 ||
               !Fit(w,id) || !IdleAt(w,id,At(w,id),1) || (d.Experience>=d.Required && d.MasterGoal<=1)) continue;
            nearby.Clear();
            var p=At(w,id);
            var list=nearby;
            w.Grid.Query(p.X,p.Z,20,ref list,static (int i,ref List<int> slots)=>slots.Add(i));
            foreach(int slot in nearby) {
                var partner=w.Characters.IdOf(slot);
                if(partner==id || !residents.TryGetValue(partner,out var other) || !MayPractise(w,partner,other) || other.Active!=TaskType.None || !other.Visiting.IsNone || other.D.Censured(w) || !IdleAt(w,partner,p,20) ||
                   !Eligible(w,id,partner,0) || other.D.ServiceHours<other.D.NextSpar) continue;
                bool score=ScoreValue(w,id,r,partner,other)>0;
                if(score && (!CanContest(d,r.Key.Value,w.GameHours) || !CanContest(other.D,other.Key.Value,w.GameHours)))continue;
                if(!score && (NeedsScore(d) || NeedsScore(other.D))) continue;
                BeginMatch(w,id,d,score?2:0,partner);
                if(!InEncounter(id)) continue;
                RestPair(d,other.D,score);
                break;
            }
        }
    }
    bool AvailableMember(World w,CharacterId id,CharacterCold c)=>!c.IsImprisoned && c.SlaveState==0 &&
        !InEncounter(id) && Quiet(w,id) && c.OperateSite==null && (CharacterTask)w.Characters.Previous[id.Slot].Task==CharacterTask.Idle;
    internal static int TeachingGap(int ranks,float proficiency,int mastery) =>
        1+Math.Clamp(ranks,0,7)+Math.Clamp((int)(proficiency/15),0,6)+Math.Clamp(mastery,0,4);
    static S DisciplineOf(CharacterCold c)=>c.Fighter is {Unarmed:false} f?f.WeaponSkill:S.MartialArts;
    // Compare the same skill on both bodies. A defensive specialist teaches defence,
    // never an unfamiliar weapon. Shared art mastery can qualify by itself.
    internal readonly record struct Coaching(S? Skill,float Gap,int Lead,int Guidance) {
        internal string Subject=>Skill switch {
            S.Medic=>"Field Medic",S.MeleeDefence=>"Defence",S.MeleeAttack=>"Attack",
            S.MartialArts=>"Martial Arts",null=>"Art mastery",_=>Skill.ToString()!
        };
    }
    internal static Coaching Coach(CharacterCold pupil,Disciple d,CharacterCold teacher,Disciple? master) {
        if(pupil.Stats is not {} own || teacher.Stats is not {} tutor)return default;
        S? subject=null;
        float gap=0;
        void Compare(S skill) {
            float advantage=tutor.Stored(skill)-own.Stored(skill);
            if(advantage>gap) { gap=advantage; subject=skill; }
        }
        Compare(DisciplineOf(pupil));
        Compare(S.MeleeDefence);
        Compare(S.Dodge);
        Compare(S.MeleeAttack);
        int lead=0;
        if(d.Equipped>=0)foreach(var a in d.Loadout()) {
            if(Disciplines.Find(a.Design)?.Style=="Medical")Compare(S.Medic);
            if(master==null)continue;
            int known=a.Design is {} art ? master.Progress(art).Item1 :
                (master.Learned&(1<<a.Form))!=0?master.Level(a.Form):0;
            if(a.Design is {} spec) {
                int practice=master.Progress(spec).Item2;
                while(known>0 && spec.Goal(known)>practice) known--;
            }
            lead=Math.Max(lead,known-a.Level);
        }
        if(gap<=0 && lead==0)return default;
        return new(subject,gap,lead,TeachingGap((master?.Rank??Mastery(teacher))-d.Rank,gap,lead));
    }
    internal static int Guidance(World w,CharacterId id,Disciple d,CharacterId teacher,Disciple master) =>
        Coach(w.Characters.Cold(id.Slot)!,d,w.Characters.Cold(teacher.Slot)!,master).Guidance;
    readonly Dictionary<CharacterId,TrainingRecord> meditationLog=new();
    void FinishMeditation(World w,CharacterId id) {
        if(w.Characters.IsAlive(id)) Trained(w,id)?.LeaveSeat();
        if(!meditationLog.Remove(id,out var prior) || !Player(w,id) || Trained(w,id) is not {} student) return;
        var gains=prior.Gains(w,id,student);
        // A job resuming for a sliver of Qi can otherwise interrupt conversations on every tick.
        if(gains.StartsWith("Qi +0.",StringComparison.Ordinal) && !gains.Contains(',')) return;
        meditationResults.Add((id,w.Characters.NameOf(id)+" / Meditation / "+gains,
            student.VisibleQi-prior.StartQi,prior.StartInjury-student.Injury));
    }
    sealed class TrainingRecord {
        readonly float qi,practice;
        internal float StartQi=>qi;
        internal int StartInjury=>injury;
        readonly int injury,merit,fame,purity,contacts,risk,arts;
        readonly (S skill,float value)[] skills;
        static int Mastery(Disciple d)=>d.Loadout(true).Sum(a=>a.Design is {} art?d.Progress(art).Item2:d.Uses[a.Form]);
        internal TrainingRecord(World w,CharacterId id,Disciple d) {
            qi=(float)d.VisibleQi;injury=d.Injury;practice=d.CombatProgress;merit=d.Deeds;fame=d.Fame;purity=d.Purity;
            contacts=d.Contacts;risk=d.Risk;arts=Mastery(d);
            var c=w.Characters.Cold(id.Slot)!;
            skills=new[]{DisciplineOf(c),S.MeleeAttack,S.MeleeDefence,S.Dodge,S.Toughness,S.Strength,S.Dexterity,S.Athletics,S.Robotics,S.Medic}
                .Distinct().Select(s=>(s,c.Stats?.Stored(s)??0)).ToArray();
        }
        internal string Gains(World w,CharacterId id,Disciple d) {
            var changes=new List<string>();
            void Delta(string name,float amount) {
                if(Math.Abs(amount)>=.005f) changes.Add(name+" "+amount.ToString("+0.##;-0.##;0",System.Globalization.CultureInfo.InvariantCulture));
            }
            Delta("Combat XP",d.CombatProgress-practice); Delta("Injury",d.Injury-injury);
            Delta("Mastery",Mastery(d)-arts); Delta("Qi",(float)d.VisibleQi-qi); Delta("Purity",d.Purity-purity);
            Delta("Risk %",d.Risk-risk); Delta("Merit",d.Deeds-merit); Delta("Fame",d.Fame-fame);
            if(d.Contacts>contacts) Delta("Trial points",d.Contacts-contacts);
            var stats=w.Characters.Cold(id.Slot)?.Stats;
            string? trained=null;
            if(stats!=null) foreach(var (skill,value) in skills) {
                float current=stats.Stored(skill);
                if(current>value) trained??=skill.ToString();
                Delta(skill.ToString(),MathF.Floor(current)-MathF.Floor(value));
            }
            if(changes.Count==0 && trained!=null) return trained+" practised.";
            return changes.Count==0?"No gains at current limits.":string.Join(", ",changes);
        }
    }
    internal const int AskTradition=96;
    internal static OralHistory? TraditionOf(CharacterCold teacher) {
        if(teacher.Race is not {} race)return null;
        var form=BodyTradition.Of(race.StringId,race.GroupId).Name;
        foreach(var t in OralHistory.All)if(t.Form==form)return t;
        return null;
    }
    internal static S Specialty(OralHistory t)=>t.Relic switch {
        "wake"=>S.Robotics,"horn"=>S.Toughness,"tracks"=>S.Dodge,"mist"=>S.Dexterity,_=>S.MeleeDefence
    };
    internal static bool HasTrace(CharacterCold student,OralHistory t)=>student.Inventory?.All().Any(x=>
        x.Record==Heirlooms.Roll && t.Relic=="wake" || x.Record==t.Record || x.Record==t.Witness || Heirlooms.Recognize(x.Record,t)!=null)==true;
    internal static bool Keeper(CharacterCold teacher,OralHistory t)=>
        teacher.Stats?.Stored(Specialty(t))>=40;
    internal static string TraditionTalk(CharacterCold actor,CharacterCold teacher) {
        if(teacher.IsPlayer || TraditionOf(teacher) is not {} t)return "Ask a local practitioner.";
        if(!Keeper(teacher,t))return t.Reply+" Seek a "+t.TitleOfTeacher+" for the full form.";
        if(t.Relic=="wake" && Carries(actor,Heirlooms.Roll))
            return "An. I remember that name. He taught me to feel the return stroke with the power cut. Bring the roll to our lesson.";
        if(actor.Inventory!=null) foreach(var item in actor.Inventory.All())
            if(Heirlooms.Recognize(item.Record,t) is {} vestige) return t.TitleOfTeacher+" / "+vestige.Lesson;
        bool found=HasTrace(actor,t);
        string answer=found?(actor.Inventory!.All().Any(x=>x.Record==t.Record)?t.Reading:t.Memory):
            t.Reply+" Bring me "+t.Title+" if you ever find it.";
        return t.TitleOfTeacher+" / "+answer;
    }
    internal static string TraditionLesson(CharacterCold student,CharacterCold teacher,bool apply=false) {
        if(TraditionOf(teacher) is not {} t || !Keeper(teacher,t) || student.Stats is not {} stats)return "";
        var skill=Specialty(t);
        float gap=teacher.Stats!.Stored(skill)-stats.Stored(skill);
        if(gap<=0)return "";
        bool proof=HasTrace(student,t);
        if(apply)stats.Gain(skill,Math.Min(gap,proof?.6f:.3f),CharacterStats.XpCap,ExperienceSource.Work);
        return " / "+t.Form+" "+(skill==S.MeleeDefence?"Defence":skill.ToString())+(proof?" (history x2)":"");
    }
    internal static int LessonCredit(int guidance)=>1+Math.Clamp(guidance,0,18)/4;
    internal static string PracticePreview(Disciple d,int credit) {
        int xp=Math.Clamp(d.DrillLimit-d.Experience,0,credit);
        return xp>0?$"+{xp} combat XP":"Practice XP capped";
    }
    static int ArtPractice(Disciple d,EquippedArt art)=>art.Design is {} spec?d.Progress(spec).Item2:d.Uses[art.Form];
    static int CoachingPoints(Disciple d,Disciple teacher,EquippedArt art,int guidance,int initial) {
        int Cap(int level)=>art.Design is {} spec?spec.Goal(level):Manuals.Goals[level];
        int standard=Cap(Math.Min(2,art.Pages));
        int prior=ArtPractice(d,art);
        int current=prior+Math.Clamp(standard-prior,0,initial);
        int ceiling=ArtPractice(teacher,art);
        // Beyond basic drills the teacher must be ahead, and the student must own the page.
        int limit=ceiling>current?Math.Min(ceiling,Cap(art.Pages)):standard;
        return current-prior+Math.Clamp(limit-current,0,guidance);
    }
    internal static string LessonPreview(CharacterCold pupil,Disciple d,CharacterCold teacher,Disciple master) {
        var plan=Coach(pupil,d,teacher,master);
        int g=plan.Guidance;
        if(g==0)return "No stronger skill or shared art in your current style.";
        int credit=LessonCredit(g);
        int mastery=d.Loadout().Sum(a=>CoachingPoints(d,master,a,g,credit));
        int purity=g<4?0:Math.Clamp(100-d.Purity,0,g/2);
        double qi=Math.Clamp(d.Capacity-d.VisibleQi,0,credit*2);
        return "30m / "+PracticePreview(d,credit)+(plan.Skill!=null?" / "+plan.Subject:"")+
            (mastery>0?$" / +{mastery} mastery":"")+(purity>0?$" / +{purity} purity":"")+
            (qi>0?" / +"+Disciple.FormatProgress((float)qi)+" Qi":"")+TraditionLesson(pupil,teacher);
    }
    string SchoolDrill(World w,CharacterId id,Disciple d,double now,int guidance=0) {
        if(d.Censured(w)) return "Censured. Drills resume in "+Math.Ceiling(d.CensureUntil-w.GameHours)+" hours.";
        if(d.Injury>0 || d.DantianDamage==3 || w.Characters.Cold(id.Slot)?.Medical is {Hunger:<1.5f} or {Bleeding:>0})
            return "Recover before drilling.";
        if(now<d.NextDrill) return "The next lesson starts in "+Math.Ceiling((d.NextDrill-now)*60)+" minutes.";
        var c=w.Characters.Cold(id.Slot)!;
        var instructor=guidance>0?w.LastingIds.Find(new LastingId(d.Teacher)):CharacterId.None;
        var teacher=!instructor.IsNone && w.Characters.IsAlive(instructor)?w.Characters.Cold(instructor.Slot):null;
        var tutor=teacher!=null?Trained(w,instructor):null;
        var plan=teacher!=null && tutor!=null?Coach(c,d,teacher,tutor):default;
        if(guidance>0 && plan.Guidance!=guidance)return "Your master can no longer teach this style.";
        d.NextDrill=now+4;
        d.Contact(); Fundamentals(w,id,d,LessonCredit(guidance));
        if(guidance==0)c.Stats?.Gain(DisciplineOf(c),.4f);
        else if(plan.Skill is {} skill)c.Stats?.Gain(skill,Math.Min(plan.Gap,.12f*guidance));
        if(guidance>0) {
            TraditionLesson(c,teacher!,true);
            foreach(var art in d.Loadout()) {
                int gain=CoachingPoints(d,tutor!,art,guidance,0);
                if(gain>0)d.PracticeOne(art,gain);
            }
            if(guidance>=4) d.Purity=Math.Min(100,d.Purity+guidance/2);
            Art.Apply(w,id,d);
        } else ApplyLesson(w,id,d);
        return "Supervised forms   /   "+d.Job;
    }
    sealed record Instruction(CharacterId Teacher,string Sect,bool Exam,bool Personal,double Start,bool Forms=false) {
        internal int Exercise {get;init;}
        internal TrainingRecord? Baseline {get;init;}
        internal S Style {get;init;}
        internal double Paid;
    }
    static string ExerciseLabel(int mode)=>mode switch {1=>"Weapon or fist drills",2=>"Footwork",_=>"Conditioning"};
    // Native skill gains per game hour, identical for residents and the squad.
    internal static void PhysicalGain(World w,CharacterId id,int exercise,double hours) {
        if(hours<=0 || !double.IsFinite(hours) || !w.Characters.IsAlive(id) ||
           w.Characters.Cold(id.Slot) is not {Stats:{} stats} c) return;
        var practice=BodyPractice(c,exercise);
        if(practice.Calibrate)stats.Gain(S.Robotics,(float)(.18*hours),CharacterStats.XpCap,ExperienceSource.Work);
        double adjusted=hours*(1+practice.Percent/100.0);
        void Earn(S skill,float rate)=>stats.Gain(skill,(float)(rate*adjusted),CharacterStats.XpCap,ExperienceSource.Work);
        switch(exercise) {
            case 1: Earn(DisciplineOf(c),.48f); Earn(S.Dexterity,.12f); break;
            case 2: Earn(S.Dodge,.32f); Earn(S.Athletics,.25f); break;
            case 3:
                Earn(S.Strength,.4f);
                if(Shek(c)) Earn(S.Toughness,.1f);
                break;
        }
    }
    static bool ExerciseReady(World w,CharacterId id,int mode) =>
        Player(w,id) && Quiet(w,id) && w.Characters.Cold(id.Slot) is {IsImprisoned:false,Stats:not null,Animal:null} c &&
        c.Medical is not ({Dead:true} or {Prone:true} or {Bleeding:>0} or {Hunger:<1.5f}) &&
        (mode!=2 || c.Medical?.LegsMessedUp!=true);
    internal string ExerciseOrder(World w,CharacterId id,Disciple d,int mode) {
        if(!Player(w,id) || mode is <0 or >3) return "Select a fighter.";
        if(instruction.TryGetValue(id,out var old) && old.Exercise>0) {
            if(mode!=0) return "Already practising. Use Stop practice first.";
            StopInstruction(w,id);
            return ExerciseLabel(old.Exercise)+" / "+old.Baseline!.Gains(w,id,d);
        }
        if(mode==0) return "No physical practice in progress.";
        if(InEncounter(id) || id==Owner || instruction.ContainsKey(id) || lessons.ContainsKey(id) ||
           gathering.ContainsKey(id) || desk.ContainsKey(id) || !ExerciseReady(w,id,mode))
            return "Finish other work and stand still, healthy and outside combat.";
        var style=DisciplineOf(w.Characters.Cold(id.Slot)!);
        StopPractice(w,id);
        if(!WorkOrder.Begin(w,id,DrillRow)) return "Unable to start practice.";
        instruction[id]=new(CharacterId.None,"",false,false,w.GameHours) {
            Exercise=mode,Style=style,Baseline=new(w,id,d)
        };
        ShowWork(w,id,ExerciseLabel(mode),0);
        var training=BodyPractice(w.Characters.Cold(id.Slot)!,mode);
        return (mode==1?style+" and Dexterity":mode==2?"Dodge and Athletics":Shek(w.Characters.Cold(id.Slot)!)?"Strength and Toughness":"Strength")+
            (training.Calibrate?" + Robotics":"")+(training.Name==""?"":" / "+training.Name)+
            (training.Percent>0?" +"+training.Percent+"% drill XP":"")+" / Move to finish.";
    }
    readonly Dictionary<CharacterId,Instruction> instruction=new();
    bool CanInstruct(World w,CharacterId id,Disciple d,Instruction lesson) {
        if(!Player(w,id) || !Quiet(w,id) || Owner==id || InEncounter(id) || d.Injury>0 || d.DantianDamage==3 ||
           d.Censured(w) || w.Characters.Cold(id.Slot) is not {IsImprisoned:false,Departed:false} self ||
           self.Medical is {Dead:true} or {Prone:true} or {Hunger:<1.5f} or {Bleeding:>0}) return false;
        var who=lesson.Teacher;
        if(!who.IsNone && (!w.Characters.IsAlive(who) || InEncounter(who) ||
           w.Characters.Cold(who.Slot) is not {IsImprisoned:false,Departed:false,InCombat:false} teacher ||
           teacher.Medical is {Dead:true} or {Incapacitated:true} || !teacher.CarriedBy.IsNone)) return false;
        if(lesson.Forms) return d.SectId==lesson.Sect && d.Standing>0 && d.Equipped>=0 &&
            d.Loadout().Any() && w.GameHours>=d.NextYard && AtForms(w,id,d,SurveyPlaces(w,id,d));
        if(lesson.Personal) return !who.IsNone && w.Characters.Cold(who.Slot)!.LastingId.Value==d.Teacher && TeacherObstacle(w,id,d,personal:true)==null;
        if(lesson.Exam ? d.Standing!=0 || d.ApplicantSect!=lesson.Sect : d.Standing==0 || d.SectId!=lesson.Sect) return false;
        if(Disciple.IsHome(lesson.Sect)) return lesson.Exam?NearHead(w,id,out _):AtSchool(w,id,d);
        if(who.IsNone || Places(w) is not {} map) return false;
        var official=w.Characters.Cold(who.Slot)!;
        return map.Relations.IndexOf(lesson.Sect)==official.Faction && !map.Relations.IsHostile(official.Faction,self.Faction) &&
            Vector3.DistanceSquared(At(w,id),At(w,who))<=10000 &&
            (InSpeakingRange(w,id,who) || w.Sight.BuildingOf(id.Slot) is {Length:>0} building && building==w.Sight.BuildingOf(who.Slot));
    }
    string BeginInstruction(World w,CharacterId id,Disciple d,CharacterId who,bool personal=false) {
        if(instruction.ContainsKey(id)) return "Training takes half an hour. Finish this session first.";
        if(d.DantianDamage==3) return Disciple.ShatteredNotice;
        if(d.NextDrill>w.GameHours) return "The next lesson starts in "+Math.Ceiling((d.NextDrill-w.GameHours)*60)+" minutes.";
        bool exam=!personal && d.Standing==0;
        string sect=exam?d.ApplicantSect:d.SectId;
        CharacterId officer=CharacterId.None;
        if(!personal && !Disciple.IsHome(sect) && (sect=="" || Places(w) is not {} data ||
           !NearOfficer(w,id,data.Relations.IndexOf(sect),out officer,who.IsNone?null:[who.Slot])))
            return "Train beside your registrar or leader.";
        else if(!personal && !Disciple.IsHome(sect)) who=officer;
        var lesson=new Instruction(who,sect,exam,personal,w.GameHours);
        if(personal && TeacherObstacle(w,id,d,personal:true) is {} reason) return d.Master+" / "+reason;
        if(!CanInstruct(w,id,d,lesson)) return "Stand still beside your instructor, healthy and outside combat.";
        if(gathering.ContainsKey(id) || lessons.ContainsKey(id) || desk.ContainsKey(id)) return "Finish your current work first.";
        StopPractice(w,id);
        if(!WorkOrder.Begin(w,id,DrillRow)) return "Unable to begin training.";
        instruction.Add(id,lesson);
        ShowWork(w,id,"Supervised training",0);
        return personal && Trained(w,who) is {} master?
            "Training for "+LessonPreview(w.Characters.Cold(id.Slot)!,d,w.Characters.Cold(who.Slot)!,master):
            "Training for half an hour. "+PracticePreview(d,1)+" / "+(exam?"Entry exam":DisciplineOf(w.Characters.Cold(id.Slot)!).ToString());
    }
    void StopInstruction(World w,CharacterId id) {
        if(!instruction.Remove(id)) return;
        if(w.Characters.IsAlive(id) && w.Characters.Cold(id.Slot) is {} practitioner) PracticeDraw(practitioner,false);
        WorkOrder.Finish(w,id,DrillRow);
        HideWork(w,id);
    }
    static void ExamCredit(World w,CharacterId id,Disciple d) {
        d.Meditate(true,false);
        d.ExamContact();
        Fundamentals(w,id,d,1);
    }
    void InstructionTick(World w) {
        foreach(var (id,lesson) in instruction) {
            if(lesson.Exercise>0) {
                if(!WorkOrder.Active(w,id,DrillRow) || !ExerciseReady(w,id,lesson.Exercise) || InEncounter(id) ||
                   lesson.Exercise==1 && DisciplineOf(w.Characters.Cold(id.Slot)!)!=lesson.Style) {
                    StopInstruction(w,id);
                    if(Player(w,id) && Trained(w,id) is {} fighter)
                        w.Notify(id,ExerciseLabel(lesson.Exercise)+" / "+lesson.Baseline!.Gains(w,id,fighter));
                    continue;
                }
                PracticeDraw(w.Characters.Cold(id.Slot)!,true);
                double elapsed=w.GameHours-lesson.Start;
                PhysicalGain(w,id,lesson.Exercise,elapsed-lesson.Paid);
                lesson.Paid=elapsed;
                ShowWork(w,id,ExerciseLabel(lesson.Exercise)+" / "+(int)(elapsed*60)+" min",(float)(elapsed*2%1));
                continue;
            }
            if(!WorkOrder.Active(w,id,DrillRow) || Trained(w,id) is not {} d || !CanInstruct(w,id,d,lesson)) {
                StopInstruction(w,id);
                if(Player(w,id)) w.Notify(id,lesson.Forms?"Practice interrupted. Return to the courtyard.":
                    lesson.Personal && Trained(w,id) is {} pupil && TeacherObstacle(w,id,pupil,personal:true) is {} reason?
                    "Lesson stopped / "+reason:"Training interrupted. Return to your instructor.");
                continue;
            }
            PracticeDraw(w.Characters.Cold(id.Slot)!,true);
            double time=w.GameHours-lesson.Start;
            if(time<.5) { ShowWork(w,id,lesson.Forms?"School forms":"Supervised training",(float)(time*2)); continue; }
            StopInstruction(w,id);
            var record=new TrainingRecord(w,id,d);
            if(lesson.Forms) {
                Fundamentals(w,id,d,Math.Min(3,d.Standing));
                ApplyLesson(w,id,d);
                d.NextYard=w.GameHours+6;
                w.Notify(id,"School forms / "+record.Gains(w,id,d));
            }
            else if(lesson.Exam) { ExamCredit(w,id,d); w.Notify(id,d.ExamStatus+" / "+record.Gains(w,id,d)); }
            else {
                int guidance=lesson.Personal && Trained(w,lesson.Teacher) is {} tutor?Guidance(w,id,d,lesson.Teacher,tutor):0;
                string report=SchoolDrill(w,id,d,w.GameHours,guidance);
                w.Notify(id,report.StartsWith("Supervised forms",StringComparison.Ordinal)?
                    (lesson.Personal?"Master lesson / ":"Supervised forms / ")+record.Gains(w,id,d):report);
            }
        }
    }
    string LivingAction(World w,CharacterId id,Disciple d,int action) {
        if(Places(w) is not {} data) return "No local school.";
        if(action==2) return BeginInstruction(w,id,d,CharacterId.None);
        if(action==3) { d.RosterIndex=(d.RosterIndex+1)%Math.Max(1,Roster(d).Length); return "Roster updated."; }
        if(!d.HomeSchool || d.Standing!=4) return "Select the founder or current leader.";
        if(action==0) { d.Closed=!d.Closed; return d.Closed?"Admissions suspended.":"Applications welcome."; }
        if(action==4) {
            if(w.GameHours<d.VisitAfter) return "Wait one day between visits.";
            int faction=Sponsor(w,id,data);
            if(faction<0 || data.IsPlayerFaction(w,faction) || Order.Find(data.Db,data.FactionId(faction)??"") is not {} sect ||
               !NearOfficer(w,id,faction,out _) || data.Relations.IsHostile(faction,Clan(w,id)) || !d.Welcome(sect.Id))
                return "Visit a friendly sect officer.";
            d.VisitAfter=w.GameHours+24;
            d.EarnFame(1);
            data.Relations.AddGlobalTrustOf(Clan(w,id),faction,1);
            return sect.Name+" welcomes your delegation. +1 trust and fame.";
        }
        if(action!=1 || d.Closed) return "Reopen admissions first.";
        var host=new Host(HomeFor(d.SectId),Clan(w,id),d,w.Characters.Cold(id.Slot)!.LastingId.Value,At(w,id),Prestige(d));
        if(d.NextIntake>w.GameHours) return "Allow twelve hours between invitations.";
        foreach(var (who,r) in residents.OrderBy(p=>Vector3.DistanceSquared(At(w,p.Key),host.Place)))
            if(Vector3.DistanceSquared(At(w,who),host.Place)<=10000 && Candidate(w,data,who,r,host)) {
                return Petition(w,data,who,r,host)?"New Outer Disciple.":"Invitation sent. Allow time for travel and examination.";
            }
        return "Find a free recruit or independent pupil within 100 units.";
    }
    KeyValuePair<ulong,Disciple>[] Roster(Disciple d)=>students.Where(p=>d.Standing>0 && p.Value.SectId==d.SectId &&
        p.Value!=d && p.Value.Standing>0).OrderBy(p=>p.Key).ToArray();
    string[] LivingView(World w,CharacterId id,Disciple d) {
        var roster=d.Standing==0?Array.Empty<KeyValuePair<ulong,Disciple>>():Roster(d);
        var head=d.HomeSchool?HomeHead(d):d;
        var member=roster.Length==0?default:roster[d.RosterIndex%roster.Length];
        var who=member.Key==0?CharacterId.None:w.LastingIds.Find(new LastingId(member.Key));
        var n=member.Value;
        return new[]{
            d.Standing==0?"Join a school to view its roster.":d.Sect+"   /   "+(head?.Closed==true?"Closed":"Open")+"   /   Prestige "+Prestige(head??d),
            $"Fellows {roster.Length}   /   Autonomous {roster.Count(p=>p.Value.Npc)}   /   Applicants {residents.Values.Count(r=>d.Standing>0 && r.D.ApplicantSect==d.SectId)}",
            n==null?"No other members recorded.":(w.Characters.IsAlive(who)?w.Characters.NameOf(who):"Away")+"   /   "+n.Office+"   /   "+n.Realm,
            n==null?"Recruits and free pupils may apply while nearby.":Activity(w,who,n),
            n==null?"A registered hall attracts students while you travel.":$"Merit {n.Deeds}   /   Fame {n.Fame}   /   "+(n.Npc?"Independent":"Squad")+(n.Rival!=0?"   Rival "+n.RivalName:""),
            d.Censured(w)?$"Censured for {Math.Ceiling(d.CensureUntil-w.GameHours)} more hours.":School(w,d)?.Way.Lesson??"Supervised drills count toward promotion every four hours."};
    }
}

