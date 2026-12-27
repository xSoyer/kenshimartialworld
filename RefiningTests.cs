using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Construction;

namespace FourGates;

static class RefiningTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        foreach(var (product,skill,a,b) in new[]{(14,30,7,1),(15,65,8,3),(16,70,8,6)}) {
            check(Pharmacy.Block(product,skill-1,null)!=null && Pharmacy.Block(product,skill,null)==null,"alchemy requirement "+product);
            string hall=product==16?"murim-hall-furnace":"murim-hall-alchemy";
            check(Path.Stations[hall].Contains(product),"hall menu "+product);
            foreach(string key in new[]{hall,product==16?"murim-furnace":"murim-alchemy"}) {
                var bench=MachineData.From(db,db.Find(key)!)!;
                var option=bench.Craft!.Options.Single(x=>x.Item==Path.MedicineId(product));
                var recipe=bench.Craft.Recipe(db,GameConstants.Default,option,bench.Inputs);
                check(recipe.Inputs.Count==2 && recipe.Inputs.All(x=>x.PerItem==1) &&
                    recipe.Inputs.Any(x=>x.Item==Path.MedicineId(a)) &&
                    recipe.Inputs.Any(x=>x.Item==Path.MedicineId(b)),key+" physical inputs "+product);
            }
        }
        check(Refining.SpoilChance(14,30)==10 && Refining.SpoilChance(15,65)==10,"same initial waste at recipe threshold");
        check(!Pharmacy.Failed(15,75,0) && Pharmacy.Failed(15,65,0),"experienced refiners avoid waste");
        check(Refining.Extra(100,2400) && !Refining.Extra(100,2500) && !Refining.Extra(65,2400),"alchemy alone affects double yield");
    }
}
