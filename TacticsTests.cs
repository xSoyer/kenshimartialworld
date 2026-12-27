using System;
using System.IO;
using System.Linq;
namespace FourGates;
static class TacticsTests {
    internal static void Run(Action<bool,string> check) {
        var book=Disciplines.All.First(a=>a.Key=="chainlock").Art;
        var d=new Disciple{Rank=3,Learned=3,Qi=100,Policy=2};
        d.ToggleArt(1);d.LearnPage(book,4);d.ToggleArt(Design.Slot,book);
        d.HeldSkill=book.Build().Stat;
        d.PracticeEquipped(9000);
        check(d.ArtPlans().Length==2 && d.ArtPlans().All(a=>a.Mode==0),"default tactics");
        d.ConfigureArt(Design.Slot,book,4);
        d.ConfigureArt(1,null,5);
        foreach(var a in d.Loadout()) {
            check(d.AllowsSpecial(a)==(a.Design!=null) && !d.CanTrigger(a,0) && !d.CanSecond(a,0),"distinct rules for same form");
        }
        using var file=new MemoryStream();
        using(var writer=new BinaryWriter(file,System.Text.Encoding.UTF8,true))d.WriteTactics(writer);
        file.Position=0;
        var prior=d.ArtPlans();
        d.ClearTactic(1,null); d.ClearTactic(Design.Slot,book);
        d.ReadTactics(new BinaryReader(file));
        check(prior.SequenceEqual(d.ArtPlans()),"tactic roundtrip");
        var named=d.Loadout().Single(x=>x.Design!=null);
        foreach(int mode in new[]{6,7}) {
            d.ConfigureArt(Design.Slot,book,mode);
            check(d.AllowsSpecial(named,true)==(mode==6) && d.AllowsSpecial(named,false)==(mode==7) &&
                !d.CanTrigger(named,0) && !d.CanSecond(named,0),"named technique direction "+mode);
        }
        d.ToggleArt(1); d.ToggleArt(1);
        check(d.ArtPlans().Single(a=>a.Book==null).Mode==5,"reorder maintains choices");
        d.ConfigureArt(1,null,4);d.ConfigureArt(1,null,-1);
        check(d.ArtPlans().Single(a=>a.Book==null).Mode==5,"invalid specialty rejected");
        d.ConfigureArt(1,null,2);d.TechniqueMode=2;
        check(d.Loadout().Any(a=>a.Design==null && d.CanTrigger(a,0) && !d.CanSecond(a,0)),"primary override");
        d.ConfigureArt(1,null,3);d.TechniqueMode=1;
        check(d.Loadout().Any(a=>a.Design==null && !d.CanTrigger(a,0) && d.CanSecond(a,0)),"second override");
        check(Tactics.Affinity(1,0)==-2 && Tactics.Affinity(1,4)==2 && Tactics.Affinity(2,1)==-2 &&
            Tactics.Affinity(3,4)==-2 && Tactics.Affinity(0,3)==0,"method alignment");
        check(Art.All.Length+Order.All.Length+Disciplines.All.Length+Afterfall.Tales.Count(t=>t.Lost!=null)==52,"retain all 52 arts");
    }
}
