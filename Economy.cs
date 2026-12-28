using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Ai;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using HarmonyLib;

namespace FourGates;

internal static class InventoryArt
{
    // Native item functions. Remedies are applied by our use handler, never eaten or
    // selected by the vanilla Medic job. A trade flag would also change resale prices.
    const int Goods=0, Book=13;
    const int Fabric=2, Kits=5, Tools=14, Water=15, Wheat=16, Blueprints=18;
    static void Carry(FcsRecord item,int width,int height,int stack,float kg,int sound,int function=Goods)
    {
        item.Ints["inventory footprint width"]=width;
        item.Ints["inventory footprint height"]=height;
        item.Ints["stackable"]=stack;
        item.Floats["weight kg"]=kg;
        item.Bools["artifact"]=false;
        item.Ints["item function"]=function;
        item.Ints["inventory sound"]=sound;
    }

    internal static void Document(FcsRecord item,float kg=.1f)
        =>Carry(item,2,2,1,kg,Blueprints,Book);

    internal static void Supply(FcsRecord item,string key)
    {
        Set(item,key);
        switch(key) {
            case "leaf": Carry(item,2,3,5,.3f,Wheat); break;
            case "root": Carry(item,2,2,5,.4f,Wheat); break;
            case "mint": Carry(item,2,2,5,.2f,Wheat); break;
            case "lotus": Carry(item,2,2,3,.2f,Fabric); break;
            case "ginseng": Carry(item,2,2,3,.3f,Wheat); break;
            case "tonic": case "decoction": Carry(item,2,3,2,1f,Water); break;
            case "elixir": Carry(item,2,2,2,.6f,Water); break;
            case "poison": case "antidote": Carry(item,1,2,2,.3f,Water); break;
            case "salve": case "balm": Carry(item,2,1,3,.2f,Kits); break;
            case "clarity": case "qi": case "restore": case "marrow": case "detox":
                Carry(item,1,1,5,.1f,Kits); break;
            default: throw new ArgumentOutOfRangeException(nameof(key),key,"Missing inventory profile");
        }
    }

    internal static void Seal(FcsRecord item,string code)
    {
        Set(item,"seal-"+code);
        Carry(item,1,2,1,.2f,Tools);
    }

    internal static void Written(FcsRecord item,string key,float kg=.1f)
    {
        Set(item,key);
        Document(item,kg);
    }

    static void Set(FcsRecord item,string key)
    {
        item.Bools["auto icon image"]=false;
        item.Filenames["icon"]=@".\mods\Kenshi Martial World\items\icons\mw-"+key+".png";
    }
}

sealed partial class Disciple
{
    public bool Clarity;
    public int Risk=>Math.Max(0,BaseRisk-(Clarity?15:0));
    internal double NextGather,PoisonEnd,NextLeak;
    internal string Coating="";
    internal void WriteMedicine(BinaryWriter b) {
        b.Write(Clarity); b.Write(NextGather); b.Write(PoisonEnd); b.Write(NextLeak); b.Write(Coating);
    }
    internal void ReadMedicine(BinaryReader b) {
        Clarity=b.ReadBoolean(); NextGather=b.ReadDouble(); PoisonEnd=b.ReadDouble(); NextLeak=b.ReadDouble(); Coating=b.ReadString();
        if(!double.IsFinite(NextGather) || !double.IsFinite(PoisonEnd) || !double.IsFinite(NextLeak) ||
            NextGather<0 || NextLeak<0 || PoisonEnd<NextLeak || PoisonEnd-NextLeak>1 || Coating.Length>512)
            throw new InvalidDataException("Invalid medicine data");
    }
    internal void HashMedicine(ref StateHasher h) {
        h.Add(Clarity); h.Add(NextGather); h.Add(PoisonEnd); h.Add(NextLeak);
        h.Add(Coating.Length); foreach(char c in Coating) h.Add((int)c);
    }
}

sealed partial class Path
{
    // Stable record ids keep merchant stock, gear transfers and inventory saves native.
    static readonly string[] Supplies={"leaf","root","tonic","salve","clarity","poison","antidote","mint","lotus","ginseng","qi","restore","marrow","elixir","decoction","balm","detox"};
    static readonly string[] SupplyNames={"Reedleaf","Red mountain root","Reedleaf tonic","Root salve","Clarity pill","Quiet Needle poison","Clear spring antidote","Silvermint","Snow lotus","Golden ginseng","Still water pill","Silk channel pill","Golden Marrow pill","Breakthrough elixir","Mint decoction","Lotus balm","Clear blood pill"};
    // Native farm sites and resource stores let Meitou own watering, growth, harvesting,
    // hauling and persistence. Wild plants remain a source of seed stock for travellers.
    internal static void Plots(ModDataContext c,FcsRecord project) {
        FcsRecord Building(string source,string id,string name,string description) {
            var b=c.Data.Find(source)!.ToFcsRecord();
            b.StringId=id;
            b.Name=name;
            b.Strings["building group"]="";
            b.Strings["Description"]=description;
            b.References.Remove("upgrades to");
            project.References["enable buildings"].Add(new(id,0,0,0));
            c.Apply(b);
            return b;
        }
        for(int i=0;i<2;i++) {
            var work=c.Data.Find("2022-gamedata.base")!.ToFcsRecord();
            work.StringId="murim-grow-"+Supplies[i];
            work.Name="Grow "+SupplyNames[i];
            work.References["produces"]=new(){new(MedicineId(i),20,0,0)};
            c.Apply(work);
            var plot=Building("56918-rebirth.mod","murim-plot-"+Supplies[i],SupplyNames[i]+" plot",
                "Plant four "+SupplyNames[i]+" outdoors. Supply water and assign a farmer to harvest the crop.");
            plot.References["functionality"]=new(){new(work.StringId,0,0,0)};
            plot.References["construction"]=new(){new(MedicineId(i),4,0,0)};
        }
        // Each herb has a separate crop and seed cost. Keep the existing
        // outdoor plots and the nursery workbench for established saves.
        foreach(var (i,source,hours,yieldPerPlant) in new[]{
            (0,"40569-small_changes_otto.mod",10,2),(1,"40550-small_changes_otto.mod",15,1),
            (7,"40561-small_changes_otto.mod",24,.5f),(8,"40560-small_changes_otto.mod",36,.3f),
            (9,"40550-small_changes_otto.mod",48,.2f)}) {
            var template=c.Data.Find(source)!;
            var growth=c.Data.Find(template.GetReferences("farm data").First().TargetStringId)!.ToFcsRecord();
            growth.StringId="murim-crop-"+Supplies[i];
            growth.Name=SupplyNames[i]+" cultivation";
            growth.Floats["growth time"]=hours;
            growth.Floats["output per plant"]=yieldPerPlant;
            c.Apply(growth);
            var farming=c.Data.Find(template.GetReferences("functionality").First().TargetStringId)!.ToFcsRecord();
            farming.StringId="murim-tend-"+Supplies[i];
            farming.Name="Tend "+SupplyNames[i];
            farming.References["produces"]=new(){new(MedicineId(i),20,0,0)};
            c.Apply(farming);
            var farm=Building(source,"murim-herbfarm-"+Supplies[i],"Herb Farm / "+SupplyNames[i],
                $"Indoor {SupplyNames[i]} crop. Supply water and electricity. Growth takes {hours} hours under ideal conditions.");
            farm.References["farm data"]=new(){new(growth.StringId,0,0,0)};
            farm.References["functionality"]=new(){new(farming.StringId,0,0,0)};
            farm.References["construction"]=new(){new(MedicineId(i),i<2?4:2,0,0),new("42159-gamedata.base",4,0,0),new("42164-gamedata.base",2,0,0)};
        }
        Fields(c,project);
        var herbs=Building("2946-gamedata.base","murim-herb-store","Storage: Medicinal herbs","Store harvested herbs for the nursery and apothecary.");
        var remedies=Building("2946-gamedata.base","murim-remedy-store","Storage: Medicines","Store finished medicines and poison.");
        herbs.References["limit inventory"]=new();
        remedies.References["limit inventory"]=new();
        for(int i=0;i<Supplies.Length;i++) {
            (i is 0 or 1 or 7 or 8 or 9?herbs:remedies).References["limit inventory"].Add(new(MedicineId(i),0,0,0));
            var bin=Building("2946-gamedata.base",SupplyStore(i),"Storage: "+SupplyNames[i],
                $"Holds only {SupplyNames[i]}. Assign a hauling job to keep this supply separate.");
            bin.References["limit inventory"]=new(){new(MedicineId(i),0,0,0)};
        }
    }
    [HarmonyPatch(typeof(ProductionSystem),"HarvestStep")]
    static class HerbalCrop {
        // Count the actual output delta, excluding dead plants and full stores.
        static void Prefix(Machine __2,out int __state) =>
            __state=__2.Data.Id is "murim-plot-leaf" or "murim-plot-root" || __2.Data.Id.StartsWith("murim-field-",StringComparison.Ordinal) || __2.Data.Id.StartsWith("murim-herbfarm-",StringComparison.Ordinal)?__2.Output?.Count??-1:-1;
        static void Postfix(World __0,int __1,Machine __2,int __state) {
            if(__state<0 || __2.Output is not {} crop || crop.Count<=__state || __1<0 ||
                __0.Characters.Cold(__1)?.Stats is not {} stats || __0.SystemOf<Path>() is not {} school) return;
            var id=__0.Characters.IdOf(__1);
            Pharmacy.Train(stats,1,school.Trained(__0,id));
            if(crop.Recipe.Item==MedicineId(0) || crop.Recipe.Item==MedicineId(1)) school.HerbsPicked(__0,id,crop.Count-__state);
        }
    }
    internal static string Workstation(int i)=>i switch {
        1 or 7 or 8 or 9=>"Herb Nursery",4 or 11 or 12 or 16=>"Pill Furnace",
        5 or 6=>"Alchemy Bench or Poison Table",13=>"Elixir Furnace",_=>"Alchemy Bench"};
    internal static readonly string[] Descriptions={
        "Gather wild plants outdoors. Plant four Reedleaf in a plot after Mountain pharmacy research. Brew two leaves into a tonic at an Alchemy Bench.",
        "Plant four roots in a plot after Mountain pharmacy research. Used in salves, pills and poison.",
        "Restore 24 Qi.",
        "Relieve four levels of internal injury in a living body. Ineffective on Skeletons.",
        "Reduce the next breakthrough risk by 15 percentage points.",
        "Coat weapon for one melee hit. Briefly drains the target's Qi.",
        "Clear Quiet Needle and stop further Qi loss.",
        "Brew with Red mountain root for Mint decoction or Reedleaf for a Still water pill.", "Use in Lotus balm, Silk channel pills and Clear blood pills.", "Combine with a Clarity pill to make a Golden Marrow pill.",
        "Restore 60 Qi.", "Reconnect one severed meridian. Cannot restore a shattered Dantian.",
        "Permanently improve Body by one, once. Requires the sect formula from a tonic mission at 15 contribution.",
        "Reduce the next breakthrough risk by eight points. Brew at an Elixir Furnace using a tonic and a Clarity pill.",
        "Restore 18 Qi and ease two levels of internal injury. Made from Silvermint and red mountain root.",
        "A stronger treatment for internal injuries in living bodies. Ineffective on Skeletons. Refine a root salve with Snow lotus.",
        "Clear poison and reduce medicinal toxicity. Refine an antidote with Snow lotus."};
    static readonly int[] Costs={18,75,48,125,245,118,56,90,360,1200,190,830,2400,480,188,540,490};
    static readonly (int leaves,int roots)[] Recipes={(2,0),(1,1),(2,2),(0,1),(2,0)};
    internal static int SupplyIndex(string item)=>Array.IndexOf(Supplies,item.Substring("murim-remedy-".Length));
    internal static string ProductName(int i)=>SupplyNames[i];
    internal static string SupplyStore(int i)=>"murim-store-"+Supplies[i];
    internal static string MedicineId(int i)=>"murim-remedy-"+Supplies[i];
    internal static void EconomyData(ModDataContext context) {
        if(context.Data.Find(Art.Book) is not {} source) return;
        for(int i=0;i<Supplies.Length;i++) {
            var item=source.ToFcsRecord();
            item.StringId=MedicineId(i);
            InventoryArt.Supply(item,Supplies[i]);
            item.Name=SupplyNames[i];
            item.Strings["description"]=(i is >=2 and <=6 or >=10?"Right-click to use. ":"")+Descriptions[i]+(Pharmacy.Need(i)>0?$" To make at the {Workstation(i)}, you need {Pharmacy.Trade(i).Label} {Pharmacy.Need(i)}.":"");
            item.Ints["value"]=Costs[i];
            if(i is 1 or >=7) {
                var (a,n,b,m)=Ingredients(i);
                item.Ints["production time"]=i is 9 or 11 or 12?4:2;
                item.References["ingredients"]=new(){new(MedicineId(a),100*n,0,0)};
                if(m>0) item.References["ingredients"].Add(new(MedicineId(b),100*m,0,0));
            }
            if(i is >=2 and <=6) {
                var (leaves,roots)=Recipes[i-2];
                item.Ints["production time"]=i==4?3:1;
                item.References["ingredients"]=new();
                if(leaves>0) item.References["ingredients"].Add(new(MedicineId(0),100*leaves,0,0));
                if(roots>0) item.References["ingredients"].Add(new(MedicineId(1),100*roots,0,0));
            }
            context.Apply(item);
        }
        Workshop.Edit(context);
        // Append weighted references, leaving existing vanilla drops intact.
        void Stock(string vendor,params (string item,int weight)[] goods) {
            if(context.Data.Find(vendor)?.Type!=FcsRecordType.VendorList) return;
            var list=context.Edit(vendor);
            list.References["items"]=new();
            foreach(var (item,weight) in goods) list.References["items"].Add(new(item,weight,0,0));
            foreach(var course in Disciplines.All)
                if(course.Pool!="" && vendor==course.Pool+"-rebirth.mod")
                    list.References["items"].Add(new(Folios.Record(course.Art,4),1,0,0));
        }
        static string Page(int i,int p)=>Folios.Record(Order.All[i].Signature,p);
        Stock("14471-rebirth.mod",(MedicineId(0),70),(MedicineId(1),35),(MedicineId(2),50),
            (MedicineId(3),45),(MedicineId(4),10),(MedicineId(6),30));
        Stock("44862-rebirth.mod",(MedicineId(0),80),(MedicineId(1),25),(MedicineId(2),60),(MedicineId(6),30));
        Stock("51746-rebirth.mod",(MedicineId(5),80),(MedicineId(6),60));
        Stock("50929-rebirth.mod",(MedicineId(5),35),(MedicineId(6),30));

        // Weight is per draw. The Bookshop draws about 12 times from its lore list,
        // the Scraphouse about 146 from its weapon list. Keep secret pages out of
        // travel supplies, guild specials and bars, including their residential users.
        // Ordinary sellers carry introductory independent texts, never sect signatures.
        var publicArts=Disciplines.All.Where(a=>a.Sect=="" && a.Grade<5).ToArray();
        Stock("51316-Dialogue.mod",publicArts.Select(a=>(Folios.Record(a.Art,1),1)).ToArray());
        Stock("52319-rebirth.mod",publicArts.Where(a=>a.Key is "reedstaff" or "coin").Select(a=>(Folios.Record(a.Art,2),1)).ToArray());

        // Intact and damaged libraries share the second pool. Only more dangerous
        // sites have the first. Distinct fourth pages reward visiting multiple regions.
        Stock("49936-rebirth.mod",(Page(0,2),1),(Page(3,2),1),(Page(4,2),1),
            (Page(5,2),1),(Page(6,2),1),(Page(7,2),1),(Page(8,2),1),(Page(9,2),1),
            (Folios.Fragment(3),1),(Folios.Fragment(5),1),(Folios.Fragment(8),1));
        Stock("49934-rebirth.mod",(Page(0,3),1),(Page(3,3),1),(Page(4,4),1),
            (Folios.Fragment(0),1),(Folios.Fragment(4),1));
        Stock("48675-rebirth.mod",(Page(4,3),1),(Page(5,3),1),(Page(6,3),1),
            (Page(7,3),1),(Page(8,3),1),(Page(9,3),1),(Page(0,4),1),(Page(1,4),1),
            (Page(3,4),1),(Page(5,4),1),(Page(6,4),1),(Page(7,4),1),(Page(8,4),1),
            (Folios.Fragment(6),1),(Folios.Fragment(7),1));
        Stock("62771-rebirth.mod",(Page(1,3),1),(Page(2,3),1),(Page(2,4),1),(Page(9,4),1),
            (Folios.Fragment(1),1),(Folios.Fragment(2),1),(Folios.Fragment(9),1));
    }
    static int Units(Inventory? bag,int i)=>bag?.All().Where(x=>x.Record==MedicineId(i)).Sum(x=>x.Quantity)??0;
    static void UseUnits(Inventory bag,int i,int count=1) {
        for(int n=0;n<count;n++) bag.RemoveOne(bag.All().First(x=>x.Record==MedicineId(i) && x.Quantity>0));
    }
    internal const double HarvestHours=.25;
    sealed class Harvest(Vector3 point,int crop,double start,double hours) {
        internal double Hours=hours;
        internal string? Bench;
        internal Meitou.Simulation.Production.Machine? Mill;
        internal void HashQueue(ref StateHasher hash) {
            if(Mill?.Craft is not {} state) return;
            hash.Add(Rng.StableHash(Mill.Site)); hash.Add(state.Rolls);
            hash.Add(state.Queue.Count);
            foreach(var job in state.Queue) { hash.Add(job.Progress); hash.Add((int)job.Critical); hash.Add(Rng.StableHash(job.Option.Item)); }
            foreach(var slot in Mill.Inputs) hash.Add(slot.Level);
        }
        internal Vector3 Point=point;

        internal int Crop=crop; // -1 while walking
        internal double Start=start;
        internal float Fraction(World w)=>Mill?.Craft is {Queue.Count:>0} q?q.Queue[0].Progress:(float)Math.Clamp((w.GameHours-Start)/Hours,0,1);
    }
    readonly Dictionary<CharacterId,Harvest> gathering=new();
    static double Duration(World w,CharacterId id)=>HarvestHours/(1+.006*Pharmacy.Herbs.Level(w.Characters.Cold(id.Slot)!.Stats!));
    bool CanGather(World w,CharacterId id)=>(Player(w,id) || residents.ContainsKey(id)) && w.Characters.Cold(id.Slot)?.Stats!=null && Owner!=id && !InEncounter(id) &&
        !lessons.ContainsKey(id) && !instruction.ContainsKey(id) && !desk.ContainsKey(id) &&
        w.Characters.Cold(id.Slot) is {Inventory:not null,Animal:null,IsImprisoned:false,InCombat:false} c &&
        c.CarriedBy.IsNone && c.Medical is not ({Incapacitated:true} or {Dead:true}) && c.Gunning==null;
    string StartGather(World w,CharacterId id,Vector3? target) {
        if(gathering.TryGetValue(id,out var old) && target==null) {
            StopHarvest(w,id);
            if(old.Crop<0 && w.Characters.Cold(id.Slot)?.Running is {Row:TaskType.MoveCusOrdered} &&
                (CharacterTask)w.Characters.Next[id.Slot].Task==CharacterTask.GoTo)
                TaskStart.End(w,id.Slot,TaskEnd.Done);
            return old.Bench==null?"Gathering stopped.":"Batch stopped.";
        }
        if(!CanGather(w,id)) return "Finish combat or training before gathering.";
        var at=At(w,id);
        bool native=Places(w)?.ResourceNodes!=null;
        var aim=target??at;
        if(!(Vector3.DistanceSquared(aim,at)<=(native?700*700:300*300))) return "Move closer to the herbs.";
        var patch=HerbsNear(w,aim,target==null?(native?650:150):75).MinBy(p=>Vector3.DistanceSquared(p.Position,aim));
        if(patch==null) return "No nearby herbs. Look for wild plants outdoors.";
        if(ProductionSystem.IsNatural(patch.Id)) return WorkPlant(w,id,patch);
        var goal=patch.Position;
        if(gathering.Any(pair=>pair.Key!=id && pair.Value.Bench==null &&
            Vector3.DistanceSquared(pair.Value.Point,goal)<12*12)) return "Someone is already gathering here.";
        StopHarvest(w,id);
        StopPractice(w,id);
        if(Vector3.DistanceSquared(goal,at)>100) {
            if(w.SystemOf<MovementSystem>()==null || TaskStart.Walk(w,id.Slot,goal,SpeedMode.Run,
                    Player(w,id)?TaskType.MoveCusOrdered:SupplyRow,Player(w,id)?TaskSource.Order:TaskSource.Goal)!=StartResult.Started) return "Cannot reach that patch.";
            gathering[id]=new(goal,-1,w.GameHours,Duration(w,id));
            return "Walking to the herb patch.";
        }
        if(!Quiet(w,id) || (CharacterTask)w.Characters.Previous[id.Slot].Task!=CharacterTask.Idle)
            return "Stop on open ground to gather.";
        int crop=PatchAt(w,id);
        if(crop<0) return "Gather on dry ground outdoors.";
        if(Player(w,id) && !WorkOrder.Begin(w,id,WorkOrder.Gather)) return "Cannot gather here.";
        gathering[id]=new(at,crop,w.GameHours,Duration(w,id));
        HarvestBar(w,id,gathering[id]);
        return "Gathering "+SupplyNames[crop]+$". Each harvest takes {60*Duration(w,id):0.#} game minutes.";
    }
    void HarvestTick(World w) {
        foreach(var (id,h) in gathering) {
            void Stop(string msg) {
                StopHarvest(w,id);
                if(Player(w,id)) Note(id,msg);
                if(Player(w,id)) w.Notify(id,msg);
            }
            if(!CanGather(w,id) || practice.ContainsKey(id)) { StopHarvest(w,id); continue; }
            var task=(CharacterTask)w.Characters.Next[id.Slot].Task;
            var at=At(w,id);
            if(h.Crop<0) {
                if(task==CharacterTask.GoTo) continue;
                if(task!=CharacterTask.Idle || Vector3.DistanceSquared(at,h.Point)>100) {
                    Stop("Gathering cancelled. The patch was not reached."); continue;
                }
                if(!Quiet(w,id)) continue;
                h.Crop=PatchAt(w,id);
                if(h.Crop<0) { Stop("Gather on dry ground outdoors."); continue; }
                if(Player(w,id) && !WorkOrder.Begin(w,id,WorkOrder.Gather)) { Stop("Unable to start gathering."); continue; }
                h.Point=at;
                h.Start=w.GameHours;
                HarvestBar(w,id,h);
                if(Player(w,id)) Note(id,"Gathering "+SupplyNames[h.Crop]+".");
                if(Player(w,id)) w.Notify(id,"Gathering "+SupplyNames[h.Crop]+".");
                continue;
            }
            if(Player(w,id) && !WorkOrder.Active(w,id,h.Bench==null?WorkOrder.Gather:WorkOrder.Batch)) {
                StopHarvest(w,id); continue;
            }
            HarvestBar(w,id,h);
            if(h.Bench!=null) {
                if(task!=CharacterTask.Idle || !Quiet(w,id) || Vector3.DistanceSquared(at,h.Point)>9 ||
                   Trained(w,id) is not {} d) {
                    Stop("Preparation interrupted."); continue;
                }
                if(WorkBatch(w,id,d,h) is {} message) Stop(message); else HarvestBar(w,id,h);
                continue;
            }
            if(task!=CharacterTask.Idle || !Quiet(w,id) || Vector3.DistanceSquared(at,h.Point)>9 || PatchAt(w,id)<0) {
                Stop("Gathering interrupted."); continue;
            }
            if(w.GameHours-h.Start+1e-9<h.Hours) continue;
            var bag=w.Characters.Cold(id.Slot)!.Inventory!;
            int crop=h.Crop, count=crop==0?2:1, before=Units(bag,crop);
            if(Places(w)?.Items.Create(MedicineId(crop),count) is not {} item) { Stop("No herbs available."); continue; }
            bag.Add(item);
            int gained=Units(bag,crop)-before;
            if(gained>0) {
                HerbsPicked(w,id,gained);
                var stats=w.Characters.Cold(id.Slot)!.Stats!;
                float level=Pharmacy.Herbs.Level(stats);
                var roll=Pharmacy.Roll(w,id,crop);
                int extra=level>=100 && roll%20==0?9:level>=75 && roll%10==1?8:level>=25 && roll%100<15?7:
                    level>=50 && (roll/100)%100<30?crop:-1;
                if(extra>=0 && Places(w)?.Items.Create(MedicineId(extra)) is {} bonus) bag.Add(bonus);
                GatherXp(w,w.Characters.Cold(id.Slot)!,Trained(w,id),(float)(h.Hours*World.SecondsPerGameHour));
                h.Hours=Duration(w,id);
                if(!Player(w,id)) { StopHarvest(w,id); continue; }
            }
            if(gained<count) { Stop("Gathering stopped. Make room for herbs."); continue; }
            if(Player(w,id)) Note(id,$"Gathered {gained} {SupplyNames[crop]}.");
            h.Start=w.GameHours;
            h.Crop=PatchAt(w,id);
            HarvestBar(w,id,h);
        }
    }
    // Plants are a sparse, reproducible scatter on the actual outdoor navmesh.
    // Their occupancy belongs to the actor's transient work, never the HUD.
    internal static IEnumerable<HerbPatch> HerbsNear(World w,Vector3 from,float radius) {
        if(Places(w)?.ResourceNodes is {} nodes) {
            foreach(var node in nodes.Near(0,from.X,from.Z,radius)) {
                int crop=node.Record switch{
                    "murim-wild-leaf"=>0,"murim-wild-root"=>1,"murim-wild-mint"=>7,
                    "murim-wild-lotus"=>8,"murim-wild-ginseng"=>9,_=>-1};
                if(crop>=0 && node.Operable)
                    yield return new(ProductionSystem.NaturalId(node.Record,node.Position),node.Position,crop);
            }
            yield break;
        }
        // Bare terrain sandboxes have no foliage host.
        const int step=110;
        var nav=w.Walkability;
        for(int x=(int)MathF.Floor((from.X-radius)/step);x<=(int)MathF.Floor((from.X+radius)/step);x++)
        for(int z=(int)MathF.Floor((from.Z-radius)/step);z<=(int)MathF.Floor((from.Z+radius)/step);z++) {
            ulong key=unchecked(((ulong)(uint)x<<32)|(uint)z);
            ulong hash=Rng.Mix(w.Seed^key);
            float a=x*step+20+(hash&65535)*.001f,b=z*step+20+((hash>>16)&65535)*.001f;
            if((from.X-a)*(from.X-a)+(from.Z-b)*(from.Z-b)>radius*radius || nav.AwaitsMesh(a,b)) continue;
            float terrain=nav.TerrainHeight(a,b);
            if(!float.IsFinite(terrain) || nav.GroundHeight(a,b)>terrain+2 ||
               !nav.TryStand(a,b,terrain,out float y) || Math.Abs(y-terrain)>2) continue;
            var pos=new Vector3(a,y,b);
            if(Vector3.DistanceSquared(pos,from)>radius*radius || nav.InteriorNear(pos,3)!=null) continue;
            yield return new("wild-herb-"+key,pos,((hash>>32)&3)==0?1:0);
        }
    }
    HerbPatch[] wild=[];
    long herbSurveyTick=-100;
    Vector3 centre;
    HerbPatch[] NearbyHerbs(World w,CharacterId who) {
        if(Places(w)?.ResourceNodes!=null) return []; // stock foliage owns drawing and picking
        var at=At(w,who);
        if(herbSurveyTick>w.Tick || w.Tick-herbSurveyTick>=30 || Vector3.DistanceSquared(centre,at)>25*25) {
            herbSurveyTick=w.Tick; centre=at;
            wild=HerbsNear(w,at,250).ToArray();
        }
        return wild;
    }
    static int PatchAt(World w,CharacterId id) {
        if(w.Characters.Cold(id.Slot)?.WaterState>0 || !string.IsNullOrEmpty(w.Sight.BuildingOf(id.Slot))) return -1;
        var at=At(w,id);
        var patch=HerbsNear(w,at,10).FirstOrDefault();
        return patch!=null && w.Walkability.LineOfSight(at,patch.Position)?patch.Crop:-1;
    }
    internal string[] EconomyView(World w,CharacterId id,Disciple d) {
        var bag=w.Characters.Cold(id.Slot)?.Inventory;
        int clinical=(Carries(w.Characters.Cold(id.Slot),Heirlooms.Triage)?1:0)+Disciple.MedicTier(w.Characters.Cold(id.Slot)?.Stats?[Meitou.Data.Gameplay.Bodies.StatsEnumerated.Medic]??0);
        Span<int> counts=stackalloc int[Supplies.Length];
        counts.Clear();
        if(bag!=null) foreach(var item in bag.All()) {
            if(item.Record is not string record || !record.StartsWith("murim-remedy-",StringComparison.Ordinal)) continue;
            int slot=Array.IndexOf(Supplies,record.Substring("murim-remedy-".Length));
            if(slot>=0) counts[slot]+=item.Quantity;
        }
        var crop=PatchAt(w,id);
        string field=gathering.TryGetValue(id,out var h)?h.Crop<0?"Walking to herbs":$"{(h.Bench==null?"Gathering":"Preparing")} {SupplyNames[h.Crop]} {(int)(h.Fraction(w)*100)}%":
            crop<0?"Gather walks to a nearby wild herb":Places(w)?.ResourceNodes!=null?"Wild "+SupplyNames[crop]+" / collect from plant":SupplyNames[crop]+$" every {60*Duration(w,id):0.#} min";
        return new[]{
            $"{field}    /    Leaf {counts[0]}    Root {counts[1]}",
            $"Tonic {counts[2]} (2L, +{24+d.MedicineBonus} qi)    Salve {counts[3]} (1L 1R, -{4+clinical+d.MedicineBonus} injury)",
            $"Clarity {counts[4]} (2L 2R, -15% risk)    /    "+(d.Clarity?"Active":"Next breakthrough"),
            $"Poison {counts[5]} (1R)    Antidote {counts[6]} (2L)    /    Coat for one hit",
            (d.Coating!=""?"Weapon coated":"Weapon clean")+"    /    "+(d.PoisonEnd>w.GameHours?$"Poisoned {d.PoisonEnd-w.GameHours:0.0}h":"Poison drains qi for 1h")
        };
    }
    internal string EconomyAction(World w,CharacterId id,Disciple d,int action,Meitou.Simulation.Items.ItemInstance? clicked=null) {
        if(action==0) return StartGather(w,id,null);
        if(!Quiet(w,id) || w.Characters.Cold(id.Slot)?.Inventory is not {} bag) return "Stand still outside combat with an inventory.";
        if(action is >=1 and <=5) {
            var (leaves,roots)=Recipes[action-1];
            if(Units(bag,0)<leaves || Units(bag,1)<roots) return $"Requires {leaves} leaf and {roots} root.";
            return StartBatch(w,id,d,action+1);
        }
        if(action is <6 or 12 or 13 or >20) return "Unknown remedy.";
        int supply=action==11?5:action-4;
        if(clicked!=null && (clicked.Quantity<=0 || clicked.Record!=MedicineId(supply) || !bag.All().Any(i=>ReferenceEquals(i,clicked)))) return "Item moved.";
        if(Units(bag,supply)<1) return "Need "+SupplyNames[supply]+".";
        if(action is 7 or 19 && w.Characters.Cold(id.Slot)?.Race?.IsRobot==true)
            return "Salves cannot repair a Skeleton. Meditate or repair mechanical wounds with Robotics 25+.";
        bool dose=action is 6 or 7 or 8 or >=14 and <=19;
        double load=Math.Max(0,d.ClearAt-w.GameHours);
        if(dose && load>=8) return $"Medicine toxicity. Rest {(int)Math.Floor(load-8)+1}h or use a Clear blood pill.";
        int medic=(Carries(w.Characters.Cold(id.Slot),Heirlooms.Triage)?1:0)+Disciple.MedicTier(w.Characters.Cold(id.Slot)?.Stats?[Meitou.Data.Gameplay.Bodies.StatsEnumerated.Medic]??0);
        int injury=d.Injury;
        int qi=d.Qi;
        void Restore(int raw)=>d.Qi=Math.Min(d.Capacity,d.Qi+raw);
        void Soothe(int raw)=>d.Injury=Math.Max(0,d.Injury-(raw+medic+d.MedicineBonus));
        switch(action) {
            case 18:
                if(d.Qi>=d.Capacity && d.Injury<=0) return "Qi full and no internal injury.";
                if(d.Qi<d.Capacity) Restore(18+d.MedicineBonus);
                if(d.Injury>0) Soothe(2);
                break;
            case 19:
                if(d.Injury<=0) return "No internal injury.";
                Soothe(8); break;
            case 20:
                if(d.PoisonEnd<=w.GameHours && load<=0) return "No poison or toxicity to clear.";
                ClearPoison(id,d);
                d.ClearAt=w.GameHours+Math.Max(0,load-6);
                break;
            case 17:
                if(d.DantianDamage>=3) return Disciple.ShatteredNotice;
                if(d.Elixir || d.Risk==0) return "Elixir active or no breakthrough risk.";
                d.Elixir=true; break;
            case 14:
                if(d.Qi>=d.Capacity) return "Qi is full.";
                Restore(60); break;
            case 15:
                if(d.Severed<=0 || d.DantianDamage>=3) return "Requires a severed channel and intact Dantian core.";
                d.Severed--; Realm.Apply(w,id,d); break;
            case 16:
                if(d.Fortified || d.Trait(2)>=5) return "Body already fortified or at its limit.";
                d.Fortified=true; break;
            case 6:
                if(d.Qi>=d.Capacity) return "Qi is full.";
                Restore(24+d.MedicineBonus); break;
            case 7:
                if(d.Injury<=0) return "No internal injury.";
                Soothe(4); break;
            case 8:
                if(d.Clarity || d.Risk==0) return "Already active or no risk at this stage.";
                d.Clarity=true; break;
            case 9:
                if(d.PoisonEnd>w.GameHours) return "Already poisoned.";
                Poison(w,id,d); break;
            case 10:
                if(d.PoisonEnd<=w.GameHours) return "No poison to clear.";
                ClearPoison(id,d); break;
            case 11:
                if(w.Characters.Cold(id.Slot)?.Fighter is not {Unarmed:false,Weapon:{} weapon}) return "Equip a melee weapon first.";
                if(d.Coating!="") return "Already coated.";
                d.Coating=weapon.Data.StringId; break;
        }
        if(dose) {
            d.ClearAt=w.GameHours+load+2;
        }
        if(clicked!=null) bag.RemoveOne(clicked); else UseUnits(bag,supply);
        string gain=(d.Qi>qi?$" Qi +{d.Qi-qi}.":"")+(d.Injury<injury?$" Injury -{injury-d.Injury}.":"");
        return "Used "+SupplyNames[supply]+"."+gain+(dose || action==20?" "+d.ClinicalStatus(w.GameHours):"");
    }
    readonly Dictionary<CharacterId,Disciple> poisoned=new();
    internal void EconomyReset() { herbSurveyTick=-100; wild=[]; gathering.Clear(); poisoned.Clear(); pendingCopy=null; }
    internal void EconomyRestore(CharacterId id,Disciple d) {
        if(d.PoisonEnd>0) poisoned[id]=d;
    }
    void ClearPoison(CharacterId id,Disciple d) {
        d.PoisonEnd=d.NextLeak=0;
        poisoned.Remove(id);
    }
    void Poison(World w,CharacterId id,Disciple d,Disciple? applier=null) {
        d.Qi=Math.Max(0,d.Qi-Styles78.PoisonLoss(applier,d));
        d.PoisonEnd=w.GameHours+1; d.NextLeak=w.GameHours+.25;
        poisoned[id]=d;
    }
    internal void EconomyHit(World w,in CombatHit h,Disciple? a,Disciple? v) {
        if(a==null || v==null || a.Coating=="" || h.Source!=CombatHitSource.Melee || !h.Intended ||
           !h.VictimWasAlive || h.VictimWasIncapacitated || w.Characters.Cold(h.Attacker.Slot)?.Fighter?.Weapon?.Data.StringId!=a.Coating) return;
        a.Coating="";
        Poison(w,h.Victim,v,a);
    }
    internal void EconomyTick(World w) {
        foreach(var (who,site) in stopPicking)
            if(w.Characters.TryResolveNext(who,out int slot) && w.Characters.Cold(slot)?.OperateSite==site)
                TaskStart.End(w,slot,TaskEnd.Done);
        stopPicking.Clear();
        HarvestTick(w);
        foreach(var (id,d) in poisoned) {
            if(!w.Characters.IsAlive(id)) { poisoned.Remove(id); continue; }
            if(w.GameHours>=d.PoisonEnd) { ClearPoison(id,d); continue; }
            for(int i=0;i<3 && w.GameHours>=d.NextLeak;i++) {
                d.Qi=Math.Max(0,d.Qi-2);
                d.NextLeak+=.25;
            }
        }
    }
}
