using System;

namespace FourGates;

// The recipe determines the ingredients. Only Alchemy affects waste and bonus doses.
static class Refining {
    internal static ulong SpoilChance(int product,float level)=>
        (ulong)Math.Clamp(10-(level-Pharmacy.Need(product)),0,10);
    internal static bool Extra(float level,ulong roll)=>(roll/100)%100<(ulong)Math.Clamp(level*.25f,0,25);
    internal static string Hint(int product) {
        return Pharmacy.Trade(product)==Pharmacy.Herbs?"Herbalism improves yield.":
            "Alchemy reduces waste and can double yield.";
    }
}
