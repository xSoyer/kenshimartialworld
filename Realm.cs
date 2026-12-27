using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Data.Gameplay.Bodies;
using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;
namespace FourGates;

static class Realm
{
    internal static readonly S[] CombatStats={S.Strength,S.Dexterity,S.Toughness,S.Perception,S.MeleeAttack,S.MeleeDefence,
        S.MartialArts,S.Dodge,S.Katanas,S.Sabres,S.Hackers,S.HeavyWeapons,S.Blunt,S.Polearms,S.Crossbows,
        S.Turrets,S.FriendlyFire,S.MassCombat,S.Assassination,S.Athletics};
    internal static float Points(Disciple d)=>d.Policy==3 ? 0 : d.Rank*8f+d.Stage;
    // Bare strikes have a shallower realm curve in native combat. Armed
    // strikes already separate adjacent realms. Never change stored skills.
    internal static float Conditioning(Disciple attacker,Disciple defender,bool fists,float edge) {
        if(defender.Rank<=attacker.Rank || defender.Force<=0 || edge>=40) return 1;
        float gap=Math.Clamp((Points(defender)-Points(attacker))/8f,0,2);
        float reduction=fists ? Math.Min(.86f,.48f*gap) : .265f*Math.Max(0,gap-1);
        return 1-reduction*Math.Clamp(1-edge/40,0,1);
    }
    internal static float StrikeFactor(Disciple attacker,Disciple defender,bool fists,CharacterStats raw,CharacterStats guard) {
        float edge=fists ? raw.Stored(S.MartialArts)-guard.Stored(S.Dodge)
                         : raw.Stored(S.MeleeAttack)-guard.Stored(S.MeleeDefence);
        return Conditioning(attacker,defender,fists,edge);
    }
    // Each additional refinement is half a native skill point, never stored XP.
    internal static readonly (S stat,string label)[] Specialties={
        (S.Perception,"Perception"),(S.MeleeDefence,"Defence"),(S.Toughness,"Toughness"),(S.Dexterity,"Dexterity"),
        (S.MartialArts,"Martial Arts"),(S.MeleeAttack,"Attack"),(S.Athletics,"Athletics"),(S.Strength,"Strength"),
        (S.Blunt,"Blunt"),(S.Crossbows,"Crossbows"),(S.Katanas,"Katanas"),(S.HeavyWeapons,"Heavy Weapons"),
        (S.Sabres,"Sabres"),(S.Polearms,"Polearms"),(S.Hackers,"Hackers"),(S.MassCombat,"Mass Combat"),
        (S.Dodge,"Dodge"),(S.MartialArts,"Martial Arts"),(S.MeleeDefence,"Defence"),(S.MeleeAttack,"Attack")
    };
    internal static float Specialty(Disciple d,S stat) {
        float bonus=0;
        for(int i=0;i<20;i++)
            if(d.Sound(i) && Specialties[i].stat==stat) bonus+=(d.ChannelLevel(i)-1)*.5f;
        return bonus;
    }
    internal static void Apply(World w,CharacterId id,Disciple d)
    {
        if(w.Characters.Cold(id.Slot)?.Stats==null) return;
        var modifiers=w.Modifiers.ForCharacter(id);
        if(Points(d)==0) { modifiers.RemoveAll("fourgates.realm"); return; }
        foreach(var stat in CombatStats)
            modifiers.Set("fourgates.realm",ModifierTarget.Of(stat),ModifierOp.Add,Points(d)+Specialty(d,stat));
    }
}


sealed partial class Path : ICharacterLoadedObserver
{
    // The admission callback is read-only. Resolve the same generation at the next serial step.
    readonly List<CharacterId> arrivals=new();
    readonly HashSet<CharacterId> promoted=new();
    public void Loaded(World w,in CharacterLoaded notice)=>arrivals.Add(notice.Character);

    static void RefreshDress(World w,CharacterId id,Disciple d)
    {
        if(d.Rank>0 && w.Characters.Cold(id.Slot) is {IsPlayer:false} c && Places(w) is {} data &&
            SectDress.Dress(data,c,d.Rank,grade:d.NpcGrade)) CharacterRefresh.Refresh(data,c,CharacterRefreshKind.Equipment);
    }

    void RestoreFighter(World w,CharacterId id,Disciple d)
    {
        EconomyRestore(id,d);
        RefreshDress(w,id,d);
        Realm.Apply(w,id,d);
        Art.Apply(w,id,d);
    }

    internal static int InitialRank(CharacterCold c)
    {
        if(c.Stats is not {} s) return 0;
        float attack=Skill(c), defence=Math.Max(s.Stored(S.MeleeDefence),s.Stored(S.Dodge)), body=s.Stored(S.Toughness);
        float median=Math.Clamp(body,Math.Min(attack,defence),Math.Max(attack,defence));
        return median switch {>=100=>5,>=90=>4,>=75=>3,>=55=>2,>=30=>1,_=>0};
    }

    void Admit(World w)
    {
        foreach(var id in arrivals) {
            if(!w.Characters.IsAlive(id) || w.Characters.Cold(id.Slot) is not {Stats:not null} c) continue;
            if(c.IsPlayer) uniforms.Add(id);
            if(residents.ContainsKey(id)) continue;
            if(!c.LastingId.IsNone && students.TryGetValue(c.LastingId.Value,out var d)) {
                Track(w,id,c,d);
                if(d.Drill!="") trainees.Add(id);
                RestoreFighter(w,id,d);
                continue;
            }
            if(c.IsPlayer || c.Animal!=null || c.Fighter is not {IsAnimal:false}) continue;
            var key=w.LastingIds.GetOrGive(id);
            if(key.IsNone) continue;
            students[key.Value]=d=pending.Remove(id,out var prior)?prior:Create(w,id);
            Track(w,id,c,d);
            if(d.Rank>0 || d.Equipped>=0) RestoreFighter(w,id,d);
        }
        arrivals.Clear();
    }

    internal Disciple? Trained(World w,CharacterId id)
    {
        var c=w.Characters.Cold(id.Slot);
        return c!=null && !c.LastingId.IsNone && students.TryGetValue(c.LastingId.Value,out var d)?d:null;
    }
}
