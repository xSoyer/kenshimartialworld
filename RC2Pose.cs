using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Meitou.Data.Characters;
using Meitou.Modding;
using Meitou.Simulation;

namespace FourGates;

// RC2 RightPunchKeys and ThrustKeys are Ogre local rotations relative to bind.
// Rebuild derived rotations for the current race. Keep body proportions, gear
// attachments and the engine's own root displacement and ragdoll ownership.
sealed class RC2Pose : IPoseModifier
{
    readonly record struct Key(float At,Quaternion Q,float Height);
    readonly Dictionary<string,Dictionary<string,Key[]>> clips=new(StringComparer.OrdinalIgnoreCase);
    sealed record Frame(long Key,Dictionary<string,Key[]> Tracks,float Time,bool Thrust);
    volatile Frame? frame;
    public RC2Pose() {
        using var stream=typeof(RC2Pose).Assembly.GetManifestResourceStream("RC2.keys")!;
        using var r=new BinaryReader(stream);
        while(stream.Position<stream.Length) {
            var tracks=clips[r.ReadString()]=new(StringComparer.OrdinalIgnoreCase);
            r.ReadSingle();
            int count=r.ReadInt32();
            for(int i=0;i<count;i++) {
                var keys=tracks[r.ReadString()]=new Key[r.ReadInt32()];
                for(int j=0;j<keys.Length;j++)
                    keys[j]=new(r.ReadSingle(),new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),r.ReadSingle());
            }
        }
    }
    public void Update(CharacterId id,Feedback? cue) {
        frame=cue is { } c && c.Who==id && c.Clip!=null && clips.TryGetValue(c.Clip,out var tracks)
            ? new((((long)id.Slot<<32)|(uint)id.Generation)+1,tracks,c.Progress,c.Clip=="thrust") : null;
    }
    public bool NeedsRepose(long characterKey)=>frame?.Key==(characterKey & 0x00ffffffffffffffL);
    public BonePose? ResolveBonePose(in PoseModifierContext context,BonePose? current) {
        var state=frame;
        if(current!=null || state==null || context.IsPortrait || state.Key!=(context.CharacterKey & 0x00ffffffffffffffL)) return current;
        var rig=context.Rig;
        if(rig.Handle("Bip01 Pelvis")==null) return current;
        var pose=new BonePose(rig.BoneCount){Weight=Math.Clamp(Math.Min(state.Time,1-state.Time)*8,0,1)};
        foreach(int h in rig.Order) {
            if(rig.ByHandle[h] is not {} b) continue;
            int parent=rig.Parent[h];
            Quaternion q=b.Orientation;
            if(state.Tracks.TryGetValue(b.Name,out var keys)) {
                int k=1;
                while(k<keys.Length && keys[k].At<state.Time) k++;
                var a=keys[k-1]; var z=keys[Math.Min(k,keys.Length-1)];
                float u=Math.Clamp((state.Time-a.At)/Math.Max(.00001f,z.At-a.At),0,1);
                q=Quaternion.Normalize(q*Quaternion.Slerp(a.Q,z.Q,u));
                pose.Set[h]=true;
                if(parent<0) pose.Position[h]=b.Position+Vector3.UnitY*(a.Height+(z.Height-a.Height)*u);
            }
            pose.Rotation[h]=parent<0?q:pose.Rotation[parent]*q;
        }
        // Kenshi attaches the mesh to Prop2. Its long axis is local +Y.
        // The original clip aims the wrist instead, which leaves a guard-pose
        // offset on the prop. Ease the attachment into line at full extension.
        if(state.Thrust && rig.Handle("Bip01 Prop2") is int prop && pose.Set[prop]) {
            var rotation=pose.Rotation[prop];
            var axis=Vector3.Transform(Vector3.UnitY,rotation);
            var correction=new Quaternion(Vector3.Cross(axis,Vector3.UnitZ),1+axis.Z);
            if(correction.LengthSquared()>1e-5f) {
                float blend=Math.Clamp(1-MathF.Abs(state.Time-.48f/.95f)*3,0,1);
                pose.Rotation[prop]=Quaternion.Slerp(rotation,Quaternion.Normalize(correction*rotation),blend);
            }
        }
        return pose;
    }
}
