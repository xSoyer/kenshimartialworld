using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Game.Ui;

namespace FourGates;

// Use 0.53's column measurements so ARTS stays above WIKI, MEDITATE follows
// SNEAK and the game's other mod rows still have their own hit rectangles.
static class Dock
{
    internal static Journal? Live;
    static Type Ui(string name)=>typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui."+name,true)!;
    static MethodBase Target(string name)=>AccessTools.Method(Ui("Hud.CommandDock"),name);
    static readonly MethodInfo forged=AccessTools.Method(Ui("Kit.KitCanvas"),"ForgedButton");
    internal static bool Button(object canvas,ulong id,UiRect bounds,string label,bool selected,bool danger,
        bool disabled,float size,bool uppercase,string? tip)=>
        forged.Invoke(canvas,new object?[]{id,bounds,label,selected,danger,disabled,size,uppercase,tip,false}) is true;
    static readonly PropertyInfo input=AccessTools.Property(Ui("Kit.KitCanvas"),"Input");
    static readonly PropertyInfo shift=AccessTools.Property(Ui("Kit.KitInput"),"ShiftHeld");
    static readonly MethodInfo stance=AccessTools.Method(Ui("Kit.KitCanvas"),"StanceToggle");
    internal static UiRect Arts(float x,float top,float width,float height,float gap)=>new(x,top-height-gap,width,height);
    internal static UiRect Meditate(float x,float top,float width,float height)=>new(x,top,width,height);
    static UiRect Wiki(UiRect r,float s)=>r with {Y=r.Y+r.Height+4*s};

    // Faithful builds a fresh list from its cached MyGUI layout. Reserve one
    // row in each visible column before the host arranges mod contributions.
    internal static UiRect ReserveRow(List<UiControl> hud,string first,string last,bool aheadOfLast) {
        int start=hud.FindIndex(c=>c.Name==first),end=hud.FindIndex(c=>c.Name==last);
        if(start<0 || end<0) return default;
        var top=hud[start].Bounds;
        var bottom=hud[end].Bounds;
        int rows=aheadOfLast?6:7;
        float step=(bottom.Y-top.Y)/(rows-1);
        if(step<=0 || top.Width<=0 || Math.Abs(top.X-bottom.X)>2) return default;
        float pitch=(bottom.Y+bottom.Height-top.Y)/(rows+1);
        float height=pitch*Math.Clamp(top.Height/step,.8f,.97f);
        UiRect Row(int index)=>top with {Y=top.Y+pitch*index,Height=height};
        for(int i=0;i<hud.Count;i++) {
            var c=hud[i]; var b=c.Bounds;
            if(!c.Name.StartsWith(aheadOfLast?"Shortcut":"Orders",StringComparison.Ordinal) ||
                !c.Name.EndsWith("Button",StringComparison.Ordinal) || Math.Abs(b.X-top.X)>2 ||
                b.Y<top.Y || b.Y>bottom.Y) continue;
            int index=(int)Math.Round((b.Y-top.Y)/step);
            var dest=Row(i==end&&aheadOfLast?rows:index);
            hud[i]=c with {Bounds=dest,Clip=c.Clip==b?dest:c.Clip};
        }
        return Row(aheadOfLast?rows-1:rows);
    }
    [HarmonyPatch]
    static class Faithful {
        static MethodBase TargetMethod()=>AccessTools.Method(typeof(UiRegistration).Assembly.GetType("Meitou.Game.PlayerInterface",true)!,"ArrangeHud");
        static void Postfix(List<UiControl> __result) {
            if(Live is not {} book) return;
            book.ClassicArts=ReserveRow(__result,"ShortcutInventoryButton","ShortcutHelpButton",true);
            book.ClassicMeditate=ReserveRow(__result,"OrdersBlockButton","OrdersSneakButton",false);
        }
    }

    // Reserve a row in the native sizing pass. Draw at the mod insertion
    // point using the exact x/top, width, height and gap supplied by the host.
    // The stock registration API has static tooltips and no Shift-job input.
    static IEnumerable<CodeInstruction> Column(IEnumerable<CodeInstruction> instructions,bool nav) {
        var code=instructions.ToList();
        var buttons=Ui("Hud.DockButtons");
        int rows=code.FindIndex(c=>c.Calls(AccessTools.Method(buttons,"Rows")));
        int draw=code.FindIndex(c=>c.Calls(AccessTools.Method(buttons,"Draw")));
        if(rows<0 || draw<rows+6 || !code.Skip(draw-4).Take(4).All(c=>c.IsLdloc()))
            throw new InvalidOperationException("Unsupported Meitou dock rows");
        // Leave the original x on the stack, substitute our returned top.
        code.InsertRange(draw-4,new CodeInstruction[]{
            new(OpCodes.Dup),code[draw-4].Clone(),code[draw-3].Clone(),
            code[draw-2].Clone(),code[draw-1].Clone(),new(OpCodes.Ldarg_0),
            CodeInstruction.Call(typeof(Dock),nav?nameof(DrawArts):nameof(DrawMeditate))
        });
        code.RemoveAt(draw-4+7);
        code.InsertRange(rows+1,new CodeInstruction[]{new(OpCodes.Ldc_I4_1),new(OpCodes.Add)});
        if(nav) {
            int wiki=code.FindIndex(c=>c.operand as string=="WIKI");
            if(wiki<1 || code[wiki-1].opcode!=OpCodes.Newobj)
                throw new InvalidOperationException("Unsupported Meitou Wiki button");
            code.Insert(wiki,new CodeInstruction(OpCodes.Ldarg_3));
            code.Insert(wiki+1,CodeInstruction.Call(typeof(Dock),nameof(Wiki)));
        }
        return code;
    }
    static float DrawArts(float x,float top,float width,float height,float gap,object canvas) {
        if(Live is {} j && Button(canvas,0x464741525453UL,Arts(x,top,width,height,gap),"ARTS",j.Open,false,!(j.Available || j.GroupJob),
            12f,true,j.GroupJob?"Set combat priorities, Qi use and meditation jobs for the selection":"Martial Arts (Ctrl+K)") && (j.Available || j.GroupJob)) j.Toggle();
        return top+height+gap;
    }
    static float DrawMeditate(float x,float top,float width,float height,float gap,object canvas) {
        if(Live is {} j && stance.Invoke(canvas,new object[]{0x46474D4544UL,Meditate(x,top,width,height),j.GroupJob?"MEDITATE JOB":"MEDITATE",j.Sitting,!(j.CanMeditate || j.GroupJob),
            j.MeditationTip}) is true
            && (j.CanMeditate || j.GroupJob)) j.Meditate(shift.GetValue(input.GetValue(canvas)) is true);
        return top+height+gap;
    }

    [HarmonyPatch]
    static class Navigation {
        static MethodBase TargetMethod()=>Target("DrawNavColumn");
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)=>Column(instructions,true);
    }

    [HarmonyPatch]
    static class Stances {
        static MethodBase TargetMethod()=>Target("DrawStancesColumn");
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)=>Column(instructions,false);
    }

    [HarmonyPatch]
    static class Refresh
    {
        static MethodBase TargetMethod()=>Target("Draw");
        // The native cache key doesn't include meditation or journal state.
        static void Prefix(ref bool cacheAllowed)=>cacheAllowed=false;
    }
}
