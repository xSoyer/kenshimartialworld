using System;
using System.IO;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Population;

namespace FourGates;
static class JianghuTests {
    static void TestHouses(GameDatabase db,Action<bool,string> check) {
        var fs=new[]{new FactionData{Id="player",Name="Player"},new FactionData{Id="51707-rebirth.mod",Name="Drifters"}};
        var map=new PopulationData{Db=db,Sites=[],Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs)};
        using var pop=new PopulationSystem(map);
        var path=new Path();
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{path,pop});
        CharacterId Spawn(string role,int x,int faction=1,int level=40) {
            var c=new CharacterCold{Faction=faction,IsPlayer=faction==0,Stats=new CharacterStats(),Name=role,
                RecordId="murim-road-"+role,Fighter=new Fighter(null,[])};
            c.Stats[StatsEnumerated.MeleeAttack]=c.Stats[StatsEnumerated.MeleeDefence]=c.Stats[StatsEnumerated.Toughness]=level;
            return w.Characters.Spawn(new CharacterHot{Position=new(1000+x,150,1000),Health=100},c,0);
        }
        var player=Spawn("traveller",0,0);
        var inn=Spawn("physician",1);
        var qiao=Spawn("qiao-student",2);
        var lin=Spawn("lin-student",3);
        var elder=Spawn("elder",4,1,74);
        var kin=Spawn("lin",50);
        path.Seed(w,player,new Disciple());
        w.TellReady(false); w.RunTicks(61);
        Disciple Profile(CharacterId id)=>path.Trained(w,id)!;
        ulong Key(CharacterId id)=>w.Characters.Cold(id.Slot)!.LastingId.Value;
        check(Profile(elder).Concealed,"Reed Mat Elder travels incognito");
        check(Profile(qiao).Rival==Key(lin) && Profile(lin).Rival==Key(qiao) && Profile(lin).Grudge==1 &&
            !Profile(lin).Vengeance && !Profile(qiao).Vengeance,"rival disciples recognize one another once without combat");
        check(Profile(kin).Rival==0 && Profile(inn).Rival==0,"family feud respects distance and leaves other drifters alone");
        path.JianghuBout(w,lin,qiao);
        w.RunTicks(31);
        check(Profile(lin).Grudge==0,"passing a settled rival does not renew the grudge");
        path.JianghuDeath(w,new CharacterDeath(w.Tick,lin,"",1,0,default,DeathSite.Melee,player,0));
        w.RunTicks(31);
        check(Profile(kin).Vengeance && Profile(kin).Rival==Key(player) && !Profile(inn).Vengeance &&
            !Profile(qiao).Vengeance && !map.Relations.IsHostile(1,0),"a witnessed family loss binds only kin without turning Drifters hostile");
    }

    internal static void Run(GameDatabase db,Action<bool,string> check) {
        TestHouses(db,check);
        var s=Order.All[0];
        var fs=new[]{new FactionData{Id="player",Name="Player"},new FactionData{Id=s.Id,Name=s.Name},new FactionData{Id="wild",Name="Wild"}};
        var map=new PopulationData{Db=db,Sites=[],Factions=fs,PlayerFaction=0,Relations=FactionRelations.Build(fs)};
        using var pop=new PopulationSystem(map);
        var path=new Path();
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{path,pop});
        CharacterId Create(string name,int faction,int skill) {
            var c=new CharacterCold{Faction=faction,IsPlayer=faction==0,Stats=new CharacterStats(),Name=name,Fighter=new Fighter(null,[])};
            c.Stats[StatsEnumerated.MeleeAttack]=c.Stats[StatsEnumerated.MeleeDefence]=c.Stats[StatsEnumerated.Toughness]=skill;
            return w.Characters.Spawn(default,c,0);
        }
        var hero=Create("Lin",0,30);
        var peer=Create("Zhu",0,30);
        var expert=Create("Han",2,80);
        var leader=Create("Sun",1,85);
        w.Characters.Cold(leader.Slot)!.RecordId=s.Senior;
        var witness=Create("Bai",1,50);
        var d=new Disciple{Rank=1};
        path.Seed(w,hero,d);
        w.TellReady(false); w.RunTicks(2);
        path.JianghuAction(w,hero,d,0);
        check(d.Concealed && path.RanksForHud().Label(w.Characters.Cold(hero.Slot)!.LastingId,false)=="Concealed","concealed HUD");
        check(path.JianghuAction(w,hero,d,5).Contains("Han"),"independent master located");
        w.Player.Inspected=expert;
        var teacher=path.Trained(w,expert)!;
        teacher.ExpertSeeded=false; teacher.Nature=8; teacher.Qi=teacher.Capacity; teacher.SeedExpert(w.Characters.Cold(expert.Slot)!);
        check(path.JianghuAction(w,hero,d,1).Contains("Concealed"),"low realm cannot identify hidden master");
        w.Player.Inspected=peer;
        path.JianghuAction(w,hero,d,2);
        var fellow=path.Trained(w,peer)!;
        check(d.Oath!=0 && fellow.Oath==w.Characters.Cold(hero.Slot)!.LastingId.Value,"mutual oath");
        path.JianghuBout(w,expert,hero);
        check(d.Grudge==2 && path.JianghuAction(w,hero,d,4).Contains("Han"),"rival after defeat");
        path.JianghuBout(w,hero,expert);
        check(d.Grudge==0 && d.Fame>=5 && fellow.Qi==0 && d.Epithet!="Unknown","no free Qi for witnessing challenges");
        var debt=teacher.Rival; int severity=teacher.Grudge;
        path.JianghuBout(w,expert,peer);
        check(severity>0 && teacher.Rival==debt && teacher.Grudge==severity,"a victory over a stranger leaves the original grievance intact");
        var crime=new CrimeEvent(w.Tick,CrimeEventKind.Witnessed,hero,CrimeCode.Theft,1,0,witness);
        path.CrimeNoted(w,crime); path.CrimeNoted(w,crime);
        check(d.Notoriety==1,"deduplicate witnesses");
        path.JianghuDeath(w,new CharacterDeath(w.Tick,leader,"",1,0,default,DeathSite.Melee,hero,0));
        var avenger=path.Trained(w,witness)!;
        check(avenger.Vengeance && avenger.Rival==fellow.Oath && d.Notoriety==11,"witness vows revenge for elder");
        check(d.EldersSlain==1,"confirmed elder death credited");
        d.Rank=1; teacher.Rank=3;
        path.JianghuBout(w,hero,expert);
        check(fellow.Qi==0,"witnessing a victory grants no Qi");
        check(d.HasTitle(4),"two-realm upset");
        teacher.Rank=1; teacher.Qi=0; d.Rank=3;
        path.JianghuBout(w,expert,hero);
        check(teacher.HasTitle(4),"NPC upset uses same rule");
        foreach(var fighter in new[]{d,teacher}) {
            fighter.FistWins=49;
            fighter.Victory(fellow,false);
            check(!fighter.HasTitle(1),"armed victory does not count for Iron Fist");
            fighter.Victory(fellow,true);
            fighter.EldersSlain=2;
            fighter.SlayElder();
            check(fighter.HasTitle(1) && fighter.HasTitle(3),"persistent martial deeds");
            var sword=new Design("Blade",7,4,0);
            var skill=new CharacterStats();
            skill[StatsEnumerated.Katanas]=89;
            fighter.Archive[sword]=(4,sword.Goal(4));
            fighter.CheckSword(skill);
            check(!fighter.HasTitle(5),"weapon skill threshold");
            skill[StatsEnumerated.Katanas]=90;
            fighter.CheckSword(skill);
            check(fighter.HasTitle(5) && fighter.Epithet=="Sword Saint","mastered archived sword art");
            fighter.Archive.Remove(sword);
        }
        path.JianghuAction(w,hero,d,7);
        check(d.Chosen==0 && d.HasTitle(5),"choose reputation without losing title");
        var newcomer=new Disciple();
        newcomer.Entrance(s); newcomer.ExamSpar(); newcomer.ExamBreath(); newcomer.ExamBreath();
        newcomer.Fame=5;
        check(newcomer.Passed(s),"fame reduces exam");
        newcomer.Notoriety=15;
        check(newcomer.Wanted && newcomer.Entrance(s).Contains("refuses"),"red notice rejection");
        newcomer.ClearExam();
        check(!newcomer.Entrance(Order.All[4]).Contains("refuses"),"shadow hand welcomes the notorious");
        newcomer.Fame=40; newcomer.Goal=7;
        check(newcomer.MeritReward==10 && newcomer.Respected(s.Id),"social standing changes commission and training access");
        using var save=new MemoryStream();
        path.Write(save); save.Position=0; path.Read(save); path.Ready(w,true);
        d=path.Trained(w,hero)!;
        avenger=path.Trained(w,witness)!;
        check(d.Notoriety==11 && d.Oath!=0 && d.Concealed && d.BoutWins==2 && avenger.Vengeance,"Jianghu persistence");
        check(d.HasTitle(1) && d.HasTitle(5) && d.Chosen==0 && path.Trained(w,expert)!.Epithet=="Sword Saint","NPC and player titles survive reload");
        map.Relations.Set(0,1,100);
        w.RunTicks(31);
        check(avenger.Vengeance,"allies not targeted");
        map.Relations.Set(0,1,-100);
        w.RunTicks(31);
        check(!avenger.Vengeance && avenger.RevengeAfter>=24,"close hostile witness sends attack order once");
        path.JianghuAction(w,hero,d,3);
        check(d.Oath==0 && path.Trained(w,peer)!.Oath==0,"release oath");
    }
}


