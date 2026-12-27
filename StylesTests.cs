using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

namespace FourGates;

static class StylesTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var original=new DamagePacket(20,20,20,0,1,0) with {ArmourPenetration=0};
        check(Styles78.Description(Design.Default)=="" && Styles78.Description(null)=="","no passive for ordinary forms");
        var normal=new Disciple();
        var forms=Disciplines.All.Select(x=>x.Art).Concat(Afterfall.Tales.Where(t=>t.Lost!=null).Select(t=>t.Art)).ToArray();
        var names=new System.Collections.Generic.HashSet<string>();
        check(forms.Distinct().Count()==36 && Styles78.Preview(Design.Default)=="" && Styles78.Detail(null,true)=="","only printed supplemental and historical books");
        foreach(var design in forms) {
            var student=new Disciple{Rank=2,Policy=2,HeldSkill=design.Target,Qi=50};
            student.LearnPage(design,2);
            check(student.ToggleArt(Design.Slot,design),"equip "+design.Name);
            bool fists=design.Focus==5;
            var motion=Disciplines.Find(design)?.Style=="Leg"?Motion.Leg:Motion.Hand;
            if(design.Name is "Cinder Boxing" or "Scree Sweep" or "Part the Current") {
                student.Drills=design.Goal(2);
                check(Styles78.Windup(student,motion,fists,true,1)?.Design==design &&
                    student.Qi==50 && student.NextTechnique==0,"visual preparation costs no Qi "+design.Name);
                if(fists) check(Styles78.Windup(student,motion==Motion.Leg?Motion.Hand:Motion.Leg,true,true,1)==null,"wrong limb has no preview "+design.Name);
                student.NextTechnique=10;
                check(Styles78.Windup(student,motion,fists,true,1)==null,"cooldown prevents windup "+design.Name);
                student.NextTechnique=0;
            }
            var enemy=new Disciple{Rank=2,Qi=10};
            int learned=0;
            var packet=new DamagePacket(10,10,10,0,1,0);
            foreach(bool attack in new[]{true,false}) {
                enemy.ClearControl();
                var label=Styles78.Detail(design,attack);
                check(label.Length is >0 and <=62 && Styles78.Preview(design).Length<=65,"detail "+label);
                var hit=packet;
                student.Drills=0;
                student.NextTechnique=0;
                student.Qi=50;
                student.LastMove="";
                check(!Styles78.Special(student,enemy,ref hit,attack,fists,true,1,.1f,motion) && student.Qi==50,"requires mastery "+design.Name);
                student.Drills=design.Goal(1);
                if(Styles78.Special(student,enemy,ref hit,attack,fists,true,1,.1f,motion)) {
                    learned++;
                    check(student.Qi==45,"first technique price "+label);
                }
                student.Drills=design.Goal(2);
                enemy.ClearControl();
                student.NextTechnique=0;
                student.Qi=50;
                enemy.Qi=10;
                hit=packet;
                var empty=default(DamagePacket);
                check(!Styles78.Special(student,enemy,ref empty,attack,fists,true,1,.1f,motion),"no phantom contact "+label);
                if(design.Focus is >=5 and <=12 && design.Focus!=6)
                    check(!Styles78.Special(student,enemy,ref hit,attack,!fists,true,1,.1f,motion),"weapon fit "+label);
                if(Disciplines.Find(design)?.Style is "Leg" or "Lightness" || design.Name=="Sunblind Step")
                    check(!Styles78.Special(student,enemy,ref hit,attack,fists,false,1,.1f,motion),"injured legs "+label);
                if(attack && Disciplines.Find(design)?.Style is "Leg" or "Fist") {
                    foreach(var wrong in new[]{Motion.Native,motion==Motion.Hand?Motion.Leg:Motion.Hand}) {
                        check(!Styles78.Special(student,enemy,ref hit,true,true,true,1,.1f,wrong) &&
                            student.Qi==50 && student.NextTechnique==0 && hit==packet,"reject wrong limb without spending "+label);
                    }
                }
                student.Policy=0;
                check(!Styles78.Special(student,enemy,ref hit,attack,fists,true,1,.1f,motion),"no Qi policy "+label);
                student.Policy=2;
                check(Styles78.Special(student,enemy,ref hit,attack,fists,true,1,.1f,motion) &&
                    student.Qi==(label.StartsWith("1 ")?45:42) && (hit!=packet || enemy.Qi<10) &&
                    label.Contains(student.LastMove) && names.Add(student.LastMove),"unique active effect "+label);
                check(!Styles78.Special(student,enemy,ref hit,attack,fists,true,2,.1f,motion),"cooldown "+label);
            }
            check(learned==1,"one move at Minor Accomplishment "+design.Name);
        }
        check(names.Count==72,"two distinct techniques per text");
        var grip=Disciplines.All.Single(x=>x.Key=="chainlock").Art;
        var lockUser=new Disciple{Rank=2,Policy=2,HeldSkill=grip.Target,Qi=50};
        lockUser.LearnPage(grip,2);
        lockUser.ToggleArt(Design.Slot,grip);
        lockUser.Drills=grip.Goal(2);
        var strike=original;
        var armed=new Exchange(false,false,false,false,true);
        check(!Styles78.Special(lockUser,normal,ref strike,true,true,true,1,.1f,Motion.Hand,armed with{Armed=false}) &&
            lockUser.Qi==50,"do not disarm an unarmed target");
        normal.GripUntil=5;
        check(!Styles78.Special(lockUser,normal,ref strike,true,true,true,1,.1f,Motion.Hand,armed) &&
            lockUser.Qi==50,"do not pay to refresh an active hold");
        check(Styles78.Special(lockUser,normal,ref strike,true,true,true,5,.1f,Motion.Hand,armed) &&
            normal.GripUntil>5 && lockUser.NextTechnique==45,"Broken Chain exploits an armed target after the hold expires");

        var iron=Order.All.Single(o=>o.Code=="iron").Signature;
        var wheel=Order.All.Single(o=>o.Code=="wheel").Signature;
        var brush=Order.All.Single(o=>o.Code=="scroll").Signature;
        var mixed=new Disciple{Rank=3,Policy=2,HeldSkill=wheel.Target,Qi=50};
        foreach(var text in new[]{brush,wheel}) {
            mixed.LearnPage(text,4);
            mixed.ToggleArt(Design.Slot,text);
        }
        mixed.PracticeEquipped(100000);
        mixed.FollowUp=true;
        strike=original;
        Path.FinishForm(mixed,normal,ref strike,10,.1f,false,false,true,situation:armed);
        check(mixed.LastMove=="Ink Reversal" && mixed.NextTechnique==60,
            "independent staff fighter uses a Lost Scroll counter against an armed practitioner");
        check(armed.Opening(Depth.School(iron)!.Code,false,false,30) && !armed.Opening("iron",false,false,29) &&
            !(armed with {Pressed=true}).Opening("wheel",true,true,30),"heavy brace and single-target precision");
        foreach(var text in Disciplines.All) {
            var sig=text.Art;
            var d=new Disciple{Rank=2,HeldSkill=sig.Target};
            d.LearnPage(sig,4);
            check(d.ToggleArt(Design.Slot,sig) && Styles78.Description(sig)!="","specialty identified "+text.Key);
            int initial=Styles78.Benefit(d,text.Style);
            d.Drills=sig.Goal(4);
            check(initial==2+text.Grade && Styles78.Benefit(d,text.Style)==initial+8,"grade and mastery "+text.Key);
            if(sig.Build().WeaponArt) {
                d.WrongWeapon=true;
                check(Styles78.Benefit(d,text.Style)==0,"wrong weapon suppresses specialty "+text.Key);
                d.WrongWeapon=false;
            }
            if(text.Style=="Medical") {
                check(d.MedicineBonus>normal.MedicineBonus,"stronger tonic and salve "+text.Key);
            } else if(text.Style=="Poison") {
                check(Styles78.PoisonLoss(d,normal)>8 && Styles78.PoisonLoss(null,d)<8 &&
                    Styles78.PoisonLoss(d,d)==8,"coating, resistance and parity "+text.Key);
            } else {
                bool attack=text.Style is not ("Lightness" or "Staff" or "Grappling" or "Saber");
                var foe=new Disciple{Qi=10};
                var p=original;
                Styles78.Contact(d,foe,ref p,!attack,true);
                check(p==original && foe.Qi==10,"no effect on opposite contact "+text.Key);
                if(text.Style is "Leg" or "Lightness") {
                    Styles78.Contact(d,foe,ref p,attack,false);
                    check(p==original,"limited mobility "+text.Key);
                }
                if(text.Style is "Leg" or "Fist") {
                    Styles78.Contact(d,foe,ref p,true,true,text.Style=="Leg"?Motion.Hand:Motion.Leg);
                    check(p==original,"no passive bonus on the wrong limb "+text.Key);
                }
                Styles78.Contact(d,foe,ref p,attack,true,text.Style=="Leg"?Motion.Leg:Motion.Hand);
                check(p!=original || foe.Qi<10,"situational contact "+text.Key);
                var empty=default(DamagePacket);
                foe.Qi=10;
                Styles78.Contact(d,foe,ref empty,attack,true);
                check(empty==default && foe.Qi==10,"no damage from empty hit "+text.Key);
            }
            d.DantianDamage=3;
            check(Styles78.Benefit(d,text.Style)==0,"shattered "+text.Key);
        }
        var path=new Path();
        using var world=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),new ITickSystem[]{path});
        CharacterId Fighter(bool player,string style) {
            var id=world.Characters.Spawn(default,new CharacterCold{IsPlayer=player,Stats=new CharacterStats(),Fighter=new Fighter(null,[])},0);
            var profile=new Disciple{Rank=1,Policy=0,Qi=20};
            var spec=Disciplines.All.First(t=>t.Style==style).Art;
            profile.LearnPage(spec,1);
            profile.ToggleArt(Design.Slot,spec);
            path.Seed(world,id,profile);
            return id;
        }
        var hand=Fighter(false,"Finger");
        var guard=Fighter(true,"Grappling");
        var contact=new PendingHit{Attacker=hand,Victim=guard,Source=CombatHitSource.Melee,Packet=original};
        path.HitLanding(world,ref contact);
        check(path.Trained(world,guard)!.Qi==20,"no pressure point on incidental contact");
        float incidental=contact.Packet.Blunt;
        contact=contact with{Intended=true};
        contact.Packet=original;
        path.HitLanding(world,ref contact);
        check(path.Trained(world,guard)!.Qi<20 && contact.Packet.Blunt<incidental,"NPC pressure point meets player grappling at intended contact");

        var carrier=new Disciple{Rank=2};
        foreach(var text in Disciplines.All.Where(t=>t.Style=="Hidden Weapons").Take(2)) {
            carrier.LearnPage(text.Art,4);
            carrier.ToggleArt(Design.Slot,text.Art);
        }
        var test=original;
        Styles78.Contact(carrier,normal,ref test,true,true);
        check(carrier.Worn==2 && Math.Abs(test.Pierce-original.Pierce-2.34f)<.001f,"only strongest contact effect");
    }
}
