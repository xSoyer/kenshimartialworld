using System;
using System.Linq;
using System.IO;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Items;
namespace FourGates;
static class DisciplineTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var all=Disciplines.All;
        check(all.Select(a=>a.Grade).Distinct().Count()==7 && all.Select(a=>a.Art.Name).Distinct().Count()==all.Length,"all grades and unique new teachings");
        var fs=new[]{new FactionData{Id="player",Name="Player"}};
        var data=new PopulationData{Db=db,Sites=[],Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs)};
        using var pop=new PopulationSystem(data);
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{pop});
        w.TellReady(false);
        foreach(var a in all) {
            check(a.Art.Valid && a.Art.Build().Grade==Disciplines.Label(a.Grade),"grade "+a.Key);
            for(int p=1;p<=4;p++) {
                string id=Folios.Record(a.Art,p);
                var item=data.Items.Create(id);
                check(item!=null && Folios.Read(item)==(a.Art,p),"physical art "+id);
            }
            if(a.Pool!="")
                check(db.Find(a.Pool+"-rebirth.mod")!.GetReferences("items").Any(x=>x.TargetStringId==Folios.Record(a.Art,4)),"lost full page "+a.Key);
        }
        foreach(var s in Order.All) {
            var inner=all.Single(a=>a.Sect==s.Code && a.Standing==2).Art;
            var core=all.Single(a=>a.Sect==s.Code && a.Standing==3).Art;
            var elder=new Disciple{Npc=true,Standing=3,NpcOffice=5,SectId=s.Id,Rank=4,Lineage=s.Signature};
            var tight=new Inventory(6,2);
            check(!Path.IssuePages(w,tight,elder) && elder.Outstanding && Folios.Has(tight,s.Signature,4) &&
                Folios.Has(tight,inner,4) && Folios.Has(tight,core,4),"current courses before redundant editions");
            check(!Path.IssuePages(w,tight,elder) && tight.Items.Count==3,"full pack never duplicates a manual");
            var spare=new Inventory();
            check(Path.IssuePages(w,spare,elder) && spare.Items.Count==3 && !elder.Outstanding,"issue only outstanding back copies");
            foreach(bool npc in new[]{false,true}) {
                var d=new Disciple{Npc=npc,Standing=1,SectId=s.Id,Rank=3,Lineage=s.Signature};
                var bag=new Inventory();
                check(Path.IssuePages(w,bag,d) && !d.Outstanding && !Folios.Has(bag,inner,2),"outer receives signature only");
                d.Standing=2;
                check(!Path.IssuePages(w,null,d) && d.Outstanding,"deferred kit");
                bool Collect() {
                    if(!Path.IssuePages(w,bag,d)) return false;
                    if(!npc) {
                        check(d.Outstanding && !Folios.Has(bag,inner,d.Entitled),"player chooses secondary courses");
                        if(!Path.IssuePages(w,bag,d,inner)) return false;
                        if(d.Standing>=3 && !Path.IssuePages(w,bag,d,core)) return false;
                    }
                    return !d.Outstanding;
                }
                check(Collect() && Folios.Has(bag,inner,2) && d.Due(core)==0,"inner copy "+s.Code);
                d.Standing=3;
                check(Collect() && Folios.Has(bag,inner,3) && Folios.Has(bag,core,3),"core copies");
                d.Personal=true;
                check(Collect() && Folios.Has(bag,inner,4) && Folios.Has(bag,core,4) && d.Knowledge==0,"complete personal copies");
                d.LearnPage(s.Signature,4);
                check(d.NextManuscript(bag)==(inner,4),"next school manuscript");
                d.LearnPage(inner,4);
                check(d.NextManuscript(bag)==(core,4),"core school manuscript");
                using var ms=new MemoryStream();
                d.WriteLibrary(new BinaryWriter(ms)); ms.Position=0;
                var copy=new Disciple{Standing=3,Personal=true,SectId=s.Id};
                copy.ReadLibrary(new BinaryReader(ms));
                check(!copy.Outstanding && copy.Progress(inner).pages==4,"no duplicate claims after reload");
            }
        }
    }
}
