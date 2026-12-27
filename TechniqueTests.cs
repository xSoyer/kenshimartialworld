using System;
using System.Linq;
using Meitou.Simulation.Movement;
using System.Numerics;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;
namespace FourGates;
static class TechniqueTests
{
    public static void Run(GameDatabase db,CombatDatabase data,RaceData race,AnimationLengths clips,Action<bool,string> check)
    {
        var readout=new Disciple();
        readout.ShowForm(30,.05f,"Split the Mountain","Armour piercing");
        check(readout.RecentForm(74)=="Split the Mountain   /   Armour piercing" &&
            readout.RecentForm(75)==null && readout.LastMove=="Split the Mountain","short, non-queued form caption");
        foreach(var style in Enum.GetValues<Motion>()) {
            var list=MotionPreference.For(data.Techniques,style);
            check(list.Count==data.Techniques.Count && list.Select((t,i)=>t with {Chance=data.Techniques[i].Chance}==data.Techniques[i]).All(x=>x),
                "preserve every native filter, clip and strike "+style);
            check(style==Motion.Native?ReferenceEquals(list,data.Techniques):
                list.Where((t,i)=>t.Chance>data.Techniques[i].Chance).Any(),"native preference "+style);
        }
        foreach(var t in data.Techniques.Where(t=>t.AnimName is "kicklow" or "megakick" or "ma chudan" or "ma 2strike"))
            for(int i=1;i<=t.Blows;i++)
                check(MotionPreference.Contact(t,i)==(t.AnimName is "kicklow" or "megakick"?Motion.Leg:Motion.Hand),"native contact "+t.AnimName+" "+i);
        var queryKick=new AttackQuery {Category=5,Skill=75,UnarmedSkill=75,Encumbrance=1,Scale=1,LeftArm=true,RightArm=true,ArmOutKick=true};
        var kickIndex=MotionPreference.Kick(data.Techniques,queryKick,.5f);
        check(kickIndex>=0 && MotionPreference.Contact(data.Techniques[kickIndex],1)==Motion.Leg,"eligible kick selected");
        check(MotionPreference.Kick(data.Techniques,queryKick with {LegDown=true},.5f)<0 &&
              MotionPreference.Kick(data.Techniques,queryKick with {Gap=10000},.5f)<0,"no forced kick on injured leg or beyond reach");
        var leg=Disciplines.All.First(s=>s.Style=="Leg").Art;
        var sweep=new Disciple{Rank=2};
        sweep.LearnSignature(leg);sweep.Equipped=Design.Slot;sweep.Pages=3;sweep.Drills=leg.Goal(2);
        check(MotionPreference.Pick(sweep,true,true)==Motion.Leg && MotionPreference.Pick(sweep,true,false)==Motion.Native &&
            MotionPreference.Pick(sweep,false,true)==Motion.Native,"leg practice follows equipment and injuries");
        sweep.Qi=40;
        check(Styles78.KickReady(sweep,1),"learned leg technique ready");
        sweep.Qi=0;
        check(!Styles78.KickReady(sweep,1),"no forced kicks without Qi");
        var willow=Art.All[0];
        check(Enumerable.Range(0,5).Select(willow.Primary).SequenceEqual(new[]{1,2,4,6,9}) &&
              Enumerable.Range(0,5).Select(willow.Secondary).SequenceEqual(new[]{0,3,6,9,12}) &&
              Enumerable.Range(0,5).Select(willow.AttackSpeed).SequenceEqual(new[]{1,2,3,5,7}),"Willow progression");
        check((willow with{Resource=Art.Engineering}).Primary(4)==10 &&
              (willow with{Resource=Art.Ancient}).Primary(4)==11,"grade scales same art");
        var mixed=new Disciple{Rank=4,Learned=1|2|8|32,Qi=70};
        check(mixed.ToggleArt(0) && mixed.ToggleArt(1) && mixed.ToggleArt(5) && mixed.ToggleArt(3),"equip four common disciplines");
        check(Techniques.Candidate(mixed,0,false,0,out int alternate)==5 && alternate==0 &&
              Techniques.Candidate(mixed,0,true,0)==1,"offensive options with a defensive priority art");
        mixed.LastAttackForm=5;
        check(Techniques.Candidate(mixed,0,false,0)==0,"autonomous attack rotation");
        mixed.NextTechnique=5;
        check(Techniques.Candidate(mixed,0,true,4)<0 && Techniques.Candidate(mixed,0,false,4)<0,"shared technique cooldown");
        mixed.Policy=2; mixed.Qi=8; mixed.LastAttackForm=0;
        check(Techniques.Candidate(mixed,0,false,5)==0,"affordable fallback");
        mixed.DantianDamage=3;
        check(Techniques.Candidate(mixed,0,false,5)<0,"shattering disables every art");
        var maker=data.Manufacturers.First(m=>m.Models.Any(x=>x.Level==50));
        var steel=data.WeaponMaterial(maker.Models.First(x=>x.Level==50).ModelStringId)!;
        var constants=GameConstants.FromDatabase(db);
        foreach(bool fists in new[]{true,false}) {
            var combat=new CombatSystem(data.Techniques,data.Constants,constants,BodyOptions.Default,clips);
            var school=new Path();
            var ground=new OpenGroundWalkability((_,_)=>150);
            using var w=new World(new WorldSettings{Seed=42,PublishSnapshots=false},ground,
                [new Meitou.Simulation.Player.PlayerSystem(),new MovementSystem(new PathService(ground,true)),combat,school]);
            var weapon=WeaponInstance.Create(.5f,data.Weapon("476-gamedata.base")!,maker,steel,data.Constants);
            var cold=new CharacterCold{IsPlayer=true,Stats=new CharacterStats(),Race=race,
                Medical=MedicalState.Create(race,1),Fighter=new Fighter(fists?null:weapon,[]){Fists=WeaponInstance.Create(1,data.Weapon("FISTS")!,null,null,data.Constants)}};
            foreach(var stat in Realm.CombatStats) cold.Stats[stat]=1;
            var a=w.Characters.Spawn(new CharacterHot{Position=new(1000,150,1000),Health=100,MaxSpeed=65,WalkSpeed=15},cold,0);
            w.Characters.Spawn(new CharacterHot{Position=new(1009,150,1000),Health=100},
                new CharacterCold{Faction=1,Stats=new CharacterStats(),Race=race,Medical=MedicalState.Create(race,1),Fighter=new Fighter(weapon)},0);
            school.Seed(w,a,new Disciple());
            w.TellReady(false); w.RunTicks(2);
            void Input(Move m,Gate g=0)=>w.Commands.Enqueue(new Intent(a,m,g){Tick=w.Tick,Field=Vector3.UnitX});
            Vector3 Pos()=>w.Characters.Previous[a.Slot].Position;
            Input(Move.Toggle); Input(Move.Draw); w.RunTick();
            Input(Move.Strike,Gate.Right); w.RunTicks(2);
            check(school.committed==Gate.Right,"starter attack commits "+fists);
            var start=Pos();
            cold.Animation=new CharacterAnimation {HoldsStill=true};
            w.Commands.Enqueue(new Intent(a,Move.Footwork,0){Tick=w.Tick,Field=Vector3.UnitZ});
            w.RunTicks(6);
            check(w.Characters.Previous[a.Slot].Velocity.Length() is >14.9f and <=15.01f,"combat pace capped at walk");
            check(Pos().Z>start.Z+0.1f && school.committed==Gate.Right,"strafe through swing "+fists);
            check(Math.Abs(w.Characters.Previous[a.Slot].Yaw-MathF.PI/2)<.01f,"face camera while strafing");
            w.Commands.Enqueue(new Intent(a,Move.Footwork,0){Tick=w.Tick});
            w.RunTicks(4);
            check(w.Characters.Previous[a.Slot].Velocity.Length()<.01f,"release stops combat movement");
            check(school.committed==Gate.Right,"stop during swing "+fists);
            var attack=combat.StateOf(a);
            int impact=attack.AttackStart+(int)MathF.Ceiling(combat.Techniques[attack.AttackTech].StrikeProgress(1)*attack.AttackTicks);
            while(w.Tick<impact-3) w.RunTick();
            var prior=Pos();
            w.Commands.Enqueue(new Intent(a,Move.Footwork,0){Tick=w.Tick,Field=-Vector3.UnitZ});
            while(w.Tick<=impact) w.RunTick();
            Console.WriteLine($"Moving impact fists={fists} tick={impact} z={prior.Z}->{Pos().Z} landed={combat.StateOf(a).Landed}");
            check(Pos().Z<prior.Z && combat.StateOf(a).Landed==1,"moving impact "+fists);
            w.Commands.Enqueue(new Intent(a,Move.Footwork,0){Tick=w.Tick});
            for(int n=0;n<100 && school.committed!=0;n++) w.RunTick();
            check(school.recover>w.Tick && school.SwingOwner(w)==a,"keep buffered click until recovery ends");
            w.RunTicks(100);
            check(combat.StateOf(a).AttackSeq==1 && combat.StateOf(a).Thrown==1,"one impact through move and stop "+fists);
            if(!fists) {
                var pos=Pos();
                Input(Move.Guard,Gate.Left);
                w.Commands.Enqueue(new Intent(a,Move.Footwork,0){Tick=w.Tick,Field=-Vector3.UnitZ});
                w.RunTicks(8);
                check(Pos().Z<pos.Z-.1f && school.Blocking(w.Tick) && school.Guard==Gate.Left,"strafe with raised weapon");
            }
        }
        foreach(var (attack,baseLevel,rank) in new[]{(100,40,1),(10,55,2)}) {
            var c=new CharacterCold{Stats=new CharacterStats()};
            c.Stats[S.MeleeAttack]=attack;
            c.Stats[S.MeleeDefence]=c.Stats[S.Toughness]=baseLevel;
            check(Path.InitialRank(c)==rank,"NPC realm independent of attack alone");
        }
        foreach(int mode in new[]{0,1,2}) // manual, autonomous squadmate, NPC
        foreach(int trial in Enumerable.Range(0,6+Order.All.Length)) {
            var signature=trial<6?null:Order.All[trial-6].Signature;
            int art=signature?.EffectiveForm??trial;
            var combat=new CombatSystem(data.Techniques,data.Constants,constants,BodyOptions.Default,clips);
            var school=new Path();
            using var w=new World(new WorldSettings{Seed=42,Threads=2,MinPartitionSize=1,PublishSnapshots=false},
                new OpenGroundWalkability((_,_)=>150),new ITickSystem[]{combat,school});
            CharacterId Make(bool first,float x) {
                var stats=new CharacterStats();
                foreach(var s in Realm.CombatStats) stats[s]=40;
                var weapon=WeaponInstance.Create(.5f,data.Weapon("476-gamedata.base")!,maker,steel,data.Constants);
                if(first && signature!=null && art!=1)
                    weapon=data.Weapons.Where(x=>!x.IsUnarmed).Select(x=>WeaponInstance.Create(.5f,x,maker,steel,data.Constants)).First(x=>x.Skill==signature.Target);
                var cold=new CharacterCold{Stats=stats,IsPlayer=first && mode!=2,Race=race,
                    Medical=MedicalState.Create(race,40),Fighter=new Fighter(first && art==1?null:weapon)};
                return w.Characters.Spawn(new CharacterHot{Position=new(x,150,1000),Health=100},cold,0);
            }
            var a=Make(true,1000); var b=Make(false,1011);
            var d=new Disciple{Rank=1,Equipped=art,Learned=1<<art,Qi=40};
            var victim=new Disciple{Qi=30};
            if(mode!=2 || art!=0) school.Seed(w,a,d);
            school.Seed(w,b,victim);
            w.TellReady(false);
            w.RunTicks(2);
            if(mode==2 && art==0) d=school.Trained(w,a)??throw new Exception("NPC not initialized");
            string label=$"mode {mode} art {art} {signature?.Name}";
            if(signature!=null) {
                d.LearnSignature(signature); d.Equipped=Design.Slot; d.Pages=2; d.Qi=40;
                Art.Apply(w,a,d);
                check(!d.WrongWeapon && d.CanTrigger(w.Tick),"matching signature "+label);
            }
            var stats=w.Characters.Cold(a.Slot)!.Stats!;
            check(Realm.CombatStats.All(s=>stats[s]>=48 && stats.Stored(s)==40),"native stats "+label);
            float Rate(CombatSpeedKind k)=>school.Rate(w,new CombatSpeedAsk(w.Tick,a,k,1));
            if(signature==null) check(Rate(CombatSpeedKind.Attack)==(1+Art.All[art].AttackSpeed(0)/100f) && Rate(CombatSpeedKind.Block)==(1+Art.All[art].BlockSpeed(0)/100f)
                && Rate(CombatSpeedKind.Reload)==1,"speed "+label);
            if(mode==0) school.Inputs(w,new[]{new Intent(a,Move.Toggle,0){Tick=w.Tick},new Intent(a,Move.Draw,0){Tick=w.Tick}});
            if(art is 0 or 1 or 5) {
                var side=art switch {0=>Gate.Right,1=>Gate.Thrust,_=>Gate.Overhead};
                if(mode==0) w.Commands.Enqueue(new Intent(a,Move.Strike,side){Tick=w.Tick,Field=System.Numerics.Vector3.UnitX});
                w.Commands.Enqueue(new AttackOrder([a],b){Tick=w.Tick});
                for(int i=0;i<90 && combat.StateOf(a).AttackSeq==0;i++) w.RunTick();
                int tech=combat.StateOf(a).AttackTech;
                check(tech>=0 && combat.Techniques[tech].StringId==Techniques.Id(art),"native move "+label+" "+(tech<0?"none":combat.Techniques[tech].Name));
                for(int i=0;i<100 && d.LastMove=="";i++) w.RunTick();
                check(d.LastMove==Techniques.Names[art],"contact "+label+" landed "+combat.StateOf(a).Landed);
                if(art==1) check(victim.Qi<30,"qi disruption");
            } else {
                if(art!=4) {
                    school.Defended(w,new CombatDefence(w.Tick,b,a,1,1,CombatDefenceKind.Blocked,false,true));
                    school.SlowWorld(w);
                }
                var hit=new PendingHit{Source=CombatHitSource.Melee,Intended=true,Attacker=art==4?b:a,
                    Victim=art==4?a:b,Tick=w.Tick,Packet=new DamagePacket(50,0,0,0,1,0)};
                school.HitLanding(w,ref hit);
                if(art==4) check(hit.Packet.Cut<32,"brace "+label);
                if(art==3) check(hit.Packet.Blunt>15 && d.MirrorUntil==0,"counter "+label);
                check(d.LastMove==Techniques.Names[art],"reaction "+label);
            }
            check(!d.CanTrigger(w.Tick),"recovery "+label);
            d.Qi=0;
            check(!d.CanTrigger(d.NextTechnique+1),"exhaustion "+label);
            if(signature!=null) continue;
            var spec=Art.All[art];
            float trained=stats.Stored(spec.Stat),extra=stats.Stored(spec.Extra);
            foreach(var points in new[]{0,12,55,140,300}) {
                d.Uses[art]=points;
                Art.Apply(w,a,d);
                var level=d.Level(art);
                check(Math.Abs(stats[spec.Stat]-8-trained-Art.Basis(trained)*spec.Primary(level)/100f)<.001f &&
                      Math.Abs(stats[spec.Extra]-8-extra-Art.Basis(extra)*spec.Secondary(level)/100f)<.001f &&
                      stats.Stored(spec.Stat)==trained && stats.Stored(spec.Extra)==extra,"graded stats "+label+" "+points+$" raw {trained} {extra} effective {stats[spec.Stat]} {stats[spec.Extra]}");
                check(Rate(CombatSpeedKind.Attack)==1+spec.AttackSpeed(level)/100f &&
                      Rate(CombatSpeedKind.Block)==1+spec.BlockSpeed(level)/100f,"graded speed "+label+" "+points);
            }
            foreach(var raw in new[]{20f,40f,41f,60f,80f,100f,40f}) {
                stats[spec.Stat]=stats[spec.Extra]=raw;
                school.SlowWorld(w);
                float basis=raw<=40?raw:36+raw*.1f;
                check(Math.Abs(stats[spec.Stat]-8-raw-basis*spec.Primary(4)/100)<.001f &&
                    Math.Abs(stats[spec.Extra]-8-raw-basis*spec.Secondary(4)/100)<.001f &&
                    stats.Stored(spec.Stat)==raw && stats.Stored(spec.Extra)==raw,"threshold "+label+" "+raw);
            }
            stats[spec.Stat]=trained; stats[spec.Extra]=extra;
            d.Equipped=-1;
            Art.Apply(w,a,d);
            check(stats[spec.Stat]==8+trained && stats[spec.Extra]==8+extra && Rate(CombatSpeedKind.Attack)==1 &&
                Rate(CombatSpeedKind.Block)==1,"remove graded bonuses "+label);
            if(art==0) {
                d.Rank=3; d.Learned=1|4|8;
                check(d.ToggleArt(0) && d.ToggleArt(2) && d.ToggleArt(3),"equip running and defence alongside attack "+label);
                Art.Apply(w,a,d);
                check(Rate(CombatSpeedKind.Attack)==1+Art.Combined(willow.AttackSpeed(4)+Art.All[2].AttackSpeed(0),willow.AttackSpeed(4))/100f &&
                      Rate(CombatSpeedKind.Block)==1+Art.All[3].BlockSpeed(0)/100f,"stacked speed "+label);
                d.Qi=60; d.NextTechnique=0;
                int prior=d.Uses[2], defence=d.Uses[3];
                check(school.DepthAction(w,a,d,3).StartsWith("Passing Swallow") &&
                    d.Uses[2]==prior+1 && d.Uses[3]==defence,"secondary slot footwork credit "+label);
            }
        }
    }
}
