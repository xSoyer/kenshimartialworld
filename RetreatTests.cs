using System;

namespace FourGates;

static class RetreatTests {
    internal static void Run(Action<bool,string> check) {
        foreach(bool npc in new[]{false,true}) {
            var d=new Disciple{Rank=5,Nature=127,Npc=npc,Stage=3};
            var whole=new Disciple{Rank=5,Nature=127,Npc=npc,Stage=3};
            d.Settle(0.5,0.5,false,false,null,false,false);
            check(!d.RetreatSummary.Contains("+0%") && !d.RetreatSummary.Contains("Open sky"),"no neutral meditation indicator "+npc);
            d=new Disciple{Rank=5,Nature=127,Npc=npc,Stage=3};
            for(int i=1;i<=400;i++) d.Settle(i*.01,.01,false,false,"hall",true,false);
            whole.Settle(4,4,false,false,"hall",true,false);
            check(d.Constitution=="Stone Marrow" && d.RetreatSummary.Contains("Closed retreat") &&
                d.RetreatSummary.Contains("+85%") && d.Purity==whole.Purity && d.Purity==5+2*d.Trait(1) &&
                Math.Abs(d.VisibleQi-whole.VisibleQi)<1e-6,"continuous indoor retreat with cushion "+npc);
            check(!d.CanRefinePurity,"four hours ends purity-only practice");
            d.Settle(5,.5,false,false,"hall",true,false);
            check(d.CanRefinePurity,"a fresh sitting can build purity");
            check(!d.RetreatSummary.Contains("Closed retreat"),"gap breaks retreat");
            d.Settle(6.5,1.5,false,false,"next",false,false);
            check(!d.RetreatSummary.Contains("Closed retreat"),"changing rooms ends seclusion");
            d.Settle(7,.5,false,true,"next",false,false);
            check(d.RetreatSummary.Contains("Meditate indoors"),"impaired retreat stops");
            d.Nature=113;
            d.Settle(7.5,.5,false,false,null,false,true);
            check(d.Constitution=="Reed Pulse" && d.RetreatSummary.Contains("+45%"),"open sky at night");
            check(!d.Realize(6),"no instant enlightenment");
            d.Experience=d.Required;
            int risk=d.Risk;
            check(!d.Realize(5) && d.Realize(6) && !d.Realize(6) && d.Risk<=risk-5,"one revelation per realm");
            d.Rank++;
            check(!d.Enlightened,"new revelation available");
            d=new Disciple{Rank=3,Nature=113,Npc=npc,Policy=2,Opened=1,Breath=1,Qi=12,Purity=10};
            check(d.SpendFinish(4,10) && d.Injury==2 && d.Purity==7 && d.Qi==0,"forced opposition causes deviation");
            d.Meditate(false,false); d.Meditate(false,false);
            d.Qi=12;
            check(d.SpendFinish(0,10) && d.Injury==0,"matching breath spares injury");
        }
    }
}
