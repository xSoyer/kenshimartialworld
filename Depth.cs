using System;
using System.Linq;
using System.IO;
using Meitou.Simulation;
using Meitou.Simulation.Combat;

namespace FourGates;

sealed partial class Disciple
{
    // Method, technique priority and footwork are independent of the equipped arts.
    internal int Breath,TechniqueMode,FootworkMode;
    internal bool Elixir,FreeStep,FollowUp;
    internal int Special=>Nature==0?0:Nature%101==0?1:Nature%103==0?2:Nature%107==0?3:Nature%109==0?4:Nature%113==0?5:Nature%127==0?6:0;
    internal int FocusLevel(int index)=>Sound(index)?ChannelLevel(index):0;
    internal int MedicineBonus=>(Sound(3)?1+FocusLevel(3)/4:0)+(Special==4?2:0)+(Styles78.Benefit(this,"Medical")+2)/4;
    internal int Method=>(Npc || Breath==0)?(Injury>0 && Sound(7)?3:Sound(0) && Qi<Capacity/2?1:
        Purity<100 && Sound(4) && Risk>0?2:0):MeetsChannel(Depth.Needs[Breath])?Breath:0;
    internal int RecoveryGain=>1+(Sound(11)?1:0)+(Method==3?1:0);
    internal int RiskRelief=>(Enlightened?5:0)+(Sound(4)?2:0)+(Sound(18)?3:0)+(Special==3?4:0)+(Elixir?8:0);
    internal int QiCost(int cost)=>Math.Max(1,cost-(Sound(12)?1:0));
    internal float Incoming=>1-(Sound(15)?.03f:0)-(Special==1?.04f:0)-(Policy!=3 && Method==3?.04f:0);
    internal int SpeedChange(bool attack)=>FocusLevel(attack?5:1)/2+(Sound(attack?17:8)?3:0)-(Policy!=3 && Method==3 && attack?4:0);
    internal int Recovery(int seconds)=>Math.Max(1,seconds-(Sound(19)?1:0));
    internal bool HasSecond=>Loadout().Any(a=>a.Pages>=2 && a.Level>=2);
    internal void WriteDepth(BinaryWriter b) { b.Write(Breath); b.Write(TechniqueMode); b.Write(FootworkMode); b.Write(Elixir); }
    internal void ReadDepth(BinaryReader b) {
        Breath=b.ReadInt32(); TechniqueMode=b.ReadInt32(); FootworkMode=b.ReadInt32(); Elixir=b.ReadBoolean();
        if((uint)Breath>=Depth.Breaths.Length || (uint)TechniqueMode>=Depth.Priorities.Length ||
            (uint)FootworkMode>=Depth.Steps.Length)
            throw new InvalidDataException("Invalid breathing or footwork settings");
    }
    internal void HashDepth(ref StateHasher h) {
        h.Add(LastAttackForm); h.Add(LastDefenceForm); h.Add(LastOffensiveSecond); h.Add(LastDefensiveSecond);
        h.Add(FreeStep); h.Add(FollowUp); h.Add(Breath); h.Add(TechniqueMode); h.Add(FootworkMode); h.Add(Elixir);
    }
}

static class Depth
{
    internal static readonly string[] Breaths={"Even Breath","River Breath","Lamp Breath","Mountain Breath"};
    internal static readonly string[] BreathHints={"Standard Qi recovery","+3 base Qi per 30 min when rested","When rested, +1 purity and -3 base Qi per 30 min",
        "Heal 1 extra injury per 30 min, take 4% less damage, swing 4% slower"};
    internal static readonly int[] Needs={0,1,5,8};
    internal static readonly string[] Priorities={"Balanced","Primary only","Second only","Aggressive","Defensive"};
    internal static readonly string[] Second={"Willow Bind","Empty Vessel","Reed Feint","Still Pool","Rooted Palm","Bridge Lock"};
    internal static readonly string[] Effects={"cut +18%, ignore 10% armour","drain up to 8 qi, recover half",
        "deflect 25% of cut and pierce","take 35% less blunt damage","strike adds 25% blunt force","reduce all damage 18%"};
    internal static readonly int[] Costs={8,6,7,6,9,8};
    // Shared forms follow three schools of movement. Flowing and rooted
    // stances pull against each other, while a related form reduces cost.
    internal static readonly string[] Finish={"Split Reed","Breaking Wave","Silk Retreat","Empty Scabbard","Heel Stamp","Iron Mantle"};
    internal static readonly string[] FinishHints={"deep cut, add piercing","strike spent foe, +35% blunt",
        "sidestep piercing hits","turn a slash into blunt damage","crush with a heavy hit","brace against blunt force"};
    internal static readonly string[] Style={"Flowing","Close","Flowing","Close","Rooted","Rooted"};
    internal static int FinishCost(int form,int mask) {
        int pair=form switch {0=>2,1=>3,2=>0,3=>1,4=>5,_=>4};
        int opposed=form switch {0 or 2=>48,4 or 5=>5,_=>0};
        return 12-((mask&(1<<pair))!=0?2:0)+((mask&opposed)!=0?3:0);
    }
    internal static string FinishLine(int form)=>Style[form]+" / Perfection / "+Finish[form]+" / "+FinishHints[form];
    // Resolve by the learned text, including its weapon and form. Leaving a
    // school does not take its capstone away. No new serialized identifiers.
    internal sealed record Teaching(string Code,string Move,string Effect,bool Guard,int Partner) {
        internal string Summary=>"IV / "+Move+" / "+Effect;
        internal string Guide=>"+1 mastery on "+(Guard?"defence":"hits")+" / "+Art.All[Partner].Name+" saves 2 qi on IV";
        internal int Cost(int form,int mask)=>FinishCost(form,mask)
            +2-((mask&(1<<Partner))!=0?2:0);
    }
    static readonly Teaching[] teachings={
        new("court","Seal the Gate","brace against cuts, prime a riposte",true,5),
        new("sun","High Noon","heavy hit cracks armour",false,3),
        new("iron","Hold the Pass","brace against heavy blows",true,3),
        new("scroll","Ink Reversal","deflect thrusts and regain 4 qi",true,2),
        new("shadow","Hidden Thorn","cut adds piercing and bleed",false,1),
        new("reed","Bend in Rain","turn a slash aside on sound legs",true,3),
        new("chain","Break the Lock","palm drains qi or hits harder",false,4),
        new("wheel","Axle Turn","blunt strike drives through armour",false,1),
        new("mist","Vanish in Mist","evade blunt hits on sound legs",true,1),
        new("eclipse","Last Light","deep cut against a spent foe",false,1)
    };
    static readonly System.Collections.Generic.Dictionary<Design,Teaching> schools=
        teachings.ToDictionary(t=>Order.All.Single(o=>o.Code==t.Code).Signature);
    internal static Teaching? School(Design? design)=>design!=null && schools.TryGetValue(design,out var school)?school:null;
    internal static readonly string[] Steps={"Passing Swallow","Hare Escape","Wolf Pursuit"};
    internal static readonly int[] StepNeeds={0,7,11};
    internal static readonly int[] StepCosts={12,14,10};
    internal static readonly string[] StepHints={"Skiff evades, Dust pursues","auto flee +55% run / 3s","auto chase +35% combat / 6s"};
}

sealed partial class Path
{
    internal string[] DepthView(World w,CharacterId id,Disciple d) {
        if(d.DantianDamage>=3) return new[]{Disciple.ShatteredNotice,"Qi circulation has ceased.","Techniques and footwork are unavailable.","","Scar baths treat lesser wounds only.",""};
        var active=d.Loadout().Where(a=>a.Pages>=2 && d.Rule(a)!=5).ToArray();
        string art=active.Length switch {
            0=>"Equip an art with a technique",
            1=>Techniques.Names[active[0].Form]+" / "+Depth.Second[active[0].Form]+(active[0].Level>=2?"":" (Major required)"),
            _=>active.Select(a=>a.Form).Distinct().Count()+" forms / shared recovery"
        };
        string note=active.Length switch {
            0=>"No active technique",
            1=>Depth.Effects[active[0].Form]+" / "+d.QiCost(Depth.Costs[active[0].Form])+" qi",
            _=>active.Where(a=>a.Level>=2).Select(a=>a.Form).Distinct().Count()+" unlocked at Major or higher"
        };
        int mask=active.Aggregate(0,(bits,e)=>bits|(1<<e.Form));
        var finish=active.Where(e=>d.Rule(e)==1 && e.Level>=3 && e.Pages>=3).Select(e=>e.Form).Distinct()
            .Select(i=>Depth.Finish[i]+" "+d.QiCost(d.FinisherCost(i,Depth.FinishCost(i,mask)))).ToArray();
        var secret=active.Where(e=>d.Rule(e)==1 && e.Level>=4 && e.Pages>=4 && Depth.School(e.Design)!=null)
            .Select(e=>{ var s=Depth.School(e.Design)!; return s.Move+" "+d.QiCost(d.FinisherCost(e.Form,s.Cost(e.Form,mask))); }).ToArray();
        if(secret.Length>0) finish=secret;
        int m=d.Method,f=d.FootworkMode;
        return new[]{
            (d.Breath==0?"Auto / ":"")+Depth.Breaths[m]+" / "+Depth.BreathHints[m],
            Depth.Priorities[d.TechniqueMode]+" / "+art,
            "Second form / "+note,
            Depth.Steps[f]+" / "+Depth.StepHints[f]+" / "+d.QiCost(Depth.StepCosts[f])+" qi",
            d.DantianDamage>0 || d.Severed>0?"Scar bath / tonic + salve + clarity pill or two roots":"Bath / tonic + salve / restore qi and reduce injury",
            "Elixir / use from pack / "+(d.Elixir?"active":"next risk -8 points"),
            finish.Length==0?"At Perfection, Automatic enables a finishing move after a primary.":"Finish / qi   "+string.Join("   ",finish)
        };
    }
    internal string DepthAction(World w,CharacterId id,Disciple d,int action,string? bench=null) {
        if(d.DantianDamage>=3) return Disciple.ShatteredNotice;
        if(action==4 && bench!=null) return StartBathBed(w,id,d,bench);
        if(action==3) return UseStep(w,id,d,d.FootworkMode);
        if(!Quiet(w,id)) return "Stand still outside combat.";
        if(action==0) {
            int next=(d.Breath+1)%4;
            while(!d.MeetsChannel(Depth.Needs[next])) next=(next+1)%4;
            if(next==0 && d.Breath==0) return "Open Lung, Heart or Kidney first.";
            d.Breath=next;
            return next==0?"Automatic breathing adapts to Qi, injury and breakthrough risk.":Depth.Breaths[next]+" / "+Depth.BreathHints[next];
        }
        if(action==1) {
            d.TechniqueMode=(d.TechniqueMode+1)%3;
            return d.TechniqueMode==2 && !d.HasSecond?"Second only when unlocked. Reach Major Accomplishment.":Depth.Priorities[d.TechniqueMode];
        }
        if(action==2) {
            int next=(d.FootworkMode+1)%3;
            while(!d.MeetsChannel(Depth.StepNeeds[next])) next=(next+1)%3;
            if(next==0 && d.FootworkMode==0) return "Open Bladder or Gallbladder first.";
            d.FootworkMode=next;
            return Depth.Steps[next]+" / "+Depth.StepHints[next];
        }
        if(action==4) return StartDesk(w,id,d,0,bath:true);
        if(action!=5) return "Unknown training choice.";
        return "Queue a Breakthrough elixir at the Elixir Furnace or hall furnace. Right-click the finished dose.";
    }
}

