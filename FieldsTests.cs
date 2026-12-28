using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Construction;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Bodies;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation.Combat;

namespace FourGates;
static class FieldsTests {
    sealed class Plants(ResourceNode node):IResourceNodes {
        public IReadOnlyList<ResourceNode> Near(int resource,float x,float z,float range)=>resource==0?[node]:[];
    }
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var layer=db.Find(Path.FieldLayer)!;
        check(layer.GetReferences("meshes").Count==5 && db.OfType(FcsRecordType.Biomes).Count(b=>
            b.GetReferences("foliage").Count>1 && b.GetReferences("foliage").Any(f=>f.TargetStringId==layer.StringId))>=60,"additive wild herb layer");
        var fields=new List<FarmData>();
        foreach(var (index,key) in new[]{(0,"leaf"),(1,"root"),(7,"mint"),(8,"lotus"),(9,"ginseng")}) {
            var plot=db.Find("murim-field-"+key)!;
            var crop=MachineData.From(db,plot)!;
            fields.Add(crop.Farm!);
            check(crop.Farm!.FertilityFactor(0)==0 && crop.Farm.FertilityFactor(1)==1 &&
                crop.Inputs.Count>0 && crop.Output?.Item==Path.MedicineId(index) &&
                plot.GetReferences("construction").Single().TargetStringId==Path.MedicineId(index) &&
                db.Find("murim-study-herbs")!.GetReferences("enable buildings").Any(b=>b.TargetStringId==plot.StringId),"native outdoor crop "+key);
            var plant=db.Find("murim-plant-"+key)!;
            var mine=db.Find(plant.GetReferences("building type").Single().TargetStringId)!;
            var machinery=MachineData.From(db,mine)!;
            check(machinery.OutputValue==(index switch {0=>384,1=>192,7=>64,8=>32,_=>8}),"wild output rate "+key);
            check(machinery.Operable && machinery.Resource==0 && machinery.Output?.Item==Path.MedicineId(index) &&
                machinery.Inputs.Count==0 && plant.GetPath("collision").Length>0 && plant.GetPath("mesh").Length>0 &&
                layer.GetReferences("meshes").Any(m=>m.TargetStringId==plant.StringId),"native gather "+key);
        }
        check(fields.Select(f=>f.ConsumptionRate).Distinct().Count()==5 &&
            fields.Select(f=>(f.Green,f.Arid,f.Swamp)).Distinct().Count()==5,"distinct climates and water needs");
        var factions=new[]{new FactionData{Id="player",Name="School"}};
        var spot=new Vector3(500,150,500);
        foreach(bool player in new[]{true,false})
        foreach(var (key,index) in new[]{("leaf",0),("root",1),("mint",7),("lotus",8),("ginseng",9)}) {
            var node=new ResourceNode(spot,0,25,"murim-wild-"+key){Operable=true,Function=1};
            var data=new PopulationData{Db=db,Sites=[],Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions),ResourceNodes=new Plants(node)};
            using var pop=new PopulationSystem(data);
            var production=new ProductionSystem(data);
            var school=new Path();
            using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>150),new ITickSystem[]{school,pop,production});
            var worker=new CharacterCold{Stats=new CharacterStats(),Race=RaceData.From(db.OfType(FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db),IsPlayer=player,Inventory=new Inventory()};
            var id=w.Characters.Spawn(new CharacterHot{Position=spot,Health=100},worker,0);
            var d=new Disciple(); school.Seed(w,id,d);
            var patch=Path.HerbsNear(w,spot,50).Single();
            var machine=production.RestoreRock(w,patch.Id,-1,-1)!;
            var step=AccessTools.Method(typeof(ProductionSystem),"WorkStep");
            check(patch.Crop==index && machine.Data.Stat==(int)StatsEnumerated.Farming && machine.Output!.Recipe.Item==Path.MedicineId(index),"wild plant identity "+key);
            var xp=AccessTools.Method(typeof(ProductionSystem),"OperatingXp");
            foreach(float level in new[]{1f,40f,80f,90f}) {
                worker.Stats[StatsEnumerated.Farming]=level;
                Pharmacy.Herbs.Set(worker.Stats,level);
                machine.Output!.Count=0;
                for(int tick=0;tick<60;tick++) {
                    step.Invoke(production,[w,id.Slot,worker,machine,w.TickSeconds,Array.Empty<int>()]);
                    xp.Invoke(production,[w,worker,(int)StatsEnumerated.Farming,w.TickSeconds]);
                    machine.Output.Count=0;
                }
                float farm=worker.Stats[StatsEnumerated.Farming],herb=Pharmacy.Herbs.Level(worker.Stats);
                check(farm>level && farm==herb && d.HerbalLevel==herb,$"wild gathering {key} {player} at {level}: farming {farm}, herbalism {herb}, stored {d.HerbalLevel}");
            }
            worker.Stats[StatsEnumerated.Farming]=1;
            Pharmacy.Herbs.Set(worker.Stats,1);
            void Gather() {
                for(int i=0;i<10000 && machine.Output!.Count==0 && d.Field.Count==0;i++) {
                    step.Invoke(production,[w,id.Slot,worker,machine,1f,Array.Empty<int>()]);
                    xp.Invoke(production,[w,worker,(int)StatsEnumerated.Farming,1f]);
                }
            }
            Gather();
            check(machine.Output!.Count>0 && Pharmacy.Herbs.Level(worker.Stats)>1 && !worker.Inventory.All().Any(),"node output and training "+key+player);
            float after=Pharmacy.Herbs.Level(worker.Stats);
            check(after==worker.Stats[StatsEnumerated.Farming],"no harvest XP spike "+key+player);
            Console.WriteLine($"Wild {key} player={player} first output: Farming {worker.Stats[StatsEnumerated.Farming]}, Herbalism {after}");
            if(index>1) continue;
            machine.Output.Count=0;
            d.Field.Kind=FieldDuty.Herbs;
            Gather();
            check(d.Field.Count>0 && worker.Inventory.All().Sum(x=>x.Quantity)==d.Field.Count && machine.Output.Count==0,"node contract output credited once "+player);
        }
    }
}
