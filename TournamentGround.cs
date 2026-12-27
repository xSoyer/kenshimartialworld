using System;
using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;

namespace FourGates;

// Temporary festival dressing only. All participants stand on native outdoor navigation.
sealed record TournamentGround(int Meet,Vector3 Centre,Matrix4x4[] Mats,Matrix4x4[] Banners)
{
    internal static TournamentGround? Locate(IWalkability nav,int meet,Vector3 origin,float radius) {
        TournamentGround? fallback=null;
        for(int ring=0;ring<=10 && ring*26<=radius;ring++) {
            int count=Math.Max(1,ring*6);
            for(int i=0;i<count;i++) {
                float angle=i*MathF.Tau/count;
                var p=origin+26*ring*new Vector3(MathF.Cos(angle),0,MathF.Sin(angle));
                if(nav.AwaitsMesh(p.X,p.Z) || !nav.TryStand(p.X,p.Z,p.Y,out float y) ||
                   !float.IsFinite(y) || Math.Abs(y-origin.Y)>65) continue;
                p.Y=y;
                if(nav.InteriorNear(p,2)!=null || Math.Abs(nav.TerrainHeight(p.X,p.Z)-y)>1.5f) continue;
                bool clear=true;
                float slopeX=(nav.GroundHeight(p.X+16,p.Z,y)-nav.GroundHeight(p.X-16,p.Z,y))/32;
                float slopeZ=(nav.GroundHeight(p.X,p.Z+16,y)-nav.GroundHeight(p.X,p.Z-16,y))/32;
                if(!float.IsFinite(slopeX+slopeZ) || Math.Abs(slopeX)+Math.Abs(slopeZ)>.22f) continue;
                float error=0;
                for(int x=-2;x<=2 && clear;x++) for(int z=-2;z<=2;z++) {
                    var q=p+new Vector3(x*12,0,z*12);
                    if(nav.AwaitsMesh(q.X,q.Z) || !nav.TryStand(q.X,q.Z,y,out float h) ||
                       !float.IsFinite(h) || Math.Abs(nav.TerrainHeight(q.X,q.Z)-h)>1.5f ||
                       !nav.IsOnSurface(q.X,q.Z,h)) {clear=false;break;}
                    q.Y=h;
                    if(nav.InteriorNear(q,2)!=null || !nav.LineOfSight(p,q)) {clear=false;break;}
                    error=Math.Max(error,Math.Abs(h-y-12*(slopeX*x+slopeZ*z)));
                    if(error>1.2f) {clear=false;break;}
                }
                if(!clear) continue;
                var flags=new Matrix4x4[4];
                for(int j=0;j<4;j++) {
                    var pos=p+new Vector3(j%2==0?-27:27,0,j<2?-27:27);
                    pos.Y=nav.GroundHeight(pos.X,pos.Z,y)+13.8f;
                    flags[j]=Matrix4x4.CreateRotationY(MathF.Atan2(pos.Z-p.Z,p.X-pos.X))*Matrix4x4.CreateTranslation(pos);
                }
                // Affine fit to the ground plane. Omit mats on uneven ground to avoid clipping.
                var mats=new Matrix4x4[error<=.32f?2:0];
                for(int j=0;j<mats.Length;j++) {
                    float dz=j==0?-12:12;
                    var m=Matrix4x4.CreateScale(1.64f,1,1.67f);
                    m.M12=m.M11*slopeX; m.M32=m.M33*slopeZ;
                    m.Translation=p+new Vector3(0,dz*slopeZ+error+.04f,dz);
                    mats[j]=m;
                }
                var site=new TournamentGround(meet,p,mats,flags);
                if(mats.Length!=0) return site;
                fallback??=site;
            }
        }
        return fallback;
    }
    public static void Draw(ModContext context,ModFrame frame) {
        if(frame.TitleOpen || frame.Snapshot.MurimRealm()?.Ground is not {} g ||
            Vector3.DistanceSquared(frame.CameraTarget,g.Centre)>2200*2200) return;
        for(int i=0;i<g.Mats.Length;i++) context.Meshes.DrawBuilding("ring-mat-"+i,"5357-furniture_otto.mod",g.Mats[i]);
        var sight=frame.CameraTarget-frame.CameraEye;
        for(int i=0;i<g.Banners.Length;i++) {
            var offset=g.Banners[i].Translation-frame.CameraEye;
            float t=Vector3.Dot(offset,sight)/Math.Max(.001f,sight.LengthSquared());
            if(t>0 && t<1 && (offset-t*sight).LengthSquared()<25*25) continue;
            context.Meshes.DrawBuilding("ring-post-"+i,
                i is 0 or 3?"43324-changes_otto.mod":"43323-changes_otto.mod",g.Banners[i]);
        }
    }
}

sealed partial class Path
{
    internal TournamentGround? Ground;
    long nextSurvey;
    readonly System.Collections.Generic.Dictionary<int,int> welcomed=new();
    internal bool TournamentSite(World w,out Vector3 centre) {
        var meet=Meet(w);
        centre=default;
        if(!meet.open || Places(w) is not {} data) { Ground=null; return false; }
        if(Ground!=null && Ground.Meet!=meet.number) { Ground=null; nextSurvey=0; }
        if(Ground==null) {
            if(w.Tick<nextSurvey) return false;
            nextSurvey=w.Tick+(long)Math.Ceiling(5/w.TickSeconds);
            var town=data.Sites[meet.site];
            if(w.Walkability.AwaitsMesh(town.Position.X,town.Position.Z)) return false;
            Ground=TournamentGround.Locate(w.Walkability,meet.number,town.Position,Math.Max(0,town.Town.Radius-25));
        }
        if(Ground==null) return false;
        centre=Ground.Centre;
        return true;
    }
    void VenueTick(World w) {
        if(w.Tick%30!=0) return;
        CircuitTick(w);
        var meet=Meet(w);
        if(!meet.open || Places(w) is not {} data) {Ground=null;nextSurvey=0;return;}
        foreach(var who in SelectedFighters(w)) {
            if(!Player(w,who)) continue;
            var at=At(w,who);
            if(Vector3.DistanceSquared(at,data.Sites[meet.site].Position)>1100*1100) continue;
            int clan=Clan(w,who);
            if((!welcomed.TryGetValue(clan,out var last) || last!=meet.number) && TournamentSite(w,out var p)) {
                w.Notify(who,(InternalHost(w,meet.number) is {} host?host.Name+" members only":"Martial tournament")+" / "+Bearing(p-at)+". Stand between the banners and hold right-click in the ring or press Ctrl+T.");
                welcomed[clan]=meet.number;
            }
        }
    }
}

