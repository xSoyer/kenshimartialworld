using System;
using System.Linq;
using Meitou.Data.Ui;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace FourGates;

sealed partial class Journal : IUiExtension
{
    internal int CraftOffset;
    public string Id=>"fourgates";
    readonly Action<Intent> enqueue;
    readonly string atlas;
    string swatch=System.IO.Path.GetFullPath("mod/Kenshi Martial World/swatch.tga");
    string cloth="#215951",trim="#E1B968";
    void Pick(RobeColours c) { cloth=$"#{c.Cloth:X6}"; trim=$"#{c.Trim:X6}"; }
    bool paused;
    string pending="";
    readonly Controls controls;
    CharacterId lead=CharacterId.None;
    JournalView? view;
    bool open,classic;
    int world=-1,tab,point=-1,doctrine;
    Design draft=Design.Default;
    bool confirmDesign;
    Design? browsing,forgetting;
    int leaf=1;
    const int Rows=8;
    static int GoalFor(Shelf e,int page)=>e.Common>=0?Manuals.Goals[page]:e.Art.Goal(page);
    static int StageOf(Shelf e) {
        int level=e.Pages;
        while(level>0 && e.Drills<GoalFor(e,level)) level--;
        return level;
    }
    static string RowKey(Shelf e)=>e.Common>=0?"general-"+e.Common:$"{e.Art.Focus}-{e.Art.Power}-{e.Art.Form}-{e.Art.Name}";
    static int HighestPage(int mask) {
        for(int p=4;p>0;p--) if((mask&(1<<(p-1)))!=0) return p;
        return 0;
    }
    int planIndex;
    internal static string WeaponFit(Shelf item,Meitou.Data.Gameplay.Bodies.StatsEnumerated? held) {
        if(item.Common>=0 || !item.Art.Build().WeaponArt) return "Any weapon";
        bool unarmed=item.Art.Target==Meitou.Data.Gameplay.Bodies.StatsEnumerated.MartialArts;
        if(item.Art.Target==held) return unarmed?"Unarmed ready":Design.Labels[item.Art.Focus]+" ready";
        return unarmed?"Fight unarmed":"Needs "+Design.Labels[item.Art.Focus].ToLowerInvariant();
    }
    static Shelf[] Known(JournalView v)=>v.Books.Where(x=>x.Pages>0).ToArray();
    Shelf? Current(JournalView v) {
        var entries=Known(v);
        return entries.FirstOrDefault(x=>x.Art==browsing)??entries.FirstOrDefault();
    }
    int selectedText=-1,libraryPage;
    sealed record Offer(string Name,int Minimum,int Page,int Learned,int Slot,Design? Book,string Status,string Detail,int Price=0,int Credit=0);
    Offer[] Catalogue(JournalView v) {
        if(v.Standing==0) return [];
        var result=new System.Collections.Generic.List<Offer>();
        var sect=Order.All.FirstOrDefault(x=>x.Id==v.LibrarySect);
        void Course(Design art,int minimum) {
            var item=v.Books.FirstOrDefault(x=>x.Art==art);
            int page=HighestPage(item?.Due??0),learned=item?.Pages??0,bag=HighestPage(item?.Carried??0);
            int authorized=Math.Max(v.Edition,minimum);
            string state=v.Standing<minimum?"Locked":v.Suspended?"Suspended":page>0?"Claim free":
                learned>=authorized?"Learned":bag>=authorized?"In pack":"Issued";
            result.Add(new(art.Name,minimum,page>0?page:authorized,learned,-1,art,state,
                Disciplines.Label(Disciplines.Grade(art))+" / "+Design.Labels[art.Focus]+" / Sect teaching"));
        }
        if(v.Signature is {} main) Course(main,1);
        if(sect!=null && !v.Home) foreach(var course in Disciplines.All.Where(x=>x.Sect==sect.Code)) Course(course.Art,course.Standing);
        if(sect!=null && !v.Home) for(int i=0;i<Art.All.Length;i++) {
            var art=Art.All[i];
            var item=v.Books.FirstOrDefault(x=>x.Common==i);
            int learned=item?.Pages??0,bag=HighestPage(item?.Carried??0),page=libraryPage>=1 && libraryPage<=v.Edition?libraryPage:Math.Clamp(v.Edition,1,4);
            int price=Manuals.Price(i,page,learned);
            int credit=Manuals.FullPrice(art.GradeIndex,page)-price;
            string state=learned>=page?"Learned":bag>=page?"In pack":v.Suspended?"Suspended":
                v.Merit<price?"Low merit":!v.LibraryOpen?"Visit hall":"Available";
            result.Add(new(art.Name,1,page,learned,i,null,state,art.Grade+" / "+art.Details(page,null),price,credit));
        }
        return result.ToArray();
    }
    static string Heading(int page)=>page switch {
        11=>"Sect Library",23=>"School policy",21=>"Sect roster",20=>"Sect status",8=>"Directory",9=>"Robes",10=>"Art Creator",18=>"Roads",19=>"Traditions",_=>"Martial Arts"};
    internal void Command(CharacterId who,Move move,int page=0)=>
        enqueue(new Intent(who,move,0){Tick=0,Page=page});
    // The dock can still issue orders while a nonmodal inventory or stats window is open.
    bool journalBlocked;
    readonly System.Collections.Generic.List<CharacterId> group=new();
    internal bool GroupJob=>group.Count>0;
    internal bool CanMeditate=>!lead.IsNone && !controls.InControl;
    internal bool Available=>CanMeditate && !journalBlocked;
    internal bool Open=>open;
    internal bool Sitting=>view?.Sitting==true;
    // Truncate so a partial point never appears to satisfy a whole-point requirement.
    internal static string Amount(double value)=>(Math.Floor(value*100)/100).ToString("0.##");
    internal static string Reserves(JournalView v)=>$"Qi {Amount(v.Qi)}/{v.Capacity}   Combat XP {Amount(v.Experience)}/{v.Required}";
    internal string MeditationTip=>GroupJob?"Enable Jobs and add meditation after existing jobs. Open ARTS to remove meditation across the selection.":view is {Sitting:true} v
        ? v.Retreat+"   "+Reserves(v)+(v.JobAssigned?". Stop meditation and remove the job.":". Stop meditating. Shift-click to assign a job.")
        : view?.Artificial==true
        ? "Circulate Qi from the artificial Dantian through the frame. Meditation eases internal injury. Repair physical damage with a repair kit. Shift-click for a recurring job."
        : "Meditate for Qi and internal recovery. Stay indoors for 2 hours to enter retreat. Shift-click for a recurring job.";
    internal void OpenStatus(CharacterId who)=>Request(who,20);
    internal void OpenTraining(CharacterId who)=>Request(who,1);
    public Journal(ModContext context,Controls controls) : this(controls,
        cmd=>context.Enqueue(cmd with {Tick=context.Tick}),
        System.IO.Path.GetFullPath(System.IO.Path.Combine(context.Folder,"..","..","data","gui","gfx","Kenshi_UI.png"))) { swatch=System.IO.Path.Combine(context.Folder,"swatch.tga"); RegisterPanels(context); }
    internal Journal(Controls controls,Action<Intent> enqueue,string atlas)
    {
        this.enqueue=enqueue; this.controls=controls; this.atlas=atlas;
    }
    bool Confirmed(MartialRecord record,SectCommand cmd)=>confirmSect is {} c &&
        c.Who==record.Who && c.Action==cmd.Action && c.Page==cmd.Page &&
        c.Heir==record.Sect.HeirKey && Environment.TickCount64<=c.Until;
    MartialRecord? martial;
    (CharacterId Who,Move Action,int Page,ulong Heir,long Until)? confirmSect;
    void Send(Move action,Gate gate=0,int page=0,int main=-1,int accent=-1,Design? design=null,int destination=-1,int meritQuote=0,string? heir=null)
    {
        if(!CanMeditate || (journalBlocked && action is not (Move.Meditate or Move.Job or Move.Observe))) return;
        enqueue(new Intent(lead,action,gate){Tick=0,Page=page,Cloth=main,Trim=accent,Design=design,Destination=destination,MeritQuote=meritQuote,ExamId=heir});
        if(paused && open && action is not (Move.Read or Move.Observe)) pending="Queued. Unpause to apply this action.";
    }
    internal void Meditate(bool assign) {
        if(controls.InControl)return;
        if(!GroupJob) { Send(assign?Move.Job:Move.Meditate,page:assign?1:0); return; }
        foreach(var who in group) enqueue(new Intent(who,Move.Job,0){Page=1,Tick=0});
    }
    internal void SectPage(CharacterId who,int page)=>Request(who,page);
    internal void ApplyGroup(int priority,int policy,int job) {
        if(controls.InControl || !GroupJob) return;
        foreach(var who in group) {
            if(priority is >=5 and <=7) Command(who,Move.Policy,priority);
            if(policy is >=1 and <=4) Command(who,Move.Policy,policy);
            if(job is 1 or 2) Command(who,Move.Job,job);
        }
    }
    public void Toggle()
    {
        if(GroupJob && (classic || host!=null)) {
            if(classic ? squadTargets!=null : host!.IsWindowOpen("squadarts")) {
                squadTargets=null;
                if(!classic) host!.CloseWindow("squadarts");
            }
            else {
                squadPriority=squadPolicy=squadJob=0;
                squadTargets=group.ToArray();
                if(!classic) host!.OpenWindow("squadarts");
            }
            return;
        }
        if(!Available) return;
        open=!open;
        confirmSect=null;
        if(open) { tab=1; browsing=null; forgetting=null; Send(Move.Read); }
    }
    CharacterId requested=CharacterId.None;
    int request;
    void Request(CharacterId who,int page) {
        requested=who; request=page;
        if(Available && lead==who && view!=null) ShowRequested();
    }
    void ShowRequested() {
        confirmSect=null; tab=request; selectedText=-1; libraryPage=0; open=true; requested=CharacterId.None;
        if(tab is 9 or 10) {
            draft=view!.Home?view.Signature??Design.Default:Design.Default;
            confirmDesign=false;
            Pick(view.Home?view.Colours:RobeColours.Default);
        }
        Send(Move.Read);
    }
    internal void OpenCreator(CharacterId who)=>Request(who,10);
    internal void OpenPalette(CharacterId who)=>Request(who,9);
    (int site,System.Numerics.Vector2 centre,float radius)? projectedCuts;
    void RegisterFieldMenus(UiRegistration r) {
        r.AddMenuVerbs(ctx=>{
            if(ctx.Selected.Count!=1) return Array.Empty<UiMenuVerb>();
            var who=ctx.Selected[0];
            UiMenuVerb SendHere(string title,Move move,int page=0)=>new(title,()=>ctx.Enqueue(new Intent(who,move,0){Page=page,Tick=ctx.Tick}));
            if(view?.Who==who && view.Cuts is {} cuts &&
                ctx.Target.Kind is UiMenuTargetKind.WorldPoint or UiMenuTargetKind.Building &&
                projectedCuts is {} mark && mark.site==cuts.Index &&
                System.Numerics.Vector2.Distance(ctx.Cursor,mark.centre)<=mark.radius)
                return cuts.Studied?Array.Empty<UiMenuVerb>():new[]{SendHere("Examine sword scars",Move.Heritage,9+cuts.Index)};
            if(ctx.Target.Kind==UiMenuTargetKind.WorldPoint && view?.Who==who && !view.AtTrainingHall && view.Audience is not {Benches.Length:>0})
                return new UiMenuVerb[]{new("Gather nearby herbs",()=>ctx.Enqueue(new Intent(who,Move.Medicine,0){Field=ctx.Target.Position,Tick=ctx.Tick}))};
            if(ctx.Target.Character?.Id!=who) return Array.Empty<UiMenuVerb>();
            return new UiMenuVerb[]{
                new("Sect status",()=>Request(who,20)),
                new("Sect directory",()=>Request(who,8)),
                SendHere("Tournament standings",Move.Circuit)};
        });
    }
    readonly System.Collections.Generic.List<(string Name,System.Numerics.Vector2 Point)> signs=new();
    public void Frame(ModFrame f)
    {
        group.Clear();
        if(f.Selected.Count>1 && f.UiVisible && !f.TitleOpen && !f.ModalOpen && !f.BuildModeActive &&
           !f.DialogueOpen && !f.ContextMenuOpen && !f.PhotoModeActive && !controls.InControl)
            foreach(var who in f.Selected) {
                var member=f.Snapshot.Characters.FirstOrDefault(x=>x.Id==who);
                if(member is {IsPlayer:true} && member.Body is not ({Dead:true} or {Unconscious:true}) &&
                    member.CarriedBy.IsNone && !group.Contains(who)) group.Add(who);
            }
        signs.Clear();
        // Steep walls may resolve to terrain far behind the visible cuts.
        projectedCuts=null;
        if(!f.TitleOpen && f.Snapshot.MurimJournal()?.Cuts is {} cuts &&
            System.Numerics.Vector3.Dot(f.CameraEye-cuts.Centre,cuts.Normal)>0 &&
            f.Project(cuts.Centre) is {} centre &&
            f.Project(cuts.Centre+System.Numerics.Vector3.TransformNormal(System.Numerics.Vector3.UnitX,cuts.Pose)*10) is {} end)
            projectedCuts=(cuts.Index,centre,Math.Clamp(System.Numerics.Vector2.Distance(centre,end),16,140));
        bool showSigns=f.UiVisible && !f.TitleOpen && !f.ModalOpen && !f.PhotoModeActive && !f.DialogueOpen &&
           f.Snapshot.Conversation==null && !f.BuildModeActive && !controls.InControl && !open && f.OpenScreens.Count==0;
        if(showSigns)
            foreach(var seat in Territory.Visible(f.Snapshot))
                if(seat.Building is {} roof && System.Numerics.Vector3.DistanceSquared(f.CameraEye,roof)<2400*2400 &&
                   (seat.BuildingKey==null || !f.ShownFloors.ContainsKey(seat.BuildingKey)) &&
                   f.Project(roof+System.Numerics.Vector3.UnitY*60) is {} point)
                    signs.Add((seat.HallName,point));
        if(showSigns && f.Selected.Count==1 && f.Snapshot.Characters.FirstOrDefault(c=>c.Id==f.Selected[0]) is {} visitor) {
            foreach(var c in f.Snapshot.Characters) {
                if(c.IsPlayer || c.Body is {Dead:true} or {Unconscious:true} ||
                   System.Numerics.Vector3.DistanceSquared(visitor.Position,c.Position)>65*65 ||
                   !Order.All.Any(o=>c.RecordId==o.Registrar)) continue;
                if(f.Project(c.Position+System.Numerics.Vector3.UnitY*20) is {} head)
                    signs.Add((c.Name+" / Registrar",head));
            }
        }
        if(squadTargets!=null && (world!=f.WorldNumber || !group.SequenceEqual(squadTargets))) {
            squadTargets=null;
            host?.CloseWindow("squadarts");
        }
        Path.AudienceFrame(f);
        if(panel!=null && !host!.IsWindowOpen(panel)) { open=false; panel=null; }
        if(world!=f.WorldNumber || f.Selected.Count!=1 || f.Selected[0]!=requested) requested=CharacterId.None;
        // Other nonmodal windows can coexist with Arts. Keep keyboard input
        // in the focused editor, including our own robe and art editors.
        journalBlocked=f.TextInputFocused && !(open && tab is 9 or 10);
        var id=controls.HudEligible && f.Selected.Count==1 ? f.Selected[0] : CharacterId.None;
        SelectFighter(f.WorldNumber,id,f.Paused);
        view=f.Snapshot.MurimJournal();
        martial=f.Snapshot.MurimRealm()?.Record;
        if(martial?.Who!=lead) martial=null;
        if(view?.Who!=lead) view=null;
        if(view!=null && Available) {
            if(requested==lead) ShowRequested();

        }
        SyncPanel(f);
    }
    internal void SelectFighter(int nextWorld,CharacterId id,bool isPaused) {
        bool changed=world!=nextWorld || lead!=id;
        // Leave the same native window mounted for portrait swaps. Editors and
        // other explicitly targeted windows must never follow the selection.
        if(controls.InControl || journalBlocked || changed && (world!=nextWorld ||
            lead.IsNone || id.IsNone || PanelId(tab)!="arts")) open=false;
        world=nextWorld; lead=id; paused=isPaused;
        if(!paused || changed) pending="";
        if(!changed) return;
        view=null; martial=null; confirmSect=null; browsing=forgetting=null; leaf=1; point=selectedText=-1;
        libraryPage=planIndex=doctrine=0; confirmDesign=false;
        if(!open) tab=1;
        if(!id.IsNone) Send(Move.Observe);
    }
    public void Register(UiRegistration r)
    {
        Path.Conversation(r);
        Fieldwork.Menus(r,this);
        Territory.Register(r);
        RegisterFieldMenus(r);
        var signStyle=r.RegisterStyle("hallSign",new(){Background=new(.075f,.06f,.045f,.91f),Text=new(1,.84f,.51f,1),TextAlign="Center"});
        r.Contribute(UiSlots.Overlay,f=>{
            var root=new UiNode(r.Key("hallSigns")){Visible=signs.Count>0,Pickable=false,Placement=new(f.Viewport.Width,f.Viewport.Height,0,0)};
            foreach(var (name,p) in signs) {
                if(p.X<0 || p.X>f.Viewport.Width || p.Y<0 || p.Y>f.Viewport.Height) continue;
                float width=Math.Min(f.Viewport.Width,Math.Max(202,10*name.Length+24));
                root.Children.Add(new UiNode(r.Key("hall"+root.Children.Count),UiNodeKind.Label){
                    Style=signStyle,Text=name,Pickable=false,
                    Placement=new(width,29,Math.Clamp(p.X-width/2,0,f.Viewport.Width-width),Math.Max(0,p.Y-29))});
            }
            return root;
        });
        var scar=r.RegisterStyle("scar",new(){Background=new(.77f,.27f,.19f,1)});
        var pinStyle=r.RegisterStyle("pin",new(){Text=new(.06f,.05f,.04f,1),TextAlign="Center",Hover=new(1,.91f,.63f,.35f)});
        var block=r.RegisterStyle("block",new(){Text=Markers.Green,TextAlign="Center"});
        var rim=r.RegisterStyle("rim",new(){Background=new(.59f,.45f,.24f,1)});
        var paper=r.RegisterStyle("paper",new(){Background=new(.12f,.115f,.11f,1)});
        var inset=r.RegisterStyle("inset",new(){Background=new(.084f,.08f,.075f,1)});
        var label=r.RegisterStyle("ink",new(){Text=new(.94f,.89f,.76f,1)});
        var gold=r.RegisterStyle("gold",new(){Text=new(.97f,.75f,.39f,1)});
        var jade=r.RegisterStyle("jade",new(){Background=new(.25f,.56f,.46f,1)});
        var button=r.RegisterStyle("button",new(){Background=new(.2f,.17f,.14f,1),Text=new(.93f,.88f,.76f,1),
            Hover=new(.32f,.26f,.18f,1),Active=new(.15f,.26f,.22f,1),TextAlign="Center"});
        var active=r.RegisterStyle("active",new(){Background=new(.35f,.26f,.14f,1),Text=new(1,.85f,.52f,1),
            Hover=new(.43f,.32f,.18f,1),TextAlign="Center"});
        void Choose(UiEventKind kind,string argument,string value) {
            if(kind==UiEventKind.Text && open && tab==10 && argument=="artName") {
                draft=draft with {Name=value}; confirmDesign=false; return;
            }
            if(kind==UiEventKind.Text && open && tab==9) {
                if(argument=="cloth") cloth=value;
                if(argument=="trim") trim=value;
                return;
            }
            if(kind!=UiEventKind.Press) return;
            var a=argument;
            if(a=="toggle") { Toggle(); return; }
            if(!open || !Available || view?.Who!=lead) return;
            if(a.StartsWith("sectCmd/") && tab==3 && martial is {} record && record.Who==lead) {
                var sheet=record.Sect;
                foreach(var cmd in sheet.Commands) {
                    if(a!=$"sectCmd/{lead.Slot}/{lead.Generation}/{cmd.Action}/{cmd.Page}") continue;
                    if(cmd.Confirm && !Confirmed(record,cmd)) {
                        confirmSect=(lead,cmd.Action,cmd.Page,sheet.HeirKey,Environment.TickCount64+5000);
                        return;
                    }
                    confirmSect=null;
                    if(cmd.Action==Move.Read) SectPage(lead,cmd.Page);
                    else Send(cmd.Action,page:cmd.Page,heir:cmd.Action==Move.Retire?sheet.HeirKey.ToString():null);
                    return;
                }
                return;
            }
            confirmSect=null;
            if(tab is 2 or 4 && martial?.Who==lead && a.StartsWith($"social/{lead.Slot}/{lead.Generation}/") &&
               int.TryParse(a[(a.LastIndexOf('/')+1)..],out int social)) {
                if(social==11) Send(Move.Circuit);
                else if(social is >=0 and <=10 && social!=6) Send(Move.Jianghu,page:social);
                return;
            }
            if(a!="forgetManual") forgetting=null;
            if(a.StartsWith("guide/") && int.TryParse(a[6..],out int topicId) && (uint)topicId<GuidePages.Length) { topic=topicId; return; }
            if(a is "preset5" or "preset6" or "preset7") { Send(Move.Policy,page:a[^1]-'0'); return; }
            if(a=="tab11") { selectedText=-1; libraryPage=0; }
            if(a=="tab1") { browsing=null; leaf=1; }
            if(a=="plans" && view!=null) {
                int found=Array.FindIndex(view.Plans,x=>Current(view) is {} e && (e.Common>=0?x.Slot==e.Common:x.Book==e.Art));
                planIndex=Math.Max(0,found); tab=22; return;
            }
            if(tab==22 && view is {Plans.Length:>0} plans) {
                int count=plans.Plans.Length;
                if(a=="planNext" || a=="planPrev") {
                    planIndex=(planIndex+count+(a=="planNext"?1:-1))%count;return;
                }
                if(a.StartsWith("rule-") && int.TryParse(a.Substring(5),out int mode) && planIndex<count) {
                    var row=plans.Plans[planIndex];
                    if(CanMeditate && !journalBlocked) {
                        enqueue(new Intent(lead,Move.Tactics,0){Tick=0,Page=row.Slot,Design=row.Book,Destination=mode});
                        if(paused) pending="Queued. Unpause to apply this action.";
                    }
                    return;
                }
            }
            if(tab==11 && view!=null && a.StartsWith("edition/")) {
                if(int.TryParse(a.Substring(8),out int edition) && edition>=1 && edition<=view.Edition && edition<=4)
                    libraryPage=edition;
                return;
            }
            if(tab==11 && view!=null && (a.StartsWith("title/") || a.StartsWith("issue/"))) {
                var titles=Catalogue(view);
                if(!int.TryParse(a.Substring(6),out int index) || (uint)index>=titles.Length) return;
                if(a.StartsWith("title/")) { selectedText=index; return; }
                if(selectedText!=index) return;
                var offer=titles[index];
                if(offer.Status=="Claim free") Send(Move.ClaimPages,page:offer.Page,design:offer.Book);
                if(offer.Status=="Available") Send(Move.Library,page:offer.Page,destination:offer.Slot,meritQuote:offer.Price);
                return;
            }
            if(tab==1 && view!=null && Current(view) is {} entry) {
                if(a.StartsWith("pick/") || a.StartsWith("use/")) {
                    var picked=Known(view).FirstOrDefault(x=>RowKey(x)==a.Substring(a.IndexOf('/')+1));
                    if(picked==null) return;
                    browsing=picked.Art; leaf=picked.Pages;
                    if(a.StartsWith("pick/")) return;
                    entry=picked;
                    a=nameof(Move.EquipSignature);
                }
                if(a=="earlierRows" || a=="laterRows") {
                    var list=Known(view); int n=list.Length;
                    int group=Array.IndexOf(list,entry)/Rows+(a=="earlierRows"?-1:1);
                    var next=list[Math.Clamp(group,0,(n-1)/Rows)*Rows];
                    browsing=next.Art; leaf=next.Pages; return;
                }
                if(a.StartsWith("leaf") && int.TryParse(a.Substring(4),out int num)) {leaf=num;return;}
                if(a=="forgetManual") {
                    if(forgetting==entry.Art) {
                        if(entry.Common>=0) Send(Move.ForgetArt,page:entry.Common);
                        else Send(Move.ForgetSignature,design:entry.Art);
                        forgetting=null;
                    }
                    else forgetting=entry.Art;
                    return;
                }
                if(Enum.TryParse<Move>(a,out var op) && op is Move.CopyPage or Move.EquipSignature) {
                    browsing=entry.Art;
                    if(entry.Common>=0) {
                        Send(op,page:leaf,destination:entry.Common);
                    } else Send(op,page:leaf,design:entry.Art);
                    return;
                }
            }
            if(a=="creator" && view!=null) {
                if(view.Home) draft=view.Signature??Design.Default;
                confirmDesign=false; tab=10; return;
            }
            if(tab==10 && view!=null) {
                if(a=="commitDesign" && draft.Valid) {
                    if(!view.Home) { tab=9; return; }
                    if(!confirmDesign) { confirmDesign=true; return; }
                    Send(Move.TeachSignature,design:draft); open=false; confirmDesign=false; return;
                }
                confirmDesign=false;
                if(a.StartsWith("power") && int.TryParse(a.Substring(5),out var tier) && (uint)tier<5) {
                    draft=draft with {Power=tier}; return;
                }
                if(a=="prevFocus" || a=="nextFocus") {
                    int count=Design.Labels.Length;
                    draft=draft with {Focus=(draft.Focus+count+(a=="nextFocus"?1:-1))%count};
                    draft=draft with {Form=draft.EffectiveForm}; return;
                }
                if(a=="prevForm" || a=="nextForm") {
                    int form=draft.EffectiveForm;
                    do {
                        form=(form+(a=="nextForm"?1:5))%6;
                        draft=draft with {Form=form};
                    } while(draft.EffectiveForm!=form);
                    return;
                }
            }
            if(a=="tab5") point=-1;
            if(a.StartsWith("point") && int.TryParse(a.Substring(5),out int marker) && (uint)marker<20) {
                point=marker; return;
            }
            if(a.StartsWith("refine:") && int.TryParse(a.Substring(7),out int upgrade)) {
                Send(Move.Open,page:upgrade); return;
            }
            if(a=="openPoint" && view!=null && view.Opened<20) {
                Send(Move.Open,page:(point<0?view.OrderOfOpening[view.Opened]:point)+1);
                point=-1; return;
            }
            if(a=="saveDye" && tab==9 && view!=null) {
                if(!RobeColours.Parse(cloth,out var main) || !RobeColours.Parse(trim,out var accent)) return;
                Send(view.Home?Move.SetColours:Move.Found,main:main,accent:accent,design:draft);
                open=false; return;
            }
            if(a=="jade") { Pick(RobeColours.Default); return; }
            if(a=="ink") { Pick(new(0x202331,0xAF374D)); return; }
            if(a=="snow") { Pick(new(0xEAE3CF,0x45737C)); return; }
            if(a=="plum") { Pick(new(0x733B57,0xEFC59E)); return; }
            if(tab==23 && view?.Desk is {} desk && a.StartsWith("govern-") && int.TryParse(a.Substring(7),out int decision)){
                if(view.Who==lead && decision is >=0 and <=10) {
                    enqueue(new Intent(lead,Move.Govern,0){Tick=0,Page=decision,ExamId=decision is 3 or 5?desk.Target:null,
                        Bench=decision==10?desk.LastHall:null});
                    if(paused)pending="Queued. Unpause to apply this order.";
                }
                return;
            }
            if(a=="nextMember") { Send(Move.Living,page:3); return; }
            if(a.StartsWith("depth-") && int.TryParse(a.Substring(6),out int method)) { Send(Move.Depth,page:method); return; }
            if(a.StartsWith("tale-") && int.TryParse(a.Substring(5),out int tale)) { Send(Move.Afterfall,page:tale); return; }
            if(a=="way+" || a=="way-") { doctrine=(doctrine+Order.All.Length+(a=="way+"?1:-1))%Order.All.Length; return; }
            if(a.StartsWith("world-") && int.TryParse(a.Substring(6),out int site)) { Send(Move.Heritage,page:site); return; }
            if(a.StartsWith("tab") && int.TryParse(a.Substring(3),out int t) && t is 0 or 1 or 2 or 3 or 4 or 5 or 6 or 8 or 9 or 10 or 11 or 15 or 18 or 19 or 20 or 21 or 23) tab=t;
            else if(a.StartsWith("seat") && int.TryParse(a.Substring(4),out int seat)) Send(Move.Visit,page:seat);
            else if(a.StartsWith("art") && int.TryParse(a.Substring(3),out int i)) Send(Move.SelectArt,page:i);
            else if(Enum.TryParse<Move>(a,out var move)) {
                if(move==Move.Diagnose) tab=0;
                if(move==Move.Directory && view?.Campaign==true && !view.Home) tab=8;
                Send(move);
            }
        }
        choose=Choose;
        FaithfulControls(r,button,active,label,gold,rim,paper,inset);
        WindowPlacement? faithfulPlacement=null;
        System.Numerics.Vector2 faithfulOffset=default;
        float faithfulScale=1;
        var drag=r.RegisterAction("dragArts",e=>{
            if(!classic || !open || faithfulPlacement==null) return;
            if(e.Kind==UiEventKind.Drag) faithfulOffset=faithfulPlacement.Position(faithfulOffset+e.Delta/faithfulScale,true);
            if(e.Kind==UiEventKind.Release) faithfulOffset=faithfulPlacement.Position(faithfulOffset,false);
        });
        var click=r.RegisterAction("choose",e=>Choose(e.Kind,e.Argument,e.Text));
        r.Contribute(UiSlots.Overlay,f=>{
            classic=f.Mode!=UiMode.Meitou;


            if(!open || lead.IsNone || (!classic && host!=null)) {
                return new UiNode(r.Key("off")){Visible=false,Pickable=false};
            }
            return Layout(f);
        });
        content=()=>Layout(null);
        UiNode Layout(UiFrameContext? f) {
            float w=f?.Viewport.Width??1100,h=f?.Viewport.Height??660;
            bool recordPage=tab is 0 or 2 or 3 or 4;
            bool personal=recordPage || tab is 1 or 5 or 6 or 15 or 22;
            int widthBase=personal?1080:606,offset=personal?0:213;
            float s=f==null?1:Math.Clamp(Math.Min((w-20)/widthBase,(h-110)/550),.1f,1.3f);
            float x0=(w-widthBase*s)/2,y0=Math.Max(60,(h-550*s)*.4f);
            if(f?.Mode==UiMode.Faithful) {
                if(faithfulPlacement==null) {
                    faithfulPlacement=new("faithful-arts");
                    faithfulOffset=faithfulPlacement.Position(default,false);
                }
                faithfulScale=s;
                float left=Math.Clamp(x0+faithfulOffset.X*s,0,Math.Max(0,w-widthBase*s));
                float top=Math.Clamp(y0+faithfulOffset.Y*s,0,Math.Max(0,h-550*s));
                faithfulOffset=new((left-x0)/s,(top-y0)/s);
                x0=left; y0=top;
            }
            var box=new UiNode(r.Key("record")){Layer=UiOverlayLayer.Popup,Style=rim,Placement=new(widthBase*s,550*s,x0,y0)};
            int key=0;
            void Rect(float x,float y,float width,float height,string style) {
                if(width>0) box.Children.Add(new UiNode(r.Key("field"+key++)){Style=style,Pickable=false,
                    Placement=new(width*s,height*s,(x-offset)*s,y*s)});
            }
            float Fit(string text,float width,float scale) {
                if(f==null) return scale;
                var size=f.Measure(text,scale:scale*s);
                return scale*s*Math.Min(1,(width-10)*s/Math.Max(1,size.X));
            }
            void Line(int y,string text,bool title=false,int x=238,int width=554) =>
                box.Children.Add(new UiNode(r.Key("line"+key++),UiNodeKind.Label){Text=text,Style=title?gold:label,
                    Placement=new(width*s,25*s,(x-offset)*s,y*s),TextScale=Fit(text,width,title?1:.92f),Pickable=false});
            void Button(float x,int y,float width,string text,object cmd,bool selected=false,int height=34,string tip="") =>
                box.Children.Add(new UiNode(r.Key($"b{lead.Slot}_{lead.Generation}_{key++}"),UiNodeKind.Button){Style=selected?active:button,
                    Placement=new(width*s,height*s,(x-offset)*s,y*s),Text=text,Tooltip=tip,Pointer=UiPointerEvents.Release,Action=click,Argument=cmd.ToString()!,TextScale=Fit(text,width,.92f)});
            void Row(int y,params (string name,object cmd)[] items) {
                float width=560f/items.Length;
                for(int i=0;i<items.Length;i++) Button(238+i*width,y,width-6,items[i].name,items[i].cmd);
            }
            var v=view;
            void Frame(int x,int y,int width,int height) {
                Rect(x,y,width,height,rim);
                Rect(x+1,y+1,width-2,height-2,inset);
            }
            if(f!=null) {
                Rect(offset+2,2,widthBase-4,546,paper);
                Rect(offset+5,5,widthBase-10,39,inset);
                if(classic) box.Children.Add(new UiNode(r.Key("dragTitle")){
                    Placement=new((personal?266:473)*s,39*s,5*s,5*s),Action=drag,
                    Pointer=UiPointerEvents.Drag|UiPointerEvents.Release});
            }
            if(personal) {
                Line(11,v?.Name??"Loading",true,18,248);
                Button(278,7,110,"Arts","tab1",tab is 1 or 5 or 15 or 22);
                Button(394,7,162,"Martial Record","tab0",tab==0);
                Button(562,7,108,"Jianghu","tab2",tab==2);
                Button(676,7,86,"Sect","tab3",tab==3);
                Button(768,7,90,"Titles","tab4",tab==4);
                Button(864,7,90,"Guide","tab6",tab==6);
            } else if(f!=null) Line(11,Heading(tab).ToUpperInvariant()+"    /    "+(v?.Name??"Loading"),true,offset+17,440);
            if(f!=null) Button(offset+widthBase-118,7,105,"Close","toggle");
            if(v==null) { Line(180,"Unpause to read this fighter's record."); return box; }

            if(recordPage) {
                if(martial is not {} record || record.Who!=lead) {
                    Line(180,"Waiting for this fighter's record.");
                    return box;
                }
                void Column(int x,int width,string[] rows) {
                    Frame(x,54,width,437);
                    for(int n=0;n<rows.Length;n++)
                        Line(72+n* Math.Min(48,393/Math.Max(1,rows.Length-1)),rows[n],n==0,x+13,width-26);
                }
                if(tab==0) {
                    Column(12,345,record.Cultivation);
                    Column(367,345,record.Combat);
                    Column(722,346,record.Aptitude);
                } else if(tab==3) {
                    Column(12,586,record.Sect.Lines);
                    Frame(608,54,460,437);
                    Button(622,72,432,v.Standing==0?"Entrance exam":v.Standing==4?"School status":"Mission and training details","tab20");
                    for(int i=0;i<record.Sect.Commands.Length;i++) {
                        var cmd=record.Sect.Commands[i];
                        Button(622+220*(i%2),124+62*(i/2),212,(Confirmed(record,cmd)?"Confirm ":"")+cmd.Label,
                            $"sectCmd/{lead.Slot}/{lead.Generation}/{cmd.Action}/{cmd.Page}",cmd.On,43,cmd.Hint);
                    }
                } else {
                    Column(12,608,tab==2?record.Social:record.Titles);
                    Frame(630,54,438,437);
                    void Act(int i,string label,int action,string hint="")=>
                        Button(644+209*(i%2),73+75*(i/2),201,label,$"social/{lead.Slot}/{lead.Generation}/{action}",false,44,hint);
                    if(tab==2) {
                        Act(0,"Hide / reveal",0); Act(1,"Read fighter",1); Act(2,"Find master",5);
                        Act(3,"Swear oath",2); Act(4,"End oath",3); Act(5,"Take pupil",10);
                        Act(6,"Trace rival",4); Act(7,"Standings",11);
                    } else Act(0,"Cycle title",7);
                    if(record.Titles[8].Length>0) {
                        Act(tab==2?8:2,"Accept challenge",8,record.Titles[8]);
                        Act(tab==2?9:3,"Decline challenge",9,record.Titles[8]);
                    }
                }
                Line(505,pending.Length>0 && v.Feedback.Length==0?pending:v.Feedback.Length>0?v.Feedback:record.Summary,true,23,1034);
                return box;
            }
            if(tab==5) {
                bool Sound(int index)=>Array.IndexOf(v.OrderOfOpening,index)<v.SoundChannels;
                int next=v.OrderOfOpening[Math.Min(v.Opened,19)];
                int chosen=point<0?next:point;
                var channel=Meridian.All[chosen];

                Frame(12,54,226,437); Frame(752,54,316,437);
                int start=chosen<12?0:12;
                Button(20,61,104,"Primary","point0",start==0);
                Button(129,61,101,"Extra","point12",start==12);
                for(int i=start;i<(start==0?12:20);i++) {
                    int y=102+(i-start)*32;
                    Rect(21,y,4,28,Sound(i)?jade:v.ChannelLevels[i]>0?scar:i==next?rim:button);
                    box.Children.Add(new UiNode(r.Key("list"+i),UiNodeKind.Button){
                        Style=i==chosen?active:button,Action=click,Argument="point"+i,Pointer=UiPointerEvents.Release,
                        Placement=new(199*s,28*s,30*s,y*s),Text=$"{Disciple.Channels[i]}"+(v.ChannelLevels[i]>0?$"   L{v.ChannelLevels[i]}":""),TextScale=.84f*s});
                }
                if(start==12) {
                    LeftNote(380,"EXTRAORDINARY",true);
                    LeftNote(415,"Open the twelve primary");
                    LeftNote(442,"channels first.");
                }
                void LeftNote(int y,string t,bool hi=false)=>Line(y,t,hi,23,205);
                Line(56,"FRONT",true,257,116);
                Line(56,"BACK",true,510,113);
                Line(56,$"{v.SoundChannels} / 20 sound",false,627,115);
                var red=new System.Numerics.Vector4(.92f,.32f,.22f,1);
                var amber=new System.Numerics.Vector4(1,.76f,.34f,1);
                var green=new System.Numerics.Vector4(.32f,.83f,.70f,1);
                var grey=new System.Numerics.Vector4(.50f,.48f,.43f,1);
                var focus=new System.Numerics.Vector4(1,.94f,.72f,1);
                void Layer(string name,int x,int y,int width,int height,System.Numerics.Vector4 colour) {
                    box.Children.Add(new UiNode(r.Key("plate"+key++),UiNodeKind.Image){Image=f==null?"channels/"+name+".png":System.IO.Path.Combine(
                        System.IO.Path.GetDirectoryName(swatch)!,"channels",name+".png"),
                        Tint=colour,Pickable=false,Placement=new(width*s,height*s,(x-offset)*s,y*s)});
                }
                int Origin(bool back)=>back?496:244;
                Layer("front",244,84,250,400,System.Numerics.Vector4.One);
                Layer("back",496,84,250,400,System.Numerics.Vector4.One);
                for(int i=0;i<20;i++) {
                    if(i==chosen) continue;
                    var ink=Sound(i)?green:v.ChannelLevels[i]>0?red:i==next?amber:grey;
                    Layer(i.ToString(),Origin(Meridian.All[i].Back),84,250,400,ink with {W=v.ChannelLevels[i]>0?.72f:.35f});
                }
                Layer(chosen.ToString(),Origin(channel.Back),84,250,400,focus);
                for(int i=0;i<20;i++) {
                    var m=Meridian.All[i];
                    int x=Origin(m.Back)+125+m.X,y=84+m.Y;
                    int radius=i==chosen?15:11;
                    Layer("pin",x-radius,y-radius,2*radius,2*radius,i==chosen?focus:Sound(i)?green:v.ChannelLevels[i]>0?red:i==next?amber:grey);
                    box.Children.Add(new UiNode(r.Key("node"+i),UiNodeKind.Button){
                        Style=pinStyle,Action=click,Argument="point"+i,Pointer=UiPointerEvents.Release,Tooltip=Disciple.Channels[i],
                        Placement=new(24*s,24*s,(x-12)*s,(y-12)*s),Text=(i+1).ToString(),TextScale=.73f*s});
                }
                void Info(int y,string text,bool hi=false)=>Line(y,text,hi,766,289);
                Info(62,v.Artificial?(chosen<12?"ARTIFICIAL MERIDIAN":"AUXILIARY CIRCUIT"):chosen<12?"PRIMARY MERIDIAN":"EXTRAORDINARY VESSEL",true);
                Info(94,$"{chosen+1:00}    {Disciple.Channels[chosen]}");
                Info(124,channel.Course);
                Info(151,Meridian.Benefits[chosen],true);
                int level=v.ChannelLevels[chosen];
                bool max=level==Disciple.ChannelCosts.Length, locked=level>=v.ChannelCap;
                int price=max?0:Disciple.ChannelCosts[level];
                bool blocked=v.Opened>v.SoundChannels || v.DantianDamage>=3;
                int limit=Disciple.OpenLimits[v.ChannelCap-1];
                bool gated=level==0 && (v.Opened>=limit || (chosen>=12 && v.Opened<12));
                int flow=v.SoundChannels+(Sound(0)?v.ChannelLevels[0]-1:0);
                Info(178,Sound(chosen)?$"Level {level} / 9    Realm limit {v.ChannelCap}":level>0?"SCARRED    /    Benefit disabled":"SEALED",true);
                Info(204,v.DantianDamage>=3?(v.Artificial?"Core shattered permanently":"Dantian shattered permanently"):v.DantianDamage>0 || blocked?"Treat scars in a Medicinal Bath":max?"Capacity gained    +10 qi":$"Capacity    {v.Capacity}  to  {v.Capacity+(level==0?2:1)}");
                int extra=Sound(chosen)?level-1:0;
                Info(230,$"{Realm.Specialties[chosen].label} +{extra*.5:0.#}"+(max || blocked?"":level==0?"  /  +0.5 per refinement":$" to +{(extra+1)*.5:0.#}"));
                Info(256,$"Qi    {Amount(v.Qi)} / {v.Capacity}"+(max?"":$"    /    Cost {price}"));
                Rect(766,286,288,1,rim);
                Info(301,$"Open {v.Opened} / {limit}   Qi gain +{flow}%"+(!blocked && !max && (chosen==0 || level==0)?$" to +{flow+1}%":""));
                Info(330,gated?(chosen>=12 && v.Opened<12?"Open all 12 primary channels first":"Requires "+Disciple.OpeningRealm(v.Opened)):blocked?"Scars prevent further training":v.Injury>0?(v.Artificial?"Meditate or repair (Robotics 25+)":"Meditate to heal internal injury"):max?"Fully refined":locked?"Requires "+Disciple.Ranks[level]:v.Capacity<price?"Raise your Qi capacity first":v.Qi<price?$"Meditate until you have {price} Qi":"Stand still outside combat.");
                if(v.DantianDamage>=3) Info(369,"Permanently Uninitiated",true);
                else if(blocked) Button(766,368,288,"Locate apothecary","world-3");
                else if(level==0 && !gated && v.Injury==0 && v.Qi>=price)
                    Button(766,368,288,"Open channel  /  15 qi","openPoint",true);
                else if(level>0 && !locked && v.Injury==0 && v.Qi>=price)
                    Button(766,368,288,$"Refine to L{level+1}  /  {price} qi","refine:"+(level*20+chosen+1),true);
                else if(chosen!=next && v.Opened<20)
                    Button(766,368,288,"Next  /  "+Disciple.Channels[next],"point"+next);
                else if(!locked && !gated) Info(369,v.Injury>0?"Injured":$"Need {price} qi",true);
                Button(766,414,139,Sitting?"End meditation":"Meditate",Move.Meditate);
                Button(911,414,143,"Share qi",Move.Transfer);
                Rect(766,465,9,9,jade);Line(457,"Open",false,779,62);
                Rect(852,465,9,9,rim);Line(457,"Next",false,865,62);
                Rect(940,465,9,9,button);Line(457,"Sealed",false,953,90);
                Line(505,pending.Length>0?pending:v.Feedback.Length>0?v.Feedback:"Select a number or channel name to trace its path. Inspecting a channel costs no qi.",true,offset+23,widthBase-46);
                return box;
            }
            if(personal) {
            Frame(12,54,204,175);
            Frame(12,237,204,254);
            void Left(int y,string text,bool title=false)=>Line(y,text,title,23,185);
            Left(64,"AFFILIATION",true);
            Left(92,v.Sect);
            Left(117,"MASTER",true);
            Left(143,v.Mentor);
            Left(170,"MARTIAL ARTS",true);
            Left(196,v.Equipped);
            Left(244,"BREAKTHROUGH",true);
            var requirements=v.Conditions.Split("   ",StringSplitOptions.RemoveEmptyEntries);
            for(int i=0;i<requirements.Length;i++) Left(271+26*i,requirements[i],i==0);
            if(v.NextStep!="") {
                Left(376,"NEXT STEP",true);
                var steps=v.NextStep.Split('|');
                Left(401,steps[0]);
                if(steps.Length>1) Left(426,steps[1]);
            }


            Frame(816,54,252,437);
            void Right(int y,string text,bool title=false)=>Line(y,text,title,828,228);
            void Action(int y,string name,object cmd)=>Button(828,y,228,name,cmd,cmd.ToString()=="tab5" && tab==5);
            Right(64,v.Artificial?"ARTIFICIAL DANTIAN":"CULTIVATION",true);
            Right(96,v.Realm);
            Right(130,$"Qi    {Amount(v.Qi)} / {v.Capacity}");
            Rect(828,158,228,6,button); Rect(828,158,228*Math.Clamp(v.Fill,0,1),6,jade);
            Right(175,$"Combat XP    {Amount(v.Experience)} / {v.Required}");
            Rect(828,203,228,6,button); Rect(828,203,228*Math.Clamp((float)v.Experience/Math.Max(1,v.Required),0,1),6,rim);
            Action(225,Sitting && v.JobAssigned?"Stop meditation job":Sitting?"End meditation":"Meditate",Move.Meditate);
            Action(268,"Breakthrough",Move.Breakthrough);
            Action(311,"Meridians","tab5");
            Action(354,"Examine",Move.Diagnose);
            Button(828,397,228,"Qi policy  /  "+v.Flow,Move.Policy,tip:v.Flow switch {
                "Conserve"=>"No Qi spent on techniques. Click to reserve one third instead.",
                "Balanced"=>"Keep one third for later. Click to spend freely.",
                "Force"=>"Spend freely. Click to suppress Qi and lose realm bonuses.",
                _=>"Realm bonuses suppressed. Click to restore bonuses and conserve Qi."
            });
            Action(440,v.JobAssigned?"Remove meditation job":"Assign meditation job",Move.Job);
            Frame(225,54,582,437);
            Button(238,64,274,$"Martial Arts   {v.Slots} / {v.Limit}","tab1",tab==1);
            Button(518,64,274,"Methods","tab15",tab==15);
            } else {
                Frame(225,54,582,437);
                Line(65,tab==11 && v.Standing>0?v.Sect:f==null?v.Name+"    /    "+v.Realm:Heading(tab).ToUpperInvariant(),true);
            }
            Rect(235,106,560,1,rim);
            string hint=personal && Sitting ? v.Retreat
                : tab==11?"Right-click a manual in inventory to study for one hour."
                : tab==9?"First issue equips school robes and stows current armour if there is room."
                : tab==22?v.Bonus
                : tab==1?"Right-click a manual in inventory to study it. Open ARTS / Sect for the library."
                : "Guide covers the controls and first steps. Unpause to apply actions.";
            Line(505,pending.Length>0 && v.Feedback.Length==0?pending:v.Feedback.Length>0?v.Feedback:hint,true,offset+23,widthBase-46);
            switch(tab) {
                case 10: {
                    Line(113,f==null?"Art name":"ART CREATOR",true,238,174);
                    box.Children.Add(new UiNode(r.Key("artName"),UiNodeKind.TextBox){Text=draft.Name,Style=label,
                        Action=click,Argument="artName",MaxLength=24,TextScale=.92f*s,Placement=new(362*s,31*s,(428-offset)*s,111*s)});
                    void Cycle(int y,string title,string value,string code) {
                        Line(y+3,title,true,238,120);
                        Button(360,y,48,"<","prev"+code);
                        Line(y+4,value,false,427,296);
                        Button(740,y,50,">","next"+code);
                    }
                    Cycle(152,"Specialty",Design.Labels[draft.Focus]+(draft.Build().WeaponArt?" only":""),"Focus");
                    for(int i=0;i<5;i++) Button(238+112*i,194,106,"+"+(draft with {Power=i}).Cap+"%","power"+i,draft.Power==i);
                    Cycle(233,"Technique",Techniques.Names[draft.EffectiveForm],"Form");
                    Line(268,Techniques.Hints[draft.EffectiveForm]);
                    Line(293,"Base at mastery    "+draft.Core(4),true);
                    Line(318,"Training points   /   extra specialty bonus");
                    for(int i=0;i<5;i++) {
                        int x=238+i*112;
                        Line(343,new[]{"Entry","Minor","Major","Perfect","Transcend"}[i],false,x,108);
                        Line(368,$"{draft.Goal(i)}   +{draft.Percent(i)}%",true,x,108);
                    }
                    Line(401,!draft.Valid?"Name required. Use up to 24 characters without #.":v.Home?
                        "Existing arts and mastery stay in each disciple's library.":"Higher bonuses take more practice. The usual skill soft cap applies.");
                    Button(238,440,205,"Cancel",v.Home?"toggle":"tab9");
                    if(draft.Valid) Button(450,440,340,!v.Home?"Use at founding":confirmDesign?"Confirm replacement":"Teach school","commitDesign",true);
                    break;
                }
                case 11: {
                    var titles=Catalogue(v);
                    if(titles.Length==0) {
                        Line(131,"Join a sect to use its library.");
                        Button(239,435,550,"Sect status","tab20");
                        break;
                    }
                    if((uint)selectedText>=titles.Length) selectedText=0;
                    var choice=titles[selectedText];
                    Line(110,"MANUAL",true,238,166);
                    Line(110,"RANK",true,406,73);
                    Line(110,"PAGE",true,480,53);
                    Line(110,"KNOWN",true,534,64);
                    Line(110,"MERIT",true,600,62);
                    Line(110,"STATUS",true,663,130);
                    for(int i=0;i<titles.Length;i++) {
                        var row=titles[i]; int y=137+i*28;
                        bool sel=i==selectedText;
                        Button(237,y,164,row.Name,"title/"+i,sel,26,row.Detail);
                        Line(y,row.Slot>=0 && row.Page==4?"Personal":Order.Ranks[row.Slot<0?row.Minimum:row.Page],sel,406,73);
                        Line(y,row.Page.ToString(),sel,480,53);
                        Line(y,row.Learned==0?"-":row.Learned.ToString(),sel,534,64);
                        Line(y,row.Slot<0?"Free":row.Price==0?"-":row.Price.ToString(),sel,600,62);
                        Line(y,row.Status,sel,663,130);
                    }
                    Rect(236,391,558,1,rim);
                    Line(395,choice.Name+"   /   "+choice.Detail,true);
                    string info=choice.Status switch {
                        "Locked"=>"Requires "+Order.Ranks[choice.Minimum]+" Disciple.",
                        "Learned"=>"You already know this edition.",
                        "In pack"=>"You already carry this edition. Right-click it to study.",
                        "Issued"=>"Your sect has already issued this teaching.",
                        "Suspended"=>"Your library privileges are suspended.",
                        "Visit hall"=>"Buy inside your Sect Hall or in sight of a sect officer.",
                        "Low merit"=>"Earn "+(choice.Price-v.Merit)+" more merit.",
                        "Claim free"=>"Your rank grants these pages for free.",
                        _=>v.Slots>=v.Limit && choice.Learned==0?"You can buy the text. Free an art slot before studying it.":"Buy in your Sect Hall or in sight of a sect officer."
                    };
                    if(choice.Credit>0 && choice.Price>0)
                        info=$"{choice.Price+choice.Credit} - {choice.Credit} credit = {choice.Price} merit. "+info;
                    Line(420,info);
                    if(choice.Slot<0) Line(454,$"{v.Merit} merit available",true,238,200);
                    else {
                        Line(454,"Page",false,238,48);
                        for(int page=1;page<=4;page++) {
                            int x=285+(page-1)*40;
                            if(page<=v.Edition) {
                                int cost=Manuals.Price(choice.Slot,page,choice.Learned);
                                Button(x,450,38,page.ToString(),"edition/"+page,choice.Page==page,32,
                                    cost==0?"Learned":$"Page {page} / {cost} merit");
                            } else Line(454,"-",false,x+12,20);
                        }
                    }
                    if(choice.Status is "Available" or "Claim free")
                        Button(450,450,343,choice.Slot<0?"Collect "+choice.Name:"Buy "+choice.Name+" "+choice.Page+" / "+choice.Price+" merit","issue/"+selectedText);
                    else if(choice.Slot>=0) Line(454,$"{v.Merit} merit available   /   {choice.Status}",true,464,326);
                    break;
                }
                case 1: {
                    var list=Known(v);
                    if(Current(v) is not {} entry) {
                        Line(122,$"LEARNED ARTS     {v.Slots} / {v.Limit}",true);
                        Line(166,"No arts learned yet.");
                        Line(201,"Right-click a manual in inventory to study it for one hour.");
                        Line(237,"Each new art needs one realm slot. Later pages use the same slot.");
                        Line(291,"RESEARCH A GENERAL ART",true);
                        Line(327,"TEC / Martial schools / Chapter furnishings unlocks the Writing Desk.");
                        Line(362,"In TEC / Martial arts, research a page at a research bench.");
                        Line(397,"Queue the page at a Martial Writing Desk with one Book.");
                        if(v.Standing>0) Button(238,443,554,"Sect Library","tab11");
                        break;
                    }
                    var sig=entry.Art;
                    if(browsing!=sig || leaf>entry.Pages) { browsing=sig; leaf=entry.Pages; }
                    var general=entry.Common>=0?Art.All[entry.Common]:null;
                    int form=general!=null?entry.Common:sig.EffectiveForm;
                    int level=StageOf(entry);
                    string grade=general?.Grade??Disciplines.Label(Disciplines.Grade(sig));
                    string style=general?.Label??Disciplines.Find(sig)?.Style??Design.Labels[sig.Focus];
                    int first=Array.IndexOf(list,entry)/Rows*Rows;
                    Line(107,"ART",true,239,145);
                    Line(107,"PAGE",true,385,42);
                    Line(107,"MASTERY",true,428,91);
                    Line(107,"PRACTICE",true,520,76);
                    Line(107,"WEAPON",true,598,110);
                    if(list.Length>Rows) {
                        if(first>0) Button(709,108,39,"Up","earlierRows",false,23);
                        if(first+Rows<list.Length) Button(749,108,44,"Down","laterRows",false,23);
                    } else Line(107,"LOADOUT",true,709,84);
                    for(int i=first;i<Math.Min(first+Rows,list.Length);i++) {
                        var item=list[i];
                        int y=133+26*(i-first);
                        bool selected=item.Art==sig;
                        string keyArt=RowKey(item);
                        string notes=item.Common>=0?"":Styles78.Description(item.Art);
                        string fit=WeaponFit(item,v.HeldSkill);
                        Line(y,fit,selected,598,110);
                        Button(237,y,147,item.Art.Name,"pick/"+keyArt,selected,25,item.Art.Name+" / "+fit+(notes==""?"":" / "+notes));
                        Line(y,$"{item.Pages} / 4",selected,385,42);
                        {
                            int at=StageOf(item);
                            Line(y,new[]{"Entry","Minor","Major","Perfection","Transcendence"}[at],selected,428,91);
                            int goal=GoalFor(item,Math.Min(item.Pages,at+1));
                            Line(y,at==item.Pages?"Capped":$"{item.Drills} / {goal}",selected,520,76);
                            Rect(520,y+22,72,2,button);
                            Rect(520,y+22,72*Math.Clamp((float)item.Drills/Math.Max(1,goal),0,1),2,jade);
                            Button(709,y,84,item.Equipped?"Remove":"Equip","use/"+keyArt,item.Equipped,25,
                                (item.Equipped?"Unequip ":"Equip ")+item.Art.Name+". "+fit+". Weapon-specific arts only work with matching equipment.");
                        }
                    }
                    Rect(236,344,558,1,rim);
                    Line(346,$"{sig.Name}   /   {grade}   /   {style}   /   {entry.Drills} pts",true);
                    string BonusAt(int n)=>general!=null?general.Details(n,null):$"{sig.Core(n)}   {Design.Labels[sig.Focus]} +{sig.Percent(n)}%";
                    Line(371,forgetting==sig?"Forget this art? Relearning restores your practice.":"At current mastery   "+BonusAt(level));
                    Line(396,$"At page {leaf} mastery   "+BonusAt(leaf));
                    string technique=general==null && Tactics.HasSpecial(sig)?Styles78.Preview(sig):
                        leaf==4 && general==null && Depth.School(sig) is {} school?school.Summary:
                        leaf==4?Depth.FinishLine(form):leaf==3?Depth.Second[form]+" / "+Depth.Effects[form]:
                        (leaf==1?"Page 2   /   ":"")+Techniques.Names[form]+" / "+Techniques.Hints[form];
                    Line(421,technique,true);
                    Line(454,"Page",false,237,48);
                    for(int p=1;p<=entry.Pages;p++)
                        Button(284+39*(p-1),450,37,p.ToString(),"leaf"+p,leaf==p,30,$"{GoalFor(entry,p)} pts to {Manuals.Ceiling(p)}");
                    Button(447,450,173,"Copy "+leaf+"  /  1 Book",Move.CopyPage,false,30);
                    Button(626,450,167,forgetting==sig?"Confirm forget":"Forget art","forgetManual",false,30);
                    break;
                }
                case 9: {
                    Line(115,v.Home?"SCHOOL ROBES":"FOUND A SECT    /    SCHOOL ROBES",true);
                    void Chip(int x,int y,int width,int height,int colour) {
                        box.Children.Add(new UiNode(r.Key("chip"+key++),UiNodeKind.Image){
                            Placement=new(width*s,height*s,(x-offset)*s,y*s),Pickable=false,Image=swatch,
                            Tint=new System.Numerics.Vector4((colour>>16)/255f,((colour>>8)&255)/255f,(colour&255)/255f,1)});
                    }
                    void Hex(int x,string name,string arg,string text) {
                        Line(149,name,false,x,74);
                        box.Children.Add(new UiNode(r.Key(arg),UiNodeKind.TextBox){Text=text,Style=label,
                            Action=click,Argument=arg,MaxLength=7,TextScale=.95f*s,Placement=new(138*s,32*s,(x+78-offset)*s,145*s)});
                        if(RobeColours.Parse(text,out var rgb)) Chip(x+222,146,40,30,rgb);
                    }
                    Hex(238,"Cloth","cloth",cloth); Hex(522,"Trim","trim",trim);
                    Row(191,("Jade","jade"),("Ink","ink"),("Snow","snow"),("Plum","plum"));
                    bool valid=RobeColours.Parse(cloth,out int main) & RobeColours.Parse(trim,out int accent);
                    if(valid) {
                        Line(239,"RANK PREVIEW",true);
                        var choice=new RobeColours(main,accent);
                        int col=0;
                        foreach(int rank in new[]{1,2,3,4,6}) {
                            int x=238+112*col++;
                            Chip(x,274,105,42,main);
                            Chip(x,316,105,10,choice.Accent(rank));
                            Line(333,rank==6?"Leader":Order.Ranks[rank],false,x,105);
                        }
                        Line(373,"Use #RRGGBB. Instructors wear silver trim and leaders wear gold.");
                        if(v.Home) Row(426,("Cancel","toggle"),("Apply colours","saveDye"));
                        else {
                            Line(399,"School art    /    "+draft.Name+"    /    "+Design.Labels[draft.Focus]+" +"+draft.Cap+"%",true);
                            Row(437,("Cancel","toggle"),("Art Creator","creator"),("Confirm founding","saveDye"));
                        }
                    } else {
                        Line(269,"Enter six hex digits per colour, for example #236B59.",true);
                        Row(426,("Cancel","toggle"));
                    }
                    break;
                }
                case 20:
                    Line(114,v.Sect,true);
                    Line(142,v.Discipline);
                    Line(171,v.LastDiscipline==""?"No disciplinary record.":"Last ruling / "+v.LastDiscipline);
                    if(v.Standing>0) {
                        Line(209,"FIELD MISSION",true);
                        Line(237,v.FieldOrder);
                        Line(273,"PROMOTION AND TRAINING",true);
                        Line(301,v.Job);
                        Line(329,v.Standing==4?v.Office:v.Requirements);
                        Line(355,"SECT DUTIES",true);
                        var service=v.Service.Split('\n');
                        Line(380,service.Length>1?service[0]:"");
                        Line(406,v.Standing==4?"Commissions are for disciples.":(service.Length==3?service[1]+" / ":"")+service[^1]);
                    } else {
                        Line(216,"ENTRANCE EXAM",true);
                        Line(248,v.Exam==""?"No application in progress.":v.Exam);
                        Line(294,"Talk to the hall registrar to apply, review progress or withdraw.");
                        Line(330,"Solo applicants can ask for a supervised lesson or a nonlethal spar.");
                        Line(366,"Meditate between lessons. Return for the oath when you pass.");
                    }
                    if(v.Desk!=null) Row(439,("Roster","tab21"),("School policy","tab23"),("Directory","tab8"),("Martial Arts","tab1"));
                    else if(v.Standing>0) Row(439,("Roster","tab21"),("Directory","tab8"),("Traditions","tab19"),("Sect Library","tab11"));
                    else Row(439,("Directory","tab8"),("Traditions","tab19"),("Martial Arts","tab1"));
                    break;
                case 23: {
                    if(v.Desk is not {} school) { Row(160,("Sect status","tab20")); break; }
                    Line(112,school.Rules,true);
                    if(school.Manage) Row(139,(school.Closed?"Resume intake":"Close intake","govern-0"),("Entry rule","govern-1"),("School drill","govern-2"));
                    else Line(147,"The leader can delegate admissions and drills to instructors and the heir.");
                    Line(179,school.Member,true);
                    Line(206,school.Drill);
                    Button(238,235,133,"Next member","nextMember");
                    if(school.Manage && school.CanAssign) Button(378,235,133,"Assign drill","govern-3");
                    if(school.Lead && school.CanAssign) Button(518,235,133,"Give 5 merit","govern-5");
                    Button(658,235,133,"Train myself","govern-9");
                    Line(276,school.Funds,true);
                    if(school.Lead) {
                        Row(303,("Deposit 1,000","govern-6"),("Withdraw 1,000","govern-7"),("Toggle delegation","govern-4"));
                        Line(347,school.Branches);
                        Button(238,375,274,"Open branch / 2,000 cats","govern-8");
                        if(school.LastHall!="") Button(518,375,274,"Close newest / no refund","govern-10");
                    } else Line(324,"Only the leader can move funds or register a branch.");
                    Row(436,("Sect status","tab20"),("Roster","tab21"));
                    break;
                }
                case 21:
                    Line(116,"SECT ROSTER",true);
                    for(int i=0;i<v.Living.Length;i++) Line(157+i*40,v.Living[i],i==2);
                    Row(439,("Sect status","tab20"),("Next member","nextMember"));
                    break;
                case 8:
                    Line(120,"CHAPTER DIRECTORY    /    Choose a town for directions",true);
                    for(int i=0;i<Order.All.Length;i++) {
                        var school=Order.All[i];
                        Button(238+280*(i%2),168+46*(i/2),274,school.Name.Replace(" Sect","")+" / "+school.Seat.city+" / "+school.Signature.Name,"seat"+i);
                    }
                    Row(418,("Sect status","tab20"),("Sect traditions","tab19"),("Road accounts","tab18"));
                    break;
                case 22: {
                    if(v.Plans.Length==0) {
                        Line(136,"COMBAT TACTICS",true);
                        Line(186,"Equip an art under Martial Arts to configure it.");
                        Row(244,("Martial Arts","tab1"),("Sect Library","tab11"));
                        break;
                    }
                    planIndex=Math.Clamp(planIndex,0,v.Plans.Length-1);
                    var p=v.Plans[planIndex];
                    var book=p.Book;
                    int form=book?.EffectiveForm??p.Slot;
                    bool named=Tactics.HasSpecial(book);
                    Button(238,115,46,"<","planPrev"); Button(745,115,46,">","planNext");
                    Line(118,$"{planIndex+1}/{v.Plans.Length}    {book?.Name??Art.All[form].Name}    /    {Tactics.Names[p.Mode]}",true,292,446);
                    string status=book==null?"Common art":$"Page {p.Pages}   /   {Design.Labels[book.Focus]}";
                    Line(155,status+"   /   Mastery "+p.Level+(p.Fits?"":"   /   Wrong weapon"));
                    Line(183,Techniques.Names[form]+" / "+Techniques.Hints[form]);
                    Line(211,"Major / "+Depth.Second[form]+" / "+Depth.Effects[form]);
                    Line(239,Depth.School(book)?.Summary??Depth.FinishLine(form),true);
                    Line(267,named?"Hit   /   "+Styles78.Detail(book,true):"Both techniques draw from the same Qi reserve.");
                    Line(295,named?"Guard   /   "+Styles78.Detail(book,false):"Automatic enables finishers. Passive saves Qi.");
                    Line(323,Depth.Style[form]+"   /   Breath modifier to finisher   "+p.Affinity.ToString("+0;-0;0")+" Qi",true);
                    for(int m=0;m<Tactics.Names.Length;m++) {
                        if(m is 4 or 6 or 7 && !named) continue;
                        Button(238+(m%4)*140,358+(m/4)*44,134,Tactics.Names[m],"rule-"+m,p.Mode==m);
                    }
                    Line(451,p.Affinity>0?"Force at low Qi risks deviation, internal injury and lost purity.":named?"Hit / Guard only use named moves. Numbers give page and mastery.":"Use Methods follows your global technique priority.");
                    break;
                }
                case 15:
                    Line(113,"INTERNAL METHODS     /     "+v.Retreat,true);
                    for(int j=0;j<6;j++) Line(146+j*30,v.Depth[j],j==0 || j==3);
                    Row(341,("Balanced","preset5"),("Aggressive","preset6"),("Defensive","preset7"));
                    Row(387,("Next breath","depth-0"),("Next footwork","depth-2"),("Use footwork","depth-3"));
                    Line(426,"Below half Qi, Aggressive saves Qi for hits and Defensive for guards.");
                    Row(455,("Cycle primary / second","depth-1"),("Advanced combat settings","plans"));
                    break;
                case 19: {
                    var sect=Order.All[doctrine];
                    var law=sect.Way;
                    Line(113,"SECT TRADITIONS    /    "+sect.Name,true);
                    Line(148,law.School+"    /    "+sect.Seat.city+"    /    "+sect.Signature.Name);
                    Line(184,law.Keeper+"    /    "+law.Post,true);
                    Line(216,law.Oath);
                    Line(249,law.Relic);
                    Line(285,"Law    /    "+law.Law,true);
                    Line(320,law.Lesson);
                    Row(367,("Previous sect","way-"),("Next sect","way+"),("Directions","seat"+doctrine));
                    Row(417,("Directory","tab8"));
                    break;
                }
                case 18:
                    Line(113,"ROADS OF THE OLD EMPIRE",true);
                    for(int j=0;j<6;j++) Line(148+j*30,v.Tales[j],j==0 || j==4);
                    Row(341,("Previous tale","tale-0"),("Next tale","tale-1"),("Research","tale-2"));
                    Line(388,"Search old libraries, workshops and labs for martial research papers.");
                    Row(433,("Research sources","world-5"),("Find an inn","world-8"),("Directory","tab8"));
                    break;
                case 6:
                    for(int i=0;i<GuidePages.Length;i++)
                        Button(238+i%4*140,115+i/4*39,136,GuidePages[i].Title,"guide/"+i,topic==i);
                    Line(235,GuidePages[topic].Title,true);
                    for(int i=0;i<GuidePages[topic].Lines.Length;i++)
                        Line(276+i*35,GuidePages[topic].Lines[i]);
                    break;
            }
            return box;
        }
    }
}
