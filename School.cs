using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;

using S=Meitou.Data.Gameplay.Bodies.StatsEnumerated;
namespace FourGates;

sealed record Art(string Name, StatsEnumerated Stat, string Label, int Max,S Extra,string ExtraName,int ExtraMax,int AttackMax,int BlockMax,string Resource, int Count,int Tier=0)
{
    public const string Book="16855-nodes_otto1.mod", Ancient="43953-rebirth.mod", Engineering="43951-rebirth.mod";
    const string Key="fourgates.battleart";
    // Keep the best contribution in full. Only overlapping bonuses compete.
    internal static float Combined(int total,int best) {
        int rest=total-best;
        return best+rest*12f/(36+rest);
    }
    public static readonly Art[] All={
        new("Willow Blade",S.MeleeAttack,"Attack",9,S.Dexterity,"Dex",12,7,0,Book,2),
        new("Empty Palm",S.MartialArts,"Unarmed",15,S.Dodge,"Dodge",5,0,0,Book,2),
        new("Swallow Step",S.Dexterity,"Dex",30,S.MeleeAttack,"Attack",3,10,0,Ancient,1),
        new("Still Water",S.MeleeDefence,"Defence",13,S.MeleeAttack,"Attack",0,0,14,Ancient,1),
        new("Mountain Root",S.Toughness,"Toughness",17,S.MeleeAttack,"Attack",0,0,0,Engineering,1),
        new("Iron Bridge",S.Strength,"Strength",38,S.MeleeAttack,"Attack",3,9,0,Engineering,1)
    };
    static readonly int[] main={5,10,18,28,40}, secondary={0,5,10,15,20}, speed={3,6,10,16,22};
    int GradeFactor=>Resource==Book?100:Resource==Ancient?120:110;
    int Scale(int cap,int[] curve,int level)=>(int)Math.Round(cap*GradeFactor*curve[level]/(100d*curve[4]),MidpointRounding.AwayFromZero);
    public int Primary(int level)=>Count==0 && Max>0
        ? Math.Clamp(Scale(Max,main,level),level+1,Max-4+level)
        : Scale(Max,main,level);
    public int Secondary(int level)=>Scale(ExtraMax,secondary,level);
    public int AttackSpeed(int level)=>Count==0?AttackMax*(level+1)/5:Scale(AttackMax,speed,level);
    public int BlockSpeed(int level)=>Count==0?BlockMax*(level+1)/5:Scale(BlockMax,speed,level);
    internal const float Threshold=40f, Tail=.10f;
    internal static float Basis(float trained)=>trained<=Threshold?trained:Threshold+(trained-Threshold)*Tail;
    internal bool WeaponArt=>Tier>0 && Stat is S.Katanas or S.Sabres or S.Polearms or S.Hackers or S.HeavyWeapons or S.Blunt or S.MartialArts;
    internal int Band(CharacterStats stats,S? weapon)=>WeaponArt && weapon!=Stat ? -1 : (stats.Stored(Stat)>Threshold?1:0)|(stats.Stored(Extra)>Threshold?2:0)|
        (Tier==0?0:(stats.Stored(S.MeleeAttack)>Threshold?4:0)|(stats.Stored(S.MeleeDefence)>Threshold?8:0)|(stats.Stored(S.Toughness)>Threshold?16:0)|(Stat==S.MartialArts && stats.Stored(S.Dodge)>Threshold?32:0));
    internal bool Support {get;init;}
    internal (int attack,int defence,int toughness) Foundation(int level) {
        // Experimental. Preserve the original grade, saved training and weapon restrictions.
        if(Support || !WeaponArt) return (0,0,0);
        int Part(int cap)=>(Tier*cap*main[level]+100)/200;
        // Max grade, max mastery percentage budgets. Defending with a heavy
        // weapon is already highly effective in the native combat experiments.
        var (a,b,t)=Stat switch {
            S.Katanas => (6,4,2), S.Sabres => (4,6,2), S.Polearms => (5,5,2),
            S.Hackers => (6,3,3), S.HeavyWeapons => (5,3,4), S.Blunt => (4,4,3),
            S.MartialArts => (0,6,3), _ => (0,0,0)
        };
        return (Part(a),Part(b),Part(t));
    }
    static string Show(int percent,float raw)=>raw<=Threshold?$"+{percent}%":$"+{Basis(raw)*percent/100:0.##} pts";
    public string Details(int level,CharacterStats? stats)=>Count==0 && Max==0?$"{Label} +{AttackSpeed(level)+BlockSpeed(level)}%":$"{Label} {Show(Primary(level),stats?.Stored(Stat)??0)}"+
        (Secondary(level)>0?$"   {ExtraName} {Show(Secondary(level),stats?.Stored(Extra)??0)}":"")+
        (AttackMax>0?$"   Swing +{AttackSpeed(level)}%":"")+
        (BlockMax>0?$"   Block +{BlockSpeed(level)}%":"");
    internal int SchoolGrade {get;init;}
    internal int GradeIndex=>Count==0?SchoolGrade:Resource==Book?1:Resource==Ancient?3:2;
    public string Grade=>Disciplines.Label(GradeIndex);
    public string Cost => $"{Count} " + (Resource==Book?"Books":Resource==Ancient?"Ancient Science Book":"Engineering Research");
    public string Effect => $"{Name} ({Grade})";
    public static string Equipped(Disciple d) => d.Equipped<0 ? "No Battle Art" : $"{d.Worn}/{d.Rank} equipped   {d.ActiveArt.Name} / {d.Mastery(d.Equipped)}";

    public static void Apply(World w,CharacterId id,Disciple d)
    {
        if(w.Characters.Cold(id.Slot)?.Stats==null) return;
        var modifiers=w.Modifiers.ForCharacter(id);
        modifiers.RemoveAll(Key);
        var school=w.SystemOf<Path>();
        d.WrongWeapon=false;
        if(d.DantianDamage==3 || d.Equipped<0) { school?.Bands.Remove(id); return; }
        var cold=w.Characters.Cold(id.Slot)!;
        d.HeldSkill=cold.Fighter?.WeaponSkill;
        d.MasteryChanged=false;
        var bands=new List<(Art art,int band)>();
        var bonuses=new Dictionary<S,(int amount,int best,bool above)>();
        foreach(var entry in d.Loadout(true)){
            int band=entry.Art.Band(cold.Stats!,d.HeldSkill);
            if(bands.Count==0) d.WrongWeapon=band<0;
            bands.Add((entry.Art,band));
            if(band>=0) Accumulate(entry.Art,entry.Level,band);
        }
        if(school!=null) school.Bands[id]=bands;
        // Combine percentages before writing a single native modifier per stat.
        foreach(var (stat,(amount,best,above)) in bonuses){
            var target=ModifierTarget.Of(stat);
            float rate=Combined(amount,best)/100f;
            modifiers.Set(Key,target,ModifierOp.Scale,above?rate*Tail:rate);
            if(above) modifiers.Set(Key,target,ModifierOp.Add,Threshold*(1-Tail)*rate);
        }
        void Set(S stat,int percent,bool above){
            if(percent==0) return;
            var old=bonuses.GetValueOrDefault(stat);
            bonuses[stat]=(old.amount+percent,Math.Max(old.best,percent),above);
        }
        void Accumulate(Art art,int level,int band){
            if(art.Tier>0) {
                var (attack,defence,toughness)=art.Foundation(level);
                int total(S stat,int amount)=>amount+(art.Stat==stat?art.Primary(level):0);
                if(art.Stat==S.MartialArts) {
                    Set(S.MartialArts,art.Primary(level),(band&1)!=0);
                    Set(S.Dodge,defence,(band&32)!=0);
                    Set(S.Toughness,toughness,(band&16)!=0);
                    return;
                }
                Set(S.MeleeAttack,total(S.MeleeAttack,attack),(band&4)!=0);
                Set(S.MeleeDefence,total(S.MeleeDefence,defence),(band&8)!=0);
                Set(S.Toughness,total(S.Toughness,toughness),(band&16)!=0);
                if(art.Stat is S.MeleeAttack or S.MeleeDefence or S.Toughness) return;
            }
            Set(art.Stat,art.Primary(level),(band&1)!=0);
            Set(art.Extra,art.Secondary(level),(band&2)!=0);
        }
    }

    public static string Handle(World w,CharacterId id,Disciple d,Move action)
    {
        if(action==Move.NextArt) d.Page=(d.Page+1)%All.Length;
        var art=All[d.Page];
        int bit=1<<d.Page;
        bool learned=(d.Learned & bit)!=0;
        if(action==Move.Equip && learned) {
            d.MirrorUntil=0;
            if(!d.ToggleArt(d.Page)) return "Realm limit reached. Remove an equipped art first.";
            Apply(w,id,d);
            return Equipped(d);
        }
        string hint=!learned ? $"Study a physical manual. See TEC / Martial arts." :
            d.HasArt(d.Page) ? "Unequip in ARTS" : "Equip in ARTS";
        return $"{d.Page+1}/{All.Length} {art.Name} {art.Details(d.Level(d.Page),w.Characters.Cold(id.Slot)?.Stats)} | {hint}";
    }
}



