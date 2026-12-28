using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation.Saving;

namespace FourGates;

// Inspect the same hooks that will run, before changing any data or installing patches.
static class Compatibility {
    const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
    internal static string? Optional(Type t)=>t.FullName switch {
        "FourGates.WindowPlacement+StatsPosition"=>"STA position memory",
        "FourGates.WindowPlacement+ArtsPosition"=>"ARTS position memory",
        "FourGates.OrderGoal"=>"extra job labels",
        _=>null
    };
    internal static IEnumerable<MethodBase> Early() {
        yield return AccessTools.Method(typeof(BuildingLayouts),"Items",[typeof(GameRecord),typeof(BuildingPlacement)]);
        yield return AccessTools.Method(typeof(TownBuildingBuilder),"MemberOf");
        yield return AccessTools.GetDeclaredMethods(typeof(ResidentHomes)).Single(m=>m.Name=="Assign" && m.GetParameters().Length==7);
        yield return AccessTools.Method(typeof(ResidentRuins),"Apply");
        yield return AccessTools.Method(typeof(SaveNavSeed),"Extract");
        yield return AccessTools.Method(typeof(SaveLoader),"Load");
    }
    internal static IEnumerable<MethodBase> Targets(Type type) {
        if(type.GetMethod("TargetMethods",Static) is {} many)
            return (IEnumerable<MethodBase>)many.Invoke(null,null)!;
        if(type.GetMethod("TargetMethod",Static) is {} one)
            return [(MethodBase)one.Invoke(null,null)!];
        var patch=type.GetCustomAttribute<HarmonyPatch>()!.info;
        return [AccessTools.Method(patch.declaringType,patch.methodName,patch.argumentTypes)];
    }
    internal static IEnumerable<FieldInfo> Bindings(Type t)=>t.GetFields(Static).Where(f=>
        f.IsInitOnly && (typeof(Delegate).IsAssignableFrom(f.FieldType) ||
        typeof(MethodInfo).IsAssignableFrom(f.FieldType) || typeof(PropertyInfo).IsAssignableFrom(f.FieldType) ||
        typeof(FieldInfo).IsAssignableFrom(f.FieldType)));
    internal static string Signature(MethodBase m)=>m.DeclaringType!.FullName+"."+(m.IsStatic?"static ":"")+m;

    internal static string[] Contract() {
        using var reader=new System.IO.StreamReader(typeof(Mod).Assembly.GetManifestResourceStream("MeitouHooks")!);
        return reader.ReadToEnd().Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries);
    }
    // There is no network flag or user override for these decisions. Only local
    // presentation may vary. A broken simulation binding must reject the mod.
    internal static List<Type> Inspect(Assembly assembly,string[] contract,Action<string> log) {
        var expected=contract.Select(line=>line.Split('|',2)).ToLookup(pair=>pair[0],pair=>pair[1],StringComparer.Ordinal);
        var plan=new List<Type>();
        var errors=new List<string>();
        void Match(string key,IEnumerable<string> found) {
            var actual=found.ToArray();
            if(actual.Length==0 || !actual.Order(StringComparer.Ordinal).SequenceEqual(expected[key].Order(StringComparer.Ordinal)))
                throw new MissingMethodException(key+" changed: "+string.Join(", ",expected[key].Except(actual).Concat(actual.Except(expected[key]))));
        }
        try { Match("early",Early().Select(Signature)); }
        catch(Exception e) { errors.Add("housing/save loading: "+e.GetBaseException().Message); }
        var types=assembly.GetTypes();
        foreach(var type in types) {
            string key=type.FullName!;
            try {
                // Force delegate/field binding now, including hooks otherwise
                // first used during a spar, treatment, delivery or siege.
                foreach(var f in Bindings(type)) {
                    var value=f.GetValue(null);
                    if(value==null && key=="FourGates.RealmHud" && f.Name=="draw") {
                        log("Disabled extra character labels - DrawText unavailable.");
                        continue;
                    }
                    if(value==null) throw new MissingMemberException(key,f.Name);
                    if(value is MemberInfo member)
                        Match(key+"#"+f.Name,[member.DeclaringType!.FullName+"."+member]);
                }
                if(!type.IsDefined(typeof(HarmonyPatch),false)) continue;
                var targets=Targets(type).ToArray();
                if(targets.Any(m=>m==null)) throw new MissingMethodException(string.Join(", ",expected[key]));
                Match(key,targets.Select(Signature));
                foreach(var field in type.GetMethods(Static).SelectMany(m=>m.GetParameters())
                    .Where(p=>p.Name?.StartsWith("___",StringComparison.Ordinal)==true))
                    foreach(var target in targets) {
                        string name=field.Name![3..];
                        var actual=AccessTools.Field(target.DeclaringType,name);
                        var need=field.ParameterType;
                        if(actual==null || !(need.IsByRef?need.GetElementType()==actual.FieldType:need.IsAssignableFrom(actual.FieldType)))
                            throw new MissingFieldException(target.DeclaringType!.FullName,name);
                    }
                plan.Add(type);
            } catch(Exception e) {
                string why=key+": "+e.GetBaseException().Message;
                if(Optional(type) is {} feature) log("Disabled "+feature+" - "+why);
                else errors.Add(why);
            }
        }
        if(errors.Count!=0) throw new InvalidOperationException("Martial World requires compatible Meitou hooks. "+
            "Do not overwrite your save with the mod disabled. "+string.Join(" | ",errors));
        return plan;
    }

    static readonly Lazy<List<Type>> Startup=new(()=>Inspect(typeof(Mod).Assembly,Contract(),
        message=>Console.WriteLine("mod       fourgates: "+message)));
    internal static void Verify(Action<string> log) {
        var plan=Startup.Value;
        log($"Compatibility checks passed for {plan.Count} patch classes on Meitou {typeof(Meitou.Modding.ModHost).Assembly.GetName().Version}.");
    }
    internal static void Install(Harmony owner,Action<string> log) {
        foreach(var type in Startup.Value) {
            try { owner.CreateClassProcessor(type).Patch(); }
            catch(Exception e) when(Optional(type)!=null) {
                log("Disabled "+Optional(type)+" - "+e.GetBaseException().Message);
            }
        }
    }

    // Only for local draw calls. Never continue after a simulation error.
    internal static Action<T> Cosmetic<T>(string name,Action<T> draw,Action<string> log) {
        bool disabled=false;
        return frame=>{
            if(disabled) return;
            try { draw(frame); }
            catch(Exception e) when(e.GetBaseException() is MissingMemberException or TypeLoadException or MethodAccessException) {
                disabled=true;
                log("Disabled "+name+" - "+e.GetBaseException().Message);
            }
        };
    }
}
