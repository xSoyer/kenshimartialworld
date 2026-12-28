using System;
using System.Linq;
using System.IO;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Production;
using Meitou.Modding;

namespace FourGates;

sealed partial class Disciple {
    // Rehydrated platoon members can receive a fresh CharacterStats object.
    internal float HerbalLevel,BrewLevel;
    internal void RestoreTrades(CharacterStats stats) {
        if(HerbalLevel>Pharmacy.Herbs.Level(stats)) Pharmacy.Herbs.Set(stats,HerbalLevel);
        if(BrewLevel>Pharmacy.Brew.Level(stats)) Pharmacy.Brew.Set(stats,BrewLevel);
    }
    internal double ClearAt;
    internal bool Fortified,Formula;
    internal void ReadTrade(BinaryReader b) {
        HerbalLevel=b.ReadSingle(); BrewLevel=b.ReadSingle();
        if(!(HerbalLevel>=0 && HerbalLevel<=100 && BrewLevel>=0 && BrewLevel<=100)) throw new InvalidDataException("Invalid trade skills");
        ClearAt=b.ReadDouble(); Fortified=b.ReadBoolean(); Formula=b.ReadBoolean();
        if(!double.IsFinite(ClearAt) || ClearAt<0) throw new InvalidDataException("Invalid medicine timer");
    }
}

static class Pharmacy {
    internal static readonly ModSkill Herbs=new("fourgates.herbalism","Herbalism",SkillColumn.Thievery){
        Start=0, Group="Medicine", Description="Find and cultivate medicinal plants.",
        Training=["Gather wild herbs, harvest medicinal plots or tend an Herb Nursery."],
        Affects=["Harvest speed and yield","25 Silvermint, 75 Snow lotus, 100 Golden ginseng"]};
    internal static readonly ModSkill Brew=new("fourgates.alchemy","Alchemy",SkillColumn.Thievery){
        Start=0, Group="Medicine", Description="Brew tonics, grind salves and refine pills from gathered herbs.",
        Training=["Make tonics and salves. Difficult recipes teach more."],
        Affects=["Speed, success and extra doses","20 Still water, 40 poison, 60 Clarity, 80 Silk channel, 95 Golden Marrow"]};
    internal static void Register(ModContext c) { c.AddSkill(Herbs); c.AddSkill(Brew); }
    internal static int Need(int i)=>i switch {4=>60,5 or 6=>40,7=>25,8=>75,9=>100,10=>20,11=>80,12=>95,13=>60,14=>30,15=>65,16=>70,_=>0};
    internal static ModSkill Trade(int i)=>i is 1 or 7 or 8 or 9?Herbs:Brew;
    internal static string? Block(int i,float level,Disciple? d) =>
        level<Need(i)?$"Requires {Trade(i).Label} {Need(i)}.":
        i==12 && d?.Formula!=true?"Find the rejected batch notes or report a tonic mission with 15 total merit.":null;
    internal static void Train(CharacterStats stats,int i,Disciple? d) {
        var trade=Trade(i);
        float v=trade.Level(stats);
        if(v>=100) return;
        float xp=(trade==Herbs?1.15f:2.2f)*Math.Clamp(1-(v-Need(i)-20)/100,.25f,1);
        // Keep the native XP curve, with a reachable last few levels.
        trade.Gain(stats,Math.Min(20,xp*(1+v/12)));
        if(trade.Level(stats)>=99) trade.Set(stats,100);
        if(d!=null) {
            d.HerbalLevel=Math.Clamp(Herbs.Level(stats),0,100);
            d.BrewLevel=Math.Clamp(Brew.Level(stats),0,100);
        }
    }
    internal static ulong Roll(World w,CharacterId id,int i)=>Rng.Mix(w.Seed^(ulong)w.Tick^
        (w.Characters.Cold(id.Slot)!.LastingId.Value*7919UL)^(ulong)i*131UL);
    internal static bool Failed(int i,float level,ulong roll)=>Trade(i)==Brew && Need(i)>0 &&
        roll%100<Refining.SpoilChance(i,level);
    static int Product(string item)=>item.StartsWith("murim-remedy-",StringComparison.Ordinal)?Path.SupplyIndex(item):-1;

    [HarmonyPatch(typeof(ProductionSystem),"CraftStep")]
    static class Work {
        static bool Prefix(ProductionSystem __instance,World __0,Machine __1,ref float __2,ref float __3,ref bool __result) {
            if(__1.Craft is not {Queue.Count:>0} state) return true;
            int i=Product(state.Queue[0].Option.Item);
            if(i<1) return true;
            var id=__1.Smith;
            if(!__0.Characters.IsAlive(id)) return false;
            if(ProductionSystem.IsTownWork(__1.Site) && Path.Stations.ContainsKey(__1.Data.Id) &&
                __0.SystemOf<Path>()?.CanOperateHall(__0,id,__1)!=true) {
                __1.Status=0;
                if(__0.Tick%600==0) __0.Post("This workstation requires a disciple in good standing.");
                return false;
            }
            if(__0.Characters.Cold(id.Slot)?.Stats is not {} stats) return false;
            __2=Trade(i).Level(stats);
            if(Block(i,__2,__0.SystemOf<Path>()?.Trained(__0,id)) is {} reason) {
                __1.Status=0;
                if(__0.Characters.Cold(id.Slot)!.IsPlayer && __0.Tick%600==0) __0.Post(reason);
                return false;
            }
            if(Path.RetryDelivery(__instance,__0,__1,state,__2,ref __result))return false;
            __3=.75f+__2*.009f;
            return true;
        }
        static void Postfix(ProductionSystem __instance,World __0,Machine __1,bool __result) {
            if(!__result || __1.Craft is not {Queue.Count:>0} state) return;
            Path.BindNextHallBatch(__instance,__0,__1,state);
            int i=Product(state.Queue[0].Option.Item);
            if(i>0)__0.SystemOf<Path>()?.MachineProgress(__0,__1,i);
        }
    }
    [HarmonyPatch(typeof(ProductionSystem),"Finish")]
    static class Batch {
        static readonly System.Reflection.PropertyInfo Revision=AccessTools.Property(typeof(CraftState),"QueueRevision");
        static bool Prefix(World __0,Machine __1,CraftState __2,CraftJob __3,float __4,out int __state) {
            __state=-1;
            int i=Product(__3.Option.Item);
            if(i<1) return true;
            var id=__1.Smith;
            ulong roll=Roll(__0,id,i);
            if(!Failed(i,__4,roll)) {
                // Check delivery once, before Finish awards XP or mission credit.
                if((Path.HallMachine(__1) || __0.SystemOf<Path>()?.PersonalQueue(__1)==true) &&
                   !Path.FitsRemedy(__0,__1,__3,Refining.Extra(__4,roll))) return false;
                __state=__2.Done.Where(x=>x.Record==__3.Option.Item).Sum(x=>x.Quantity);
                return true;
            }
            // The native work step has already drawn all ingredients.
            __2.Queue.RemoveAt(0);
            if(__2.Repeat) __2.Queue.Add(new CraftJob(__3.Recipe));
            Revision.SetValue(__2,(long)Revision.GetValue(__2)!+1);
            __0.Machines.Touch();
            if(__0.Characters.Cold(id.Slot)!.IsPlayer && __0.SystemOf<Path>()?.PersonalQueue(__1)!=true) __0.Post("Batch spoiled. "+Path.ProductName(i));
            return false;
        }
        static void Postfix(ProductionSystem __instance,World __0,Machine __1,CraftState __2,CraftJob __3,float __4,int __state) {
            if(__state<0) return;
            var id=__1.Smith;
            int i=Product(__3.Option.Item);
            var made=__2.Done.Where(x=>x.Record==__3.Option.Item);
            if(made.Sum(x=>x.Quantity)<=__state || __0.Characters.Cold(id.Slot)?.Stats is not {} stats) return;
            Train(stats,i,__0.SystemOf<Path>()?.Trained(__0,id));
            Credit(__0.SystemOf<Path>()?.Trained(__0,id),i);
            if(Refining.Extra(__4,Roll(__0,id,i)) && made.FirstOrDefault(x=>x.Quantity<x.StackLimit) is {} stack)
                stack.Quantity++;
            if(Path.HallMachine(__1) && __0.Characters.Cold(id.Slot)?.Inventory!=null) {
                int count=made.Sum(x=>x.Quantity)-__state;
                for(int k=__2.Done.Count-1;k>=0 && count>0;k--) {
                    var item=__2.Done[k];
                    if(item.Record!=__3.Option.Item) continue;
                    int units=Math.Min(count,item.Quantity);
                    Scribe.Collect(__0,__1,__2,k,units);
                    count-=units;
                }
                if(__0.Characters.Cold(id.Slot)!.IsPlayer) __0.Post("Prepared "+Path.ProductName(i)+".");
            }
        }
    }
    internal static void Credit(Disciple? d,int i) {
        if(i==2 && d?.Field is {Kind:FieldDuty.Tonic,Count:<3} m) m.Count++;
    }
}
