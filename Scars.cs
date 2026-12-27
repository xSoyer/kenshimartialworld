using System;
using System.IO;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Bodies;
using Meitou.Modding;

namespace FourGates;

sealed partial class Disciple {
    public int Severed, DantianDamage;
    public int SoundChannels=>DantianDamage==3?0:Opened-Severed;

    internal (string? label,string? tip) HealthNotice(bool machine=false) {
        if(DantianDamage>=3) return machine?("Shattered Core","The artificial Dantian is destroyed. Replacing a limb cannot restore cultivation."):("Shattered Dantian","Cultivation is permanently lost.");
        if(Severed>0 || DantianDamage>0) {
            string loss=Severed>0?Channels[ChannelAt(SoundChannels)]+" meridian damaged. Lost benefit: "+Meridian.Benefits[ChannelAt(SoundChannels)]+". ":"";
            if(DantianDamage>0) loss+=machine?"Core damage reduces Qi capacity. ":"Scarred Dantian reduces Qi capacity. ";
            return (Severed>0?"Damaged Meridian":machine?"Damaged Core":"Scarred Dantian",loss+
                "\nUse a Medicinal Bath with 1 Reedleaf tonic, 1 Root salve and either 1 Clarity pill or 2 Red mountain roots.");
        }
        return Injury>0?("Internal Injury",machine?"Qi circulation is disrupted. Meditate or have someone with Robotics 25+ repair mechanical wounds.":"Meditate or use Root salve to ease internal injuries."):(null,null);
    }

    void ShatterDantian() {
        Rank=Stage=Qi=Experience=twentieths=0; rematches.Clear(); others.Clear(); Equipped=-1;
    }

    // Use a separate roll from breakthrough failure, stable for the saved attempt.
    internal string RiskScars() {
        if(Rank==0 || DantianDamage==3) return "";
        var roll=Rng.Mix((Nature+(ulong)Attempts)^0x8B716DA57D042CE3UL)%100;
        string result;
        if(roll<8) {
            DantianDamage++;
            if(DantianDamage==3) {
                ShatterDantian();
                return " Dantian shattered permanently. Cultivation lost.";
            }
            result=" Dantian scarred. Seek a medicinal bath.";
        } else if(roll<20 && SoundChannels>0) {
            Severed++;
            result=" "+Channels[ChannelAt(SoundChannels)]+" severed. Seek a medicinal bath.";
        } else return "";
        Qi=Math.Min(Qi,Capacity);
        return result;
    }
    internal void WriteScars(BinaryWriter b) { b.Write(Severed); b.Write(DantianDamage); }
    internal void ReadScars(BinaryReader b) {
        Severed=b.ReadInt32(); DantianDamage=b.ReadInt32();
        if(Severed<0 || Severed>Opened || DantianDamage is <0 or >3)
            throw new InvalidDataException("Invalid lasting injuries");
        if(DantianDamage==3) ShatterDantian();
    }
    internal void HashScars(ref StateHasher h) { h.Add(Severed); h.Add(DantianDamage); }
}

sealed partial class Path {
    static readonly StatusEffect Toxin=new("fourgates.poison","Poisoned") {
        Tone=StatusEffectTone.Bad,Priority=20,Description="Poison drains qi. Use an antidote."};
    static readonly StatusEffect Wound=new("fourgates.injury","Internal injury") {
        Tone=StatusEffectTone.Bad,Priority=10,Description="Meditate or use a salve to recover."};
    static readonly StatusEffect Channel=new("fourgates.scar","Impaired circulation") {
        Tone=StatusEffectTone.Bad,Priority=8,Description="A severed channel impairs circulation. Seek a medicinal bath."};
    static readonly StatusEffect Scar=new("fourgates.dantian","Scarred Dantian") {
        Tone=StatusEffectTone.Bad,Priority=9,Description="Diminished qi capacity. Seek a medicinal bath."};
    static readonly StatusEffect Broken=new("fourgates.shattered","Shattered Dantian") {
        Tone=StatusEffectTone.Bad,Priority=12,Description="Cultivation is permanently lost."};
    internal static void RegisterConditions(ModContext context) {
        foreach(var effect in new[]{Toxin,Wound,Channel,Scar,Broken}) context.AddStatusEffect(effect);
    }
    // No duplicate penalties or healing. The saved martial profile is the source
    // of truth, including poison time that may have elapsed while unloaded.
    internal static void Conditions(World w,CharacterId id,Disciple d) {
        if(!w.Characters.IsAlive(id) || w.Characters.Cold(id.Slot)?.Stats is not {} stats) return;
        void Sync(StatusEffect effect,bool active) {
            if(active==(effect.On(stats)!=null)) return;
            if(active) effect.Apply(w,id,double.PositiveInfinity); else effect.Remove(w,id);
        }
        Sync(Wound,d.Injury>0);
        Sync(Channel,d.Severed>0);
        Sync(Scar,d.DantianDamage is 1 or 2);
        Sync(Broken,d.DantianDamage==3);
        var left=d.PoisonEnd-w.GameHours;
        var toxin=Toxin.On(stats);
        if(left<=0) {
            if(toxin!=null) Toxin.Remove(w,id);
        } else if(toxin==null || Math.Abs(toxin.Value.TicksLeft-left*World.SecondsPerGameHour/w.TickSeconds)>2)
            Toxin.Apply(w,id,left);
    }
    void ConditionTick(World w) {
        for(int slot=0;slot<w.Characters.HighWater;slot++) {
            if(!w.Characters.Next[slot].Alive) continue;
            var id=w.Characters.IdOf(slot);
            if(!Player(w,id) && (slot+w.Tick)%30!=0) continue;
            if(Trained(w,id) is {} d) {
                Conditions(w,id,d); HallMeal(w,id,d);
                if(d.Field.Kind is FieldDuty.CircuitRide or FieldDuty.Shield or FieldDuty.Scout &&
                   (slot+w.Tick)%30==0 && Fit(w,id) && w.Characters.Cold(slot) is {Departed:false,IsImprisoned:false} actor &&
                   actor.CarriedBy.IsNone && Places(w) is {} map) {
                    int site=map.TownAt(At(w,id)), before=d.Field.Count;
                    d.Field.Visit(site<0?"":map.Sites[site].Record.Id,(actor.Orders & Meitou.Simulation.Player.CharacterOrders.Sneak)!=0);
                    if(before!=d.Field.Count && Player(w,id)) w.Notify(id,d.Field.SpecialStatus);
                }
            }
        }
    }
    static string? ScarRequirements(Inventory bag,Disciple d) {
        if(d.DantianDamage==3) return "A shattered Dantian cannot be restored.";
        if(d.DantianDamage==0 && d.Severed==0) return "No lasting injuries.";
        bool pill=Units(bag,4)>0;
        if(Units(bag,2)<1 || Units(bag,3)<1 || (!pill && Units(bag,1)<2))
            return "Bath needs 1 tonic, 1 salve and either 1 Clarity pill or 2 Red mountain roots.";
        return null;
    }
    internal static string RepairScars(Inventory bag,Disciple d) {
        if(ScarRequirements(bag,d) is {} problem) return problem;
        UseUnits(bag,2); UseUnits(bag,3);
        return RestoreScar(d,bag);
    }
    static string RestoreScar(Disciple d,Inventory bag) {
        if(d.DantianDamage>=3) return Disciple.ShatteredNotice;
        if(d.DantianDamage==0 && d.Severed==0) return "No lasting injuries.";
        if(Units(bag,4)>0) UseUnits(bag,4);
        else if(Units(bag,1)>=2) UseUnits(bag,1,2);
        else return "Bath complete. Scar remains without a Clarity pill or two Red mountain roots.";
        if(d.DantianDamage>0) {
            d.DantianDamage--;
            return $"Medicinal bath. Remaining Dantian damage {d.DantianDamage}/3.";
        }
        d.Severed--;
        return "Medicinal bath. "+Disciple.Channels[d.ChannelAt(d.SoundChannels-1)]+" meridian restored.";
    }
}
