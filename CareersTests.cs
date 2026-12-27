using System;
using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;
using System.IO;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace FourGates;
static class CareersTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var s=Order.All[0];
        foreach(var sect in Order.All) {
            var principals=db.OfType(Meitou.Data.Fcs.FcsRecordType.Character).Where(x=>sect.Principal(x.StringId)).ToArray();
            var actor=principals.Single();
            var profile=actor.GetReferences("stats").FirstOrDefault();
            var stats=profile.TargetStringId==null?CharacterStats.FromGroups(actor.GetInt("combat stats"),actor.GetInt("unarmed stats"),0,0,actor.GetInt("strength")):Meitou.Data.Gameplay.Bodies.StatsData.Read(db.Find(profile.TargetStringId)!);
            var c=new CharacterCold{RecordId=actor.StringId,Stats=new CharacterStats()};
            foreach(var skill in Meitou.Data.Gameplay.Bodies.StatsInfo.RecordStats)c.Stats[skill]=stats[(int)skill];
            Disciple Head()=>new(){Npc=true,Standing=3,NpcOffice=6,SectId=sect.Id,Rank=Path.InitialRank(c)};
            var starter=Head();
            int native=starter.Rank;
            bool seeded=Path.FoundingTraining(sect,c,starter,true);
            var sig=sect.Signature;
            check(seeded && starter.Rank is 5 or 6 && starter.Qi==starter.Capacity && starter.Opened>=13 &&
                starter.Progress(sig).pages==4 && starter.Progress(sig).drills>=sig.Goal(3) &&
                c.Stats.Stored(sig.Target)>=91 && new[]{S.MeleeAttack,S.MeleeDefence,S.Dodge,S.MartialArts,S.Strength,S.Dexterity,S.Toughness}
                   .All(skill=>c.Stats.Stored(skill)>=Math.Max(85,stats[(int)skill])),"founder background "+sect.Name);
            var saved=Head(); saved.Rank=3; saved.Qi=19; saved.Experience=22; saved.Deeds=46;
            saved.Opened=19; saved.LearnPage(sig,4); saved.Drills=sig.Goal(4);
            check(Path.FoundingTraining(sect,c,saved,false) && saved.Rank>=5 && saved.Qi==19 && saved.Experience==22 &&
                saved.Deeds==46 && saved.Opened==19 && saved.Drills==sig.Goal(4) && saved.BackgroundSet &&
                !Path.FoundingTraining(sect,c,saved,false),"preserve existing progress "+sect.Name);
            var damaged=Head();damaged.Rank=0;damaged.DantianDamage=3;
            check(!Path.FoundingTraining(sect,c,damaged,false) && damaged.Rank==0,"permanent damage "+sect.Name);
            var former=Head();former.NpcOffice=5;
            check(!Path.FoundingTraining(sect,c,former,false),"no reinstatement "+sect.Name);
            c.IsPlayer=true;
            check(!Path.FoundingTraining(sect,c,Head(),false),"no player bonus "+sect.Name);
            c.IsPlayer=false;
            c.RecordId=sect.Junior;
            check(!Path.FoundingTraining(sect,c,Head(),false),"no successor bonus "+sect.Name);
            Console.WriteLine($"Seat {sect.Name} {actor.Name} {native} -> {starter.Realm}, attack {c.Stats.Stored(S.MeleeAttack)}, {sig.Target} {c.Stats.Stored(sig.Target)}");
            foreach(var (record,grade,rank,floor) in new[]{(sect.Junior,1,1,20),(sect.Peer,2,1,36),
                    (sect.Dispatch,3,2,53),(sect.Tutor,4,3,66),(sect.Senior,5,4,76)}) {
                var npc=new CharacterCold{RecordId=record,Stats=new CharacterStats()};
                var pupil=new Disciple{Npc=true,Standing=Math.Min(grade,3),NpcOffice=grade>3?grade:0,SectId=sect.Id};
                check(Path.FoundingTraining(sect,npc,pupil,true) && pupil.Rank==rank &&
                    npc.Stats.Stored(S.Toughness)==floor && pupil.NpcGrade==grade &&
                    pupil.Progress(sig).pages==(grade==1?0:pupil.Entitled),"resident profile "+record);
            }
            check(principals.Length==1,"one founding office per sect "+sect.Name);
        }
        foreach(var b in Path.Branches) {
            var lord=new CharacterCold {RecordId=b.Actor,FactionImportance=100};
            check(SectDress.Grade(Order.All.Single(o=>o.Code==b.School),lord)==5 && db.Find(b.Town)!=null &&
                db.Find(b.Actor)!=null,"branch authority separated from leader "+b.City);
        }
        var fs=new[]{new FactionData{Id=FactionData.PlayerId,Name="Player"},new FactionData{Id=s.Id,Name=s.Name}};
        var map=new PopulationData{Db=db,Sites=[],Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs)};
        using var pop=new PopulationSystem(map);
        var path=new Path();
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{path,pop});
        w.Player.Faction=0;
        CharacterId Spawn(string name,Disciple d,bool registrar=false) {
            var c=new CharacterCold{Name=name,RecordId=registrar?s.Registrar:"",Faction=d.Npc?1:0,IsPlayer=!d.Npc,
                Stats=new CharacterStats(),Fighter=new Fighter(null,[]),Inventory=new Inventory()};
            var id=w.Characters.Spawn(new CharacterHot{Position=new(1000,150,1000),Health=100},c,0);
            path.Seed(w,id,d);
            return id;
        }
        Disciple Contender(bool npc)=>new Disciple{Rank=4,SectId=s.Id,Sect=s.Name,Standing=3,Equipped=0,
            Learned=1,Uses={[0]=140},Npc=npc,ServiceHours=0,Deeds=85,Nature=npc?1ul:2ul};
        using(var isolated=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{})) {
            var legacy=new Path();
            Disciple Founder(string key) {
                var id=isolated.Characters.Spawn(default,new CharacterCold{IsPlayer=true,Stats=new CharacterStats()},0);
                var d=new Disciple{SectId=key,Sect="Legacy",Standing=4,Rank=2};
                legacy.Seed(isolated,id,d);
                return d;
            }
            var first=Founder("player");var duplicateHead=Founder("player");var otherClan=Founder("player:1");
            duplicateHead.Headquarters="legacy-hall";
            legacy.RepairOffices();
            check(first.Reigning && first.Headquarters=="legacy-hall" && duplicateHead is {Standing:3,Instructor:true,Headquarters:""} &&
                otherClan.Reigning,"one leader per faction and preserve a duplicate founder's hall");
        }
        var slots=new Path();
        var keepers=new System.Collections.Generic.List<CharacterId>();
        for(int i=0;i<4;i++) {
            var member=Contender(true); member.NpcOffice=4;
            var resident=w.Characters.Spawn(default,new CharacterCold{Faction=1},0);
            keepers.Add(resident); slots.Seed(w,resident,member);
        }
        check(slots.CouncilFull(s.Id,4) && !slots.CouncilFull(s.Id,5),"only four central instructor posts");
        slots.Died(w,new CharacterDeath(w.Tick,keepers[0],"",1,0,default,default,CharacterId.None,-1));
        check(!slots.CouncilFull(s.Id,4),"death frees the instructor post");
        foreach(var resident in keepers) w.Characters.Remove(resident);
        var jin=Contender(false); var pai=Contender(true);
        jin.Fame=12; pai.BoutWins=3;
        var hero=Spawn("Jin",jin);
        var other=Spawn("Pai",pai);
        var chief=Contender(true); chief.NpcOffice=6;
        var head=Spawn("Head",chief,true);
        w.TellReady(false); w.RunTicks(2);
        w.GameHours=80; pai.ServiceHours=80;
        jin.CensureUntil=95;
        check(!jin.ReadyForOffice(w),"suspended members cannot compete");
        jin.CensureUntil=0;
        check(jin.ReadyForOffice(w) && pai.ReadyForOffice(w) && jin.CouncilMerit>pai.CouncilMerit,"branches weigh fame and victories");
        foreach(bool npc in new[]{false,true}) {
            var instructor=Contender(npc);
            instructor.NpcOffice=4;
            instructor.Deeds=96;
            instructor.Joined=-96;
            instructor.ServiceHours=80;
            int score=instructor.CouncilMerit;
            instructor.SpendMerit(25);
            instructor.SpendMerit(25);
            check(instructor is {Contribution:96,Deeds:46} && instructor.ReadyForOffice(w) && instructor.CouncilMerit==score,
                "Studying Still Water I then II does not cost an Elder nomination");
            var recipient=Contender(npc);
            recipient.ServiceHours=80;
            recipient.Deeds=55;
            int before=recipient.CouncilMerit;
            check(instructor.GiveMerit(recipient,5) && instructor.Contribution==96 && recipient is {Contribution:55,Deeds:60}
                && !recipient.ReadyForOffice(w) && recipient.CouncilMerit==before && recipient.TermMerit==0,
                "A gift buys supplies, never eligibility, service or a contest advantage");
            using var ledger=new MemoryStream();
            recipient.WriteMuster(new BinaryWriter(ledger),35);
            ledger.Position=0;
            var reloaded=Contender(npc);
            reloaded.Deeds=60;
            reloaded.ReadMuster(new BinaryReader(ledger),35);
            reloaded.SpendMerit(60);
            check(reloaded.Deeds==0 && reloaded.Contribution==55 && reloaded.ServiceCredit(w,6,false)==6 &&
                reloaded is {Contribution:61,Deeds:6,TermMerit:6},"spending a gift and serving after reload");
            using var oldLedger=new MemoryStream();
            recipient.TermMerit=18;
            recipient.WriteMuster(new BinaryWriter(oldLedger),34);
            oldLedger.Position=0;
            var migrated=new Disciple{Deeds=2};
            migrated.ReadMuster(new BinaryReader(oldLedger),34);
            migrated.RecoverContribution();
            check(migrated is {Deeds:2,Contribution:18,TermMerit:18},"legacy service credit survives without minting merit");
            migrated.Classes=1; migrated.Shifts=1; migrated.WorkShifts=4; migrated.RecoverContribution();
            check(migrated is {Deeds:2,Contribution:38},"prior paid duties are a minimum, not additive with overlapping credit");
        }
        path.CareerReview(w);
        check(jin.NpcOffice==4 && pai.NpcOffice==0 && pai.ReadyForOffice(w) && pai.Joined==0,"one appointment preserves the runner-up's service");
        check(jin.Rival==w.Characters.Cold(other.Slot)!.LastingId.Value &&
            pai.Rival==w.Characters.Cold(hero.Slot)!.LastingId.Value && !pai.Vengeance,"contested office creates a nonlethal rivalry");
        pai.ServiceHours+=72; w.GameHours+=72;
        path.CareerReview(w);
        check(pai.NpcOffice==4,"NPC contender can win next review");
        w.GameHours+=96;
        path.CareerReview(w);
        check(jin.NpcOffice==5 && path.Tag(w,hero).Office=="Elder","player instructor advances to elder");
        jin.Rank=5; jin.Deeds=100; jin.Uses[0]=300;
        check(!jin.ReadyForOffice(w),"grand elder requires time as elder");
        jin.Joined=w.GameHours-120;
        check(jin.ReadyForOffice(w),"elder eligible for grand elder");
        path.CareerReview(w);
        check(jin.NpcOffice==7 && path.Tag(w,hero).Office=="Grand Elder","senior appointment and HUD");
        using(var grand=new MemoryStream()) {
            jin.WriteNpc(new BinaryWriter(grand)); grand.Position=0;
            var restored=new Disciple{Standing=3,SectId=s.Id};
            restored.ReadNpc(new BinaryReader(grand));
            check(restored.Office=="Grand Elder" && RobeColours.Grade(restored)==5,"grand elder save and trim");
        }
        var second=Contender(true);second.NpcOffice=5;second.Rank=5;second.Deeds=110;second.ServiceHours=150;second.Uses[0]=300;
        var deputy=Spawn("Deputy",second);
        path.CareerReview(w);
        check(second.NpcOffice==5 && jin.NpcOffice==7,"occupied Grand Elder seat cannot be filled twice");
        w.Characters.Cold(head.Slot)!.InSomething=Meitou.Simulation.Locks.HeldState.Imprisoned;
        path.ReviewOffices(w);
        check(jin.Acting && !second.Acting && chief.Reigning && chief.Captive,"captivity delegates without vacancy");
        w.Characters.Cold(head.Slot)!.InSomething=default;
        path.ReviewOffices(w);
        check(!jin.Acting && !chief.Captive && chief.Reigning,"release restores leader");
        second.NpcOffice=7;
        var duplicate=Contender(true);duplicate.NpcOffice=6;
        var extra=Spawn("Duplicate",duplicate);
        path.RepairOffices();
        check(jin.NpcOffice==7 && second.NpcOffice==5 && chief.Reigning && duplicate.NpcOffice==5,
            "duplicate legacy leaders and Grand Elders retain elder rank");
        w.Characters.Remove(deputy);w.Characters.Remove(extra);
        var rival=Contender(true); rival.NpcOffice=5; rival.Deeds=500;
        var challenger=Spawn("Challenger",rival);
        path.Died(w,new CharacterDeath(w.Tick,head,"",1,0,default,default,CharacterId.None,-1));
        w.Characters.Remove(head);
        path.CareerReview(w);
        check(jin.NpcOffice==6 && !jin.HomeSchool && jin.Standing==3 && rival.NpcOffice==5,"grand elder wins succession before richer elder");
        w.Characters.Remove(challenger);
        foreach(bool npc in new[]{false,true}) {
            var aide=Contender(npc);
            aide.CensureUntil=w.GameHours+4;
            check(aide.ServiceCredit(w,.5,false)==0 && aide.WatchHours==0 && aide.ServiceCredit(w,0,true)==0 &&
                aide.Schools==0,"suspension blocks guard and training work");
            aide.CensureUntil=0;
            check(aide.ServiceCredit(w,5.75,false)==0 && aide.Deeds==85,"incomplete watch unpaid");
            check(aide.ServiceCredit(w,0,true)==0 && aide.ServiceCredit(w,0,true)==0,"two spars are not a class");
            using var partial=new MemoryStream();
            aide.WriteMuster(new BinaryWriter(partial));
            partial.Position=0;
            var restored=Contender(npc);
            restored.ReadMuster(new BinaryReader(partial));
            check(restored.ServiceCredit(w,.25,false)==6 && restored.ServiceCredit(w,0,true)==8 &&
                restored.Deeds==99 && restored.TermMerit==14 && restored.Classes==1 && restored.Shifts==1,"merit after resuming both duties");
            check(restored.ServiceCredit(w,6,false)==0 && restored.ServiceCredit(w,0,true)==0 &&
                restored.Schools==0 && restored.Deeds==99,"no double payment in cooldown");
            restored.ClearOffice();
            check(restored.TermMerit==0 && restored.Shifts==0 && restored.NextWatch==0,"no commission carried into new sect");
        }
        var x=Contender(true); var y=Contender(false); var z=Contender(true);
        x.ServiceHours=z.ServiceHours=36;
        foreach(var candidate in new[]{x,y,z}){candidate.Deeds=20; candidate.Qi=candidate.Capacity;}
        Spawn("First",x); Spawn("Second",y); Spawn("Third",z);
        w.RunTicks(2); w.GameHours=287.99; path.Muster(w);
        x.TermMerit=18; y.TermMerit=12; z.TermMerit=6;
        w.GameHours=288.01; path.Muster(w);
        check(x.TermsWon==1 && x.Captain(w) && y.Contests==1 && z.Contests==1 && x.TermMerit==0,
            $"one common council elects the leading candidate {x.TermsWon} {x.Captain(w)} {y.Contests} {z.Contests} {x.TermMerit} {x.ServiceHours} {x.Joined}");
        check(z.Rival==0 && x.Rival!=0 && y.Rival!=0,"only closest challenger risks rivalry");
        var absent=Contender(true);
        var away=Spawn("Away",absent);
        w.RunTicks(2);
        absent.TermMerit=80;
        w.Characters.Remove(away);
        x.TermMerit=24;y.TermMerit=12;z.TermMerit=6;
        w.GameHours=360.01; path.Muster(w);
        check(absent.TermMerit==80 && absent.TermsWon==0,"unloaded members neither compete nor lose merit");
        check(y.TermsWon==1 && y.Captain(w) && !x.Captain(w) && y.Contests==2,"incumbent yields to qualified challenger");
        foreach(bool npc in new[]{true,false}) {
            var candidate=Contender(npc);
            candidate.ServiceHours=96;
            var distant=w.Characters.Spawn(new CharacterHot{Position=new(npc?2000:2500,150,2000),Health=100},
                new CharacterCold{Name="Caravan guard",Faction=npc?1:0,IsPlayer=!npc,Stats=new CharacterStats(),Fighter=new Fighter(null,[]),Inventory=new Inventory()},0);
            path.Seed(w,distant,candidate);
            candidate.TermMerit=6;
            path.CareerReview(w);
            check(candidate.ReadyForOffice(w) && candidate.NpcOffice==0,"ordinary nomination still needs a local officer");
            candidate.TermMerit=12;
            path.CareerReview(w);
            check(candidate.NpcOffice==4 && candidate.Deeds==85,"recent service allows a qualified away member to compete");
            if(npc){
                check(!Path.CanContest(candidate,2,3.5) && Path.CanContest(candidate,2,4.5),"an instructor challenges only off teaching shift");
                candidate.Acting=true;
                check(!Path.CanContest(candidate,2,4.5),"acting leaders remain on duty");
            }
            w.Characters.Remove(distant);
        }
        foreach(bool npc in new[]{true,false}) {
            var council=new Path();
            var ids=new System.Collections.Generic.List<CharacterId>();
            Disciple Place(int office,bool resident,int level,int merit,double hours,string record="") {
                var d=Contender(resident);
                d.NpcOffice=office; d.Rank=level; d.Deeds=merit; d.TermMerit=12;
                d.ServiceHours=hours; d.Joined=resident?0:w.GameHours-hours;
                var who=w.Characters.Spawn(new CharacterHot{Position=new(1000,150,1000),Health=100},
                    new CharacterCold{Name="Council member",RecordId=record,Faction=resident?1:0,IsPlayer=!resident,
                        Stats=new CharacterStats(),Fighter=new Fighter(null,[]),Inventory=new Inventory()},0);
                ids.Add(who); council.Seed(w,who,d);
                return d;
            }
            var absentOfficer=Place(4,true,1,5,400);
            w.Characters.Remove(ids[0]);
            var registrar=Place(4,true,1,6,400,s.Registrar);
            var incumbent=Place(4,npc,3,80,Path.DefenceHours-1);
            var busy=Place(4,true,1,9,400);
            w.Characters.Cold(ids[^1].Slot)!.InCombat=true;
            var newcomer=Place(4,true,1,12,1);
            var contender=Place(0,!npc,3,100,100);
            council.CareerReview(w);
            check(incumbent.NpcOffice==4 && contender.NpcOffice==0 &&
                absentOfficer.NpcOffice==4 && registrar.NpcOffice==4 && busy.NpcOffice==4,
                "absence, registrar duties, active combat and fresh terms protect incumbents on an overfull council");
            incumbent.Joined-=1;
            contender.Rank=2;
            council.CareerReview(w);
            check(incumbent.NpcOffice==4 && contender.NpcOffice==0,"no turnover without a qualified challenger");
            contender.Rank=3; contender.Deeds=80;
            council.CareerReview(w);
            check(incumbent.NpcOffice==4 && contender.NpcOffice==0,"the incumbent holds a tied vote");
            contender.Deeds=81;
            council.CareerReview(w);
            check(incumbent.NpcOffice==0 && incumbent.Contribution==80 && incumbent.Seniority(w)==0 &&
                contender.NpcOffice==4 && contender.Seniority(w)==0 && newcomer.NpcOffice==4 && council.CouncilFull(s.Id,4),
                "a qualified challenger can replace exactly one Instructor without expanding or wiping the legacy roster");
            incumbent.Deeds=500;
            council.CareerReview(w);
            check(incumbent.NpcOffice==0 && contender.NpcOffice==4,"service in the new role must precede another bid");
            foreach(var id in ids)if(w.Characters.IsAlive(id))w.Characters.Remove(id);
            ids.Clear();
            council=new Path();
            var veteran=Place(5,npc,3,500,300);
            var protectedElder=Place(5,true,3,12,50);
            var teacher=Place(4,!npc,4,80,96);
            var apprentice=Place(0,npc,3,150,200);
            for(int i=0;i<3;i++)Place(4,true,1,12,1);
            council.CareerReview(w);
            check(teacher.NpcOffice==5 && veteran.NpcOffice==4 && veteran.Contribution==500 &&
                protectedElder.NpcOffice==5 && apprentice.NpcOffice==0 &&
                council.CouncilFull(s.Id,4) && council.CouncilFull(s.Id,5),
                "a wealthy underqualified Elder yields to a qualified Instructor and cannot change twice in one council");
            foreach(var id in ids)if(w.Characters.IsAlive(id))w.Characters.Remove(id);
        }
        using var buffer=new MemoryStream();
        jin.WriteNpc(new BinaryWriter(buffer)); buffer.Position=0;
        var copy=new Disciple{Standing=3,SectId=s.Id};
        copy.ReadNpc(new BinaryReader(buffer));
        check(copy.Office=="Sect Leader" && !copy.Npc,"office survives the historical NPC field");
    }
}
