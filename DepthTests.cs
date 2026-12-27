using System;
using System.IO;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;

namespace FourGates;
static class DepthTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        check(Meridian.Benefits.Length==20 && Meridian.Benefits.Distinct().Count()==20,"distinct channel benefits");
        for(int rank=0;rank<=8;rank++) {
            var trainee=new Disciple{Rank=rank};
            int limit=Disciple.OpenLimits[rank];
            for(int j=0;j<limit;j++) {
                trainee.Qi=15; trainee.Open();
                check(trainee.Qi==0 && trainee.Opened==j+1,"realm opening "+rank+"/"+j);
            }
            trainee.Qi=15; trainee.Open();
            check(trainee.Opened==limit && trainee.Qi==15,"limit never spends Qi "+rank);
        }
        var veteran=new Disciple{Rank=1,Opened=14,Qi=60};
        veteran.Open();
        check(veteran.Opened==14 && veteran.Qi==60,"legacy over-limit channels retained");
        veteran.Refine(0,1);
        check(veteran.Circulation==15 && Realm.Specialty(veteran,StatsEnumerated.Perception)==.5f,"legacy Lung refinement");
        veteran.Severed=14;
        check(veteran.Circulation==0 && Realm.Specialty(veteran,StatsEnumerated.Perception)==0,"severing removes specialties");
        for(int i=1;i<=20;i++) {
            var a=new Disciple{Rank=8,Opened=i,Breath=1};
            var b=new Disciple{Rank=8,Opened=i,Breath=1,Npc=true};
            a.Breathe(.1,false,false); b.Breathe(.1,false,false);
            check(a.VisibleQi==b.VisibleQi && a.Circulation==i &&
                Math.Abs(a.VisibleQi-(i>=14?2.4:2)*(1+i*.01))<.000001,"fractional Qi per channel "+i);
        }
        var stance=new Disciple{Rank=2,Opened=8,Injury=1};
        check(stance.Method==3,"auto breathing favours injury recovery");
        stance.Injury=0;stance.SetPolicy(6);
        check(stance.Method==1 && stance.Favour(true) && !stance.Favour(false),"low Qi aggressive");
        stance.SetPolicy(7);
        check(!stance.Favour(true) && stance.Favour(false),"low Qi defensive");
        stance.Qi=stance.Capacity;
        check(stance.Favour(true) && stance.Favour(false),"ample Qi allows both");
        stance.SetPolicy(5);stance.SetPolicy(2);stance.SetPolicy(2);
        check(stance.TechniqueMode==0 && stance.Policy==1,"idempotent squad policy");
        var d=new Disciple{Rank=3,Stage=3};
        d.Meditate(false,false);
        check(d.Qi==6,"baseline practice");
        d.Qi=0; d.Opened=1; d.Breath=1;
        d.Meditate(false,false);
        check(d.Qi==10,"river method");
        d.Qi=0; d.Opened=5; d.Breath=2; d.PracticeCount=0;
        d.Meditate(false,false);
        check(d.Qi==4 && d.Purity==1,"lamp method");
        d.Injury=4; d.Opened=12; d.Breath=3;
        d.Meditate(false,false);
        check(d.Injury==1 && d.SpeedChange(true)==-4 && d.Incoming<1,"mountain recovery");
        d.Opened=20; d.Injury=0; d.Breath=0;
        check(d.MedicineBonus==1 && d.QiCost(8)==7 && d.Recovery(4)==3 && d.SpeedChange(false)==3 && d.SpeedChange(true)==3,"late meridians");
        var focused=new Disciple{Opened=6,Rank=1,Qi=50};
        focused.Refine(5,1);
        check(focused.SpeedChange(true)==1 && focused.SpeedChange(false)==0,"arm channel trains swing speed");
        focused.Severed=1;
        check(focused.SpeedChange(true)==0,"damaged arm channel removes swing bonus");
        int risk=d.Risk;
        d.Elixir=true;
        check(d.Risk==Math.Max(0,risk-8),"refined risk");
        d.FootworkMode=2; d.Breath=3; d.TechniqueMode=2;
        using var state=new MemoryStream();
        d.WriteDepth(new BinaryWriter(state)); state.Position=0;
        var read=new Disciple{Opened=20};
        read.ReadDepth(new BinaryReader(state));
        check(read.Breath==3 && read.FootworkMode==2 && read.Elixir && read.TechniqueMode==2,"depth save");
        var scarred=new Disciple{Rank=1,Opened=8,Breath=3,Severed=1,Qi=24};
        check(scarred.Method==0 && scarred.Capacity==54 && scarred.Open().Contains("Repair") && scarred.Qi==24,"severing closes method and blocks opening");
        scarred.DantianDamage=1;
        check(scarred.Capacity==40,"scarred capacity");
        scarred.DantianDamage=3; scarred.Qi=0;
        scarred.Train(4); scarred.Meditate(false,false); scarred.ExperienceOf(true,false);
        check(scarred.Capacity==0 && scarred.Qi==0 && scarred.Force==0 && scarred.Experience==0 &&
            scarred.Advance()==Disciple.ShatteredNotice && scarred.Open()==Disciple.ShatteredNotice,"shattered core permanently prevents cultivation");
        check(new Disciple{Nature=101}.Incoming<1 && new Disciple{Nature=103}.Capacity==38 &&
            new Disciple{Nature=107}.RiskRelief==4 && new Disciple{Nature=109}.MedicineBonus==2,"rare constitutions");
        var path=new Path();
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{path});
        var first=new CharacterCold{IsPlayer=true,Stats=new CharacterStats(),Fighter=new Fighter(null,[])};
        var other=new CharacterCold{Stats=new CharacterStats(),Fighter=new Fighter(null,[])};
        var hero=w.Characters.Spawn(default,first,0);
        var enemy=w.Characters.Spawn(default,other,0);
        // Invoke stock Meitou's dispatcher so the second hit detects a disabled filter.
        {
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var filters=typeof(World).GetProperty("CombatHitFilters",flags)!.GetValue(w)!;
            var pass=filters.GetType().GetMethod("Pass",flags)!;
            var attacker=new Disciple{Rank=2,Qi=30};
            path.Seed(w,hero,attacker);
            path.Seed(w,enemy,new Disciple{Qi=30});
            DamagePacket Land(float cut) {
                object[] args={w,CombatHitSource.Melee,hero,enemy,0,0,true,new DamagePacket(cut,10,0,0,.05f,-.2f)};
                check(pass.Invoke(filters,args) is true,"stock hit dispatcher accepted impact");
                return (DamagePacket)args[^1];
            }
            var mixed=Land(-.18660177f);
            check(mixed.Cut==-.18660177f && mixed.Blunt>10 && mixed.ArmourPenetration==-.2f,
                "native negative cut retained while valid blunt scales");
            var nextHit=Land(10);
            check(nextHit.Cut>10 && nextHit.Blunt==mixed.Blunt,"hit filter remains active after mixed damage");
        }
        for(int a=0;a<6;a++) check(path.DepthAction(w,hero,scarred,a)==Disciple.ShatteredNotice,"shatter bars methods "+a);
        var combat=CombatDatabase.From(db);
        var maker=combat.Manufacturers.First(m=>m.Models.Any(x=>x.Level==50));
        var steel=combat.WeaponMaterial(maker.Models.First(x=>x.Level==50).ModelStringId)!;
        var sword=WeaponInstance.Create(.5f,combat.Weapon("476-gamedata.base")!,maker,steel,combat.Constants);
        for(int form=0;form<6;form++) {
            var user=new Disciple{Equipped=form,Learned=1<<form,Qi=30,TechniqueMode=2};
            first.Fighter=new Fighter(form==1?null:sword,[]);
            user.Uses[form]=54;
            check(!user.HasSecond && user.CanTrigger(0),"second locked until major "+form);
            user.Uses[form]=55;
            check(user.HasSecond && user.CanSecond(0) && !user.CanTrigger(0),"second available "+form);
            var foe=new Disciple{Qi=30};
            path.Seed(w,hero,user); path.Seed(w,enemy,foe);
            bool outgoing=form is 0 or 1 or 4;
            var packet=new DamagePacket(20,20,20,0,1,0);
            var hit=new PendingHit{Intended=true,Attacker=outgoing?hero:enemy,Victim=outgoing?enemy:hero,
                Packet=packet,Tick=w.Tick,Source=CombatHitSource.Melee};
            path.HitLanding(w,ref hit);
            check(user.LastMove==Depth.Second[form] && user.Qi<30 && !user.CanSecond(w.Tick) &&
                  (form==1?foe.Qi==22:packet!=hit.Packet),"second technique resolves "+form);
            user.TechniqueMode=1;
            check(!user.CanSecond(user.NextTechnique+1),"primary only "+form);
        }
        check(Depth.FinishCost(0,1<<2)==10 && Depth.FinishCost(0,1<<5)==15 &&
              Depth.FinishCost(0,1<<1)==12 && Depth.FinishCost(3,1<<1)==10,"style affinity and stance conflict");
        for(int i=0;i<6;i++) {
            bool attack=i is 0 or 1 or 4;
            var master=new Disciple{Rank=1,Learned=1<<i,Equipped=i,Qi=35,FollowUp=true};
            var target=new Disciple();
            var original=new DamagePacket(20,20,20,0,1,0);
            var packet=original;
            void Strike()=>Path.FinishForm(master,target,ref packet,50,.1f,attack,i==1,true);
            master.Uses[i]=139;
            Strike();
            check(packet==original && master.Qi==35,"no finisher before perfection "+i);
            master.Uses[i]=140;
            master.Policy=0;
            Strike();
            check(packet==original && master.Qi==35,"conserve bars finisher "+i);
            master.Policy=1;
            Strike();
            check(packet!=original && master.LastMove==Depth.Finish[i] && master.Qi==23 &&
                master.NextTechnique>50 && !master.FollowUp,"perfection finisher "+i);
            Strike();
            check(master.Qi==23,"no duplicate charge "+i);
        }
        check(Order.All.Select(x=>Depth.School(x.Signature)?.Move).Distinct().Count()==10 &&
            Depth.School(Design.Default)==null,"ten distinct sect capstones without changing custom arts");
        foreach(var order in Order.All) {
            var sig=order.Signature;
            var school=Depth.School(sig)!;
            int form=sig.EffectiveForm;
            bool fists=sig.Focus==5;
            var packet=new DamagePacket(20,20,20,0,1,0);
            var original=packet;
            var target=new Disciple();
            var student=new Disciple{Rank=2,Qi=40,Policy=2,HeldSkill=sig.Target};
            student.LearnSignature(sig);
            student.ToggleArt(Design.Slot,sig);
            student.ExperienceOf(school.Guard,fists);
            check(student.Drills>=2,"specialist contact practice "+order.Code);
            student.Qi=40; // Contact training also replenishes qi.
            student.Drills=sig.Goal(4);
            student.FollowUp=true;
            void Attempt()=>Path.FinishForm(student,target,ref packet,50,.1f,!school.Guard,fists,true);
            first.Fighter=new Fighter(fists?sword:null,[]);
            path.Seed(w,hero,student);
            path.Seed(w,enemy,target);
            check(student.WrongWeapon,"weapon mismatch "+order.Code);
            Attempt();
            check(student.Qi==40 && packet==original,"wrong weapon blocks capstone "+order.Code);
            first.Fighter=new Fighter(fists?null:WeaponInstance.Create(.5f,combat.Weapon(Workshop.Arm(order.Code))!,maker,steel,combat.Constants),[]);
            Art.Apply(w,hero,student);
            check(!student.WrongWeapon && first.Fighter.WeaponSkill==sig.Target,"sect weapon "+order.Code+" "+first.Fighter.WeaponSkill);
            student.TechniqueMode=1;
            Attempt();
            check(student.Qi==40 && packet==original,"manual priority blocks capstone "+order.Code);
            student.TechniqueMode=0;
            var landing=new PendingHit{Intended=true,Attacker=school.Guard?enemy:hero,Victim=school.Guard?hero:enemy,
                Packet=original,Tick=w.Tick,Source=CombatHitSource.Melee};
            path.HitLanding(w,ref landing);
            packet=landing.Packet;
            int cost=school.Cost(form,1<<form);
            check(student.Qi==40-cost+(order.Code=="scroll"?4:0) && packet!=original &&
                student.LastMove==school.Move && !student.FollowUp,"automatic capstone "+order.Code);
            check(school.Cost(form,(1<<form)|(1<<school.Partner))==cost-2,"partner discount "+order.Code);
            int after=student.Qi;
            Attempt();
            check(student.Qi==after,"single shared cooldown "+order.Code);
        }
        foreach(bool player in new[]{true,false}) foreach(string key in new[]{"skiff","dust"}) {
            var text=Disciplines.All.Single(x=>x.Key==key).Art;
            var sprinter=new CharacterCold{Stats=new CharacterStats(),Fighter=new Fighter(null,[]),IsPlayer=player};
            var who=w.Characters.Spawn(new CharacterHot{Velocity=System.Numerics.Vector3.UnitX*8},sprinter,w.Tick);
            var bird=new Disciple{Rank=2,Qi=45,Policy=2};
            bird.LearnPage(text,4);
            check(bird.ToggleArt(Design.Slot,text),"equip lightness "+key);
            bird.Drills=text.Goal(3);
            path.Seed(w,who,bird);
            path.AutoQinggong(w,who);
            check(bird.Qi==45,"routine movement spends nothing "+key);
            void Moving(bool flee) {
                sprinter.InCombat=!flee;
                sprinter.Fleeing=flee;
                sprinter.TargetFleeingTime=flee?0:1;
            }
            Moving(key!="skiff");
            path.AutoQinggong(w,who);
            check(bird.Qi==45,"no mismatched escape or pursuit "+key);
            Moving(key=="skiff");
            bird.Policy=0;
            path.AutoQinggong(w,who);
            bird.Policy=2; bird.Injury=1;
            path.AutoQinggong(w,who);
            bird.Injury=0;
            check(bird.Qi==45,"injury and conservation bar lightness "+key);
            int beforeDrills=bird.Drills;
            path.AutoQinggong(w,who);
            path.AutoQinggong(w,who);
            check(bird.Qi==33 && bird.Drills==beforeDrills+1 && bird.LastMove.StartsWith(text.Name) &&
                bird.NextTechnique>w.Tick,"one paid native burst "+key+" player="+player+" "+bird.LastMove);
            float Speed(BodyNumber number)=>w.Modifiers.ForCharacter(who).All.Single(x=>
                x.Key=="fourgates.swift" && x.Target==ModifierTarget.Of(number) && x.Op==ModifierOp.Scale).Amount;
            check(Math.Abs(Speed(BodyNumber.RunSpeed)-(key=="skiff"?.52f:.29f))<.0001f &&
                  Math.Abs(Speed(BodyNumber.CombatMoveSpeed)-(key=="skiff"?.15f:.36f))<.0001f,
                "distinct native movement modifiers "+key);
        }
        var runner=new Disciple{Rank=2,Opened=11,Qi=60};
        path.Seed(w,hero,runner);
        check(path.DepthAction(w,hero,runner,2).Contains("Hare") && path.DepthAction(w,hero,runner,3).Contains("Hare") &&
            runner.Qi==46 && runner.NextTechnique>0,"escape burst");
        check(path.DepthAction(w,hero,runner,3).Contains("recover") && runner.Qi==46,"no burst stacking");
    }
}

