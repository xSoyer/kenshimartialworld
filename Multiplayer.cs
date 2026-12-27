using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Network;

namespace FourGates;

// Stock API extras are world-wide. Only project selected fighters and inspected tags,
// never whole Disciple records, inventories or journal histories.
sealed record MartialView(JournalView? Journal,MartialRecord? Stats,SectTag Selected,SectTag Inspected,Territory[] Map);
sealed record MartialFrame(Dictionary<int,MartialView> Views,Dictionary<ulong,byte> Levels,
    TournamentGround? Ground,(CharacterId Who,Vector3 Feet,bool Concealed,Vector2 Slope)[] Breathing) {
    public ArtFlash[] Flashes {get;init;}=[];
    public RealmBook? For(int seat) => Views.TryGetValue(seat,out var v) ? new RealmBook(Levels) {
        Flashes=Flashes,Ground=Ground,Breathing=Breathing,Selected=v.Selected,Inspected=v.Inspected,Record=v.Stats,Seats=v.Map
    } : null;
}
static class Multiplayer {
    internal static bool On(World w)=>w.Settings.Server!=null || w.Players.Seats.Count>1;
    internal static void Register(ModContext c)=>c.RegisterSnapshotExtra<MartialFrame>("martial.v1",new Codec());
    internal static JournalView? MurimJournal(this WorldSnapshot s)=>s.Extra<MartialFrame>() is {} frame
        ? frame.Views.GetValueOrDefault(s.Viewer.SeatId)?.Journal : s.Extra<JournalView>();
    internal static RealmBook? MurimRealm(this WorldSnapshot s)=>s.Extra<MartialFrame>() is {} frame
        ? frame.For(s.Viewer.SeatId) : s.Extra<RealmBook>();

    internal static MartialFrame Project(World w,Path path) {
        var views=new Dictionary<int,MartialView>();
        var levels=new Dictionary<ulong,byte>();
        var all=path.RanksForHud();
        SectTag Tag(CharacterId id) {
            if(!id.IsNone && w.Characters.IsAlive(id) && w.Characters.Cold(id.Slot) is {} c && !c.LastingId.IsNone)
                levels[c.LastingId.Value]=all.LevelFor(c.LastingId.Value);
            return path.Tag(w,id);
        }
        foreach(var seat in w.Players.Seats) {
            if(seat.Away || !seat.Faction.Exists) continue;
            var id=seat.Selection.Count>0?seat.Selection[0]:CharacterId.None;
            bool owned=!id.IsNone && NetworkCommands.Controls(w,seat.Id,id);
            views[seat.Id]=new(owned?path.JournalFor(w,id,seat.Id):null,owned?path.RecordFor(w,id):null,
                Tag(id),Tag(seat.Inspected),path.Territories(w,seat.Faction.Index));
        }
        return new(views,levels,path.Ground,path.BreathingAt(w)){Flashes=path.VisibleFlashes(w)};
    }
    sealed class IdKeys : JsonConverter<CharacterId> {
        public override void Write(Utf8JsonWriter w,CharacterId v,JsonSerializerOptions o)=>w.WriteNumberValue(((long)v.Slot<<32)|(uint)v.Generation);
        static CharacterId Unpack(long v)=>new((int)(v>>32),unchecked((int)v));
        public override CharacterId Read(ref Utf8JsonReader r,Type t,JsonSerializerOptions o)=>Unpack(r.GetInt64());
        public override void WriteAsPropertyName(Utf8JsonWriter w,CharacterId v,JsonSerializerOptions o)=>
            w.WritePropertyName((((long)v.Slot<<32)|(uint)v.Generation).ToString(System.Globalization.CultureInfo.InvariantCulture));
        public override CharacterId ReadAsPropertyName(ref Utf8JsonReader r,Type t,JsonSerializerOptions o)=>
            Unpack(long.Parse(r.GetString()!,System.Globalization.CultureInfo.InvariantCulture));
    }
    internal sealed class Codec : ISnapshotExtraCodec<MartialFrame> {
        static readonly JsonSerializerOptions options=new(){IncludeFields=true,IgnoreReadOnlyProperties=true,Converters={new IdKeys()}};
        const int Max=8*1024*1024;
        public void Write(BinaryWriter writer,MartialFrame frame) {
            byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(frame,options);
            if(bytes.Length>Max) throw new InvalidDataException();
            writer.Write(bytes.Length);
            using var stream=new BrotliStream(writer.BaseStream,CompressionLevel.Fastest,true);
            stream.Write(bytes);
        }
        public MartialFrame Read(BinaryReader reader) {
            int size=reader.ReadInt32();
            if(size<1 || size>Max) throw new InvalidDataException();
            using var stream=new BrotliStream(reader.BaseStream,CompressionMode.Decompress,true);
            var bytes=new byte[size];
            stream.ReadExactly(bytes);
            return JsonSerializer.Deserialize<MartialFrame>(bytes,options)??throw new InvalidDataException();
        }
    }
}
