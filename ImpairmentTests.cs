using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Gameplay.Combat;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;

namespace FourGates;

static class ImpairmentTests {
    internal static void Run(Action<bool,string> check,GameDatabase db) {
        var pupil=new Disciple();
        pupil.Impair("pressure",10,.25f,2);
        pupil.Impair("pressure",11,.25f,2);
        check(pupil.NextTechnique==18 && pupil.ImpairmentRate(17,true)==.75f && pupil.ImpairmentRate(18,true)==1,"pressure point window cannot refresh itself");
        pupil.Impair("suppress",11,.25f,2);
        check(pupil.NextTechnique==19 && pupil.ImpairmentRate(17,false)==.72f && pupil.ImpairmentRate(18,true)==.85f &&
              pupil.ImpairmentRate(19,false)==1,"suppression shares a bounded penalty with pressure");
        pupil.Impair("throw",20,.25f,12);
        pupil.Impair("disarm",21,.25f,12);
        check(pupil.ThrowUntil==27 && pupil.GripUntil==37,"throws and disarms are temporary");
        pupil.ClearControl();
        check(!pupil.FreshControl && pupil.ControlEnd==0,"no stale controls after cleanup");
        var slot=new CombatSlot{AttackTech=5,ReactTech=3,NextBlow=1,StunUntil=39};
        Path.Stagger(ref slot,35,36);
        check(slot.StunUntil==39 && slot.ReadyTick>=39 && slot.AttackTech==-1 && slot.NextBlow==0 && slot.ReactTech==-1,"throw interrupts combat and preserves longer native stumble");
        var data=CombatDatabase.From(db);
        var maker=data.Manufacturers.First(m=>m.Models.Any(x=>x.Level==50));
        var steel=data.WeaponMaterial(maker.Models.First(x=>x.Level==50).ModelStringId)!;
        var blade=WeaponInstance.Create(.5f,data.Weapon("476-gamedata.base")!,maker,steel,data.Constants);
        var bag=new Inventory();
        var armed=new Fighter(blade,[],.85f,.86f,-3,.9f){BackWeapon=blade};
        var c=new CharacterCold{Inventory=bag,Fighter=armed,InCombat=true};
        var hold=new GripLoss(c,armed);
        check(c.Fighter.Unarmed && c.Fighter.HipWeapon==null && c.Fighter.BackWeapon==null && c.Inventory==bag &&
              c.Fighter.CombatSpeed==armed.CombatSpeed && c.Fighter.DefenceBonus==armed.DefenceBonus &&
              armed.Weapon==blade,"temporary fists preserve pack, inventory and original loadout");
        hold.Restore();
        check(c.Fighter==armed && c.Fighter.Weapon==blade && !c.FistsDrawn,"grip returns on expiry");
        var again=new GripLoss(c,armed);
        var swapped=new Fighter(null,[]);
        c.Fighter=swapped;
        again.Restore();
        check(c.Fighter==swapped,"an inventory refresh during a hold wins");
    }
}
