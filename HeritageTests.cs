using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Economy;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Bodies;

namespace FourGates;
static class HeritageTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        foreach(var (id,exercise) in new[]{("17946-stick_people.mod",1),("5276-chareditor.mod",3),
            ("17-gamedata.quack",1),("18019-gamedata.base",2),("18960-gamedata.base",2),("57771-Newwworld.mod",2)}) {
            var row=db.Find(id)!;
            var practitioner=new CharacterCold{Race=RaceData.From(row,db)};
            var affinity=Path.BodyPractice(practitioner,exercise);
            check(affinity.Percent==10 && Path.BodyPractice(practitioner,exercise%3+1).Percent==0 &&
                row.GetString("description").Contains(affinity.Name) &&
                (!practitioner.Race.IsRobot || row.GetString("description").Contains("Qi awakened")),
                "practice tradition and race description "+row.Name);
        }
        var histories=new PopulationData{Db=db,Sites=[],Factions=[],PlayerFaction=0};
        foreach(var (role,key) in new[]{("elder","wake"),("carver","horn"),("pilgrim","tracks"),("qiao","mist"),("lin","debt")}) {
            var person=db.Find("murim-road-"+role)!;
            var guide=new CharacterCold{Race=RaceData.From(db.Find(person.GetReferences("race").Single().TargetStringId)!,db),Stats=new CharacterStats()};
            var story=Path.TraditionOf(guide)!;
            var skill=Path.Specialty(story);
            guide.Stats[skill]=role=="elder"?StatsData.Read(db.Find(person.GetReferences("stats").Single().TargetStringId)!)[(int)skill]:person.GetInt("combat stats");
            check(story.Relic==key && Path.Keeper(guide,story),"named master "+role);
            foreach(bool player in new[]{true,false}) {
                var bag=new Inventory();
                var novice=new CharacterCold{Stats=new CharacterStats(),Inventory=bag,IsPlayer=player};
                var reader=new CharacterCold{Stats=new CharacterStats(),Inventory=new Inventory(),IsPlayer=player};
                check(Path.TraditionTalk(novice,guide).Contains(story.Reply) &&
                    bag.Add(histories.Items.Create(story.Witness)!) && Path.TraditionTalk(novice,guide).Contains(story.Memory) &&
                    bag.Add(histories.Items.Create(story.Record)!) && Path.TraditionTalk(novice,guide).Contains(story.Reading),"two independent histories "+key);
                float baseline=novice.Stats.Stored(skill);
                check(Path.TraditionLesson(novice,guide).Contains("x2") && novice.Stats.Stored(skill)==baseline,"preview only "+key);
                var witness=new CharacterCold{Stats=new CharacterStats(),Inventory=new Inventory(),IsPlayer=player};
                witness.Inventory.Add(histories.Items.Create(story.Witness)!);
                Path.TraditionLesson(witness,guide,true);
                Path.TraditionLesson(novice,guide,true);Path.TraditionLesson(reader,guide,true);
                check(witness.Stats.Stored(skill)==novice.Stats.Stored(skill),"two papers cannot stack "+key);
                check(novice.Stats.Stored(skill)>reader.Stats.Stored(skill) && reader.Stats.Stored(skill)>baseline &&
                    bag.All().Count()==2,"advance without consuming histories "+key);
                foreach(var relic in Heirlooms.Remains.Where(r=>r.Tradition==key)) {
                    var carrier=new CharacterCold{Stats=new CharacterStats(),Inventory=new Inventory(),IsPlayer=player};
                    check(carrier.Inventory.Add(histories.Items.Create(relic.Id)!) &&
                        Path.TraditionTalk(carrier,guide).Contains(relic.Lesson),"historical encounter "+relic.Code);
                    check(OralHistory.All.Count(t=>Path.HasTrace(carrier,t))==1,"only the matching tradition "+relic.Code);
                    Path.TraditionLesson(carrier,guide,true);
                    check(carrier.Stats.Stored(skill)==novice.Stats.Stored(skill) && carrier.Inventory.All().Single().Record==relic.Id,
                        "matching equipment teaches without consumption "+relic.Code);
                }
                novice.Stats[skill]=90;
                check(Path.TraditionLesson(novice,guide,true)=="" && novice.Stats.Stored(skill)==90,"cannot coach beyond proficiency");
            }
        }
        foreach(var entry in Path.Inheritances)
            check(db.Find(entry.town)?.Type==FcsRecordType.Town && db.Find(Folios.Record(Path.Teaching(Array.IndexOf(Path.Inheritances,entry)),entry.page))!=null,"inheritance town and reward "+entry.name);
        var record=db.Find("murim-apothecary");
        check(record!=null,"apothecary missing from MurimSects world module");
        if(record==null) return;
        var list=VendorList.From(db,record);
        check(list.Entries.Count==6 && list.Entries.All(e=>e.Weight>0),"apothecary formulations");
        var shops=db.OfType(FcsRecordType.SquadTemplate).Where(r=>r.GetReferences("vendors").Any(v=>v.TargetStringId==list.Id)).Select(SquadTemplate.From).ToList();
        check(shops.Count==12 && shops.All(s=>s.IsTrader && s.Vendors.Count>1),"stock supplements native shops");
        var order=Order.All[0];
        var factions=new[]{new FactionData{Id="player",Name="School"},new FactionData{Id=order.Id,Name=order.Name}};
        void Visit(int index) {
            bool ruin=index>=0;
            var entry=Path.Inheritances[Math.Max(index,0)];
            var town=TownData.From(db.Find(ruin?entry.town:order.Seat.town)!);
            var hall=new TownBuilding("hall","3384-TwoStorey.mod","Chapter",new Vector3(0,150,0),0,false,false,[]){ResidentsTemplate=order.Chapter};
            var shop=new TownBuilding("clinic","3384-TwoStorey.mod","Shop",new Vector3(60,0,0),0,false,false,[]){ResidentsTemplate=shops[0].Id};
            var data=new PopulationData{Db=db,Sites=[new TownSite(0,town,new Vector3(0,150,0),default){Buildings=ruin?[]:[hall,shop]}],Factions=factions,
                PlayerFaction=0,Relations=FactionRelations.Build(factions),SiteFactions=[1]};
            var school=new Path();
            using var pop=new PopulationSystem(data);
            using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>150),new ITickSystem[]{school,pop});
            var bag=new Inventory();
            var cold=new CharacterCold{IsPlayer=true,Stats=new CharacterStats(),Inventory=bag,Faction=0};
            var id=w.Characters.Spawn(new CharacterHot{Position=new Vector3(0,150,0)},cold,0);
            var d=new Disciple{Rank=1};
            school.Seed(w,id,d);
            string Act(int n)=>school.HeritageAction(w,id,d,n);
            if(ruin) {
                check(school.SurveyYard(w,id,d)==null && !Act(6).Contains("Recovered"),"no synthetic discovery yard");
                var paper=data.Items.Create(Folios.PaperId(entry.town))!;
                check(bag.Add(paper) && Folios.Has(bag,Path.Teaching(index),entry.page),"study physical paper "+entry.name);
                Folios.RecordStudy(d,bag,Path.Teaching(index),entry.page);
                check(d.Rubbings==(1L<<index) && school.NearbyRoadHint(w,id)=="","individual paper record");
            } else {
                check(Act(0).Contains(order.Name) && Act(3).Contains("Shop"),"chapter and apothecary guidance");
                check(Act(1).Contains("member"),"outsider blocked");
                d.SectId=order.Id; d.Standing=1; d.Deeds=5; d.BeginLineage(order.Signature);
                d.Equipped=0;d.Learned=1;d.Rank=2;
                d.LearnPage(order.Signature,1);
                check(d.ToggleArt(Design.Slot,order.Signature),"equip signature beside common art");
                d.WrongWeapon=true;
                var start=Act(1);
                check(start.Contains("half an hour") && d.Uses[0]==0 && cold.ModTaskBar!=null,"courtyard order without instant credit "+start);
                w.GameHours+=.25; w.RunTick();
                check(d.Uses[0]==0 && cold.ModTaskBar!=null,"forms halfway");
                d.Injury=1;
                w.RunTick();
                check(d.Uses[0]==0 && d.NextYard==0 && cold.ModTaskBar==null,"injury interrupts forms without cooldown or credit");
                d.Injury=0;
                check(Act(1).Contains("half an hour"),"restart forms after interruption");
                w.GameHours+=.25;
                w.GameHours+=.26; w.RunTick();
                int trained=d.Uses[0];
                check(trained>0 && d.Drills==0 && d.NextYard>0 && cold.ModTaskBar==null,"completed courtyard order");
                check(Act(1).Contains("available") && d.Uses[0]==trained,"practice cooldown");
                bag.Add(data.Items.Create(Art.Book)!);
                check(Act(2).Contains("Sect Hall") && d.Deeds==5 && !Folios.Has(bag,order.Signature,1),"no library copy in courtyard");
                bag.Add(data.Items.Create(Path.MedicineId(0))!); bag.Add(data.Items.Create(Path.MedicineId(1))!);
                check(!Act(4).Contains("Refined") && !bag.All().Any(x=>x.Record==Path.MedicineId(2)),"no instant courtyard refinement");
            }
            using var save=new MemoryStream();
            d.WriteHeritage(new BinaryWriter(save),index>=31); save.Position=0;
            var restored=new Disciple(); restored.ReadHeritage(new BinaryReader(save),index>=31);
            check(restored.Rubbings==d.Rubbings && restored.NextYard==d.NextYard,"heritage persistence");
        }
        for(int i=-1;i<Path.Inheritances.Length;i++) Visit(i);
        using(var test=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>150),Array.Empty<ITickSystem>())) {
            foreach(bool player in new[]{true,false}) {
                var race=RaceData.From(db.Find("17-gamedata.quack")!,db);
                var body=MedicalState.Create(race,20);
                var stats=new CharacterStats();
                stats[StatsEnumerated.Robotics]=60;
                var c=new CharacterCold{Race=race,IsPlayer=player,Stats=stats,Medical=body};
                var id=test.Characters.Spawn(new CharacterHot{Position=new Vector3(10,150,10)},c,0);
                foreach(var (kind,exercise) in new[]{(BodyPartType.Arm,1),(BodyPartType.Leg,2)}) {
                    var part=body.Parts.First(p=>p.Template.Type==kind);
                    var baseline=Path.BodyPractice(c,exercise);
                    part.Limb=LimbState.Replaced;
                    var fitted=Path.BodyPractice(c,exercise);
                    check(fitted.Calibrate && fitted.Percent==baseline.Percent+6 && !Path.BodyPractice(c,3-exercise).Calibrate,
                        "only matching prosthetic calibrates "+player+kind);
                    float before=stats.Stored(StatsEnumerated.Robotics);
                    Path.PhysicalGain(test,id,exercise,1);
                    check(stats.Stored(StatsEnumerated.Robotics)>before,"native Robotics XP "+player+kind);
                    part.Stun=part.Flesh;
                    check(Path.BodyPractice(c,exercise)==baseline,"broken limb gives no extra practice "+player+kind);
                    part.Stun=0;part.Limb=LimbState.Stump;
                    check(Path.BodyPractice(c,exercise)==baseline,"removed part clears practice bonus "+player+kind);
                }
            }
        }
        foreach(bool controlled in new[]{true,false}) {
            using var field=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),Array.Empty<ITickSystem>());
            CharacterId Spawn(string race,int squad,float x)=>field.Characters.Spawn(new CharacterHot{Position=new Vector3(x,0,5),Health=100},
                new CharacterCold{IsPlayer=controlled,Faction=1,SquadId=squad,Stats=new CharacterStats(),Race=RaceData.From(db.Find(race)!,db)},0);
            var a=Spawn("18960-gamedata.base",2,1);
            var b=Spawn("57771-Newwworld.mod",2,6);
            var shek=Spawn("5276-chareditor.mod",2,6);
            Spawn("18960-gamedata.base",2,90);
            field.TellReady(false);field.RunTicks(2);
            var victor=field.Characters.Cold(shek.Slot)!;
            check(Path.StoneHonour(victor,1,2) && !Path.StoneHonour(victor,2,2) &&
                !Path.StoneHonour(field.Characters.Cold(a.Slot)!,1,2),"Stone Shoulder upset "+controlled);
            check(Path.SixTracks(field,a) && !Path.SixTracks(field,shek),"nearby hive formation "+controlled);
            field.Characters.Cold(b.Slot)!.SquadId=3;
            check(!Path.SixTracks(field,a),"outside squad and distant workers cannot supply the missing step");
            field.Characters.Cold(a.Slot)!.Stats![StatsEnumerated.Dodge]=40;
            check(Path.SixTracks(field,a),"solo reconstruction through trained Dodge");
            var strength=field.Characters.Cold(shek.Slot)!.Stats!;
            Path.PhysicalGain(field,shek,3,1);
            check(strength.Stored(StatsEnumerated.Toughness)>0 && strength.Stored(StatsEnumerated.Strength)>0,"Stone Shoulder conditioning "+controlled);
        }
        foreach(int i in new[]{0,1}) {
            var floor=new Vector3(i==0?-99651:-60481,150,0);
            var tower=new TownBuilding("wreck","4104-D-TwoStorey.mod","Watchtower",floor-new Vector3(0,85,65),0,false,false,[]);
            var town=TownData.From(db.Find("47958-rebirth.mod")!);
            var towerFactions=new[]{new FactionData{Id="player",Name="School"}};
            var data=new PopulationData{Db=db,Sites=[new TownSite(0,town,floor,default){Buildings=[tower]}],
                Factions=towerFactions,PlayerFaction=0,Relations=FactionRelations.Build(towerFactions),SiteFactions=[0]};
            var path=new Path();
            using var pop=new PopulationSystem(data);
            using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>150),new ITickSystem[]{path,pop});
            foreach(bool player in new[]{true,false}) {
                var id=w.Characters.Spawn(new CharacterHot{Position=floor},new CharacterCold{IsPlayer=player,Stats=new CharacterStats(),Faction=0},0);
                var d=new Disciple();
                path.Seed(w,id,d);
                check(path.StudyCuts(w,id,d,1-i).StartsWith("Approach") && d.Rubbings==0,"reject remote scars");
                check(path.StudyCuts(w,id,d,i).Contains(" +"),"individual wall lesson");
                using var stream=new MemoryStream();
                d.WriteHeritage(new BinaryWriter(stream),true);stream.Position=0;
                var copy=new Disciple();copy.ReadHeritage(new BinaryReader(stream),true);
                check(path.StudyCuts(w,id,copy,i).Contains("already"),"no repeat scar lesson after load");
            }
        }
    }
}

