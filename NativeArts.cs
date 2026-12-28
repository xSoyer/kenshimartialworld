using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Modding;

namespace FourGates;

sealed partial class Journal
{
    ModInterface? host;
    string? panel;
    Func<UiNode>? content;
    Action<UiEventKind,string,string>? choose;
    static string PanelId(int page)=>page switch {
        11=>"sectlibrary",23=>"policy",21=>"sectroster",20=>"sectstatus",8=>"schools",9=>"robes",10=>"creator",18=>"roads",19=>"traditions",_=>"arts"};
    const string WelcomeId="welcome";
    bool welcomed,classicWelcome,classicShift;
    internal UiRect ClassicArts,ClassicMeditate;
    delegate void PanelText(int y,string text,bool title=false);
    delegate bool PanelButton(string id,float x,int y,float width,string caption,bool selected=false);
    int topic;
    bool reading;
    static readonly string[] Features=[
        "Meditate to build Qi and fight to advance through nine realms.",
        "Study manuals and equip martial arts for automatic use in combat.",
        "Open meridians to improve your fighter's abilities.",
        "Spar with a partner, challenge a rival or enter a tournament.",
        "Ten martial sects replace major factions. Join one or found your own.",
        "Gather herbs for alchemy and grow them in your settlement.",
        "Brew tonics and make pills at new workbenches.",
        "Search ancient ruins for lost teachings."
    ];
    internal static readonly (string Title,string[] Lines)[] GuidePages=[
        ("First steps",[
            "Select a squad member and open ARTS to see their progress.",
            "Find a safe place, click MEDITATE and unpause to build Qi.",
            "For practice, hold right-click on a nearby fighter and ask to spar.",
            "Then challenge a peer or fight for real. Stronger foes teach more.",
            "When Qi and combat XP are full, open ARTS and try Breakthrough.",
            "Each squad member follows their own path. Joining a sect is optional."
        ]),
        ("Qi",[
            "Qi is the energy you spend on techniques, training and breakthroughs.",
            "Check your reserve in ARTS before starting a fight.",
            "Meditate while stationary to refill it. Fighting earns combat XP.",
            "For regular practice, choose Assign meditation job in ARTS.",
            "Select several fighters and open ARTS for group orders and jobs.",
            "Hover over Qi policy for its effect. Methods sets combat priorities."
        ]),
        ("Realms",[
            "A realm measures martial development. Each breakthrough advances",
            "a stage or takes you into the next realm, from Uninitiated to",
            "Third-rate, Second-rate, First-rate, Peak, Transcendent,",
            "Unrestrained, Profound and finally Life and Death.",
            "Realm bonuses build on your skills. A veteran Third-rate swordsman",
            "can still beat a Second-rate fighter who barely knows the blade."
        ]),
        ("Meridians",[
            "ARTS lets you choose any primary channel. Open all 12 for the last 8.",
            "Each healthy channel adds 2 Qi capacity and 1% meditation yield.",
            "Refining adds 1 capacity and half a point in the listed skill.",
            "Each Lung refinement also adds 1% to meditation yield.",
            "Your realm limits how many channels you can open and their level.",
            "You can advance realms without opening any channels."
        ]),
        ("Manuals and arts",[
            "For shared stats the best bonus applies fully. Others add less.",
            "Right-click a manual in inventory and stay still for one game hour.",
            "Open ARTS to equip what you learned. Use the art to build mastery.",
            "Third-rate gives one art slot. Each higher realm adds another.",
            "Page IV includes I through III and still takes just one slot.",
            "Find books in ruins, trade for them or visit ARTS > Sect > Sect Library."
        ]),
        ("Spar / Challenge",[
            "Both partners spend Qi. Light spars train Defence and Dodge.",
            "Hard spars train Attack, Martial Arts and Toughness.",
            "Spars and forms cover up to half the combat XP for each stage.",
            "Challenge a peer or stronger foe. Rematches with the same rival",
            "pay half, a quarter, a quarter, then no combat XP within 24 hours.",
            "Real melee gives 10% XP against weaker foes and up to 150% vs stronger."
        ]),
        ("Sects",[
            "Ask a Sect Hall registrar to join or take missions for merit.",
            "Spend merit at the Sect Library without losing promotion credit.",
            "To found a sect, reach Second-rate. Stay independent or leave yours.",
            "Open Build and construct your own Sect Hall. Stand beside it,",
            "select the completed building and choose Found a sect.",
            "Choose your robe colours and design your signature art."
        ]),
        ("Herbs and pills",[
            "Hold right-click on open ground and choose Gather nearby herbs.",
            "Herbalism helps you gather and grow ingredients. Alchemy lets you",
            "turn them into medicine at the Alchemy Bench and Pill Furnace.",
            "As a disciple, use your hall's workshops. Select a bench and open",
            "Queue to check recipes. Try two Reedleaf for one Reedleaf tonic.",
            "Give the ingredients to the worker and let them finish the order."
        ]),
        ("Furniture",[
            "Research Chapter furnishings for a Meditation Cushion (+15% Qi).",
            "Research Meditation Platform (+25%), then Refined (+35%).",
            "Find blueprints in ancient labs or try the Scraphouse near",
            "Black Desert City for the Qi Gathering Platform (+50%) and",
            "Ancient Cultivation Chamber (+75%). Read each plan in inventory.",
            "Shift-click MEDITATE nearby. Only the best free seat applies."
        ]),
    ];
    void DrawWelcome(MeitouHudContext ctx,IMeitouCanvas ui,UiRect body) {
        float s=ui.Scale;
        void Text(int y,string text,bool title=false)=>
            ui.Text(text,body.X+24*s,body.Y+y*s,title?19:16,title?ui.Tokens.Good:ui.Tokens.PaperLight);
        bool Button(string id,int x,int y,int width,string caption,bool selected=false)=>
            ui.Button(id,new UiRect(body.X+x*s,body.Y+y*s,width*s,34*s),caption,selected);
        if(!reading) ui.Rule(body.X+24*s,body.Y+111*s,body.Width-48*s);
        WelcomeContents(Text,(id,x,y,width,name,on)=>Button(id,(int)x,y,(int)width,name,on));
    }
    void WelcomeContents(PanelText Text,PanelButton Button) {
        if(!reading) {
            Text(19,"This Kenshi conversion brings Murim, Jianghu and Wuxia to the wasteland.");
            Text(44,"Among the ruins of the old world, rival schools guard their techniques.");
            Text(69,"Seek out a master, recover a lost fighting style or teach your own disciples.");
            for(int i=0;i<Features.Length;i++) Text(130+i*31,"-   "+Features[i]);
            Text(397,"For more information, open the guide here or later from ARTS > Guide.");
        } else {
            for(int i=0;i<GuidePages.Length;i++)
                if(Button("topic"+i,20+i%4*161,20+i/4*39,157,GuidePages[i].Title,i==topic)) topic=i;
            Text(142,GuidePages[topic].Title,true);
            int n=0;
            foreach(string line in GuidePages[topic].Lines) Text(180+n++*33,line);
            Text(397,"Reopen this guide from ARTS > Guide.");
        }
        if(Button("read",20,446,315,reading?"Overview":"Open guide")) reading=!reading;
        if(Button("finish",345,446,315,"Close")) {
            if(classic) classicWelcome=false;
            else host!.CloseWindow(WelcomeId);
        }
    }
    Meitou.Simulation.CharacterId[]? squadTargets;
    int squadPriority,squadPolicy,squadJob;
    void DrawSquad(MeitouHudContext ctx,IMeitouCanvas ui,UiRect body) {
        if(!GroupJob || squadTargets==null || !group.SequenceEqual(squadTargets)) return;
        float s=ui.Scale;
        SquadContents((y,text,_)=>ui.Text(text,body.X+18*s,body.Y+y*s,15,ui.Tokens.PaperLight),
            (id,x,y,w,name,on)=>ui.Button(id,new UiRect(body.X+x*s,body.Y+y*s,w*s,34*s),name,on));
    }
    void SquadContents(PanelText Text,PanelButton Button) {
        void Options(int y,ref int value,int first,params string[] labels) {
            float w=552f/labels.Length;
            for(int i=0;i<labels.Length;i++) {
                int choice=i==0?0:first+i-1;
                if(Button($"order{y}/{choice}",18+i*w,y,w-4,
                    labels[i],value==choice)) value=choice;
            }
        }
        Text(12,$"{group.Count} fighters selected. Individual art settings stay in place.");
        Text(46,"Technique priority below half Qi");
        Options(70,ref squadPriority,5,"No change","Balanced","Aggressive","Defensive");
        Text(117,"Qi for techniques");
        Options(141,ref squadPolicy,1,"No change","Save all","Keep 1/3","Spend freely","Suppress");
        Text(183,squadPolicy==4?"Suppression also removes realm bonuses.":"Saving Qi keeps passive bonuses.");
        Text(220,"Meditation job");
        Options(244,ref squadJob,1,"No change","Assign","Remove");
        Text(287,squadJob==1?"Enables Jobs and adds meditation after existing duties.":
            squadJob==2?"Keeps all other jobs and their order.":"Orders take effect when the game is running.");
        if(squadPriority+squadPolicy+squadJob!=0 &&
           Button("apply",18,321,548,$"Apply to {group.Count} fighters",false)) {
            ApplyGroup(squadPriority,squadPolicy,squadJob);
            squadTargets=null;
            if(!classic) host!.CloseWindow("squadarts");
        }
    }
    void FaithfulControls(UiRegistration r,string button,string active,string label,string gold,string rim,string paper,string inset) {
        var dock=r.RegisterAction("dock",e=>{
            if(!classic || e.Kind!=UiEventKind.Press) return;
            if(e.Argument=="arts") Toggle();
            else if(e.Argument=="sit" && (CanMeditate || GroupJob)) Meditate(classicShift);
        });
        r.Contribute(UiSlots.Overlay,f=>{
            var root=new UiNode(r.Key("dockRows")){Pickable=false,Placement=new(f.Viewport.Width,f.Viewport.Height,0,0)};
            void Row(UiRect box,string name,string text,string tip,bool on,bool enabled) {
                if(box.Width<=0 || box.Height<=0) return;
                float size=Math.Min(1,Math.Min(box.Height/19,(box.Width-4)/Math.Max(1,f.Measure(text).X)));
                root.Children.Add(new UiNode(r.Key(name),UiNodeKind.Button){Style=on?active:button,
                    Placement=new(box.Width,box.Height,box.X,box.Y),Text=text,TextScale=Math.Max(.1f,size),
                    Tooltip=tip,Action=dock,Argument=name,Enabled=enabled});
            }
            Row(ClassicArts,"arts","ARTS",GroupJob?"Squad martial orders":"Martial Arts (Ctrl+K)",open||squadTargets!=null,Available||GroupJob);
            Row(ClassicMeditate,"sit","MEDITATE",MeditationTip,Sitting,CanMeditate||GroupJob);
            return root;
        },mode:UiMode.Faithful);
        var press=r.RegisterAction("classic",e=>{
            if(!classic || e.Kind!=UiEventKind.Press) return;
            // Resolve only controls that are still offered for this selection.
            if(classicWelcome) WelcomeContents((_,_,_)=>{},(id,_,_,_,_,_)=>id==e.Argument);
            else if(squadTargets!=null && GroupJob && group.SequenceEqual(squadTargets)) {
                if(e.Argument=="cancel") squadTargets=null;
                else SquadContents((_,_,_)=>{},(id,_,_,_,_,_)=>id==e.Argument);
            }
        });
        r.Contribute(UiSlots.Overlay,f=>{
            bool welcome=classicWelcome;
            if(!welcome && (squadTargets==null || !GroupJob || !group.SequenceEqual(squadTargets)))
                return new UiNode(r.Key("classicOff")){Visible=false,Pickable=false};
            float w=welcome?680:584,h=welcome?530:410;
            float s=Math.Clamp(Math.Min((f.Viewport.Width-20)/w,(f.Viewport.Height-20)/h),.1f,1.3f);
            var box=new UiNode(r.Key("classicWindow")){Layer=UiOverlayLayer.Popup,Style=rim,
                Placement=new(w*s,h*s,(f.Viewport.Width-w*s)/2,(f.Viewport.Height-h*s)/2)};
            int n=0;
            void Add(string style,float x,float y,float width,float height,string caption="",string id="") {
                var kind=id!=""?UiNodeKind.Button:caption!=""?UiNodeKind.Label:UiNodeKind.Panel;
                float font=caption==""?1:Math.Min(s,(width-6)*s/Math.Max(1,f.Measure(caption).X));
                box.Children.Add(new UiNode(r.Key("classicRow"+n++),kind){Style=style,Text=caption,
                    Placement=new(width*s,height*s,x*s,y*s),TextScale=font,Pickable=id!="",Argument=id,Action=id!=""?press:""});
            }
            Add(paper,2,2,w-4,h-4); Add(inset,5,5,w-10,32);
            Add(gold,18,8,w-124,25,welcome?"Kenshi: Martial World":"Squad martial orders");
            void Text(int y,string text,bool title)=>Add(title?gold:label,18,y+40,w-36,25,text);
            bool Button(string id,float x,int y,float width,string text,bool selected) {
                Add(selected?active:button,x,y+40,width,34,text,id);
                return false;
            }
            if(welcome) WelcomeContents(Text,Button);
            else {
                Add(button,w-98,7,90,28,"Close","cancel");
                SquadContents(Text,Button);
            }
            return box;
        },order:100,mode:UiMode.Faithful);
    }
    void RegisterPanels(ModContext c) {
        host=c.Interface;
        c.MeitouUi.AddPanel("squadarts",new MeitouPanelOptions("Squad martial orders",584,410),DrawSquad);
        c.MeitouUi.AddPanel(WelcomeId,new MeitouPanelOptions("Kenshi: Martial World",680,530),DrawWelcome);
        foreach(int page in new[]{1,8,9,10,11,18,19,20,21,23}) {
            string key=PanelId(page);
            // API 11 qualifies the local panel id with the mod id during registration.
            c.MeitouUi.AddPanel(key,new MeitouPanelOptions(
                Heading(page),key=="arts"?1080:606,key=="arts"?588:538),DrawPanel);
        }
    }
    // The clan editor can open after the first world frame and before all
    // starter appearances arrive. Only the local seat controls this panel.
    internal static bool IntroReady(Meitou.Simulation.Player.SeatView viewer,bool editorOpen)=>
        viewer.Exists && !viewer.NobodyLeft && !viewer.InCreation && viewer.Starter.IsNone &&
        viewer.CreationMembers.Count==0 && !editorOpen;

    void SyncPanel(ModFrame frame) {
        if(host==null) return;
        classic=Kit.Mode.Invoke(Kit.Player.Invoke(frame,null),null) is UiMode.Faithful;
        classicShift=frame.Shift;
        if(!GroupJob && host.IsWindowOpen("squadarts")) host.CloseWindow("squadarts");
        bool ready=IntroReady(frame.Snapshot.Viewer,host.IsOpen(ModScreen.CharacterEditor) || frame.IsOpen("editor"));
        if(!ready && welcomed && (classicWelcome || host.IsWindowOpen(WelcomeId))) {
            if(!classicWelcome) host.CloseWindow(WelcomeId);
            classicWelcome=welcomed=false;
        }
        if(ready && !welcomed && frame.UiVisible && !frame.TitleOpen && !frame.ModalOpen && !frame.DialogueOpen &&
           !frame.PhotoModeActive && !frame.BuildModeActive && !frame.ContextMenuOpen && !frame.TextInputFocused &&
           frame.WorldNumber>=0) {
            if(classic) classicWelcome=welcomed=true;
            else welcomed=host.OpenWindow(WelcomeId);
        }
        var wanted=open && !classic && Available?PanelId(tab):null;
        if(panel!=wanted) {
            if(panel!=null) host.CloseWindow(panel);
            panel=null;
            if(wanted!=null && host.OpenWindow(wanted)) panel=wanted;
        }
    }

    // Meitou exposes plates, wells and buttons publicly. The diagram, text
    // editing and precise text measurements use the same kit as Stats.
    static class Kit {
        internal static readonly MethodInfo Player=AccessTools.PropertyGetter(typeof(ModFrame),"Ui");
        internal static readonly MethodInfo Mode=AccessTools.PropertyGetter(Player.ReturnType,"UiMode");
        internal static readonly FieldInfo Canvas=typeof(IMeitouCanvas).Assembly.GetType("Meitou.Modding.ModKitCanvasAdapter",true)!
            .GetFields(BindingFlags.Instance|BindingFlags.NonPublic).Single(f=>f.FieldType.Name=="KitCanvas");
        internal static readonly MethodInfo Pen=AccessTools.PropertyGetter(Canvas.FieldType,"Renderer");
        internal static readonly MethodInfo Input=AccessTools.PropertyGetter(Canvas.FieldType,"Input");
        internal static readonly MethodInfo Hit=AccessTools.Method(Input.ReturnType,"Interact");
        internal static readonly MethodInfo Edit=AccessTools.Method(Canvas.FieldType,"EditableLabel");
        internal static readonly MethodInfo Centre=AccessTools.Method(Canvas.FieldType,"DrawCenteredText");
        internal static readonly MethodInfo Fit=AccessTools.Method(Pen.ReturnType,"FitText");
        internal static readonly MethodInfo Measure=AccessTools.Method(Pen.ReturnType,"MeasureText");
        internal static readonly MethodInfo Rect=AccessTools.Method(Pen.ReturnType,"Rect");
    }
    void DrawPanel(MeitouHudContext ctx,IMeitouCanvas ui,UiRect body) {
        if(!open || content==null || !Available || PanelId(tab)!=panel) return;
        var canvas=Kit.Canvas.GetValue(ui)!;
        var pen=Kit.Pen.Invoke(canvas,null)!;
        var colours=ui.Tokens;
        float s=ui.Scale;
        string? pressed=null;
        foreach(var node in content().Children) {
            var p=node.Placement;
            var r=new UiRect(body.X+p.Left.Pixels*s,body.Y+(p.Top.Pixels-(panel=="arts"?0:50))*s,p.Width.Pixels*s,p.Height.Pixels*s);
            var role=node.Style.AsSpan(node.Style.LastIndexOf(':')+1);
            ulong id=0x46474D0000000000UL | (uint)StringComparer.Ordinal.GetHashCode(node.Id);
            switch(node.Kind) {
                case UiNodeKind.Label: {
                    float size=16f*(node.TextScale??1);
                    float width=(float)Kit.Measure.Invoke(pen,new object[]{node.Text,size*s,0f,false})!;
                    size*=Math.Min(1,(r.Width-4*s)/Math.Max(1,width));
                    ui.Text(node.Text,r.X,r.Y+(r.Height-size*s)*.42f,size,
                        role is "gold"?colours.Good:colours.PaperLight);
                    break;
                }
                case UiNodeKind.Button:
                    if(role is "pin") {
                        var hit=((bool,bool,bool,bool,bool))Kit.Hit.Invoke(Kit.Input.Invoke(canvas,null),
                            new object[]{id,r,node.Tooltip,true,false})!;
                        Kit.Centre.Invoke(canvas,new object[]{node.Text,r,12*s,colours.Secondary,0f,false});
                        if(hit.Item3) pressed=node.Argument;
                    } else {
                        string caption=(string)Kit.Fit.Invoke(pen,new object[]{node.Text,r.Width-12*s,12*s,.6f*s,true})!;
                        if(ui.Button(node.Id,r,caption,role is "active",tooltip:caption.EndsWith("...",StringComparison.Ordinal)?node.Text:node.Tooltip))
                            pressed=node.Argument;
                    }
                    break;
                case UiNodeKind.TextBox:
                    ui.Well(r);
                    if(Kit.Edit.Invoke(canvas,new object?[]{id,r,node.Text,true,14f,null}) is string text)
                        choose!(UiEventKind.Text,node.Argument,text[..Math.Min(text.Length,node.MaxLength)]);
                    break;
                case UiNodeKind.Image:
                    if(node.Image==swatch) Fill(r,node.Tint??Vector4.One);
                    else if(!string.IsNullOrEmpty(node.Image)) ui.Image(node.Image,r,node.Tint);
                    break;
                case UiNodeKind.Panel:
                    if(role is "inset") ui.Well(r);
                    else if(p.Height.Pixels<=1) ui.Rule(r.X,r.Y,r.Width);
                    else if(p.Height.Pixels<=10 || p.Width.Pixels<10)
                        Fill(r,role is "jade"?colours.Good:role is "rim"?colours.PaperLight:role is "scar"?colours.BadBright:colours.WellFill);
                    break;
            }
        }
        if(pressed!=null) choose!(UiEventKind.Press,pressed,"");
        void Fill(UiRect r,Vector4 colour)=>Kit.Rect.Invoke(pen,new object?[]{r,colour,0f,null,0f,0f});
    }
}


// Local UI preferences. Keep native logical offsets independent of save slots and network state.
sealed class WindowPlacement(string name)
{
    readonly string file=Meitou.Content.DataFolder.Folder("FourGates",name+".json");
    Vector2? saved;
    bool loaded,dragged;
    internal static Vector2? Decode(string json) {
        try {
            if(System.Text.Json.JsonSerializer.Deserialize<float[]>(json) is [var x,var y] &&
               float.IsFinite(x) && float.IsFinite(y)) return new Vector2(x,y);
        } catch(System.Text.Json.JsonException) {}
        return null;
    }
    internal Vector2 Position(Vector2 offset,bool dragging) {
        if(!loaded) {
            loaded=true;
            try {
                if(System.IO.File.Exists(file)) saved=Decode(System.IO.File.ReadAllText(file));
            } catch(Exception ex) when(ex is System.IO.IOException or UnauthorizedAccessException) {
                Console.WriteLine($"FourGates layout read failed: {ex.Message}");
            }
        }
        if(dragging) { dragged=true; return offset; }
        if(dragged) {
            dragged=false;
            if(offset!=saved && float.IsFinite(offset.X) && float.IsFinite(offset.Y)) {
                saved=offset;
                try {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
                    var tmp=file+".tmp";
                    System.IO.File.WriteAllText(tmp,System.Text.Json.JsonSerializer.Serialize(new[]{offset.X,offset.Y}));
                    System.IO.File.Move(tmp,file,true);
                } catch(Exception ex) when(ex is System.IO.IOException or UnauthorizedAccessException) {
                    Console.WriteLine($"FourGates layout write failed: {ex.Message}");
                }
            }
        }
        return saved??offset;
    }
    internal static Vector2 FitArts(Vector2 offset,float width,float height) {
        float dx=Math.Max(0,(width-1080)/2);
        float dy=Math.Max(0,(height-588)/2);
        return new Vector2(Math.Clamp(offset.X,-dx,dx),Math.Clamp(offset.Y,-dy,dy));
    }
    static Type Hud(string name)=>typeof(UiRegistration).Assembly.GetType("Meitou.Game.Ui.Hud."+name,true)!;

    [HarmonyPatch]
    static class StatsPosition {
        static readonly WindowPlacement placement=new("stats");
        static MethodBase TargetMethod()=>AccessTools.Method(Hud("MeitouStatsWindow"),"ResolveBounds");
        // Meitou clamps the restored offset to the current screen in ResolveBounds.
        static void Prefix(ref Vector2 ____dragOffset,bool ____dragging)=>
            ____dragOffset=placement.Position(____dragOffset,____dragging);
    }

    [HarmonyPatch]
    static class ArtsPosition {
        static readonly WindowPlacement placement=new("arts");
        static MethodBase TargetMethod()=>AccessTools.Method(Hud("ModHudHost"),"DrawOpenPanels");
        static readonly Type panel=Hud("ModHudHost+ModPanel");
        static readonly AccessTools.FieldRef<object,Vector2> offset=AccessTools.FieldRefAccess<Vector2>(panel,"<DragOffset>k__BackingField");
        static readonly AccessTools.FieldRef<object,bool> dragging=AccessTools.FieldRefAccess<bool>(panel,"<Dragging>k__BackingField");
        static void Prefix(System.Collections.IDictionary ____panelsById,float __3,float __4,float __5) {
            if(____panelsById["mod:fourgates:arts"] is not {} arts || __5<=0) return;
            ref var current=ref offset(arts);
            current=FitArts(placement.Position(current,dragging(arts)),__3/__5,__4/__5);
        }
    }
}
