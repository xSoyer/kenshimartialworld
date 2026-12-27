using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using Meitou.Data.Characters;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Player;

namespace FourGates;

sealed class Meditation : IPoseModifier
{
    volatile (CharacterId Who,Vector3 Feet,bool Concealed,Vector2 Slope)[] active=[];
    readonly ConditionalWeakTable<SkeletonRig,Dictionary<(int,int),BonePose>> poses=new();
    public void Update((CharacterId,Vector3,bool,Vector2)[] sit)=>active=sit;
    public bool NeedsRepose(long characterKey) {
        long key=characterKey & 0x00ffffffffffffffL;
        foreach(var (id,_,_,_) in active)
            if((((long)id.Slot<<32)|(uint)id.Generation)+1==key) return true;
        return false;
    }
    public BonePose? ResolveBonePose(in PoseModifierContext context,BonePose? current) {
        if(current!=null || context.IsPortrait || !NeedsRepose(context.CharacterKey)) return current;
        var rig=context.Rig;
        if(rig.Handle("Bip01 Pelvis")==null || rig.Handle("Bip01 L Calf")==null || rig.Handle("Bip01 R Calf")==null) return current;
        var world=context.World;
        Vector2 slope=default;
        if(!context.IsInterior) foreach(var (id,_,_,gradient) in active) {
            if((((long)id.Slot<<32)|(uint)id.Generation)+1!=(context.CharacterKey & 0x00ffffffffffffffL)) continue;
            var v=Vector3.TransformNormal(new Vector3(gradient.X,0,gradient.Y),Matrix4x4.Transpose(world));
            slope=new Vector2(v.X,v.Z)/Math.Max(.01f,new Vector3(world.M11,world.M12,world.M13).Length());
            break;
        }
        int Step(float x)=>(int)Math.Clamp(MathF.Round(x*10),-5,5);
        var key=(Step(slope.X),Step(slope.Y));
        var cache=poses.GetOrCreateValue(rig);
        lock(cache) {
            if(!cache.TryGetValue(key,out var result))
                cache[key]=result=Build(rig,key.Item1*.1f,key.Item2*.1f);
            return result;
        }
    }
    // Bip01 long bones run along local X. Use the bend plane to set twist
    // so knees open outward and the soles turn under the opposite shins.
    static Quaternion Frame(Vector3 x,Vector3 z) {
        x=Vector3.Normalize(x);
        var y=Vector3.Normalize(Vector3.Cross(z,x));
        z=Vector3.Cross(x,y);
        return Quaternion.CreateFromRotationMatrix(new(
            x.X,x.Y,x.Z,0,y.X,y.Y,y.Z,0,z.X,z.Y,z.Z,0,0,0,0,1));
    }
    internal static BonePose Build(SkeletonRig rig,float dx=0,float dz=0) {
        var tilt=Quaternion.Normalize(new Quaternion(-dz,0,dx,1+MathF.Sqrt(1+dx*dx+dz*dz)));
        var pose=new BonePose(rig.BoneCount);
        foreach(int h in rig.Order) {
            if(rig.ByHandle[h] is not {} b || !b.Name.StartsWith("Bip01",StringComparison.Ordinal)) continue;
            pose.Set[h]=true;
            pose.Rotation[h]=Quaternion.Conjugate(rig.BindRotationInverse[h]);
            if(rig.Parent[h]<0) pose.Position[h]=new(0,1.48f-1.65f*dz,-1.65f);
        }
        void Set(string bone,Quaternion rotation) {
            if(rig.Handle("Bip01 "+bone) is int h) pose.Rotation[h]=bone=="Head"?rotation:tilt*rotation;
        }
        Set("Pelvis",Frame(Vector3.UnitY,-Vector3.UnitZ));
        Set("Head",Frame(new(0,1,.16f),-Vector3.UnitZ));
        foreach(int s in new[]{1,-1}) {
            string side=s==1?"L ":"R ";
            Vector3 thigh=new(.69f*s,.08f,.72f), shin=new(-.95f*s,s==1?.04f:-.17f,s==1?.41f:.21f);
            Set(side+"Thigh",Frame(thigh,shin));
            Set(side+"Calf",Frame(shin,-thigh));
            Set(side+"Foot",Frame(new(-s,-.22f,-.4f),new(s,.1f,-.6f)));
            // Shoulders stay level while knees follow the ground.
            Vector3 arm=new(.35f*s,-.9f,.19f);
            Vector3 wrist=new(.23f*s,-.33f+dx*s*.59f+dz*.72f,.94f);
            Set(side+"UpperArm",Quaternion.Conjugate(tilt)*Frame(arm,wrist));
            Set(side+"Forearm",Quaternion.Conjugate(tilt)*Frame(wrist,-arm));
            Set(side+"Hand",Frame(new(-.35f*s,-.1f,1),-Vector3.UnitY));
        }
        // Let digits and attachments follow the new wrist and ankle frames.
        foreach(int h in rig.Order) {
            string? name=rig.ByHandle[h]?.Name;
            if(name!=null && (name.Contains("Finger") || name.Contains("Toe") || name.Contains("Prop") ||
                name.Contains("Jaw") || name.Contains("Nub"))) pose.Set[h]=false;
        }
        return pose;
    }
}


sealed partial class Path {
    // Bucket only the current command pass. Different clients can give orders
    // to the same faction on the same tick and need separate replies.
    readonly List<(PlayerFaction Faction,int Seat,CharacterId Id,string Text)> squadReplies=new();
    readonly List<(CharacterId Id,string Text,double Qi,int Healed)> meditationResults=new();
    void SquadReply(World w,Intent cmd,string text) {
        if(QuickNotices.Recipient(w,cmd.Who) is {} faction)
            squadReplies.Add((faction,cmd.Seat,cmd.Who,text));
    }
    void ReportSquadOrders(World w) {
        if(squadReplies.Count==0) return;
        foreach(var orders in squadReplies.GroupBy(x=>(x.Faction,x.Seat))) {
            int count=orders.Select(x=>x.Id).Distinct().Count();
            if(count==1) {
                foreach(var row in orders) w.Feedback(row.Id,row.Text);
                continue;
            }
            var outcomes=orders.GroupBy(x=>x.Text).Select(g=>{
                int n=g.Select(x=>x.Id).Distinct().Count();
                return n==count?g.Key:$"{n}/{count} {g.Key}";
            });
            w.Post(orders.Key.Faction,count+" selected / "+string.Join(" / ",outcomes));
        }
        squadReplies.Clear();
    }
    void ReportMeditation(World w) {
        if(meditationResults.Count==0) return;
        foreach(var results in meditationResults.GroupBy(x=>QuickNotices.Recipient(w,x.Id))) {
            if(results.Key is not {} faction) continue;
            if(results.Count()==1) { w.Post(faction,results.First().Text); continue; }
            var message=results.Count()+" finished meditation.";
            double qi=results.Sum(x=>x.Qi);
            int healed=results.Sum(x=>x.Healed);
            if(Math.Abs(qi)>=.05) message+=FormattableString.Invariant($" Qi {qi:+0.#;-0.#;0} total.");
            if(healed!=0) message+=$" Internal injury {-healed:+0;-0;0} total.";
            w.Post(faction,message);
        }
        meditationResults.Clear();
    }
}

// Only immediate Four Gates command replies pass through here. World events,
// inventory confirmations and other mods keep their normal banner and log.
static class QuickNotices
{
    sealed class Burst {
        public long Start;
        public CharacterId Actor;
        public string? Last;
    }
    static readonly ConditionalWeakTable<PlayerFaction,Burst> bursts=new();
    internal static PlayerFaction? Recipient(World w,CharacterId id) =>
        w.Players.Factions.Count==1 ? w.Players.Factions[0] :
        w.Characters.IsAlive(id) && w.Characters.Cold(id.Slot) is {IsPlayer:true} c ? w.Players.Of(c.Faction) : null;

    internal static void Notify(this World w,CharacterId id,string text) {
        if(Recipient(w,id) is {} faction) w.Post(faction,text);
    }
    internal static void Announce(this World w,string text) {
        foreach(var faction in w.Players.Factions) if(faction.Exists || w.Players.Factions.Count==1) w.Post(faction,text);
    }
    internal static void BoutNews(this World w,CharacterId a,CharacterId b,string text) {
        var first=Recipient(w,a);
        if(first!=null) w.Post(first,text);
        if(Recipient(w,b) is {} other && other!=first) w.Post(other,text);
    }
    internal static bool Same(string a,string b) {
        const string lesson="The next lesson starts in ";
        return a==b || a.StartsWith(lesson,StringComparison.Ordinal) && b.StartsWith(lesson,StringComparison.Ordinal);
    }
    internal static void Feedback(this World w,CharacterId id,string text) {
        if(string.IsNullOrEmpty(text)) return;
        if(Recipient(w,id) is not {} faction) return;
        var burst=bursts.GetOrCreateValue(faction);
        // Elapsed simulation ticks keep output reproducible. A burst never
        // extends the hold just because a player clicked the button again.
        bool banner=burst.Last==null || w.Tick<burst.Start || (w.Tick-burst.Start)*w.TickSeconds>=4.5;
        if(!banner && burst.Actor==id && Same(burst.Last!,text)) return;
        burst.Actor=id;
        burst.Last=text;
        if(banner) {
            burst.Start=w.Tick;
            w.Post(faction,text);
        } else {
            string name=w.Characters.IsAlive(id)?w.Characters.NameOf(id):"";
            w.Said(string.IsNullOrEmpty(name)?"Four Gates":name,text,false,id,id);
        }
    }
}
