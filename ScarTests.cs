using System;
using System.IO;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace FourGates;
static class ScarTests {
    internal static void Run(GameDatabase db,Action<bool,string> check) {
        var wounded=new Disciple{Opened=4,Severed=1,Injury=2};
        check(wounded.HealthNotice().label=="Damaged Meridian" && wounded.HealthNotice().tip!.Contains("Clarity pill"),"scar and treatment on HUD");
        check(RealmHud.Replaceable("Wounded") && !RealmHud.Replaceable("Bleeding") && !RealmHud.Replaceable("Dying"),"preserve urgent native warnings");
        wounded.Severed=0;
        check(wounded.HealthNotice().label=="Internal Injury","repaired channel clears header");
        var d=new Disciple{Opened=4,Nature=11};
        for(int i=1;i<=100;i++) { d.Attempts=i; d.RiskScars(); }
        check(d.SoundChannels==4 && d.DantianDamage==0,"first realm protected");
        d.Rank=2;
        int initial=d.Capacity;
        bool found=false;
        for(int i=1;i<=1000 && !found;i++) {
            var first=new Disciple{Rank=2,Opened=4,Attempts=i};
            if(first.RiskScars().Contains("severed")) {
                var replay=new Disciple{Rank=2,Opened=4,Attempts=i};
                replay.RiskScars();
                found=first.SoundChannels==3 && replay.SoundChannels==3 && first.Capacity==initial-2;
            }
        }
        check(found,"latest channel severed and repeatable on reload");
        d.Qi=initial; d.Stage=1; d.Experience=17; d.Learned=1; d.Uses[0]=42;
        for(int i=1;i<=1000 && d.DantianDamage<3;i++) {
            d.Attempts=i;
            d.RiskScars();
        }
        check(d.DantianDamage==3 && d.Capacity==0 && d.Qi==0,"Dantian destruction");
        check(d.Rank==0 && d.Stage==0 && d.Experience==0 && d.SoundChannels==0 &&
            d.Learned==1 && d.Uses[0]==42,"shatter clears cultivation and preserves study");
        d.Meditate(false,false);
        check(d.Qi==0 && d.Capacity==0,"ordinary meditation cannot repair");
        d.Severed=2;
        using var save=new MemoryStream();
        d.WriteHeritage(new BinaryWriter(save)); save.Position=0;
        var restored=new Disciple{Opened=4};
        restored.ReadHeritage(new BinaryReader(save));
        check(restored.DantianDamage==3 && restored.SoundChannels==0 && restored.Severed==2,"lasting injuries saved");
        save.Position=0;
        bool rejected=false;
        try {new Disciple().ReadHeritage(new BinaryReader(save));}
        catch(InvalidDataException) { rejected=true; }
        check(rejected,"more severed channels than opened rejected");
        var factions=new[]{new FactionData{Id="player",Name="School"}};
        var data=new PopulationData{Db=db,Sites=[],Factions=factions,PlayerFaction=0,Relations=FactionRelations.Build(factions)};
        var bag=new Inventory();
        void Add(int i,int count=1)=>bag.Add(data.Items.Create(Path.MedicineId(i),count)!);
        Add(2); Add(3); Add(4); Add(1,2);
        int Remaining()=>bag.All().Sum(i=>i.Quantity);
        Path.RepairScars(bag,d);
        check(d.DantianDamage==3 && Remaining()==5,"bath cannot restore shattered Dantian or consume items");
        d=new Disciple{Rank=2,Opened=4,Severed=1,Nature=11,DantianDamage=2};
        Path.RepairScars(bag,d);
        check(d.DantianDamage==1 && d.Severed==1 && Remaining()==2 && bag.All().All(i=>i.Record==Path.MedicineId(1)),"bath prefers pill and Dantian");
        Add(2); Add(3);
        Path.RepairScars(bag,d);
        check(d.DantianDamage==0 && d.Severed==1 && Remaining()==0,"roots substitute for pill");
        Add(2); Add(3); Add(1);
        Path.RepairScars(bag,d);
        check(d.Severed==1 && Remaining()==3,"incomplete bath spends nothing");
        Add(1);
        Path.RepairScars(bag,d);
        check(d.Severed==0 && Remaining()==0,"root bath repairs meridian");
        check(d.Capacity==initial && d.Qi==0 && d.SoundChannels==4,"restores potential only");
    }
}
