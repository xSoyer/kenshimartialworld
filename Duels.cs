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
sealed partial class Path
{
    internal void Seed(World w, CharacterId id, Disciple d)
    {
        book=null;
        students[w.LastingIds.GetOrGive(id).Value]=d;
        Realm.Apply(w,id,d);
        if(d.Equipped>=0) Art.Apply(w,id,d);
    }
}
static class Duels
{
    internal static void ValidateProfiles(GameDatabase db,Action<bool,string> check)
    {
        var data=CombatDatabase.From(db);
        var maker=data.Manufacturers.First(m=>m.Models.Any(x=>x.Level==50));
        var steel=data.WeaponMaterial(maker.Models.First(x=>x.Level==50).ModelStringId)!;
        var school=new Path();
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{school});
        var stats=new CharacterStats();
        foreach(var stat in Realm.CombatStats) stats[stat]=40;
        var cold=new CharacterCold{Stats=stats,IsPlayer=true};
        var id=w.Characters.Spawn(default,cold,0);
        Fighter Armed(S stat)=>new Fighter(data.Weapons.Where(x=>!x.IsUnarmed).Select(x=>WeaponInstance.Create(.5f,x,maker,steel,data.Constants)).First(x=>x.Skill==stat),[]);
        foreach(int focus in new[]{5,7,8,9,10,11,12}) {
            var spec=new Design("Test",focus,4,0);
            var d=new Disciple{Signature=spec,Drills=750,Equipped=Design.Slot,Rank=1};
            var art=d.ActiveArt;
            var matching=focus==5?new Fighter(null,[]):Armed(art.Stat);
            cold.Fighter=matching;
            school.Seed(w,id,d);
            float target=48+.4f*spec.Cap;
            check(d.Form>=0 && Math.Abs(stats[art.Stat]-target)<.001,"matching "+art.Label);
            cold.Fighter=focus==5?Armed(S.Katanas):new Fighter(null,[]);
            school.SlowWorld(w);
            check(d.WrongWeapon && d.Form<0 && stats[art.Stat]==48 && stats[S.Toughness]==48 &&
                stats[S.MeleeAttack]==48 && stats[S.MeleeDefence]==48 && stats[S.Dodge]==48,"suspend "+art.Label);
            cold.Fighter=matching;
            school.SlowWorld(w);
            check(!d.WrongWeapon && d.Drills==750 && Math.Abs(stats[art.Stat]-target)<.001,"restore "+art.Label);
        }
    }

    public static void Run(GameDatabase db,string root,int count,int group=-1)
    {
        if(group is >=900 and <=908) { Phase9Duels.Run(db,root,count,group-900); return; }
        if(count<2 || count%2!=0) throw new ArgumentOutOfRangeException(nameof(count),"Use complete mirrored pairs.");
        var data=CombatDatabase.From(db);
        var race=RaceData.From(db.OfType(Meitou.Data.Fcs.FcsRecordType.Race).First(r=>r.Name=="Greenlander"),db);
        var clips=AnimationLengths.Load(root);
        var maker=data.Manufacturers.First(m=>m.Models.Any(x=>x.Level==50));
        var steel=data.WeaponMaterial(maker.Models.First(x=>x.Level==50).ModelStringId)!;
        var constants=GameConstants.FromDatabase(db);
        var ground=new OpenGroundWalkability((_,_)=>150);
        // Groups 7-11 run one original matchup each for the player school art.
        // One tournament shard per skill and first focus. Negative focus denotes the control.
        int[] pool={0,1,4,13,14,2,3,7,6,-1};
        // Two-realm gap. Paired seeds and gear match the original trials.
        bool bare=group is >=400 and <=411;
        if(bare) group-=100;
        bool gap=group is >=300 and <=312;
        bool mismatch=group==312;
        int scenario=gap?(group-300)/4:0;
        if(gap) group=mismatch?110:100+10*((group-300)%4);
        bool passive=group is >=200 and <204;
        if(passive) group=100+10*(group-200);
        bool league=group is >=100 and <140;
        int focus=league?pool[(group-100)%pool.Length]:0;
        int bracket=league?new[]{20,40,60,80}[(group-100)/pool.Length]:0;
        string Focus(int i)=>i<0?"None":Design.Labels[i];
        bool custom=group is >=7 and <=11;
        var design=new Design("Rising Crane",0,4,0);
        bool fists=bare || group==6;
        int art=(league||custom)?Design.Slot:fists?1:group;
        int[] uses={0,12,55,140,300};
        var cases=new[]{(-1,-1),(0,-1),(1,-1),(2,-1),(3,-1),(4,-1),(0,0),(4,0),(4,4)};
        if(custom) cases=new[]{(-1,-1),(0,-1),(1,-1),(2,-1),(3,-1),(4,-1),(4,-2)};
        if(league) {
            int first=Array.IndexOf(pool,focus);
            cases=pool.Skip(first+1).Where(i=>i>=0).Select(i=>(i,1))
                .Concat(pool.Where(i=>focus>=0 || i<0).Select(i=>(i,2))).ToArray();
            if(passive) cases=new[]{(0,1),(0,2),(1,1),(1,2),(2,1),(2,2),(3,2),(4,2),(5,2)};
            if(gap) {
                focus=scenario is 1 or 2?0:-1;
                cases=new[]{(scenario==2?0:-1,3)};
                if(bare) {
                    focus=scenario==0?-1:5;
                    cases=new[]{(scenario==2?5:-1,2)};
                }
            }
            Console.WriteLine("skill,firstRealm,firstArt,secondRealm,secondArt,firstWins,secondWins,unresolved,firstTriggered,secondTriggered");
        }
        else if(group>=0) Console.WriteLine("weapon,art,skills,thirdAttack,secondAttack,thirdMastery,secondMastery,thirdWins,secondWins,unresolved,thirdTriggered,secondTriggered,thirdAdvancedMastery,thirdGainedWinsVsEntry,thirdLostWinsVsEntry");
        string Label(int level)=>level<0?"None":custom?new Disciple{Signature=design,Drills=design.Goal(level)}.Mastery(art):new Disciple{Uses={[art]=uses[level]}}.Mastery(art);
        int matchup=7;
        foreach(var (skill,low,high,rank) in new[]{(40,40,40,1),(40,100,10,1),(20,20,20,1),(60,60,60,1),(80,80,80,1)}) {
          if(custom && matchup++!=group) continue;
          if(league && (skill!=bracket || (low!=high)!=mismatch)) continue;
          var entry=new bool[count];
          foreach(var (third,second) in cases) {
            if(group<0 && third>=0) continue;
            int rival=third;
            if(passive) (focus,rival)=new[]{(1,4),(0,13),(0,1),(4,1),(13,0),(1,0)}[third];
            int wins=0,losses=0,draws=0,lt=0,ht=0,advanced=0,gain=0,lost=0;
            for(int n=0;n<count;n++) {
                var combat=new CombatSystem(data.Techniques,data.Constants,constants,BodyOptions.Default,clips);
                var school=new Path();
                using var w=new World(new WorldSettings{Seed=(ulong)(1000+n/2),Threads=1,PublishSnapshots=false},ground,new ITickSystem[]{combat,school});
                CharacterId Make(bool higher,float x) {
                    var stats=new CharacterStats();
                    foreach(var s in Realm.CombatStats) stats[s]=skill;
                    stats[S.MeleeAttack]=higher?high:low;
                    // Match the modern unarmed trials. Fists use Martial Arts for attack.
                    if(fists) stats[S.MartialArts]=stats[S.MeleeAttack];
                    var weapon=WeaponInstance.Create(.5f,data.Weapon("476-gamedata.base")!,maker,steel,data.Constants);
                    var cold=new CharacterCold{Stats=stats,Race=race,Medical=MedicalState.Create(race,skill),Fighter=new Fighter(fists?null:weapon,[])};
                    var id=w.Characters.Spawn(new CharacterHot{Position=new(x,150,1000),Health=100},cold,0);
                    var d=new Disciple{Rank=higher?(league?second:rank+1):rank};
                    int level=higher?second:third;
                    if(group>=0) d.Qi=d.Capacity;
                    int pick=higher?rival:focus;
                    if(passive) d.Policy=0;
                    if(league) {
                        if(pick>=0) {
                            var signature=design with {Focus=pick};
                            d.LearnSignature(signature);
                            d.Equipped=Design.Slot;
                            d.Drills=signature.Goal(4);
                        }
                    } else if(custom && level>=0) {
                        d.LearnSignature(design);
                        d.Equipped=Design.Slot;
                        d.Drills=design.Goal(level);
                        if(second==-2) d.Policy=0; // Conserve: passive only
                    } else if(level>=0) {
                        d.Equipped=art;
                        d.Learned=1<<art;
                        d.Uses[art]=uses[level];
                    }
                    school.Seed(w,id,d);
                    if(bare && n<2 && pick==5 && (d.Form!=1 ||
                       Math.Abs(stats[S.MartialArts]-skill-8*d.Rank-.34f*Art.Basis(skill))>.001 ||
                       Math.Abs(stats[S.Dodge]-skill-8*d.Rank-.25f*Art.Basis(skill))>.001))
                        throw new Exception("Unarmed art inactive");
                    if(!bare && gap && n<2) {
                        float raw=higher?high:low;
                        float expected=raw+(higher?24:8)+(pick<0?0:35*Art.Basis(raw)/100f);
                        if(d.Realm!=(higher?"First-rate / Early":"Third-rate / Early") ||
                           Math.Abs(stats[S.MeleeAttack]-expected)>.001f ||
                           Math.Abs(stats[S.MeleeDefence]-(skill+(higher?24:8)+(pick<0?0:.2f*Art.Basis(skill))))>.001f)
                            throw new Exception("Incorrect two-realm gap");
                    }
                    if(!bare && league && n<2 && pick>=0) {
                        var chosen=d.ActiveArt;
                        float expected=skill+8*d.Rank+Art.Basis(skill)*(chosen.Max+(pick switch {0 or 13 or 14=>25,1=>20,4=>10,_=>0}))/100f;
                        if(d.Level(art)!=4 || d.Form!=0 || Math.Abs(stats[chosen.Stat]-expected)>.001f ||
                            chosen.AttackSpeed(4)!=(pick==13?40:0) || chosen.BlockSpeed(4)!=(pick==14?50:0))
                            throw new Exception("Invalid tournament build");
                    }
                    if(custom && n<2) {
                        float raw=higher?high:low;
                        float expected=raw+8*d.Rank+(level<0?0:Art.Basis(raw)*(design.Percent(level)+design.Build().Foundation(level).attack)/100f);
                        if(Math.Abs(stats[S.MeleeAttack]-expected)>.001f || (level>=0 && d.Level(art)!=level))
                            throw new Exception("Unexpected starting attack or mastery");
                    }
                    return id;
                }
                var a=Make(n%2==0,1000);
                var b=Make(n%2!=0,1014);
                var ma=w.Characters.Cold(a.Slot)!.Medical!;
                var mb=w.Characters.Cold(b.Slot)!.Medical!;
                w.Commands.Enqueue(new AttackOrder([a],b){Tick=0});
                w.Commands.Enqueue(new AttackOrder([b],a){Tick=0});
                for(int tick=0;tick<12000&&!ma.Incapacitated&&!mb.Incapacitated;tick++)w.RunTick(false);
                if(ma.Incapacitated==mb.Incapacitated)draws++;
                else if(ma.Incapacitated==(n%2!=0)) wins++;
                else losses++;
                if(group>=0) {
                    var l=school.Trained(w,n%2==0?b:a)!;
                    var h=school.Trained(w,n%2==0?a:b)!;
                    if(l.LastMove!="") lt++;
                    if(h.LastMove!="") ht++;
                    if(league) continue;
                    if(third>=0 && l.Level(art)>third) advanced++;
                    bool win=ma.Incapacitated!=mb.Incapacitated && ma.Incapacitated==(n%2==0);
                    // Compare with Entry only against the same opponent and policy.
                    if(third==0 && second is -1 or 0) entry[n]=win;
                    if(third>0 && second is -1 or 0) {
                        if(win && !entry[n]) gain++;
                        if(!win && entry[n]) lost++;
                    }
                }
            }
            if(league) Console.WriteLine($"{skill},Third-rate,{Focus(focus)},{Disciple.Ranks[second]},{Focus(rival)},{losses},{wins},{draws},{lt},{ht}");
            else if(group>=0) Console.WriteLine($"{(fists?"Fists":"Katana")},{(custom?(third<0?"Control":second==-2?"Attack only":"Attack + Twin Reeds"):Art.All[art].Name)},{skill},{low},{high},{Label(third)},{Label(second)},{losses},{wins},{draws},{lt},{ht},{advanced},{gain},{lost}");
            else Console.WriteLine($"base {skill} attack {low} vs {high} ranks {rank} vs {rank+1}: higher {wins} lower {losses} unresolved {draws}");
          }
        }
    }
}
