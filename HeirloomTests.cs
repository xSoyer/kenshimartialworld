using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Combat;
using Meitou.Data.Gameplay.Economy;
using Meitou.Simulation.Trading;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Factions;
namespace FourGates;

static class HeirloomTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var factions=new[]{new FactionData{Id="player",Name="Player"},new FactionData{Id="school",Name="Court"}};
        var data=new PopulationData{Db=db,Sites=[],Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions)};
        var tables=new VendorTables();
        var market=new Market(data,35);
        var combat=CombatDatabase.From(db);
        var all=db.OfType(FcsRecordType.VendorList).ToArray();
        foreach(var note in Heirlooms.Archive)
            check(data.Items.Create(note.Id)!=null && db.Find(note.Pool+"-rebirth.mod")!.GetReferences("items").Any(r=>r.TargetStringId==note.Id),"archive roll "+note.Id);
        foreach(var t in OralHistory.All) {
            check(data.Items.Create(t.Record)!=null && db.Find(t.Record)!.GetString("description").Contains(t.Text) &&
                db.Find(t.Pool+"-rebirth.mod")!.GetReferences("items").Count(r=>r.TargetStringId==t.Record)==1 &&
                Heirlooms.Finds.Any(x=>x.Code==t.Relic),"native historical trace "+t.Title);
        }
        foreach(var pool in OralHistory.All.GroupBy(t=>t.Pool)) {
            var template=SquadTemplate.From(db.OfType(FcsRecordType.SquadTemplate).First(x=>x.GetReferences("vendors").Any(r=>r.TargetStringId==pool.Key+"-rebirth.mod")));
            var hits=pool.ToDictionary(t=>t.Record,t=>0);
            for(ulong roll=0;roll<512;roll++)
                foreach(var item in ShopFiller.Roll(new Shop{Terms=new Trader(-1,-1)},template,market,data,tables,35,roll,false).Units)
                    if(hits.ContainsKey(item.Record))hits[item.Record]++;
            foreach(var (record,n) in hits) {
                Console.WriteLine($"Archive {template.Id} / {record} {n}/512");
                check(n>0 && n<256,"physical archive roll "+record);
            }
        }
        foreach(var pool in Heirlooms.Remains.GroupBy(t=>t.Vendor)) {
            var list=VendorList.From(db,db.Find(pool.Key)!);
            var template=SquadTemplate.From(db.OfType(FcsRecordType.SquadTemplate).First(x=>x.GetReferences("vendors").Any(r=>r.TargetStringId==pool.Key)));
            var hits=pool.ToDictionary(t=>t.Id,t=>0);
            foreach(var find in pool) {
                var item=data.Items.Create(find.Id)!;
                var source=data.Items.Create(find.Source)!;
                check(item.Name==find.Name && !template.IsTrader && list.Entries.Count(e=>e.Id==find.Id && e.Weight==1)==1 &&
                    db.Find(find.Id)!.GetString("description").Contains(find.History),"independent native ruin find "+find.Code);
                if(item.Type==FcsRecordType.LimbReplacement) {
                    var limb=data.Items.Limb(find.Id)!;
                    var stock=data.Items.Limb(find.Source)!;
                    check(limb.Slot==stock.Slot && limb.HpHigh==stock.HpHigh && limb.HpLow==stock.HpLow &&
                        (find.Code switch {
                            "brake"=>limb.DexterityLow>1 && limb.StrengthHigh<1,
                            "yoke"=>limb.StrengthLow>1 && limb.DexterityHigh<1,
                            "bank"=>limb.AthleticsLow>1 && limb.SwimmingHigh>1,
                            "shutter"=>limb.StealthLow>1 && limb.AthleticsHigh<1.1f,
                            _=>false
                        }),"preserve natural limb slot and wear, martial specialization "+find.Code);
                } else check(item.Charges>0 && item.Charges==source.Charges && item.ItemFunction==source.ItemFunction &&
                    (item.IsFood || item.ItemFunction is 1 or 2 or 12),"native charges and use "+find.Code);
            }
            for(ulong roll=0;roll<512;roll++)
                foreach(var item in ShopFiller.Roll(new Shop{Terms=new Trader(-1,-1)},template,market,data,tables,35,roll,false).Units)
                    if(hits.ContainsKey(item.Record)) hits[item.Record]++;
            foreach(var (record,n) in hits) {
                Console.WriteLine($"Equipment {template.Id} / {record} {n}/512");
                check(n>0 && n<256,"physical equipment drop "+record);
            }
        }
        const int count=512;
        check(Enumerable.Range(0,Heirlooms.Finds.Length).Select(i=>Heirlooms.WitnessAt(i).Code).Distinct().Count()==Heirlooms.Finds.Length,
            "every historical pattern has a separate surviving account");
        for(int i=0;i<Heirlooms.Finds.Length;i++) {
            var relic=Heirlooms.Finds[i];
            var paper=Heirlooms.WitnessAt(i);
            var arm=combat.Weapon(relic.Arm)!;
            var source=combat.Weapon(relic.Source)!;
            var list=db.Find(relic.Vendor)!;
            var template=SquadTemplate.From(db.Find(relic.Template)!);
            check(arm!=null && arm.SkillCategory==source.SkillCategory && arm.AttackMod==source.AttackMod+relic.Bias &&
                arm.DefenceMod==source.DefenceMod-relic.Bias && db.Find(relic.Arm)!.GetString("description")==relic.Account,"heirloom balance "+relic.Code);
            check(all.Count(r=>r.GetReferences("weapons").Any(x=>x.TargetStringId==relic.Arm))==1 &&
                list.GetReferences("weapons").Any(x=>!x.TargetStringId.StartsWith("murim-")),"localized stock retains original arms "+relic.Code);
            check(db.Find(paper.Paper)!.GetString("description").Contains(paper.Witness) && paper!=relic &&
                all.Count(r=>r.GetReferences("items").Any(x=>x.TargetStringId==paper.Paper))==1,"independent witness "+relic.Code);
            int arms=0,papers=0,broken=0;
            for(int n=0;n<count;n++) {
                var fill=ShopFiller.Roll(new Shop{Terms=new Trader(-1,-1)},template,market,data,tables,35,(ulong)n,false);
                if(fill.Units.Any(item=>item.Record=="murim-broken-crest" && item.CompanyId!="")) broken++;
                if(fill.Units.Any(item=>item.Record==relic.Arm && !item.IsLocked && item.CompanyId!="" && item.MaterialId!="")) arms++;
                if(fill.Units.Any(item=>item.Record==paper.Paper && !item.IsLocked)) papers++;
            }
            if(relic.Code=="horn")check(broken>0 && broken<count/6,"snapped blade from native stock");
            Console.WriteLine($"Historical finds {relic.Template} / {relic.Name} {arms}/{count} / {paper.Title} {papers}/{count}");
            check(arms>0 && arms<count/6 && papers>0 && papers<count/3,"native draws of both historical items "+relic.Code);
        }
    }
}
