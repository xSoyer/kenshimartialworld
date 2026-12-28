using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Construction;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;


namespace FourGates;

static class Scribe {
    internal static bool Hall(string id)=>id is "murim-hall-scribe" or "murim-hall-tailor";
    static bool Workshop(string id)=>Hall(id) || id is "murim-scribe" or "murim-tailor";
    static readonly Dictionary<string,(Order? sect,int rank)> uniforms=new();
    static readonly Dictionary<string,int> manuals=new();
    static Scribe() {
        uniforms.Add(RobeColours.Record,(null,0));
        uniforms.Add(RobeColours.Trousers,(null,0));
        foreach(var sect in Order.All){
            uniforms.Add(sect.Trousers,(sect,0));
            for(int r=1;r<=6;r++) uniforms.Add(sect.Robe(r),(sect,r));
        }
        for(int i=0;i<Art.All.Length;i++) manuals.Add(Manuals.Record(i),i);
    }
    internal static void Edit(ModDataContext c,FcsRecord room) {
        void Fixture(bool tailor,string key,string name,string description) {
            var function=c.Data.Find(tailor?"2931-gamedata.base":"2115-gamedata.base")!.ToFcsRecord();
            function.StringId="murim-work-"+key;
            function.Name=name;
            function.Ints["stat used"]=(int)(tailor?StatsEnumerated.SmithingArmour:StatsEnumerated.Science);
            function.Ints["tech level"]=100;
            function.Bools["overrides ingredients"]=true;
            function.References["consumes"]=new(){new(tailor?CraftBench.Fabrics:Art.Book,20,100,0)};
            function.References.Remove("item crafts");
            function.References.Remove("armour crafts");
            var items=tailor?uniforms.Keys.AsEnumerable():manuals.Keys.Concat(Folios.Records).Concat(Manuals.Index.Keys.Where(k=>!manuals.ContainsKey(k)));
            function.References[tailor?"armour crafts":"item crafts"]=items.Select(x=>new FcsReference(x,1,0,0)).ToList();
            room.References[tailor?"enable armour":"enable item"]=items.Where(x=>!Manuals.Index.ContainsKey(x)).Select(x=>new FcsReference(x,0,0,0)).ToList();
            c.Apply(function);
            foreach(bool hall in new[]{false,true}) {
                var piece=c.Data.Find(hall?"5465-new_furniture_otto.mod":tailor?"2929-gamedata.base":"1875-gamedata.base")!.ToFcsRecord();
                piece.StringId=(hall?"murim-hall-":"murim-")+key;
                piece.Name=name;
                piece.Strings["Description"]=description;
                piece.Strings["building group"]="";
                piece.References.Remove("upgrades to");
                piece.References["functionality"]=new(){new(function.StringId,0,0,0)};
                if(hall) piece.Bools["has inventory"]=piece.Bools["has lock"]=false;
                else room.References["enable buildings"].Add(new(piece.StringId,0,0,0));
                c.Apply(piece);
            }
        }
        Fixture(false,"scribe","Martial Writing Desk","TEC / Martial arts unlocks general pages for printing. Each printing or copy takes one Book. For missing page 3, bring a matching torn scroll and an Ancient Science Book or qualified Skeleton guidance. For other pages, the scribe must know the page or carry an original.");
        Fixture(true,"tailor","Sect Tailoring Bench","Supply Fabrics. Disciples sew their own sect's trousers and robes up to their rank. School Robes use your founded school's colours and the tailor's trim.");
    }

    // An original or a learned page always takes precedence over reconstruction.
    // Keep the ordinary desk recipe and charge the individual scribe only when
    // the native machine actually produces a restored page.
    internal static bool Restore(Disciple d,Inventory bag,string item,out ItemInstance? torn,out ItemInstance? reference,bool memory=false) {
        torn=reference=null;
        if(!Folios.Template(item,out var art,out var page) || page!=3 || art==null ||
           d.Progress(art).pages>=3 || Folios.Has(bag,art,3)) return false;
        foreach(var x in bag.All()) {
            if(x.Quantity<=0 || x.IsLocked) continue;
            if(Folios.Matches(x.Record,art)) torn=x;
            if(x.Record==Art.Ancient) reference=x;
        }
        return torn!=null && (memory || reference!=null);
    }
    internal static bool Knows(Disciple d,Inventory bag,string item,bool memory=false) {
        if(uniforms.TryGetValue(item,out var robe))
            return d.Standing>0 && (robe.sect==null?d.HomeSchool:!d.HomeSchool && d.SectId==robe.sect.Id && RobeColours.Grade(d)>=robe.rank);
        if(Manuals.Index.TryGetValue(item,out var common))
            return d.CommonPages(common.art)>=common.page || Manuals.Highest(bag,common.art)>=common.page;
        if(!Folios.Template(item,out var art,out int page)) return false;
        if(art==null) {
            if(!d.HomeSchool || d.Lineage==null || Folios.Record(d.Lineage,page)!=item) return false;
            art=d.Lineage;
        }
        return d.Progress(art).pages>=page || Folios.Has(bag,art,page) || Restore(d,bag,item,out _,out _,memory);
    }
    internal static bool Researched(World w,CharacterId id,string item) {
        if(!Manuals.Index.TryGetValue(item,out var entry) || w.Characters.Cold(id.Slot) is not {} c) return false;
        foreach(var faction in w.Players.Factions)
            if(!faction.Dissolved && faction.Index==c.Faction && faction.Research.IsDone(Manuals.Project(entry.art,entry.page))) return true;
        return false;
    }
    internal static bool Product(string record,string item)=>record switch {
        "murim-hall-tailor"=>uniforms.ContainsKey(item),
        "murim-hall-scribe"=>Manuals.Index.ContainsKey(item) || Folios.Records.Contains(item),
        _=>false
    };
    internal static bool Can(World w,CharacterId id,Machine m) {
        if(!w.Characters.IsAlive(id) || m.Craft is not {Queue.Count:>0} q ||
           w.SystemOf<Path>() is not {} path || path.Trained(w,id) is not {} d ||
           w.Characters.Cold(id.Slot)?.Inventory is not {} bag) return false;
        var item=q.Queue[0].Option.Item;
        if(Hall(m.Data.Id) && !path.CanOperateHall(w,id,m)) return false;
        return (!uniforms.ContainsKey(item) || !d.Censured(w)) && (Researched(w,id,item) || Knows(d,bag,item,path.Remembers(w,id,d,item)));
    }
    [HarmonyPatch(typeof(ProductionSystem),"Operate")]
    static class Access {
        static readonly Action<World,int> End=AccessTools.Method(typeof(ProductionSystem),"End",new[]{typeof(World),typeof(int)}).CreateDelegate<Action<World,int>>();
        static bool Prefix(World __0,int __1) {
            if(__0.Characters.Cold(__1)?.OperateSite is not {} site || __0.Machines.Find(site) is not {} m ||
               !Workshop(m.Data.Id)) return true;
            if(m.Craft is not {Queue.Count:>0}) {
                if(!Hall(m.Data.Id)) return true;
                End(__0,__1);
                return false;
            }
            if(Can(__0,__0.Characters.IdOf(__1),m)) {
                if(!Hall(m.Data.Id) || Path.MissingIngredients(m,__0.Characters.Cold(__1)!.Inventory) is not {} shortage) return true;
                if(__0.Characters.Cold(__1)!.IsPlayer) __0.Post(shortage);
                End(__0,__1);
                return false;
            }
            if(__0.Characters.Cold(__1)!.IsPlayer && __0.Tick%120==0)
                __0.Post("Choose a qualified scribe or a tailor of the required sect and rank.");
            End(__0,__1);
            return false;
        }
    }
    [HarmonyPatch(typeof(ProductionSystem),"PutCarried")]
    internal static class Deposit {
        internal static bool Prefix(Inventory __0,Machine __1,ref bool __result) {
            if(!Hall(__1.Data.Id)) return true;
            __result=false;
            if(__1.Craft is not {Queue.Count:>0} q) return false;
            foreach(var input in __1.Inputs) {
                if(input.Idle || input.Rate<=0) continue;
                int want=Math.Min(input.FillRoom,(int)MathF.Ceiling(input.Rate*(1-q.Queue[0].Progress)-input.Level-.0001f)-input.Count);
                while(want-->0 && __0.All().FirstOrDefault(x=>x.Record==input.Item && !x.IsLocked && x.Quantity>0) is {} item && __0.RemoveOne(item)) {
                    input.Count++;
                    __result=true;
                }
            }
            return false;
        }
    }
    [HarmonyPatch(typeof(ProductionSystem),"CraftStep")]
    static class Step {
        static bool Prefix(ProductionSystem __instance,World __0,Machine __1,float __2,ref bool __result) {
            if(!Workshop(__1.Data.Id) || __1.Craft is not {Queue.Count:>0} state) return true;
            if(!Can(__0,__1.Smith,__1))return false;
            return !Path.RetryDelivery(__instance,__0,__1,state,__2,ref __result);
        }
    }
    // The hall returns only the operator's own completed order. Native
    // 0.53 handles stacking and overflow with the character and take request.
    delegate void TakeFn(World world,CraftState state,CharacterCold actor,TakeFromMachine request,StolenMark mark,bool bagFirst);
    static readonly TakeFn Take=AccessTools.Method(typeof(ProductionSystem),"TakeCrafted").CreateDelegate<TakeFn>();
    internal static void Collect(World world,Machine machine,CraftState state,int index,int count) {
        if(world.Characters.Cold(machine.Smith.Slot) is not {Inventory:not null} actor) return;
        Take(world,state,actor,new TakeFromMachine(machine.Smith,machine.Site,0,index,count){Tick=world.Tick},StolenMark.None,false);
    }

    [HarmonyPatch(typeof(ProductionSystem),"Finish")]
    static class Finish {
        static bool Prefix(World __0,Machine __1,CraftJob __3) {
            if(!Hall(__1.Data.Id)) return true;
            var actor=__0.Characters.Cold(__1.Smith.Slot);
            if(actor?.Inventory?.Copy() is {} preview &&
                __0.SystemOf<Meitou.Simulation.Population.PopulationSystem>()?.Data.Items.Create(__3.Option.Item) is {} sample && preview.Add(sample)) return true;
            if(actor?.IsPlayer==true && __0.Tick%300==0) __0.Post("Clear pack space to receive the finished work.");
            return false;
        }
        static void Postfix(ProductionSystem __instance,World __0,Machine __1,CraftState __2,CraftJob __3,bool __runOriginal) {
            if(!__runOriginal) return;
            if(!Workshop(__1.Data.Id) || __0.SystemOf<Path>() is not {} path || path.Trained(__0,__1.Smith) is not {} d) return;
            int k=__2.Done.FindLastIndex(x=>x.Record==__3.Option.Item);
            if(k<0) return;
            var item=__2.Done[k];
            if(__0.Characters.Cold(__1.Smith.Slot)?.Inventory is {} pack &&
               Restore(d,pack,item.Record,out var torn,out var reference,path.Remembers(__0,__1.Smith,d,item.Record))) {
                pack.RemoveOne(torn!);
                if(!path.Remembers(__0,__1.Smith,d,item.Record))pack.RemoveOne(reference!);
            }
            if(uniforms.TryGetValue(item.Record,out var robe)) {
                if(robe.sect==null) item.ColourId=path.SchoolDye(d);
                else {
                    item.ColourId=robe.sect.Dye(robe.rank==0?RobeColours.Grade(d):robe.rank);
                    item.Uniform=robe.sect.Id;
                }
            } else if(Folios.Template(item.Record,out var art,out _) && art==null && d.Lineage!=null)
                Folios.Mark(item,d.Lineage);
            if(Hall(__1.Data.Id)) {
                Collect(__0,__1,__2,k,1);
                Path.BindNextHallBatch(__instance,__0,__1,__2);
            }
        }
    }
}


sealed partial class Path {
    // Recall substitutes for the historical reference only. The same physical
    // fragment, desk, blank Book, time, study rules and equipment checks remain.
    internal bool Remembers(World w,CharacterId id,Disciple d,string item) {
        if(!Folios.Template(item,out var art,out int page) || page!=3 || art==null ||
           d.DantianDamage>=3 || d.Progress(art).pages>=3)return false;
        var writer=w.Characters.Cold(id.Slot);
        if(writer?.Race?.IsRobot==true && d.Rank>=1 && d.Progress(art).pages>0 &&
           writer.Stats?.Stored(StatsEnumerated.Robotics)>=40)return true;
        if(d.Teacher==0 || !students.TryGetValue(d.Teacher,out var master) ||
           master.Rank<3 || master.DantianDamage>=3 || !Guided(w,id,d))return false;
        var who=w.LastingIds.Find(new LastingId(d.Teacher));
        var elder=w.Characters.Cold(who.Slot);
        return elder?.Race?.IsRobot==true && !elder.IsImprisoned && elder.SlaveState!=1 &&
            elder.CarriedBy.IsNone && !elder.Departed && !elder.Fleeing &&
            (master.Progress(art).pages>=3 || elder.Stats?.Stored(art.Target)>=60);
    }
    readonly Dictionary<string,MachineData> writingBenches=new();
    internal string SchoolDye(Disciple d)=>Palette(d).Dye(d);
    internal IEnumerable<(int index,string name,string cost)> ScribeOptions(World w,CharacterId id,Disciple d,string record) {
        if(!Scribe.Hall(record) || d.Censured(w) || Places(w) is not {} map || w.Characters.Cold(id.Slot)?.Inventory is not {} bag) yield break;
        if(!writingBenches.TryGetValue(record,out var machine)) {
            if(map.Db.Find(record) is not {} row || MachineData.From(map.Db,row) is not {} parsed) yield break;
            writingBenches[record]=machine=parsed;
        }
        if(machine.Craft is not {} craft) yield break;
        int index=0;
        foreach(var option in craft.Options) {
            index++;
            bool memory=Remembers(w,id,d,option.Item);
            if(!Scribe.Researched(w,id,option.Item) && !Scribe.Knows(d,bag,option.Item,memory)) continue;
            var recipe=craft.Recipe(map.Db,map.Bodies.Constants,option,machine.Inputs);
            var cost=string.Join(" + ",recipe.Inputs.Select(x=>$"{MathF.Ceiling(x.PerItem)} {map.Db.Find(x.Item)?.Name}"));
            if(Scribe.Restore(d,bag,option.Item,out _,out _,memory)) cost+=memory?" + torn scroll (Skeleton memory)":" + torn scroll + Ancient Science Book";
            yield return (index,map.Db.Find(option.Item)!.Name,cost);
        }
    }
    internal string OrderScribe(World w,CharacterId id,Disciple d,int index,string? key,int seat=0) {
        if(key==null || Places(w) is not {} map || d.Censured(w) ||
           w.Characters.Cold(id.Slot) is not {Inventory:{} bag} c || w.SystemOf<ProductionSystem>() is not {} production)
            return "Select your own sect workstation.";
        int faction=map.Relations.IndexOf(d.SectId);
        var room=ChapterRoom(w,id,d,true);
        if(room==null || room.LayoutBuildings.FirstOrDefault(x=>x.Id==key) is not {} piece || !Scribe.Hall(piece.RecordId) ||
           production.PieceWork(w,room,piece,faction) is not {Craft:{} queue,Data.Craft:{} bench} m ||
           !CanOperateHall(w,id,m) || index<1 || index>bench.Options.Count) return "Station unavailable.";
        var option=bench.Options[index-1];
        if(!Scribe.Researched(w,id,option.Item) && !Scribe.Knows(d,bag,option.Item,Remembers(w,id,d,option.Item))) return "Missing the original, knowledge or rank.";
        if(queue.Queue.Count>=20) return "Station queue full.";
        if(queue.Queue.Count>0 && !Scribe.Researched(w,id,queue.Queue[0].Option.Item) && !Scribe.Knows(d,bag,queue.Queue[0].Option.Item,Remembers(w,id,d,queue.Queue[0].Option.Item))) return "Another disciple's order is pending.";
        var recipe=bench.Recipe(map.Db,map.Bodies.Constants,option,m.Data.Inputs);
        foreach(var input in recipe.Inputs)
            if(bag.All().Where(x=>x.Record==input.Item && !x.IsLocked).Sum(x=>x.Quantity)<MathF.Ceiling(input.PerItem))
                return $"Bring {MathF.Ceiling(input.PerItem)} {map.Db.Find(input.Item)?.Name}.";
        queue.Queue.Add(new CraftJob(recipe));
        QueueVersion.SetValue(queue,(long)QueueVersion.GetValue(queue)!+1);
        BindJob(production,w,m,queue,queue.Queue[0]);
        w.Machines.Touch();
        if(c.OperateSite!=m.Site && m.Operators==0 && !StartOperator(w,id,m,seat)) {
            queue.Queue.RemoveAt(queue.Queue.Count-1);
            return "Cannot operate.";
        }
        return $"Queued {map.Db.Find(option.Item)?.Name}. {queue.Queue.Count} pending.";
    }
}
