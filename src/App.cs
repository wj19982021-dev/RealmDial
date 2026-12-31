using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("RealmDial")]
[assembly: AssemblyProduct("RealmDial")]
[assembly: AssemblyVersion("0.1.0.0")]

internal sealed class Tray : ApplicationContext
{
    private readonly NotifyIcon icon;
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private readonly ToolStripMenuItem active = new ToolStripMenuItem("显示滑杆主题");
    private readonly ToolStripMenuItem jade = new ToolStripMenuItem("玉青配色");
    private readonly ToolStripMenuItem name = new ToolStripMenuItem();
    private readonly PassiveSkin skin;
    private readonly System.Windows.Forms.Timer pulse = new System.Windows.Forms.Timer();
    private readonly string preferences = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RealmDial","settings.txt");
    private DialTheme theme;
    private string manifest = "";

    public Tray(EventWaitHandle refresh)
    {
        try {
            string[] lines = File.ReadAllLines(preferences);
            jade.Checked = lines[0]=="jade";
            if (lines.Length>1 && lines[1].Length>0) {
                theme=DialTheme.FromFile(lines[1]);
                manifest=lines[1];
            }
        } catch { /* A missing or invalid local theme falls back to the embedded one. */ }
        if (theme==null) theme=DialTheme.BuiltIn();
        theme.Jade=jade.Checked;
        skin=new PassiveSkin(theme);
        name.Text=theme.Name;
        name.Enabled=false;
        menu.Items.Add(name);
        menu.Items.Add(new ToolStripSeparator());
        active.Checked=active.CheckOnClick=jade.CheckOnClick=true;
        active.Click+=delegate { skin.Enabled=active.Checked; };
        menu.Items.Add(active);
        menu.Items.Add("重新识别滑杆",null,delegate { active.Checked=true; skin.Refresh(); });
        menu.Items.Add(jade);
        jade.Click+=delegate { theme.Jade=jade.Checked; skin.SetTheme(theme); Save(); };
        menu.Items.Add("导入主题…",null,Import);
        menu.Items.Add("恢复内置灵狐",null,delegate { Use(DialTheme.BuiltIn(),""); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出 RealmDial",null,delegate { ExitThread(); });
        icon=new NotifyIcon {
            Text="RealmDial · 打开应用的思考强度菜单",
            ContextMenuStrip=menu, Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath),
            Visible=true
        };
        pulse.Interval=300;
        pulse.Tick+=delegate {
            if (!refresh.WaitOne(0)) return;
            active.Checked=true;
            skin.Refresh();
            icon.ShowBalloonTip(2200,"RealmDial","已刷新。打开思考强度菜单，把鼠标移到原滑杆上。",ToolTipIcon.Info);
        };
        pulse.Start();
        icon.ShowBalloonTip(3200,"RealmDial · "+theme.Name,"打开思考强度菜单，将鼠标移到滑杆上。右键此图标可换主题或退出。",ToolTipIcon.Info);
    }
    private void Save()
    {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(preferences));
            File.WriteAllLines(preferences,new[] { jade.Checked ? "jade" : "gold", manifest });
        } catch { MessageBox.Show("偏好未能保存，主题仍可在本次使用。","RealmDial"); }
    }
    private void Use(DialTheme next,string path)
    {
        next.Jade=jade.Checked;
        skin.SetTheme(next);
        theme.Dispose();
        theme=next;
        manifest=path;
        name.Text=theme.Name;
        Save();
    }
    private void Import(object sender, EventArgs e)
    {
        using (var dialog=new OpenFileDialog { Title="选择主题 JSON 文件", Filter="RealmDial 主题|*.json", RestoreDirectory=true }) {
            if (dialog.ShowDialog()!=DialogResult.OK) return;
            try { Use(DialTheme.FromFile(dialog.FileName),dialog.FileName); }
            catch (Exception ex) {
                MessageBox.Show("无法导入，已保留当前主题。\n"+ex.Message,"RealmDial",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            pulse.Dispose();
            icon.Visible=false;
            icon.Icon.Dispose();
            icon.Dispose();
            menu.Dispose();
            skin.Dispose();
            theme.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr mode);

    [STAThread]
    private static int Main(string[] args)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        if (args.Length>0 && (args[0]=="--self-test" || args[0]=="--preview")) {
            try { return Checks.Run(args[0]=="--preview"); }
            catch { return 99; }
        }
        bool first;
        using (var refresh=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\RealmDial.Refresh"))
        using (var single=new Mutex(true,@"Local\RealmDial.Tray",out first))
        {
            if (!first) { refresh.Set(); return 0; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var app=new Tray(refresh)) Application.Run(app);
        }
        return 0;
    }
}
