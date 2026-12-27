using System;
using System.IO;
using System.Numerics;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Network;
using Meitou.Simulation.Player;

namespace FourGates;

internal static class NetCommandTests {
    internal static int SharedSeat(World w,CharacterId actor) {
        w.Player.Faction=w.Characters.Cold(actor.Slot)!.Faction;
        var add=AccessTools.Method(typeof(PlayerRoster),"AddSeat",[typeof(PlayerFaction)]);
        return ((PlayerSeat)add.Invoke(w.Players,[w.Players.Factions[0]])!).Id;
    }
    internal static Intent Receive(World w,int seat,Intent input) {
        var wire=new ModCommands();
        wire.Add(ModCommandType.Of<Intent>("fourgates",NetworkCommands.Key,new NetworkCommands.Codec(),NetworkCommands.Allows));
        if(!wire.TryDecode(wire.Encode(input),seat,out var cmd) || cmd is not Intent result || !wire.Allows(w,result))
            throw new InvalidOperationException($"Rejected {input.Action} for seat {seat}");
        return result;
    }
    internal static void Run(Action<bool,string> check) {
        var commands=new ModCommands();
        var codec=new NetworkCommands.Codec();
        commands.Add(ModCommandType.Of<Intent>("fourgates",NetworkCommands.Key,codec,NetworkCommands.Allows));
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),Array.Empty<ITickSystem>());
        w.Player.Faction=1;
        CharacterId Actor(int faction)=>w.Characters.Spawn(new CharacterHot{Health=100},
            new CharacterCold{Faction=faction,IsPlayer=true,SquadId=faction+10,Name="Student"},w.Tick);
        var host=Actor(1);
        var med=new Intent(host,Move.Meditate,Gate.None){Tick=77};
        check(NetworkCommands.Allows(w,med),"solo permits martial commands");
        var roster=w.Players;
        var add=AccessTools.Method(typeof(PlayerRoster),"AddSeat",[typeof(PlayerFaction)]);
        var co=(PlayerSeat)add.Invoke(roster,[roster.Factions[0]])!;
        check(commands.TryDecode(commands.Encode(med),co.Id,out var remote) && remote==med with {Seat=co.Id}
            && commands.Allows(w,remote!),"co-op uses the connection seat and shared squad");
        var retire=med with {Action=Move.Retire,ExamId=ulong.MaxValue.ToString()};
        check(commands.TryDecode(commands.Encode(retire),co.Id,out var transfer) && transfer==retire with {Seat=co.Id}
            && commands.Allows(w,transfer!),"retirement preserves the full nominee ID across the wire");
        AccessTools.Method(typeof(FactionRoles),"SetControl").Invoke(co.Faction.Roles,[11,co.MemberKey,false,new[]{co.MemberKey,"owner"}]);
        check(!commands.Allows(w,remote!) && NetworkCommands.Allows(w,med),"native restricted squad denies a queued request after permissions change");
        roster.Mode=PlayerMode.FreeClans;
        var clan=(PlayerFaction)AccessTools.Method(typeof(PlayerRoster),"AddFaction").Invoke(roster,[2])!;
        var other=(PlayerSeat)add.Invoke(roster,[clan])!;
        var follower=Actor(2);
        w.Feedback(host,"Training.");
        w.Feedback(follower,"Drilling.");
        w.Feedback(follower,"Drilling.");
        w.Feedback(follower,"Lesson completed.");
        var log=w.TakeSaid();
        check(log.Count==1 && log[0].Viewer==follower && log[0].Text=="Lesson completed.","only new burst replies reach the actor's native dialogue log");
        w.Notify(follower,"Exam passed.");
        w.BoutNews(host,follower,"Bout ended.");
        w.Announce("Tournament.");
        check(string.Join("/",w.TakeMessages())=="Training./Bout ended./Tournament." &&
            string.Join("/",w.TakeMessages(clan))=="Drilling./Exam passed./Bout ended./Tournament.","personal, pair and public notices route independently");
        w.BoutNews(host,host,"Practice.");
        check(w.TakeMessages().Count==1 && w.TakeMessages(clan).Count==0,"co-op sees one result");
        check(!NetworkCommands.Allows(w,med with {Seat=other.Id}) && !NetworkCommands.Allows(w,med with {Who=follower}),
            "neither host nor remote may train another clan's character");
        var own=med with {Seat=other.Id,Who=follower};
        var manual=own with {Action=Move.StudyPage,Page=3,Destination=1};
        check(NetworkCommands.Allows(w,manual) && !NetworkCommands.Allows(w,manual with {Who=host}) &&
            !NetworkCommands.Allows(w,manual with {Destination=6}) && !NetworkCommands.Allows(w,manual with {Page=0}),
            "manual lessons require an owned character and valid page and art");
        var order=manual with {Action=Move.Library,MeritQuote=40};
        check(commands.TryDecode(commands.Encode(order),other.Id,out var decodedOrder) && decodedOrder==order &&
            NetworkCommands.Allows(w,order with {Page=1,MeritQuote=10}) &&
            !NetworkCommands.Allows(w,order with {MeritQuote=0}),"merit quote round trip");
        check(NetworkCommands.Allows(w,order) && !NetworkCommands.Allows(w,order with {Who=host}) &&
            !NetworkCommands.Allows(w,order with {Destination=-1}) && !NetworkCommands.Allows(w,order with {Page=5}),
            "library purchases require an owned character, named art and valid edition");
        var tactic=own with {Action=Move.Tactics,Page=Design.Slot,Design=Disciplines.All[0].Art,Destination=7};
        check(NetworkCommands.Allows(w,tactic) && !NetworkCommands.Allows(w,tactic with {Who=host}) &&
            !NetworkCommands.Allows(w,tactic with {Destination=8}) && !NetworkCommands.Allows(w,tactic with {Page=0}),
            "per-art tactics require ownership and valid mode and identity");
        var policy=own with {Action=Move.Govern,Page=3,ExamId="400"};
        check(NetworkCommands.Allows(w,policy) && !NetworkCommands.Allows(w,policy with {Who=host}) &&
            !NetworkCommands.Allows(w,policy with {Page=11}) && !NetworkCommands.Allows(w,policy with {ExamId=null}),
            "policy orders require seat ownership and a stable pupil identity");
        var exercise=own with {Action=Move.Exercise,Page=2};
        check(NetworkCommands.Allows(w,exercise) && !NetworkCommands.Allows(w,exercise with {Page=4}) &&
              !NetworkCommands.Allows(w,exercise with {Who=host}),"exercise bound to authorized clan and valid mode");
        check(NetworkCommands.Allows(w,own) && !NetworkCommands.Allows(w,own with {Who=follower with {Generation=follower.Generation+1}}),
            "live character generation required");
        var social=own with {Action=Move.Social,Speaker=host,Page=4,Destination=int.MaxValue};
        check(NetworkCommands.Allows(w,social) && !NetworkCommands.Allows(w,social with {Action=Move.Bout,Page=0,Destination=-1}),
            "cross-clan encounters require invitations");
        check(NetworkCommands.Allows(w,social with {Action=Move.Bout,Destination=-1}),"participant can end their own bout");
        var path=new Path();
        var student=new Disciple{Rank=1};
        w.Characters.Cold(host.Slot)!.Stats=new Meitou.Simulation.Bodies.CharacterStats();
        other.Inspected=host;
        check(path.JianghuAction(w,follower,student,2,other.Id).Contains("squadmate") && student.Oath==0,
            "sworn oath cannot claim another clan's inspected character");
        foreach(var intent in new[]{social, policy, own with {Action=Move.Found,Design=new Design("River Crane",3,4,1),Cloth=0xffffff,Trim=12},
             own with {Action=Move.Medicine,Field=new Vector3(-500,3,700)},
             own with {Action=Move.Speak,ExamId="iron",Page=6,Speaker=host},
             own with {Action=Move.HallBatch,Bench="hall/1",Page=-5},
             own with {Action=Move.Birth,Nature=ulong.MaxValue}}) {
            check(commands.TryDecode(commands.Encode(intent),other.Id,out var copy) && intent==copy,"round-trip "+intent.Action);
        }
        foreach(var intent in new[]{own with {Action=Move.Footwork},own with {Action=Move.Medicine,Field=new Vector3(float.NaN)},
            own with {Action=Move.Found,Design=new Design("",0,1,0)},own with {Page=int.MinValue}}) {
            using var stream=new MemoryStream();
            codec.Write(new BinaryWriter(stream),intent);
            stream.Position=0;
            bool denied=false;
            try { codec.Read(new BinaryReader(stream),intent.Tick); } catch(InvalidDataException) { denied=true; }
            check(denied,"invalid payload denied "+intent.Action);
        }
    }
}
