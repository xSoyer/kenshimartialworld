using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation.Bodies;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Production;

namespace FourGates;

sealed partial class Path {
    // A separate layer is independently seeded by the leading digits of its id.
    // Adding meshes directly to Kenshi's layers would reshuffle existing ore nodes.
    internal const string FieldLayer="4317753-murim-herbs";
    static void Fields(ModDataContext c,FcsRecord project) {
        FcsRecord Clone(string original,string key,string name) {
            var r=c.Data.Find(original)!.ToFcsRecord();
            r.StringId=key; r.Name=name;
            c.Apply(r);
            return r;
        }
        var layer=Clone("5695-Newwworld.mod",FieldLayer,"Wild medicinal plants");
        layer.References["meshes"]=new();
        foreach(var (i,field,water,minimum,green,arid,swamp,hours,yield,mesh,density,scale) in new[]{
            (0,"56918-rebirth.mod",4f,.05f,.9f,.5f,1f,12,1f,"5602",105,.13f),
            (1,"56899-farm.mod",3f,.04f,.6f,1f,.15f,18,.7f,"5546",62,.48f),
            (7,"40548-small_changes_otto.mod",5f,.18f,1f,.45f,.65f,24,.5f,"5545",13,.44f),
            (8,"56903-rebirth.mod",8f,.28f,.7f,.08f,1f,36,.3f,"3232",4,.25f),
            (9,"56922-rebirth.mod",6f,.4f,1f,.25f,.4f,48,.2f,"55256",2,.32f)}) {
            string code=Supplies[i],name=SupplyNames[i];
            var plot=Clone(field,"murim-field-"+code,"Herb Field / "+name);
            var farm=Clone(plot.References["farm data"][0].TargetStringId,"murim-field-crop-"+code,name+" (outdoor)");
            var tend=Clone(plot.References["functionality"][0].TargetStringId,"murim-field-work-"+code,"Tend "+name);
            tend.References["produces"]=new(){new(MedicineId(i),20,0,0)};
            farm.Floats["green"]=green; farm.Floats["arid"]=arid; farm.Floats["swamp"]=swamp;
            farm.Floats["minimum fertility"]=minimum; farm.Floats["fertility effect"]=.65f;
            farm.Floats["consumption rate"]=water; farm.Floats["growth time"]=hours; farm.Floats["output per plant"]=yield;
            string climate=green==1?"green":arid==1?"arid":"swamp";
            plot.Strings["Description"]=$"Outdoor {name}. Best in {climate} soil. Needs over {(int)Math.Round(minimum*100)}% fertility. Water per day {water:0} before local modifiers. Growth {hours} hours.";
            plot.Strings["building group"]=""; plot.References.Remove("upgrades to");
            plot.References["construction"]=new(){new(MedicineId(i),i<2?4:2,0,0)};
            plot.References["farm data"]=new(){new(farm.StringId,0,0,0)};
            plot.References["functionality"]=new(){new(tend.StringId,0,0,0)};
            project.References["enable buildings"].Add(new(plot.StringId,0,0,0));

            var node=Clone("42248-gamedata.base","murim-wild-"+code,"Wild "+name);
            var pick=Clone("1869-gamedata.base","murim-pick-"+code,"Gather "+name);
            pick.Ints["world resource mining"]=0; // no dependency on iron quality
            pick.Ints["stat used"]=12; // Farming, as on planted crops
            pick.Ints["max operators"]=node.Ints["max operators"]=1;
            pick.Floats["production mult"]=i switch{0=>384,1=>192,7=>64,8=>32,_=>8};
            node.Floats["output rate"]=1;
            var hoe=c.Data.Find("2022-gamedata.base")!.ToFcsRecord();
            foreach(var key in new[]{"animation","animation events","special tool"}) pick.References[key]=hoe.References[key];
            pick.References["produces"]=new(){new(MedicineId(i),10,0,0)};
            node.References["functionality"]=new(){new(pick.StringId,0,0,0)};
            node.Strings["Description"]="Assign a gatherer to harvest "+name+". Collect the harvest from the plant or haul to medicinal herb storage.";
            var plant=Clone(mesh+"-Newwworld.mod","murim-plant-"+code,node.Name);
            plant.Bools["clustered"]=false;
            plant.Floats["min height"]=scale; plant.Floats["max height"]=scale*1.3f;
            plant.Floats["min slope"]=0; plant.Floats["max slope"]=26;
            plant.Floats["min altitude"]=101; plant.Floats["max altitude"]=30000;
            plant.Floats["vertical offset min"]=plant.Floats["vertical offset max"]=plant.Floats["navmesh cutter"]=0;
            plant.References.Remove("meshes");
            plant.References["building type"]=new(){new(node.StringId,1,0,0)};
            layer.References["meshes"].Add(new(plant.StringId,density,0,0));
        }
        foreach(var row in c.Data.OfType(FcsRecordType.Biomes).Where(b=>b.GetReferences("foliage").Count>0).ToArray())
            c.Edit(row.StringId).References["foliage"]=new(){new(FieldLayer,0,0,0)};
    }

    string WorkPlant(World w,CharacterId id,HerbPatch plant) {
        StopHarvest(w,id); StopPractice(w,id);
        if(Player(w,id)) w.Defer(new OperateOrder([id],plant.Id){Tick=w.Tick+1});
        else if(TaskStart.Start(w,id.Slot,new TaskRequest(CharacterTask.Operate,SupplyRow,TaskSource.Goal){Site=plant.Id})!=StartResult.Started)
            return "Cannot reach that plant.";
        return "Gathering "+SupplyNames[plant.Crop]+". Collect from the plant output.";
    }

    // Match OperatingXp for Farming. The harvesting speed bonus changes output only.
    static void GatherXp(World w,CharacterCold worker,Disciple? d,float seconds) {
        if(seconds<=0 || worker.Stats is not {} stats || Places(w) is not {} data) return;
        float race=worker.Race?.StatMultiplier(StatsEnumerated.Farming)??1f;
        float amount=XpService.ContinuousRate*seconds*data.Bodies.Constants.ExpGainMultiplier*.75f*race;
        float level=Pharmacy.Herbs.Gain(stats,amount);
        if(d!=null) d.HerbalLevel=Math.Clamp(level,0,100);
    }

    [HarmonyPatch(typeof(ProductionSystem),"WorkStep")]
    static class HerbNodeWork {
        static void Prefix(CharacterCold __2,Machine __3,ref float __4,out (int Count,float Seconds) __state) {
            __state=(-1,0);
            if(!__3.Data.Id.StartsWith("murim-wild-",StringComparison.Ordinal) || __2.Stats==null || __3.Output==null) return;
            __state=(__3.Output.Count,__4);
            __4*=1+.006f*Pharmacy.Herbs.Level(__2.Stats);
        }
        static void Postfix(World __0,int __1,CharacterCold __2,Machine __3,(int Count,float Seconds) __state) {
            if(__state.Count<0 || __3.Output is not {} crop || __0.SystemOf<Path>() is not {} path) return;
            var id=__0.Characters.IdOf(__1);
            var d=path.Trained(__0,id);
            int type=__3.Data.Id switch {"murim-wild-leaf"=>0,"murim-wild-root"=>1,"murim-wild-mint"=>7,"murim-wild-lotus"=>8,_=>9};
            int gained=crop.Count-__state.Count;
            if(gained>0 || !crop.Full)
                GatherXp(__0,__2,d,__0.FrameSeconds(__state.Seconds));
            if(gained>0 && type<2) path.HerbsPicked(__0,id,gained);
            // Mission workers carry their own freshly collected herbs. Existing stock
            // and non-contract production stay in the node for native hauling.
            if(d?.Field.Kind is not (FieldDuty.Herbs or FieldDuty.Tonic) || type>1 || __2.Inventory is not {} bag) return;
            bool brew=d.Field.Kind==FieldDuty.Tonic;
            bool blocked=crop.Full && gained==0;
            while(gained-->0) {
                if(Places(__0)?.Items.Create(MedicineId(type)) is not {} item || !bag.Add(item)){blocked=true; break;}
                crop.Count--;
                __0.Machines.Touch();
            }
            if(!Player(__0,id) && (blocked || (brew?Units(bag,0)>=2:Units(bag,0)+Units(bag,1)>=10)))
                path.stopPicking.Add((id,__3.Site));
        }
    }
    readonly List<(CharacterId Who,string Site)> stopPicking=new();
}


