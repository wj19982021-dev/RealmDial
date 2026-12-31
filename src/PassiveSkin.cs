using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Accessibility;

public sealed class PassiveSkin : IDisposable
{
    private const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
    private enum Host { Unknown, Codex, ZCode }
    private Host host;
    private readonly System.Windows.Forms.Timer ticker = new System.Windows.Forms.Timer();
    private readonly FocusNotify receiveFocus;
    private Layer layer;
    private bool enabled, disposed, wasDown, tracking, big, wasOverApp;
    private Point lastPointer, anchor;
    private int lastProbe, seekUntil, nextSeek, lastFocus, lastOwnerTest;
    private int busy, focusPending, released, showing = -1, pending = -1;
    private string shownLabel;
    private double shownX;
    private IntPtr cachedWindow, eventSource;
    private Rectangle knownRail, lastRect;
    private uint clientPid;
    private volatile int generation = 1;
    private volatile Sample latest;
    private Scale scale;
    private DialTheme theme;

    private sealed class Sample
    {
        public IntPtr Owner;
        public Rectangle Rail;
        public int Band, Time, Generation, Count = 6;
        public string Label;
        public double Inset;
    }

    public PassiveSkin(DialTheme initialTheme)
    {
        theme = initialTheme;
        receiveFocus = OnFocus;
        ticker.Tick += Tick;
        Enabled = true;
    }
    public void SetTheme(DialTheme next)
    {
        Hide();
        theme = next;
    }
    public void Refresh()
    {
        Enabled = false;
        Enabled = true;
    }
    private void Invalidate()
    {
        generation++;
        knownRail = Rectangle.Empty;
        latest = null;
        wasDown = wasOverApp = false;
        seekUntil = nextSeek = Environment.TickCount;
        Hide();
    }
    public bool Enabled
    {
        get { return enabled; }
        set
        {
            if (value == enabled || disposed) return;
            enabled = value;
            if (value) { ticker.Interval = 40; ticker.Start(); }
            else { ticker.Stop(); Unsubscribe(); Invalidate(); }
        }
    }
    public void Dispose()
    {
        if (disposed) return;
        Enabled = false;
        disposed = true;
        ticker.Dispose();
        if (layer != null) layer.DestroyHandle();
    }

    private static readonly Regex Label = new Regex(
        @"^\s*(?:GPT[\s\-]*)?6\.3[\s\-]+Astra[\s·\-:：,，]+(?<level>[^,，。]{1,22})[,，]\s*(?:第\s*(?<num>[1-6])\s*项[,，]\s*共\s*[67]\s*项|(?<num>[1-6])\s+of\s+[67])(?:[\s。.，,]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly string[] Levels = {"|轻度|低|轻量|light|low|","|标准|中|中等|medium|standard|","|深度|高|extended|high|",
        "|极高|超高|xhigh|extra high|extra-high|","|max|最高|","|ultra|"};
    internal static int ParseBand(string description)
    {
        if (String.IsNullOrEmpty(description) || description.Length > 450) return -1;
        description=Regex.Replace(description,@"[\u200B-\u200F\u202A-\u202E\u2066-\u2069]","");
        Match m = Label.Match(description);
        if (!m.Success) return -1;
        int b = m.Groups["num"].Value[0] - '1';
        string name = m.Groups["level"].Value.Trim().ToLowerInvariant();
        return name.Length > 0 && name.IndexOf('|') < 0 && Levels[b].Contains("|" + name + "|") ? b : -1;
    }
    private static Host Identify(IntPtr window, uint pid)
    {
        if (window == IntPtr.Zero || pid == 0) return Host.Unknown;
        IntPtr h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero) return Host.Unknown;
        try {
            int size = 1024;
            var path = new StringBuilder(size);
            if (!QueryFullProcessImageName(h,0,path,ref size)) return Host.Unknown;
            string exe = Path.GetFileName(path.ToString());
            if (String.Equals(exe,"ZCode.exe",StringComparison.OrdinalIgnoreCase)) return Host.ZCode;
            if (!String.Equals(exe,"ChatGPT.exe",StringComparison.OrdinalIgnoreCase)) return Host.Unknown;
            size = 160;
            var family = new StringBuilder(size);
            return GetPackageFamilyName(h,ref size,family) == 0 && family.ToString() == Family
                ? Host.Codex : Host.Unknown;
        } finally { CloseHandle(h); }
    }
    private static bool AtOwner(IntPtr owner, Point p)
    {
        IntPtr hit = WindowFromPoint(p);
        return hit!=IntPtr.Zero && GetAncestor(hit,2)==owner;
    }
    private static Sample Probe(IntPtr owner,Point pos,int epoch)
    {
        if(!AtOwner(owner,pos))return null;

        IAccessible a;
        object id;
        if(AccessibleObjectFromPoint(pos,out a,out id)!=0 || a==null) return null;
        return ReadMenu(a,id,owner,pos,epoch,false);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo {
        public int size,flags;
        public IntPtr active,focus,capture,menuOwner,moveSize,caret;
        public int x1,y1,x2,y2;
    }
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread,ref GuiInfo gui);
    [DllImport("oleacc.dll")] private static extern int AccessibleObjectFromWindow(IntPtr hwnd,uint obj,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IAccessible accessible);
    private static Sample FocusedMenu(IntPtr owner, int epoch)
    {

        uint pid;
        var info=new GuiInfo{size=Marshal.SizeOf(typeof(GuiInfo))};
        if(!GetGUIThreadInfo(GetWindowThreadProcessId(owner,out pid),ref info) || info.focus==IntPtr.Zero ||
            GetAncestor(info.focus,2)!=owner)return null;
        Guid iid=typeof(IAccessible).GUID;
        IAccessible node;
        if(AccessibleObjectFromWindow(info.focus,0xFFFFFFFC,ref iid,out node)!=0 || node==null)return null;
        try{
            object selected=node.accFocus;
            var focus=selected as IAccessible;
            if(focus==null)return null;
            var found=ReadMenu(focus,0,owner,Point.Empty,epoch,true);

            return found;
        } finally {if(Marshal.IsComObject(node))Marshal.ReleaseComObject(node);}
    }
    private static Sample ReadMenu(IAccessible a,object id,IntPtr owner,Point pos,int epoch,bool focus)
    {
        try {
            for(int depth=0; depth<=5 && a!=null; depth++)
            {
                // Never ask an edit, document, text, or other non-menu object for its text.
                object role = a.get_accRole(id);
                if(role is int && (int)role==12)
                {

                    int x,y,w,h;
                    a.accLocation(out x,out y,out w,out h,id);
                    Rectangle r = new Rectangle(x,y,w,h);
                    if(h<12 || h>140 || w<5*h || w>20*h || (!focus&&!r.Contains(pos))) {return null;}
                    string name=a.get_accName(id);
                    if(name!="强度" && name!="Power" && name!="思考强度" && name!="Reasoning effort"){return null;}

                    object state = a.get_accState(id);
                    if (state is int && (((int)state & 0x18001)!=0)) return null;
                    int band = -1;
                    try { band = ParseBand(a.get_accDescription(id)); } catch (COMException) {}
                    if (band < 0) try { band = ParseBand(a.get_accHelp(id)); } catch (COMException) {}
                    if (band < 0) return null;
                    return new Sample { Owner=owner, Rail=r, Band=band, Inset=h*13.0/28,
                        Label=Efforts[band], Generation=epoch, Time=Environment.TickCount };
                }
                if(depth==5) break;
                if(id is int && (int)id!=0) { id=0; continue; }
                IAccessible next=a.accParent as IAccessible;
                if(Marshal.IsComObject(a)) Marshal.ReleaseComObject(a);
                a=next; id=0;
            }
        } finally { if(a!=null && Marshal.IsComObject(a)) Marshal.ReleaseComObject(a); }
        return null;
    }
    // Out-of-process accessibility notification from the active Store app only.
    // Never register for other apps, keyboard events, text events or global input.
    private delegate void FocusNotify(IntPtr registration,uint type,IntPtr window,int objectId,int childId,uint tid,uint timestamp);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,FocusNotify receive,uint pid,uint tid,uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr registration);
    [DllImport("oleacc.dll")] private static extern int AccessibleObjectFromEvent(IntPtr hwnd,int objectId,int child,[MarshalAs(UnmanagedType.Interface)] out IAccessible accessible,[MarshalAs(UnmanagedType.Struct)]out object id);
    private void Unsubscribe()
    {
        if(eventSource!=IntPtr.Zero)UnhookWinEvent(eventSource);
        eventSource=IntPtr.Zero;clientPid=0;cachedWindow=IntPtr.Zero;
    }
    internal static readonly string[] Efforts = { "Low","Medium","High","XHigh","Max","Ultra" };
    private bool ObserveOwner(IntPtr owner, int now)
    {
        uint pid;
        if (owner == IntPtr.Zero || GetWindowThreadProcessId(owner,out pid)==0) {
            if (cachedWindow != IntPtr.Zero) { Unsubscribe(); Invalidate(); }
            return false;
        }
        if (owner==cachedWindow && pid==clientPid && unchecked((uint)(now-lastOwnerTest))<3000)
            return host!=Host.Unknown;
        Host next = Identify(owner,pid);
        if (next!=host || owner!=cachedWindow || pid!=clientPid) {
            Unsubscribe();
            Invalidate();
            scale=null;
        }
        host=next;
        lastOwnerTest=now;
        cachedWindow=owner;
        clientPid=pid;
        if (host==Host.Codex && eventSource==IntPtr.Zero)
            eventSource=SetWinEventHook(0x8005,0x8005,IntPtr.Zero,receiveFocus,pid,0,2);
        return host!=Host.Unknown;
    }
    private void OnFocus(IntPtr reg,uint type,IntPtr hwnd,int obj,int child,uint thread,uint time)
    {
        if(!enabled || disposed || reg!=eventSource || hwnd==IntPtr.Zero || type!=0x8005)return;
        IntPtr owner=GetForegroundWindow();
        if(owner!=cachedWindow || GetAncestor(hwnd,2)!=owner)return;

        int epoch=generation;
        if(System.Threading.Interlocked.CompareExchange(ref focusPending,epoch,0)!=0)return;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{
            try{
                IAccessible acc;object id;
                if(AccessibleObjectFromEvent(hwnd,obj,child,out acc,out id)!=0||acc==null)return;
                var result=ReadMenu(acc,id,owner,Point.Empty,epoch,true);
                if(result==null||epoch!=generation||owner!=GetForegroundWindow()||!AtOwner(owner,new Point(result.Rail.Left+result.Rail.Width/2,result.Rail.Top+result.Rail.Height/2)))return;
                latest=result;
            }catch (Exception) {}
            finally{System.Threading.Interlocked.CompareExchange(ref focusPending,0,epoch);}
        });
    }
    private static Sample At(IntPtr owner,Point p,int epoch)
    {
        try{return Probe(owner,p,epoch);}catch (Exception) { return null; }
    }
    private static Sample ReadZCode(IntPtr owner, Point pos, int epoch)
    {
        Rectangle rail; int band,count; string label;
        if (!ZCodeAdapter.TryRead(owner,pos,out rail,out band,out count,out label)) return null;
        if (rail.Width > 18*rail.Height || rail.Width < 5*rail.Height) return null;
        return new Sample { Owner=owner, Rail=rail, Band=band, Count=count, Label=label,
            Inset=rail.Height*14.0/32, Generation=epoch, Time=Environment.TickCount };
    }
    private static Sample Find(IntPtr owner, Point pointer, Rectangle saved, int epoch, bool seek, Point anchor, bool focus, Host target)
    {
        if(owner!=GetForegroundWindow())return null;
        if (target==Host.ZCode) {
            if (!saved.IsEmpty) {
                var cached=ReadZCode(owner,new Point(saved.X+saved.Width/2,saved.Y+saved.Height/2),epoch);
                if (cached!=null) return cached;
            }
            return ReadZCode(owner,pointer,epoch);
        }
        if(!saved.IsEmpty){
            // Always re-read the menu itself, even if the pointer now rests on its header.
            var hit=At(owner,new Point(saved.X+saved.Width/2,saved.Y+saved.Height/2),epoch);
            if(hit!=null){return hit;}
        }
        var current=At(owner,pointer,epoch);
        if(current!=null)return current;
        if(focus||seek)try{
            var fromFocus=FocusedMenu(owner,epoch);
            if(fromFocus!=null)return fromFocus;
        }catch (Exception) {}
        if(!seek)return null;

        // After a physical click on the model button the menu usually opens above it.
        // Probe only the adjacent menu region; non-menu elements never have their text read.
        uint dpi=GetDpiForWindow(owner);
        foreach(int dy in new[]{-36,-56,-22,-75,86,108,128,64}){
            int step=(int)Math.Round(dy*dpi/96.0);
            var sample=At(owner,new Point(anchor.X,anchor.Y+step),epoch);
            if(sample!=null)return sample;
        }
        return null;
    }
    private void Tick(object sender, EventArgs args)
    {
        if (!enabled || disposed) return;
        int now = Environment.TickCount;
        IntPtr owner = GetForegroundWindow();
        Point p;
        if (!ObserveOwner(owner,now) || !GetCursorPos(out p)) {
            Hide();
            if(ticker.Interval!=180) ticker.Interval=180;
            return;
        }
        bool down=(GetAsyncKeyState(1)&0x8000)!=0;
        bool opened=(!down && wasDown) || !wasOverApp;
        wasOverApp=true;
        if (opened && !tracking) { anchor=p; seekUntil=unchecked(now+530); nextSeek=now; }
        bool seek=unchecked(seekUntil-now)>0 && unchecked(now-nextSeek)>=0;
        Sample s=latest;
        if(s!=null && (s.Generation!=generation || s.Owner!=owner || unchecked((uint)(now-s.Time))>350)) s=null;
        bool live=s!=null;
        int interval=live ? 15 : 45;
        if(ticker.Interval!=interval) ticker.Interval=interval;
        bool moved=p!=lastPointer;
        lastPointer=p;
        bool focus=!live && unchecked((uint)(now-lastFocus))>850;
        bool near=knownRail.Contains(p);
        uint delay=live ? (down || released!=0 ? 60u : 115u) : (near ? 85u : moved ? 120u : 310u);
        bool ask=seek || opened || down!=wasDown || focus || unchecked((uint)(now-lastProbe))>delay;
        int epoch=generation;
        if (ask && System.Threading.Interlocked.CompareExchange(ref busy,epoch,0)==0)
        {
            lastProbe=now;
            if(focus) lastFocus=now;
            if(seek) nextSeek=unchecked(now+105);
            var prior=live ? s.Rail : knownRail;
            var origin=anchor;
            var target=host;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                try {
                    if (epoch!=generation) return;
                    var hit=Find(owner,p,prior,epoch,seek&&!live,origin,focus,target);
                    if (epoch!=generation || owner!=GetForegroundWindow()) return;
                    if(hit!=null) latest=hit;
                    else if(live && latest==s && unchecked((uint)(Environment.TickCount-s.Time))>115) latest=null;
                } catch { if(epoch==generation) latest=null; }
                finally { System.Threading.Interlocked.CompareExchange(ref busy,0,epoch); }
            });
        }
        bool pressed=down && !wasDown;
        wasDown=down;
        if (!live) { Hide(); return; }
        if (scale==null || scale.Count!=s.Count) { Hide(); scale=new Scale(s.Count); }
        knownRail=s.Rail;
        bool over=s.Rail.Contains(p);
        if (over && down && !tracking && (pressed || showing<0)) {
            tracking=true; pending=-1; released=0;
        }
        if (tracking) {
            if (down || over) pending=scale.Stage(Scale.Fraction(s.Rail,p.X,s.Inset));
            if (!down) { tracking=false; released=now; }
        }
        // A drag is a preview. Only a subsequent matching native reading may commit it.
        if (!down && pending>=0 && released!=0 && unchecked(s.Time-released)>=0) {
            if (scale.Band(pending)==s.Band) {
                scale.Remembered[s.Band]=pending;
                released=0; pending=-1;
            } else if (unchecked(now-released)>600) {
                released=0; pending=-1;
            }
        }
        int slot=pending>=0 && (tracking || scale.Band(pending)==s.Band) ? pending : scale.Remembered[s.Band];
        int preview=scale.Band(slot);
        string label=preview==s.Band ? s.Label :
            host==Host.Codex ? Efforts[preview] : (preview+1)+" / "+s.Count;
        Rectangle area=Scale.Place(s.Rail,s.Inset,true);
        bool full=(over || tracking) && Screen.FromRectangle(s.Rail).Bounds.Contains(area);
        if (!full) area=Scale.Place(s.Rail,s.Inset,false);
        double x=tracking ? scale.Dots[slot] : s.Band/(double)(scale.Count-1);
        if (showing==slot && lastRect==area && big==full && shownLabel==label && shownX==x) return;
        try {
            if (layer==null) layer=new Layer();
            // Anchor the idle portrait to the real thumb so the next drag starts there.
            using (Bitmap frame=theme.Render(slot,label,x,scale.Dots,!full)) {
                if (!layer.Display(frame,area,s.Rail)) { Hide(); return; }
            }
            big=full; showing=slot; lastRect=area; shownLabel=label; shownX=x;
        } catch { Hide(); }
    }
    private void Hide()
    {
        if (showing>=0 && layer!=null) ShowWindow(layer.Handle,0);
        pending=showing=-1; tracking=false; released=0;
    }

    private sealed class Layer : NativeWindow
    {
        internal Layer()
        {
            CreateHandle(new CreateParams {Caption="RealmDial",Style=unchecked((int)0x80000000),
                ExStyle=0x80000|0x20|0x8000000|0x80|0x8});
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x84) {m.Result=new IntPtr(-1);return;} // HTTRANSPARENT
            if(m.Msg==0x21) {m.Result=new IntPtr(3);return;} // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        internal bool Display(Bitmap image,Rectangle area,Rectangle rail)
        {
            using(Bitmap result=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppPArgb))
            {
                using(Graphics g=Graphics.FromImage(result))
                {
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    // Preserve the gap before a possible separate Persistent button.
                    g.SetClip(new Rectangle(0,0,rail.Right-area.Left+rail.Height*7/28,area.Height));
                    g.DrawImage(image,0,0,area.Width,area.Height);
                }
                IntPtr dc=CreateCompatibleDC(IntPtr.Zero);
                if(dc==IntPtr.Zero) return false;
                IntPtr bitmap=IntPtr.Zero, old=IntPtr.Zero;
                try {
                    bitmap=result.GetHbitmap(Color.FromArgb(0));
                    old=SelectObject(dc,bitmap);
                    var blend=new Blend {Opacity=255,AlphaFormat=1};
                    Point location=area.Location, zero=Point.Empty;
                    Size size=area.Size;
                    if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref location,ref size,dc,ref zero,0,ref blend,2))return false;
                    ShowWindow(Handle,4);return true;
                } finally {
                    if(old!=IntPtr.Zero)SelectObject(dc,old);
                    if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
                    DeleteDC(dc);
                }
            }
        }
    }
    [StructLayout(LayoutKind.Sequential,Pack=1)] private struct Blend {public byte Operation,Flags,Opacity,AlphaFormat;}
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] private static extern int GetPackageFamilyName(IntPtr h,ref int length,StringBuilder name);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h,uint flags,StringBuilder path,ref int size);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h,int type);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("oleacc.dll")] private static extern int AccessibleObjectFromPoint(Point p,[MarshalAs(UnmanagedType.Interface)]out IAccessible element,[MarshalAs(UnmanagedType.Struct)]out object child);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dst,ref Point location,ref Size size,IntPtr src,ref Point zero,uint key,ref Blend blend,int flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
}
