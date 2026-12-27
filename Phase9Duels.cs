using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;
namespace FourGates;
static class Phase9Duels {
    internal static void Run(GameDatabase db,string root,int count,int group) {
        if(count<2 || count%2!=0) throw new ArgumentOutOfRangeException(nameof(count));
        var data=CombatDatabase.From(db);
        var race=RaceData.From(db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
        var clips=AnimationLengths.Load(root);
        var maker=data.Manufacturers.First(m=>m.Models.Any(x=>x.Level==50));
        var steel=data.WeaponMaterial(maker.Models.First(x=>x.Level==50).ModelStringId)!;
        var constants=GameConstants.FromDatabase(db);
        var ground=new OpenGroundWalkability((_,_)=>150);

        Design Find(string key)=>Disciplines.All.Single(a=>a.Key==key).Art;
        Console.WriteLine("test,weapon,skill,attackA,attackB,rankA,rankB,artA,artB,masteryA,masteryB,winsA,winsB,draws,techniqueA,techniqueB");
        void Series(string test,int rankB=2,Design[]? left=null,Design[]? right=null,int level=4,int other=4,int skill=40,int? low=null,int? high=null,int rankA=1,int? weapon=null,int refineA=-1,int refineB=-1) {
            left??=[];right??=[];
            var focus=weapon??left.Concat(right).Select(d=>d.Focus).FirstOrDefault(f=>f==5 || f>=7 && f<=12,7);
            var category=focus switch {5=>5,8=>1,9=>8,10=>4,11=>3,12=>2,_=>0};
            var blade=category==5?null:category==0?data.Weapon("476-gamedata.base")!:
                data.Weapons.Where(x=>x.SkillCategory==category && x.Name.Length>0)
                    .OrderBy(x=>x.StringId,StringComparer.Ordinal).First();
            int wins=0,loss=0,draws=0,ta=0,tb=0;
            for(int n=0;n<count;n++){
                var combat=new CombatSystem(data.Techniques,data.Constants,constants,BodyOptions.Default,clips);
                var school=new Path();
                using var w=new World(new WorldSettings{Seed=(ulong)(1000+n/2),Threads=1,PublishSnapshots=false},ground,new ITickSystem[]{combat,school});
                CharacterId Make(bool first,float x) {
                    var stats=new CharacterStats();
                    foreach(var s in Realm.CombatStats) stats[s]=skill;
                    stats[S.MeleeAttack]=(first?low:high)??skill;
                    if(category==5)stats[S.MartialArts]=stats[S.MeleeAttack];
                    var eq=blade==null?null:WeaponInstance.Create(.5f,blade,maker,steel,data.Constants);
                    var cold=new CharacterCold{Stats=stats,Race=race,Medical=MedicalState.Create(race,skill),Fighter=new Fighter(eq,[])};
                    var id=w.Characters.Spawn(new CharacterHot{Position=new(x,150,1000),Health=100},cold,0);
                    var d=new Disciple{Rank=first?rankA:rankB};
                    int refinements=first?refineA:refineB;
                    if(refinements>=0) {
                        d.Opened=Disciple.OpenLimits[d.Rank];
                        for(int i=0;i<d.Opened;i++)
                            for(int level=1;level<=refinements;level++) {
                                d.Qi=d.Capacity;
                                d.Refine(i,level);
                                if(d.ChannelLevel(i)!=level+1) throw new Exception("unreachable refinement");
                            }
                    }
                    d.Qi=d.Capacity;
                    var books=first?left:right;
                    foreach(var book in books) {
                        d.LearnPage(book,4);
                        if(!d.ToggleArt(Design.Slot,book))throw new Exception(book.Name+" limit");
                        d.Drills=book.Goal(first?level:other);
                    }
                    school.Seed(w,id,d);
                    if(d.Loadout().Count()!=books.Length || d.Loadout().Any(x=>x.Level!=(first?level:other)))
                        throw new Exception("Incompatible starting loadout "+test+" "+blade?.Name);
                    return id;
                }
                bool first=n%2==0;
                var a=Make(first,1000); var b=Make(!first,1014);
                var ma=w.Characters.Cold(a.Slot)!.Medical!; var mb=w.Characters.Cold(b.Slot)!.Medical!;
                w.Commands.Enqueue(new AttackOrder([a],b){Tick=0});
                w.Commands.Enqueue(new AttackOrder([b],a){Tick=0});
                for(int tick=0;tick<12000&&!ma.Incapacitated&&!mb.Incapacitated;tick++) w.RunTick(false);
                if(ma.Incapacitated==mb.Incapacitated)draws++;
                else if(ma.Incapacitated!=first)wins++;else loss++;
                if(school.Trained(w,first?a:b)!.LastMove!="")ta++;
                if(school.Trained(w,first?b:a)!.LastMove!="")tb++;
            }
            string Label(Design[] arts)=>arts.Length==0?"None":string.Join(" + ",arts.Select(d=>d.Name));
            Console.WriteLine($"{test},{blade?.Name.Replace(',',' ')??"Fists"},{skill},{low??skill},{high??skill},{rankA},{rankB},{Label(left)},{Label(right)},{(left.Length==0?-1:level)},{(right.Length==0?-1:other)},{wins},{loss},{draws},{ta},{tb}");
        }
        if(group==8) {
            foreach(int focus in new[]{7,5}) {
                Series("open-both",weapon:focus,refineA:0,refineB:0);
                Series("refined-third-only",weapon:focus,refineA:1,refineB:0);
                Series("refined-both",weapon:focus,refineA:1,refineB:2);
                Series("refined-third-v-first",3,weapon:focus,refineA:1,refineB:3);
                Series("refined-skill-gap",weapon:focus,refineA:1,refineB:2,low:100,high:10);
            }
        }
        if(group==0) {
            foreach(int skill in new[]{20,40,60,80})Series("baseline",skill:skill);
            Series("skill-gap",low:100,high:10);
            Series("unarmed",weapon:5);
            Series("unarmed-skill-gap",weapon:5,low:100,high:10);
            Series("unarmed-gap",3,weapon:5);
        }
        if(group==1) Series("two-realms",3);
        if(group==2) foreach(var a in Disciplines.All) Series(a.Key,left:[a.Art]);
        if(group==3) {
            foreach(string k in new[]{"ridge","sleeve","chainlock","joint","scree","spring"}) {
                var art=Find(k);
                Series(k+"-entry",left:[art],level:0);
                Series(k+"-master",left:[art]);
                Series(k+"-equal",1,[art],[art],other:0);
                Series(k+"-gap",3,[art]);
            }
            Series("sword-pair",2,[Find("ridge")],[Find("ridge"),Find("sleeve")]);
            Series("fist-pair",2,[Find("joint")],[Find("joint"),Find("chainlock")]);
            Series("signature-pair",2,[Order.All[8].Signature],[Order.All[8].Signature,Find("ridge")]);
            Series("even-pairs",2,[Find("ridge"),Find("sleeve")],[Find("ridge"),Find("sleeve")],rankA:2);
            Series("old-custom",left:[new Design("Rising Crane",0,4,0)]);
        }
        if(group==5)foreach(var focus in new[]{5,7,8,9,10,11,12}) {
            Series("weapons",weapon:focus);Series("weapon-gap",3,weapon:focus);
        }
        if(group==4) foreach(var sect in Order.All) Series("signature-"+sect.Code,left:[sect.Signature]);
        if(group==6) foreach(var art in Afterfall.Tales.Select(t=>t.Lost).OfType<Design>().Distinct())
            Series("lost",left:[art]);
        if(group==7) {
            // Separate the effect of realm from the extra slot in the paired trials.
            foreach(var (label,primary,extra) in new[]{
                ("sword",Find("ridge"),Find("sleeve")),
                ("fist",Find("joint"),Find("chainlock")),
                ("signature",Order.All.Single(s=>s.Code=="mist").Signature,Find("ridge"))}) {
                Series(label+"-same-art",2,[primary],[primary]);
                Series(label+"-extra-only",2,[primary],[primary,extra],rankA:2);
            }
        }
    }
}
