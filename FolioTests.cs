using System;
using System.IO;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Economy;
using Meitou.Simulation.Trading;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Population;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Combat;
namespace FourGates;
static class FolioTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var s=Order.All.Single(x=>x.Code=="chain");
        var faction=new[]{new FactionData{Id="player",Name="Player"},new FactionData{Id=s.Id,Name=s.Name}};
        var data=new PopulationData{Db=db,Sites=[],Factions=faction,PlayerFaction=0,Relations=FactionRelations.Build(faction)};
        // Roll native merchandise and treasure from the merged database, including
        // original list shares, item factory, weapon makers and per-fill table resets.
        int[] basePrices={5,10,15,25,40,75,150};
        for(int grade=0;grade<7;grade++)
            for(int page=1;page<=4;page++)
                check(Manuals.FullPrice(grade,page)==basePrices[grade]*(1<<(page-1)),"cumulative price schedule");
        int[] full={80,80,200,200,120,120};
        for(int slot=0;slot<6;slot++) {
            int sum=0;
            for(int page=1;page<=4;page++) {
                int cost=Manuals.Price(slot,page,page-1);
                sum+=cost;
                check(Manuals.Affordable(slot,4,page-1,cost)==page && Manuals.Affordable(slot,4,page-1,cost-1)==0,"NPC upgrade budget");
            }
            check(sum==full[slot] && Manuals.Price(slot,4,0)==sum,"buying in stages matches direct purchase");
        }
        var tables=new VendorTables();
        var market=new Market(data,35);
        var pools=db.OfType(FcsRecordType.VendorList).Where(r=>r.GetReferences("items")
            .Any(t=>t.TargetStringId.StartsWith(Folios.Prefix))).ToArray();
        int archiveCount=db.Find("murim-hermit-ink")==null?0:7;
        check(pools.Length==6 && pools.SelectMany(r=>VendorList.From(db,r).Entries)
            .Where(e=>e.Id.StartsWith(Folios.Prefix) && e.Weight>0).Select(e=>e.Id).Distinct().Count()==35+archiveCount+Disciplines.All.Count(a=>a.Pool!=""),
            "signatures, archive texts and independent disciplines in six targeted loot tables");
        var merchants=db.OfType(FcsRecordType.SquadTemplate).Where(t=>t.GetBool("is trader") &&
            t.GetReferences("vendors").Any(link=>pools.Any(r=>r.StringId==link.TargetStringId)));
        check(merchants.Select(t=>t.StringId).ToHashSet().SetEquals(new[]{"56146-rebirth.mod","56154-rebirth.mod"}),
            "only the Bookshop and Scraphouse sell independent manuals");
        foreach(var (key,minPage,maxPage) in new[]{("56146",1,1),("56154",2,2),("49357",2,2),
                ("49932",2,4),("48471",3,4),("62772",3,4)}) {
            var template=SquadTemplate.From(db.Find(key+"-rebirth.mod")!);
            var shop=new Shop{Terms=new Trader(-1,-1)};
            int hits=0;
            for(ulong roll=0;roll<256;roll++) {
                var fill=ShopFiller.Roll(shop,template,market,data,tables,35,roll,false);
                var finds=fill.Units.Where(i=>i.Record.StartsWith(Folios.Prefix)).ToArray();
                if(finds.Length==0) continue;
                hits++;
                if(template.IsTrader) check(finds.All(i=>Folios.Read(i) is ({} art,_) && Disciplines.Grade(art)<5),"rare arts excluded from shop sales");
                check(finds.All(i=>Folios.Read(i) is ({Valid:true},var page) && page>=minPage && page<=maxPage),
                    "readable, tier-appropriate physical pages at "+key);
            }
            Console.WriteLine($"Manual draws {template.Id}: {hits}/256 fills");
            check(hits>0 && hits<(template.IsTrader?48:220),"manual rarity "+key);
        }
        using var pop=new PopulationSystem(data);
        var path=new Path();
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{path,pop});
        foreach(var order in Order.All) for(int i=1;i<=4;i++) {
            var item=data.Items.Create(Folios.Record(order.Signature,i))!;
            check(item!=null && !item.IsLocked && Folios.Read(item)==(order.Signature,i),"native page "+order.Code+i);
        }
        var bag=new Inventory();
        var stats=new CharacterStats();
        stats[StatsEnumerated.MartialArts]=40;
        var hero=new CharacterCold{IsPlayer=true,Stats=stats,Inventory=bag,Fighter=new Fighter(null,[])};
        var id=w.Characters.Spawn(default,hero,0);
        var foe=new CharacterCold{Faction=1,Name="Lin",RecordId="59030-Dialogue.mod",FactionImportance=100,Stats=new CharacterStats(),Inventory=new Inventory(),Fighter=new Fighter(null,[])};
        foe.Stats[StatsEnumerated.MartialArts]=foe.Stats[StatsEnumerated.Toughness]=50;
        var npc=w.Characters.Spawn(default,foe,0);
        w.TellReady(false); w.RunTicks(2);
        var d=new Disciple{Rank=1}; path.Seed(w,id,d);
        var a=s.Signature;
        string Do(Move move,Design? design,int page=1) {
            path.Inputs(w,new[]{new Intent(id,move,0){Tick=w.Tick,Design=design,Page=page}});
            return ((JournalView)path.Publish(w)!).Feedback;
        }
        void Advance(double h=1.1) { w.GameHours+=h; path.SlowWorld(w); }
        Advance(.5); Advance(.5);
        check(path.Trained(w,npc) is {Pages:4,Equipped:Design.Slot} && Folios.Has(foe.Inventory,a,4),"NPC studies own issued manuscript");
        var loot=CarrySystem.TakeAll(bag,foe.Inventory!,StolenMark.Of(foe,npc));
        check(loot.Taken>=4 && bag.All().Any(i=>Folios.Read(i)==(a,4) && i.StolenFrom==1),"native loot with theft mark");
        Advance();
        check(!Folios.Has(foe.Inventory,a,4) && path.Trained(w,npc)!.Progress(a).pages==4,"no replacement farm or amnesia");
        var one=bag.All().Single(i=>Folios.Read(i)==(a,1));
        Do(Move.StudyPage,a); Advance(.4); bag.Remove(one); Advance();
        check(d.Knowledge==0,"missing physical manual interrupts");
        bag.Add(one);
        check(path.UseCarried(new ItemUse(w,id,one,bag)),"native right-click study");
        Advance();
        check(d.Progress(a)==(1,0) && d.Knowledge==1,"first lesson");
        Do(Move.EquipSignature,a);
        d.PracticeEquipped(9999);
        check(d.Drills==30 && !d.CanTrigger(100),"outer cap");
        Do(Move.StudyPage,a,4); Advance();
        check(d.Knowledge==1 && d.Pages==4 && d.Drills==30 && d.Standing==0,"stolen fourth page upgrades a full slot without title");
        d.PracticeEquipped(9999); Art.Apply(w,id,d);
        check(d.Drills==750 && stats[StatsEnumerated.MartialArts]>48,"signature trained");
        var custom=new Design("Eight Rivers",1,3,3);
        var original=data.Items.Create(Folios.Record(custom,4))!;
        Folios.Mark(original,custom); bag.Add(original);
        check(Do(Move.StudyPage,custom,4).Contains("full"),"second art denied");
        var blank=data.Items.Create(Art.Book)!; bag.Add(blank);
        check(path.UseCarried(new ItemUse(w,id,original,bag)) && bag.All().Contains(blank),"first click never spends book");
        path.UseCarried(new ItemUse(w,id,original,bag));
        check(!WorkOrder.Active(w,id,WorkOrder.Copy) && bag.All().Contains(blank),"no copy away from desk");
        w.Buildings.Add(new Meitou.Simulation.Construction.BuildSite{Id="desk",Record="murim-study-desk",Owner=0,Materials=[],Complete=true});
        path.UseCarried(new ItemUse(w,id,original,bag));
        path.UseCarried(new ItemUse(w,id,original,bag));
        Advance(.5);
        check(WorkOrder.Active(w,id,WorkOrder.Copy) && bag.All().Contains(blank) && hero.ModTaskBar is {Progress:>.49f and <.51f},"copy in progress");
        path.Inputs(w,[new StopCommand([id]){Tick=w.Tick}]); Advance();
        check(bag.All().Contains(blank) && hero.ModTaskBar==null,"copy cancelled");
        path.UseCarried(new ItemUse(w,id,original,bag));
        path.UseCarried(new ItemUse(w,id,original,bag));
        Advance();
        check(bag.All().Where(x=>Folios.Read(x)==(custom,4)).Sum(x=>x.Quantity)==2 && !bag.All().Contains(blank),"inventory copy keeps custom design");
        Do(Move.ForgetSignature,a);
        check(d.Knowledge==0 && d.Equipped==-1 && stats[StatsEnumerated.MartialArts]==48,"forget clears modifiers");
        Do(Move.StudyPage,custom,4); Advance(); Do(Move.EquipSignature,custom);
        check(d.Progress(custom).pages==4 && d.Knowledge==1,"fourth page alone teaches whole art");
        d.PracticeEquipped(81);
        d.Rank=2; d.Standing=1; d.SectId=s.Id; d.BeginLineage(a);
        Do(Move.StudyPage,a,4); Advance(); Do(Move.EquipSignature,a);
        check(d.Knowledge==2 && d.Progress(custom)==(4,81) && d.Drills==750,"switch preserves mastery");
        Do(Move.Leave,null);
        check(d.Standing==0 && d.Knowledge==2 && d.Drills==750,"leave retains both arts");
        CarrySystem.TakeAll(new Inventory(),bag);
        using var save=new MemoryStream();
        path.Write(save); save.Position=0; path.Read(save); path.Ready(w,true);
        d=path.Trained(w,id)!;
        check(d.Worn==2 && d.HasArt(Design.Slot,custom) && d.HasArt(Design.Slot,a),"both signatures stay equipped across save");
        Do(Move.EquipSignature,custom);
        check(d.Worn==1 && d.HasArt(Design.Slot,a),"toggle only the secondary art off");
        Do(Move.EquipSignature,custom);
        check(d.Knowledge==2 && d.Drills==81 && d.Progress(a)==(4,750) && d.Equipped==Design.Slot,"reselect archived art after reload without manuals");
        bag.Add(data.Items.Create(Art.Book)!);
        Do(Move.CopyPage,a,3); Advance();
        check(Folios.Has(bag,a,3),"write earlier page from memory");
        Do(Move.ForgetSignature,custom);
        using var forgotten=new MemoryStream();
        path.Write(forgotten); forgotten.Position=0; path.Read(forgotten); path.Ready(w,true);
        d=path.Trained(w,id)!;
        check(d.Knowledge==1 && d.Forgotten[custom]==81 && d.Progress(a)==(4,750),"forget history and archive persist");
        foreach(int format in new[]{15,14,13,12,11,10}) {
        // Version 10 stored only one signature. Preserve it even on an over-limit save.
        using var old=new MemoryStream();
        using(var b=new BinaryWriter(old,System.Text.Encoding.UTF8,true)) {
            b.Write(format); b.Write(RobeColours.Default.Cloth); b.Write(RobeColours.Default.Trim); b.Write(1);
            b.Write(hero.LastingId.Value); b.Write(1); b.Write(0); b.Write(0);
            b.Write(0); b.Write(1); b.Write(Design.Slot);
            var previous=new Disciple{Rank=1,Standing=2,SectId=s.Id,Sect=s.Name};
            if(format>=12) { previous.Medals=2; previous.Fame=17; }
            previous.SaveSchool(b); previous.SaveMartial(b);
            b.Write(0); b.Write(0); b.Write(0d); b.Write(""); previous.WriteChapter(b); previous.WriteNpc(b);
            b.Write(false); b.Write(true); a.Write(b); b.Write(64); b.Write(false); b.Write(2); b.Write(false);
            if(format>=11) { previous.Lineage=a; previous.WriteLibrary(b); }
            if(format>=12) { previous.WriteMedicine(b); previous.WriteJianghu(b); previous.WriteExam(b); }
            if(format>=13) { b.Write(3); b.Write(1); }
            if(format>=14) previous.WriteLegends(b);
            if(format==15) {
                previous.Closed=true; previous.DantianDamage=1;
                previous.WriteLiving(b); previous.WriteDepth(b); previous.WriteHeritage(b);
            }
            b.Write(0);
            if(format>=12) b.Write(0);
            if(format==15) path.WriteCircuit(b);
        }
        old.Position=0; path.Read(old); path.Ready(w,true);
        d=path.Trained(w,id)!;
        if(format==15) check(d.Closed && d.DantianDamage==1 && d.Fame==17 && d.AssignmentKind==0 && old.Position==old.Length,"v15 preserves wounds and service with no new contract");
        if(format==14) check(d.DantianDamage==0 && d.Severed==0 && d.Fame==17 && d.Silver==3,"v14 intact with previous honours");
        if(format==13) check(d.Silver==3 && d.Bronze==1 && d.Fame==17 && d.Honours==0,"pre-title history kept without invented deeds");
        if(format==12) check(d.Medals==2 && d.Fame==17 && d.Silver==0 && d.Bronze==0,"old champions keep medals without a retroactive prize");
        check(d.Knowledge==2 && !d.Room && d.Lineage==a && d.Progress(a)==(2,64),$"version {format} preserves over-limit knowledge");
        Do(Move.StudyPage,a,3); Advance();
        check(d.Progress(a)==(3,64) && d.Knowledge==2,"legacy upgrade stays in the original slot");
        }
    }
}

