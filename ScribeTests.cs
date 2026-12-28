using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Construction;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using Meitou.Simulation.Population;
namespace FourGates;

static class ScribeTests {
    internal static void Hall(World w,Path path,CharacterId jin,Disciple d,CharacterId outsider,PopulationData data,Action<bool,string> check) {
        var actor=w.Characters.Cold(jin.Slot)!;
        var original=actor.Inventory;
        var production=w.SystemOf<ProductionSystem>()!;
        foreach(var record in new[]{"murim-hall-scribe","murim-hall-tailor"}) {
            var bag=actor.Inventory=new Inventory();
            bool tailor=record=="murim-hall-tailor";
            string material=tailor?CraftBench.Fabrics:Art.Book;
            string output=tailor?Order.All[0].Robe(1):Manuals.Record(0);
            if(!tailor) bag.Add(data.Items.Create(output)!);
            int Count(string item)=>bag.All().Where(x=>x.Record==item).Sum(x=>x.Quantity);
            int before=Count(output);
            for(int i=0;i<(tailor?5:2);i++) bag.Add(data.Items.Create(material)!);
            var key=path.ChapterRoom(w,jin,d)!.LayoutBuildings.Single(x=>x.RecordId==record).Id;
            var choice=path.ScribeOptions(w,jin,d,record).Single(x=>x.name==data.Db.Find(output)!.Name);
            check(path.OrderScribe(w,jin,d,choice.index,key).StartsWith("Queued"),"hall queues "+record);
            var machine=w.Machines.Find("townwork:"+key)!;
            check(path.CanOperateHall(w,jin,machine) && !path.CanOperateHall(w,outsider,machine),"hall access "+record);
            check(Scribe.Product(record,output) && !Scribe.Product(record,material),"save validates product "+record);
            check(Path.MissingIngredients(machine,bag)==null && Path.MissingIngredients(machine,new Inventory())!=null,"job waits for personal materials "+record);
            var repeat=new Intent(jin,Move.HallBatch,Gate.None){Tick=w.Tick,Bench=key,Page=102,Destination=1,Nature=(ulong)Path.HallRevision(machine.Craft!)};
            check(path.OrderStation(w,jin,d,102,key,repeat).StartsWith("Repeating") && machine.Craft!.Repeat,"member repeat "+record);
            check(path.OrderStation(w,jin,d,102,key,repeat with {Destination=0}).Contains("changed") && machine.Craft!.Repeat,"stale repeat "+record);
            machine.Craft!.Repeat=false;
            machine.Smith=jin;
            var put=HarmonyLib.AccessTools.Method(typeof(ProductionSystem),"PutCarried");
            int carried=Count(material);
            put.Invoke(null,[bag,machine,null]);
            put.Invoke(null,[bag,machine,null]);
            check(Count(material)==carried-(tailor?5:1),"hall takes single craft "+record);
            var work=HarmonyLib.AccessTools.Method(typeof(ProductionSystem),"CraftStep");
            check((bool)work.Invoke(production,[w,machine,0f,1f,2f,true])! && machine.Craft!.Done.Count==0 &&
                Count(output)==before+1,$"hall output to individual {record} done={machine.Craft!.Done.Count} queue={machine.Craft.Queue.Count} out={Count(output)} inputs={machine.Inputs[0].Count} rate={machine.Inputs[0].Rate}");
            machine.Smith=CharacterId.None;
        }
        actor.Inventory=original;
    }
    internal static void Run(GameDatabase db,PopulationData map,Action<bool,string> check) {
        var school=new Path();
        var production=new ProductionSystem(map);
        using var pop=new PopulationSystem(map);
        using var world=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{pop,production,school});
        world.Player.Faction=0;
        var research=new Meitou.Simulation.Construction.ResearchState();
        research.Set(db,["murim-study-hall",Manuals.Project(0,1)]);
        foreach(var option in MachineData.From(db,db.Find("murim-scribe")!)!.Craft!.Options)
            if(Manuals.Index.ContainsKey(option.Item))
                check(research.UnlockedCrafts.Contains((option.Kind,option.Item))==(option.Item==Manuals.Record(0,1)),"research grants only the specific edition");
        research.Set(db,["murim-study-hall",..Manuals.Index.Values.Select(t=>Manuals.Project(t.art,t.page))]);
        foreach(bool player in new[]{true,false}) {
            var bag=new Inventory();
            var who=world.Characters.Spawn(default,new CharacterCold{Stats=new CharacterStats(),Inventory=bag,IsPlayer=player,Faction=0},0);
            var d=new Disciple{Rank=1,Standing=1,SectId="player",Lineage=Design.Default};
            school.Seed(world,who,d);
            foreach(bool tailor in new[]{true,false}) {
                string key=tailor?"tailor":"scribe";
                var bench=MachineData.From(db,db.Find("murim-"+key)!)!;
                var hall=MachineData.From(db,db.Find("murim-hall-"+key)!)!;
                var craft=bench.Craft!;
                check(craft.Options.Count==(tailor?72:44+4*Afterfall.Tales.Count(t=>t.Lost!=null)+4*Disciplines.All.Length+Manuals.Index.Count) && hall.Craft!.Options.SequenceEqual(craft.Options),"shared hall recipes "+key);
                check(research.Offered(false).Contains(bench.Id) && craft.Options.All(o=>research.UnlockedCrafts.Contains((o.Kind,o.Item))),"research "+key);
                foreach(var option in craft.Options) {
                    var recipe=craft.Recipe(db,GameConstants.Default,option,bench.Inputs);
                    check(recipe.Inputs.Single().Item==(tailor?CraftBench.Fabrics:Art.Book) && recipe.Inputs.Single().PerItem>=1 && recipe.Hours>0,"recipe "+option.Item);
                    bool printing=option.Item==Manuals.Record(1,2);
                    if(!printing && option.Item!=(tailor?RobeColours.Record:Folios.Record(Design.Default,1))) continue;
                    var q=new CraftState();
                    q.Queue.Add(new CraftJob(recipe));
                    var m=new Machine{Site="test",Data=bench,Smith=who,Craft=q,Inputs=bench.Inputs.Select(x=>new InputSlot(x)).ToArray()};
                    bool Work()=> (bool)HarmonyLib.AccessTools.Method(typeof(ProductionSystem),"CraftStep").Invoke(production,[world,m,0f,1f,2f,true])!;
                    if(printing) {
                        var faction=world.Players.Factions[0];
                        faction.Research.Set(db,["murim-study-hall",Manuals.Project(1,1)]);
                        check(!Work() && q.Bound==null,"previous research cannot print a higher page");
                        faction.Research.Set(db,["murim-study-hall",Manuals.Project(1,1),Manuals.Project(1,2)]);
                        check(Scribe.Researched(world,who,option.Item) && recipe.Inputs.Single().PerItem==1,"researched first printing requires one Book");
                    } else if(!tailor) {
                        check(!Work() && q.Bound==null,"no manuscript before instruction");
                        d.Signature=d.Lineage; d.Pages=1;
                    }
                    check(!Work() && q.Bound!=null,"no material "+key);
                    foreach(var input in m.Inputs) input.Count=(int)MathF.Ceiling(input.Rate);
                    check(Work() && q.Done.Single().Record==option.Item && m.Inputs.All(x=>x.Count==0),"production "+key);
                    if(printing) { check(d.CommonPages(1)==0,"printing never teaches the scribe"); continue; }
                    check(tailor?q.Done.Single().ColourId==school.SchoolDye(d):Folios.Read(q.Done.Single())==(Design.Default,1),"custom item metadata "+key);
                }
            }
            var signature=Order.All[0].Signature;
            var fragment=map.Items.Create(Folios.Fragment(0))!;
            var science=map.Items.Create(Art.Ancient)!;
            var restored=Folios.Record(signature,3);
            var writing=MachineData.From(db,db.Find("murim-scribe")!)!;
            var option3=writing.Craft!.Options.Single(o=>o.Item==restored);
            var restoreQueue=new CraftState();
            restoreQueue.Queue.Add(new CraftJob(writing.Craft.Recipe(db,GameConstants.Default,option3,writing.Inputs)));
            var desk=new Machine{Site="restore",Data=writing,Smith=who,Craft=restoreQueue,Inputs=writing.Inputs.Select(x=>new InputSlot(x)).ToArray()};
            bool Write()=> (bool)HarmonyLib.AccessTools.Method(typeof(ProductionSystem),"CraftStep").Invoke(production,[world,desk,0f,1f,2f,true])!;
            check(bag.Add(fragment) && Folios.Read(fragment)==(signature,1) &&
                !Write() && restoreQueue.Bound==null,"fragment teaches page one only and cannot restore free");
            check(bag.Add(science) && !Write() && restoreQueue.Bound!=null,"reconstruction needs blank Book");
            foreach(var slot in desk.Inputs) slot.Count=(int)MathF.Ceiling(slot.Rate);
            check(Write() && Folios.Read(restoreQueue.Done.Single())==(signature,3) &&
                !bag.All().Contains(fragment) && !bag.All().Contains(science) && desk.Inputs.All(slot=>slot.Count==0),
                "rebuild page three once with both resources "+player);
            var scribe=world.Characters.Cold(who.Slot)!;
            scribe.Race=RaceData.From(db.Find("17946-stick_people.mod")!,db);
            d.Rank=2;d.LearnPage(signature,1);
            scribe.Stats![StatsEnumerated.Robotics]=39;
            check(!school.Remembers(world,who,d,restored),"inexperienced Skeleton needs a reference");
            scribe.Stats[StatsEnumerated.Robotics]=40;
            check(school.Remembers(world,who,d,restored),"Skeleton remembers the pattern "+player);
            var second=map.Items.Create(Folios.Fragment(0))!;
            check(!Scribe.Knows(d,bag,restored,true) && bag.Add(second),"memory cannot invent a fragment");
            var spare=map.Items.Create(Art.Ancient)!;
            check(bag.Add(spare),"spare research");
            restoreQueue=new CraftState();
            desk=new Machine{Site="memory",Data=writing,Smith=who,Craft=restoreQueue,Inputs=writing.Inputs.Select(x=>new InputSlot(x)).ToArray()};
            restoreQueue.Queue.Add(new CraftJob(writing.Craft.Recipe(db,GameConstants.Default,option3,writing.Inputs)));
            foreach(var slot in desk.Inputs) slot.Count=(int)MathF.Ceiling(slot.Rate);
            var success=Write();
            check(success && !bag.All().Contains(second) && bag.All().Contains(spare) && restoreQueue.Done.Sum(x=>x.Quantity)==1,
                "memory replaces science only on successful reconstruction "+player);
            var elder=new CharacterCold{IsPlayer=true,Stats=new CharacterStats(),Race=scribe.Race};
            elder.Stats[StatsEnumerated.MeleeAttack]=80;
            elder.Stats[signature.Target]=65;
            var mentorID=world.Characters.Spawn(default,elder,0);
            var instructor=new Disciple{Rank=3};
            school.Seed(world,mentorID,instructor);
            d.Teacher=elder.LastingId.Value;
            scribe.Stats[StatsEnumerated.Robotics]=0;
            scribe.Race=RaceData.From(db.Find("17-gamedata.quack")!,db);
            check(school.Remembers(world,who,d,restored),"qualified Skeleton master "+player);
            instructor.Rank=2;
            check(!school.Remembers(world,who,d,restored),"junior mentor cannot reconstruct");
            d.Teacher=0;
            d.SectId=Order.All[1].Id;
            check(Scribe.Knows(d,bag,Order.All[1].Robe(1)) && !Scribe.Knows(d,bag,Order.All[1].Robe(2)) &&
                !Scribe.Knows(d,bag,Order.All[2].Robe(1)) && !Scribe.Knows(d,bag,RobeColours.Record),"sect and rank gate");
        }
    }
}
