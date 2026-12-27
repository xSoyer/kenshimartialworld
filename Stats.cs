using System;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Game.Host;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Kit;
using Meitou.Simulation;

namespace FourGates;

// Copy only the selected character. ARTS reads the same per-seat snapshot as the HUD.
sealed record MartialRecord(CharacterId Who,string Summary,string[] Cultivation,string[] Combat,string[] Aptitude,string[] Social,string[] Titles,SectSheet Sect);

sealed partial class Path
{
    internal MartialRecord? RecordFor(World w,CharacterId id) {
        if(!Player(w,id) || w.Characters.Cold(id.Slot) is not {Animal:null,Stats:{} stats} c ||
            c.Fighter?.IsAnimal==true) return null;
        var d=Trained(w,id)??Create(w,id);
        bool machine=c.Race?.IsRobot==true;
        int help=MasterRelief(w,id,d);
        int art=d.DantianDamage==3?-1:d.Equipped;
        return new(id,$"{d.Realm}      Qi  {Journal.Amount(d.VisibleQi)} / {d.Capacity}      Combat XP  {d.ProgressText} / {d.Required}",
            new[]{machine?"ARTIFICIAL DANTIAN":"CULTIVATION", $"Purity   {d.Purity}%     Internal injury   {d.Injury}",
                machine?$"Circuits   {d.SoundChannels} / 20     Core damage   {d.DantianDamage}/3":$"Meridians   {d.SoundChannels} / 20     Dantian wounds   {d.DantianDamage}/3",
                $"Known arts   {d.Knowledge} / {d.Rank}",
                d.DantianDamage==2?"Another Dantian wound is permanent":d.Complete?"Final stage":$"Breakthrough success   {100-d.Risk+help}%"+(help>0?$" (master +{help})":""),
                d.Injury>0 && machine && d.DantianDamage<3?"Meditate or repair with Robotics 25+":d.NextStep.Replace("|"," / "),
                d.Teacher==0?"No master":"Master   "+d.Master},
            new[]{"MARTIAL TRAINING",$"Realm bonus   +{Realm.Points(d):0.#}     Qi   {d.Flow}",
                d.DantianDamage==3?"Battle Arts disabled":art<0?"No Battle Art":$"{d.Worn} equipped / {d.ActiveArt.Name}",
                d.DantianDamage==3?"Dantian shattered":art<0?d.Rank==0?"Reach Third-rate to learn an art":"Choose an art in ARTS":d.Mastery(art)+(art==Design.Slot?"   "+d.ActiveArt.Details(d.Level(art),stats):""),
                art<0?"":art!=Design.Slot?d.ActiveArt.Details(d.Level(art),stats):d.WrongWeapon?"Inactive / requires "+d.ActiveArt.Label:d.Signature!.Core(d.Level(art)),
                d.Standing>0?d.Sect:"Wanderer",d.Standing>0?d.Office+" / "+d.MeritSummary:""},
            new[]{"APTITUDE",(machine?"Frame   ":"Constitution   ")+d.Constitution,
                $"Martial talent   {d.Trait(0)}     Qi affinity   {d.Trait(1)}",
                (machine?"Construction":"Physique")+$"   {d.Trait(2)}     Comprehension   {d.Trait(3)}",
                machine?$"Circuits   {d.Trait(4)}     Core   {d.Trait(5)}":$"Meridians   {d.Trait(4)}     Dantian   {d.Trait(5)}",
                "Favoured art   "+Art.All[d.Favoured].Name,d.NatureEffect,d.ClinicalStatus(w.GameHours)},
            JianghuView(w,id,d),LegendView(w,d),SectRecord(w,id,d));
    }
}

// UI drafts belong to the native creation session. Only SendEdits commits them,
// after the "untouched squad members" confirmation has been accepted.
static partial class RealmHud
{
    internal static Action<SimCommand>? SubmitBirth;
    internal sealed class Rolls {
        readonly System.Collections.Generic.Dictionary<CharacterId,Disciple> profiles=new();
        public Disciple Get(CharacterId id,bool roll=false) {
            if(!profiles.TryGetValue(id,out var d)) profiles[id]=d=new Disciple();
            if(roll || d.Nature==0) {
                ulong old=d.Nature;
                do d.Nature=Rng.Mix((ulong)Random.Shared.NextInt64()); while(d.Nature==0 || old==d.Nature);
            }
            return d;
        }
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object,Rolls> drafts=new();
    static readonly Type editor=typeof(UiRegistration).Assembly.GetType("Meitou.Game.Editor.CharacterEditorPanel",true)!;
    static readonly MethodInfo sendEdits=AccessTools.Method(editor,"SendEdits");
    static readonly Type sheet=sendEdits.GetParameters()[0].ParameterType;
    static readonly MethodInfo kind=AccessTools.PropertyGetter(sheet,"Kind");
    static readonly MethodInfo current=AccessTools.PropertyGetter(sheet,"Current");
    static readonly MethodInfo members=AccessTools.PropertyGetter(sheet,"Characters");
    static readonly MethodInfo animals=AccessTools.PropertyGetter(sheet,"Animals");
    static bool Creating(object session)=>kind.Invoke(session,null) is Meitou.Simulation.Editing.EditKind.Creation;
    [HarmonyPatch]
    static class CommitAptitude {
        static MethodBase TargetMethod()=>sendEdits;
        static void Postfix(object __0,long __1) {
            if(!Creating(__0) || !drafts.TryGetValue(__0,out var list)) return;
            var pets=(System.Collections.Generic.IReadOnlySet<CharacterId>)animals.Invoke(__0,null)!;
            foreach(var id in (System.Collections.Generic.IReadOnlyList<CharacterId>)members.Invoke(__0,null)!)
                if(!pets.Contains(id)) SubmitBirth?.Invoke(new Intent(id,Move.Birth,0){Tick=__1,Nature=list.Get(id).Nature});
            drafts.Remove(__0);
        }
    }
    [HarmonyPatch]
    static class CreationCard {
        static MethodBase TargetMethod()=>AccessTools.Method(typeof(UiRegistration).Assembly.GetType(
            "Meitou.Game.Ui.Hud.MeitouCharacterEditor",true)!,"DrawRaceInfoCards");
        static readonly MethodInfo well=AccessTools.Method(canvasType,"Well");
        static readonly string[] names={"Martial talent","Qi affinity","Physique","Comprehension","Meridians","Dantian"};
        static void Prefix(object __0,object __3,ref UiRect __5,float __6) {
            if(!Creating(__3)) return;
            var id=(CharacterId)current.Invoke(__3,null)!;
            var list=drafts.GetValue(__3,_=>new Rolls());
            var a=__5;
            float s=Math.Min(__6,Math.Min(a.Width/277f,a.Height/170f));
            if(s<=0) return;
            var pen=renderer.Invoke(__0,null)!;
            var ink=(UiTokens)tokens.Invoke(__0,null)!;
            well.Invoke(__0,new object[]{a with {Height=134*s},-1f});
            float half=(a.Width-16*s)/2;
            void Label(string text,float x,float y,float width,bool gold=false) {
                float size=12*s;
                string value=(string)fit.Invoke(pen,new object[]{text,width,size,0f,false})!;
                draw.Invoke(pen,new object[]{value,a.X+x,a.Y+y*s,size,gold?ink.Good:ink.PaperLight,0f,false});
            }
            bool click=Dock.Button(__0,0x4647524F4C4CUL,
                new UiRect(a.X+a.Width-94*s,a.Y+5*s,88*s,25*s),"Reroll",false,false,false,12f,true,null);
            var d=list.Get(id,click);
            Label("APTITUDE    1 - 5",9*s,10,a.Width-108*s,true);
            for(int i=0;i<6;i++) {
                float x=8*s+i%2*half;
                int y=34+19*(i/2);
                Label(names[i],x,y,half-24*s);
                Label(d.Trait(i).ToString(),x+half-19*s,y,18*s,true);
            }
            Label("Constitution   "+d.Constitution,8*s,93,a.Width-16*s);
            Label("Favoured art   "+Art.All[d.Favoured].Name,8*s,111,a.Width-16*s);
            __5=a with {Y=a.Y+141*s,Height=a.Height-141*s};
        }
    }
}
