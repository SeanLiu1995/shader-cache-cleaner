using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("着色器缓存清理工具")]
[assembly: System.Reflection.AssemblyDescription("扫描并清理显卡、系统与游戏平台的着色器缓存")]
[assembly: System.Reflection.AssemblyProduct("着色器缓存清理工具")]
[assembly: System.Reflection.AssemblyCompany("")]
[assembly: System.Reflection.AssemblyCopyright("")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace ShaderCacheCleaner
{
    internal sealed class CacheTarget
    {
        public string Name;
        public string Group;
        public string Note;
        public List<string> Paths = new List<string>();
        public long Size;
        public int FileCount;
        public int DirCount;
        public int Existing;
        public ListViewItem Row;
    }

    internal static class Program
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--scan", StringComparison.OrdinalIgnoreCase))
                    {
                        HeadlessScan();
                        return;
                    }
                    if (string.Equals(args[i], "--selftest", StringComparison.OrdinalIgnoreCase))
                    {
                        SelfTest();
                        return;
                    }
                }
            }

            try { SetProcessDPIAware(); }
            catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }

        // 无界面扫描:仅用于自检,把结果写入临时文件
        private static void HeadlessScan()
        {
            StringBuilder sb = new StringBuilder();
            List<CacheTarget> targets = MainForm.BuildTargets();
            long total = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                CacheTarget t = targets[i];
                long size = 0; int files = 0; int dirs = 0; int existing = 0;
                for (int p = 0; p < t.Paths.Count; p++)
                {
                    if (!Directory.Exists(t.Paths[p])) continue;
                    existing++;
                    MainForm.WalkDir(t.Paths[p], ref size, ref files, ref dirs);
                }
                total += size;
                sb.AppendLine(string.Format("[{0}] {1} | 存在{2}处 | 文件{3} | 目录{4} | {5} MB | {6}",
                    t.Group, t.Name, existing, files, dirs, (size / 1048576.0).ToString("0.0"),
                    existing > 0 ? t.Paths[0] : "(未找到)"));
            }
            sb.AppendLine("TOTAL_MB=" + (total / 1048576.0).ToString("0.0"));
            string outFile = Path.Combine(Path.GetTempPath(), "ShaderCacheCleaner_scan.txt");
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
        }

        // 自检模式:在临时目录构造样例数据,验证安全检查、彻底删除、回收站删除三条路径
        private static void SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            string root = Path.Combine(Path.GetTempPath(), "ShaderCacheCleaner_SelfTest");
            try
            {
                if (Directory.Exists(root)) MainForm.DeleteTree(root);
                for (int i = 0; i < 2; i++)
                {
                    string d = Path.Combine(root, "sub" + i);
                    Directory.CreateDirectory(Path.Combine(d, "deep"));
                    File.WriteAllBytes(Path.Combine(d, "a.bin"), new byte[20480]);
                    File.WriteAllBytes(Path.Combine(d, "deep", "b.bin"), new byte[10240]);
                    File.SetAttributes(Path.Combine(d, "a.bin"), FileAttributes.ReadOnly);
                }
                sb.AppendLine("构造样例: ok");

                // 安全检查
                sb.AppendLine("IsSafeToDelete(C:\\) = " + MainForm.IsSafeToDelete("C:\\"));
                sb.AppendLine("IsSafeToDelete(LocalAppData) = " +
                    MainForm.IsSafeToDelete(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
                sb.AppendLine("IsSafeToDelete(sample) = " + MainForm.IsSafeToDelete(Path.Combine(root, "sub0")));

                // 彻底删除(含只读文件)
                string p0 = Path.Combine(root, "sub0");
                MainForm.DeleteTree(p0);
                sb.AppendLine("DeleteTree(含只读) 后目录存在 = " + Directory.Exists(p0));

                // 回收站删除
                string p1 = Path.Combine(root, "sub1");
                try
                {
                    MainForm.RecycleTree(p1);
                    sb.AppendLine("RecycleTree 后目录存在 = " + Directory.Exists(p1));
                }
                catch (Exception ex)
                {
                    sb.AppendLine("RecycleTree 异常: " + ex.GetType().Name + " " + ex.Message);
                }

                if (Directory.Exists(root)) MainForm.DeleteTree(root);
                sb.AppendLine("清理样例目录: 完成");
                sb.AppendLine("RESULT=OK");
            }
            catch (Exception ex)
            {
                sb.AppendLine("异常: " + ex);
                sb.AppendLine("RESULT=FAIL");
            }
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "ShaderCacheCleaner_selftest.txt"),
                sb.ToString(), Encoding.UTF8);
        }
    }

    internal sealed class MainForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(47, 111, 237);
        private static readonly Color AccentHover = Color.FromArgb(31, 92, 214);
        private static readonly Color TextMain = Color.FromArgb(28, 36, 52);
        private static readonly Color TextMuted = Color.FromArgb(107, 118, 136);
        private static readonly Color SoftBg = Color.FromArgb(246, 248, 251);
        private static readonly Color LineColor = Color.FromArgb(226, 231, 240);

        private ListView _list;
        private Button _btnScan;
        private Button _btnAll;
        private Button _btnNone;
        private Button _btnClean;
        private RadioButton _rbDelete;
        private RadioButton _rbRecycle;
        private Label _lblStatus;
        private Label _lblSelected;
        private Label _lblHint;
        private ProgressBar _bar;
        private TextBox _log;
        private LinkLabel _lnkTrash;
        private Label _lblGauge;

        private List<CacheTarget> _targets = new List<CacheTarget>();
        private bool _busy;
        private long _diskFreeBefore;

        public MainForm()
        {
            BuildUi();
            this.Shown += delegate { StartScan(); };
        }

        private static Font UIFont(float size, FontStyle style)
        {
            try { return new Font("Microsoft YaHei UI", size, style); }
            catch { return new Font(FontFamily.GenericSansSerif, size, style); }
        }

        private void BuildUi()
        {
            this.Text = "着色器缓存清理工具";
            this.ClientSize = new Size(960, 680);
            this.MinimumSize = new Size(840, 600);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = SoftBg;
            this.Font = UIFont(9F, FontStyle.Regular);
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            // ---------- 顶部标题区 ----------
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 92;
            header.BackColor = Color.White;
            header.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(LineColor))
                    e.Graphics.DrawLine(p, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            this.Controls.Add(header);

            Label title = new Label();
            title.Text = "着色器缓存清理工具";
            title.Font = UIFont(16F, FontStyle.Bold);
            title.ForeColor = TextMain;
            title.AutoSize = true;
            title.Location = new Point(24, 18);
            header.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "清理显卡驱动、Windows 与游戏平台产生的着色器缓存（Shader Cache），全部为可自动重建的临时数据";
            sub.Font = UIFont(9F, FontStyle.Regular);
            sub.ForeColor = TextMuted;
            sub.AutoSize = true;
            sub.Location = new Point(26, 56);
            header.Controls.Add(sub);

            _btnScan = MakeSecondary("重新扫描", 110, 36);
            _btnScan.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnScan.Location = new Point(this.ClientSize.Width - 134, 28);
            _btnScan.Click += delegate { StartScan(); };
            header.Controls.Add(_btnScan);

            // ---------- 列表区 ----------
            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(16, 12, 16, 8);
            body.BackColor = SoftBg;
            this.Controls.Add(body);
            body.BringToFront();

            _list = new ListView();
            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.CheckBoxes = true;
            _list.FullRowSelect = true;
            _list.ShowGroups = true;
            _list.HideSelection = false;
            _list.BorderStyle = BorderStyle.FixedSingle;
            _list.BackColor = Color.White;
            _list.ForeColor = TextMain;
            _list.Font = UIFont(9F, FontStyle.Regular);
            _list.ShowItemToolTips = true;
            _list.Columns.Add("缓存项目", 250);
            _list.Columns.Add("位置", 420);
            _list.Columns.Add("文件数", 80, HorizontalAlignment.Right);
            _list.Columns.Add("占用", 100, HorizontalAlignment.Right);
            _list.ItemChecked += delegate { RefreshSelectionInfo(); };
            _list.DoubleClick += delegate
            {
                if (_list.SelectedItems.Count == 0) return;
                CacheTarget t = _list.SelectedItems[0].Tag as CacheTarget;
                if (t == null || t.Existing == 0) return;
                try
                {
                    for (int i = 0; i < t.Paths.Count; i++)
                    {
                        if (Directory.Exists(t.Paths[i]))
                        {
                            Process.Start("explorer.exe", "\"" + t.Paths[i] + "\"");
                            break;
                        }
                    }
                }
                catch { }
            };
            body.Controls.Add(_list);

            // ---------- 底部操作区 ----------
            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = 208;
            footer.BackColor = Color.White;
            footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(LineColor))
                    e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };
            this.Controls.Add(footer);

            Label lblMode = new Label();
            lblMode.Text = "删除方式";
            lblMode.AutoSize = true;
            lblMode.ForeColor = TextMain;
            lblMode.Location = new Point(24, 18);
            footer.Controls.Add(lblMode);

            _rbDelete = new RadioButton();
            _rbDelete.Text = "彻底删除（立即释放空间）";
            _rbDelete.AutoSize = true;
            _rbDelete.Checked = true;
            _rbDelete.ForeColor = TextMain;
            _rbDelete.Location = new Point(96, 16);
            footer.Controls.Add(_rbDelete);

            _rbRecycle = new RadioButton();
            _rbRecycle.Text = "移入回收站（可还原）";
            _rbRecycle.AutoSize = true;
            _rbRecycle.ForeColor = TextMain;
            _rbRecycle.Location = new Point(300, 16);
            footer.Controls.Add(_rbRecycle);

            _btnAll = MakeSecondary("全选", 76, 30);
            _btnAll.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnAll.Click += delegate { SetAllChecked(true); };
            footer.Controls.Add(_btnAll);

            _btnNone = MakeSecondary("取消全选", 96, 30);
            _btnNone.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnNone.Click += delegate { SetAllChecked(false); };
            footer.Controls.Add(_btnNone);

            _btnClean = MakePrimary("清理选中项", 132, 38);
            _btnClean.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnClean.Click += delegate { StartClean(); };
            footer.Controls.Add(_btnClean);

            _bar = new ProgressBar();
            _bar.Location = new Point(26, 64);
            _bar.Size = new Size(360, 8);
            _bar.Style = ProgressBarStyle.Continuous;
            footer.Controls.Add(_bar);

            _lblStatus = new Label();
            _lblStatus.Text = "正在准备…";
            _lblStatus.AutoSize = true;
            _lblStatus.ForeColor = TextMuted;
            _lblStatus.Location = new Point(398, 60);
            footer.Controls.Add(_lblStatus);

            _lblGauge = new Label();
            _lblGauge.AutoSize = false;
            _lblGauge.Size = new Size(260, 18);
            _lblGauge.ForeColor = TextMuted;
            _lblGauge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lblGauge.TextAlign = ContentAlignment.MiddleRight;
            footer.Controls.Add(_lblGauge);

            _lblSelected = new Label();
            _lblSelected.AutoSize = true;
            _lblSelected.Font = UIFont(9F, FontStyle.Bold);
            _lblSelected.ForeColor = Accent;
            _lblSelected.Location = new Point(26, 88);
            footer.Controls.Add(_lblSelected);

            _lblHint = new Label();
            _lblHint.AutoSize = true;
            _lblHint.ForeColor = TextMuted;
            _lblHint.Text = "提示：缓存删除后会自动重建，游戏 / 浏览器首次启动时可能短暂卡顿，属正常现象。";
            _lblHint.Location = new Point(26, 112);
            footer.Controls.Add(_lblHint);

            _lnkTrash = new LinkLabel();
            _lnkTrash.Text = "打开回收站";
            _lnkTrash.AutoSize = true;
            _lnkTrash.LinkColor = Accent;
            _lnkTrash.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _lnkTrash.LinkClicked += delegate
            {
                try { Process.Start("explorer.exe", "shell:RecycleBinFolder"); }
                catch { }
            };
            footer.Controls.Add(_lnkTrash);

            _log = new TextBox();
            _log.Multiline = true;
            _log.ReadOnly = true;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.BackColor = Color.FromArgb(249, 250, 252);
            _log.ForeColor = Color.FromArgb(72, 82, 99);
            _log.BorderStyle = BorderStyle.None;
            _log.Font = UIFont(8.5F, FontStyle.Regular);
            _log.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            footer.Controls.Add(_log);

            LayoutFooter();

            this.Resize += delegate { LayoutFooter(); };
            footer.Resize += delegate { LayoutFooter(); };
        }

        private void LayoutFooter()
        {
            Panel footer = (Panel)_log.Parent;
            if (footer == null) return;
            int w = footer.ClientSize.Width;

            _btnClean.Location = new Point(w - 24 - _btnClean.Width, 12);
            _btnNone.Location = new Point(_btnClean.Left - 12 - _btnNone.Width, 16);
            _btnAll.Location = new Point(_btnNone.Left - 8 - _btnAll.Width, 16);

            _lblGauge.Location = new Point(w - 24 - _lblGauge.Width, 58);
            _lnkTrash.Location = new Point(w - 24 - _lnkTrash.Width, 88);

            _log.Location = new Point(20, 136);
            _log.Size = new Size(w - 40, Math.Max(20, footer.ClientSize.Height - 146));

            _bar.Width = Math.Min(360, Math.Max(160, w / 3));
            _lblStatus.Location = new Point(_bar.Right + 12, 60);
        }

        private Button MakePrimary(string text, int width, int height)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(width, height);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Accent;
            b.ForeColor = Color.White;
            b.Font = UIFont(9.5F, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
            b.MouseEnter += delegate { b.BackColor = AccentHover; };
            b.MouseLeave += delegate { b.BackColor = Accent; };
            return b;
        }

        private Button MakeSecondary(string text, int width, int height)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(width, height);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Color.FromArgb(237, 241, 248);
            b.ForeColor = Color.FromArgb(52, 64, 84);
            b.Font = UIFont(9F, FontStyle.Regular);
            b.Cursor = Cursors.Hand;
            b.MouseEnter += delegate { b.BackColor = Color.FromArgb(226, 232, 242); };
            b.MouseLeave += delegate { b.BackColor = Color.FromArgb(237, 241, 248); };
            return b;
        }

        // ================= 目标清单 =================
        public static List<CacheTarget> BuildTargets()
        {
            List<CacheTarget> list = new List<CacheTarget>();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

            // 显卡驱动缓存
            Add(list, "NVIDIA DXCache", "显卡驱动缓存", "NVIDIA 显卡 DirectX 着色器缓存，占比通常最大",
                Path.Combine(local, @"NVIDIA\DXCache"));
            Add(list, "NVIDIA GLCache", "显卡驱动缓存", "NVIDIA OpenGL 着色器缓存",
                Path.Combine(local, @"NVIDIA\GLCache"));
            Add(list, "NVIDIA ComputeCache", "显卡驱动缓存", "NVIDIA 通用计算(OptiX/CUDA)缓存",
                Path.Combine(local, @"NVIDIA\ComputeCache"));
            Add(list, "NVIDIA NV_Cache（旧版驱动）", "显卡驱动缓存", "老版本 NVIDIA 驱动遗留缓存",
                Path.Combine(progData, @"NVIDIA Corporation\NV_Cache"));
            Add(list, "AMD DxCache", "显卡驱动缓存", "AMD 显卡 DirectX 着色器缓存",
                Path.Combine(local, @"AMD\DxCache"));
            Add(list, "AMD DxcCache", "显卡驱动缓存", "AMD 显卡 DX12 着色器缓存",
                Path.Combine(local, @"AMD\DxcCache"));
            Add(list, "AMD GLCache", "显卡驱动缓存", "AMD 显卡 OpenGL 着色器缓存",
                Path.Combine(local, @"AMD\GLCache"));
            Add(list, "AMD VkCache", "显卡驱动缓存", "AMD 显卡 Vulkan 着色器缓存",
                Path.Combine(local, @"AMD\VkCache"));
            Add(list, "Intel ShaderCache", "显卡驱动缓存", "Intel 核显 / 独显着色器缓存",
                Path.Combine(local, @"Intel\ShaderCache"));

            // Windows 系统缓存
            Add(list, "DirectX 着色器缓存", "Windows 系统缓存", "系统级 DX 着色器缓存，与“磁盘清理”中的同名项一致",
                Path.Combine(local, "D3DSCache"));

            CacheTarget uwp = new CacheTarget();
            uwp.Name = "UWP 应用商店应用缓存";
            uwp.Group = "Windows 系统缓存";
            uwp.Note = "微软商店应用（含 Xbox 游戏）产生的 D3DSCache";
            uwp.Paths.AddRange(FindSubDirs(Path.Combine(local, "Packages"), "D3DSCache", 2));
            if (uwp.Paths.Count > 0) list.Add(uwp);

            // 游戏与应用程序
            string steam = FindSteamPath();
            if (!string.IsNullOrEmpty(steam))
            {
                Add(list, "Steam 着色器缓存", "游戏与应用程序", "Steam 客户端与游戏预编译的着色器缓存，目录可能较大",
                    Path.Combine(steam, @"steamapps\shadercache"));
            }

            Add(list, "虚幻引擎派生数据缓存", "游戏与应用程序", "Unreal Engine 的 DerivedDataCache，可安全重建",
                Path.Combine(local, @"UnrealEngine\Common\DerivedDataCache"));

            CacheTarget chrome = new CacheTarget();
            chrome.Name = "Chrome 浏览器着色器缓存";
            chrome.Group = "游戏与应用程序";
            chrome.Note = "Chrome 的 GPU 着色器缓存，需先关闭 Chrome 才能完整清理";
            CollectBrowserCache(chrome, Path.Combine(local, @"Google\Chrome\User Data"));
            if (chrome.Paths.Count > 0) list.Add(chrome);

            CacheTarget edge = new CacheTarget();
            edge.Name = "Edge 浏览器着色器缓存";
            edge.Group = "游戏与应用程序";
            edge.Note = "Edge 的 GPU 着色器缓存，需先关闭 Edge 才能完整清理";
            CollectBrowserCache(edge, Path.Combine(local, @"Microsoft\Edge\User Data"));
            if (edge.Paths.Count > 0) list.Add(edge);

            return list;
        }

        private static void Add(List<CacheTarget> list, string name, string group, string note, string path)
        {
            CacheTarget t = new CacheTarget();
            t.Name = name;
            t.Group = group;
            t.Note = note;
            t.Paths.Add(path);
            list.Add(t);
        }

        private static void CollectBrowserCache(CacheTarget t, string userData)
        {
            if (!Directory.Exists(userData)) return;
            string gr = Path.Combine(userData, "GrShaderCache");
            if (Directory.Exists(gr)) t.Paths.Add(gr);
            string shader = Path.Combine(userData, "ShaderCache");
            if (Directory.Exists(shader)) t.Paths.Add(shader);

            string[] dirs;
            try { dirs = Directory.GetDirectories(userData); }
            catch { return; }

            for (int i = 0; i < dirs.Length; i++)
            {
                string leaf = Path.GetFileName(dirs[i]);
                if (!(leaf == "Default" || leaf.StartsWith("Profile", StringComparison.OrdinalIgnoreCase))) continue;
                string gpu = Path.Combine(dirs[i], "GPUCache");
                if (Directory.Exists(gpu)) t.Paths.Add(gpu);
                string sc = Path.Combine(dirs[i], "ShaderCache");
                if (Directory.Exists(sc)) t.Paths.Add(sc);
            }
        }

        private static List<string> FindSubDirs(string root, string leaf, int maxDepth)
        {
            List<string> found = new List<string>();
            if (!Directory.Exists(root)) return found;
            try
            {
                string[] level1 = Directory.GetDirectories(root);
                for (int i = 0; i < level1.Length; i++)
                {
                    string candidate = Path.Combine(level1[i], "LocalCache", leaf);
                    if (Directory.Exists(candidate)) { found.Add(candidate); continue; }
                    candidate = Path.Combine(level1[i], leaf);
                    if (Directory.Exists(candidate)) found.Add(candidate);
                }
            }
            catch { }
            return found;
        }

        private static string FindSteamPath()
        {
            string[] keys = new string[]
            {
                @"HKEY_CURRENT_USER\Software\Valve\Steam",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam",
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam"
            };
            string[] names = new string[] { "SteamPath", "InstallPath" };
            for (int k = 0; k < keys.Length; k++)
            {
                for (int n = 0; n < names.Length; n++)
                {
                    try
                    {
                        object v = Registry.GetValue(keys[k], names[n], null);
                        string p = v as string;
                        if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) return p;
                    }
                    catch { }
                }
            }
            string[] guess = new string[]
            {
                @"C:\Program Files (x86)\Steam",
                @"C:\Program Files\Steam",
                @"D:\Steam",
                @"D:\Program Files (x86)\Steam"
            };
            for (int i = 0; i < guess.Length; i++)
                if (Directory.Exists(Path.Combine(guess[i], "steamapps"))) return guess[i];
            return null;
        }

        // ================= 扫描 =================
        private void StartScan()
        {
            if (_busy) return;
            _busy = true;
            SetBusy(true);

            _list.Items.Clear();
            _list.Groups.Clear();
            _targets = BuildTargets();
            AddRows();

            _bar.Style = ProgressBarStyle.Marquee;
            _lblStatus.Text = "正在扫描缓存占用…";
            _lblSelected.Text = "";
            AppendLog("开始扫描 " + _targets.Count + " 类缓存位置。");

            List<CacheTarget> snapshot = _targets;
            Thread t = new Thread(delegate() { DoScan(snapshot); });
            t.IsBackground = true;
            t.Start();
        }

        private void AddRows()
        {
            Dictionary<string, ListViewGroup> groups = new Dictionary<string, ListViewGroup>();
            for (int i = 0; i < _targets.Count; i++)
            {
                CacheTarget t = _targets[i];
                ListViewGroup g;
                if (!groups.ContainsKey(t.Group))
                {
                    g = new ListViewGroup(t.Group);
                    groups[t.Group] = g;
                    _list.Groups.Add(g);
                }
                else g = groups[t.Group];

                ListViewItem row = new ListViewItem(new string[] { t.Name, "扫描中…", "-", "-" });
                row.Group = g;
                row.Tag = t;
                row.ToolTipText = t.Note;
                t.Row = row;
                _list.Items.Add(row);
            }
        }

        private void DoScan(List<CacheTarget> targets)
        {
            long total = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                CacheTarget t = targets[i];
                long size = 0; int files = 0; int dirs = 0; int existing = 0;
                for (int p = 0; p < t.Paths.Count; p++)
                {
                    if (!Directory.Exists(t.Paths[p])) continue;
                    existing++;
                    WalkDir(t.Paths[p], ref size, ref files, ref dirs);
                }
                t.Size = size; t.FileCount = files; t.DirCount = dirs; t.Existing = existing;
                total += size;
                UpdateRow(t);
            }
            FinishScan(total);
        }

        public static void WalkDir(string dir, ref long size, ref int files, ref int dirs)
        {
            string[] fs;
            string[] ds;
            try { fs = Directory.GetFiles(dir); }
            catch { fs = new string[0]; }
            try { ds = Directory.GetDirectories(dir); }
            catch { ds = new string[0]; }

            for (int i = 0; i < fs.Length; i++)
            {
                files++;
                try { size += new FileInfo(fs[i]).Length; }
                catch { }
            }
            for (int i = 0; i < ds.Length; i++)
            {
                dirs++;
                WalkDir(ds[i], ref size, ref files, ref dirs);
            }
        }

        private void UpdateRow(CacheTarget t)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke((MethodInvoker)delegate { UpdateRow(t); }); }
                catch { }
                return;
            }
            if (t.Row == null) return;

            string loc;
            if (t.Existing == 0) loc = "本机未发现该缓存";
            else if (t.Paths.Count == 1) loc = t.Paths[0];
            else loc = t.Paths[0] + "（等 " + t.Paths.Count + " 处）";

            t.Row.SubItems[1].Text = loc;
            t.Row.SubItems[2].Text = t.Existing == 0 ? "-" : t.FileCount.ToString();
            t.Row.SubItems[3].Text = t.Existing == 0 ? "-" : FormatSize(t.Size);

            if (t.Existing == 0) t.Row.ForeColor = Color.FromArgb(160, 168, 180);
            else t.Row.ForeColor = TextMain;

            t.Row.Checked = t.Size > 0;
        }

        private void FinishScan(long total)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke((MethodInvoker)delegate { FinishScan(total); }); }
                catch { }
                return;
            }
            _bar.Style = ProgressBarStyle.Continuous;
            _bar.Value = 0;
            _lblStatus.Text = "扫描完成，共发现可清理 " + FormatSize(total);
            AppendLog("扫描完成，可清理总量约 " + FormatSize(total) + "。");
            _busy = false;
            SetBusy(false);
            RefreshSelectionInfo();
        }

        // ================= 清理 =================
        private List<CacheTarget> SelectedTargets()
        {
            List<CacheTarget> sel = new List<CacheTarget>();
            for (int i = 0; i < _targets.Count; i++)
            {
                CacheTarget t = _targets[i];
                if (t.Row != null && t.Row.Checked && t.Existing > 0) sel.Add(t);
            }
            return sel;
        }

        private long SelectedSize()
        {
            long s = 0;
            List<CacheTarget> sel = SelectedTargets();
            for (int i = 0; i < sel.Count; i++) s += sel[i].Size;
            return s;
        }

        private void RefreshSelectionInfo()
        {
            if (_lblSelected == null) return;
            List<CacheTarget> sel = SelectedTargets();
            long s = 0;
            for (int i = 0; i < sel.Count; i++) s += sel[i].Size;
            _lblSelected.Text = sel.Count == 0
                ? "未选择任何缓存项"
                : string.Format("已选 {0} 项，预计可释放 {1}", sel.Count, FormatSize(s));
            if (_btnClean != null)
                _btnClean.Text = sel.Count == 0 ? "清理选中项" : string.Format("清理 {0} 项", sel.Count);
            UpdateGauge();
        }

        private void UpdateGauge()
        {
            if (_lblGauge == null) return;
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                DriveInfo d = new DriveInfo(Path.GetPathRoot(local));
                _lblGauge.Text = string.Format("系统盘剩余空间 {0} / {1}", FormatSize(d.AvailableFreeSpace), FormatSize(d.TotalSize));
            }
            catch { _lblGauge.Text = ""; }
        }

        private void StartClean()
        {
            if (_busy) return;
            List<CacheTarget> sel = SelectedTargets();
            if (sel.Count == 0)
            {
                MessageBox.Show(this, "请先在列表中勾选要清理的缓存项。", "没有选中任何项目",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            bool recycle = _rbRecycle.Checked;
            long total = 0;
            for (int i = 0; i < sel.Count; i++) total += sel[i].Size;

            string msg = string.Format(
                "即将清理 {0} 项着色器缓存，合计约 {1}。\n\n删除方式：{2}\n\n这些都是可以自动重建的临时数据，不会影响游戏存档、文档或已安装的软件。\n是否继续？",
                sel.Count, FormatSize(total),
                recycle ? "移入回收站（可在回收站还原，清空后才真正释放空间）" : "彻底删除（立即释放空间，无法撤销）");

            if (MessageBox.Show(this, msg, "确认清理", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                _diskFreeBefore = new DriveInfo(Path.GetPathRoot(local)).AvailableFreeSpace;
            }
            catch { _diskFreeBefore = 0; }

            _busy = true;
            SetBusy(true);
            _bar.Style = ProgressBarStyle.Continuous;
            _bar.Minimum = 0;
            _bar.Maximum = sel.Count;
            _bar.Value = 0;

            List<CacheTarget> snapshot = new List<CacheTarget>(sel);
            bool toRecycle = recycle;
            Thread t = new Thread(delegate() { DoClean(snapshot, toRecycle); });
            t.IsBackground = true;
            t.Start();
        }

        private void DoClean(List<CacheTarget> sel, bool toRecycle)
        {
            long freed = 0;
            int ok = 0;
            int fail = 0;

            for (int i = 0; i < sel.Count; i++)
            {
                CacheTarget t = sel[i];
                long itemFreed = 0;
                int itemFail = 0;

                for (int p = 0; p < t.Paths.Count; p++)
                {
                    string path = t.Paths[p];
                    if (!Directory.Exists(path)) continue;
                    try
                    {
                        long before = 0; int f = 0; int d = 0;
                        WalkDir(path, ref before, ref f, ref d);

                        if (!IsSafeToDelete(path))
                            throw new InvalidOperationException("路径未通过安全检查，已跳过");

                        if (toRecycle) RecycleTree(path);
                        else DeleteTree(path);
                        TryRecreate(path);

                        itemFreed += before;
                    }
                    catch (Exception ex)
                    {
                        itemFail++;
                        AppendLog("  × " + path + " 清理失败：" + ex.Message);
                    }
                }

                if (itemFail == 0) { ok++; freed += itemFreed; }
                else
                {
                    fail++;
                    freed += itemFreed;
                    if (itemFreed == 0) AppendLog("  × " + t.Name + " 未能清理，可能正被程序占用（关闭游戏/浏览器后重试）。");
                }

                if (itemFreed > 0)
                    AppendLog("  √ " + t.Name + " 释放 " + FormatSize(itemFreed));

                SetProgress(i + 1);
                UpdateAfterClean(t, itemFreed > 0);
            }

            FinishClean(freed, ok, fail, toRecycle);
        }

        private void UpdateAfterClean(CacheTarget t, bool success)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke((MethodInvoker)delegate { UpdateAfterClean(t, success); }); }
                catch { }
                return;
            }
            if (t.Row == null) return;
            if (success)
            {
                t.Row.SubItems[2].Text = "0";
                t.Row.SubItems[3].Text = "已清理";
                t.Row.Checked = false;
            }
        }

        private void SetProgress(int value)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke((MethodInvoker)delegate { SetProgress(value); }); }
                catch { }
                return;
            }
            if (value <= _bar.Maximum) _bar.Value = value;
        }

        private void FinishClean(long freed, int ok, int fail, bool toRecycle)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke((MethodInvoker)delegate { FinishClean(freed, ok, fail, toRecycle); }); }
                catch { }
                return;
            }

            _bar.Value = 0;
            _busy = false;
            SetBusy(false);
            RefreshSelectionInfo();

            string freeAfter = "";
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                long after = new DriveInfo(Path.GetPathRoot(local)).AvailableFreeSpace;
                freeAfter = string.Format("\n系统盘可用空间：{0} → {1}", FormatSize(_diskFreeBefore), FormatSize(after));
            }
            catch { }

            string tip = toRecycle
                ? "\n内容已移入回收站，需要时可打开回收站还原；清空回收站后空间才真正释放。"
                : "\n缓存会在下次运行时自动重建，游戏首次进入可能稍慢。";

            _lblStatus.Text = "清理完成，共释放 " + FormatSize(freed);
            AppendLog(string.Format("清理完成：成功 {0} 项，跳过/失败 {1} 项，释放 {2}。", ok, fail, FormatSize(freed)));

            MessageBox.Show(this,
                string.Format("已清理 {0} 项着色器缓存，释放约 {1}。{2}{3}{4}",
                    ok, FormatSize(freed), freeAfter, tip,
                    fail > 0 ? "\n\n有 " + fail + " 项未能完全清理，通常是文件正被占用，关闭相关程序后可重试。" : ""),
                "清理完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ================= 删除实现 =================
        internal static bool IsSafeToDelete(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p = Path.GetFullPath(path).TrimEnd('\\');
            if (p.Length < 16) return false;

            string root = Path.GetPathRoot(p);
            if (root == null) return false;
            if (string.Equals(root.TrimEnd('\\'), p, StringComparison.OrdinalIgnoreCase)) return false;

            string[] forbidden = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            for (int i = 0; i < forbidden.Length; i++)
            {
                string f = (forbidden[i] ?? "").TrimEnd('\\');
                if (f.Length > 0 && string.Equals(f, p, StringComparison.OrdinalIgnoreCase)) return false;
            }
            if (p.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
            return true;
        }

        internal static void DeleteTree(string path)
        {
            try { Directory.Delete(path, true); }
            catch (IOException) { ClearReadOnly(path); Directory.Delete(path, true); }
            catch (UnauthorizedAccessException) { ClearReadOnly(path); Directory.Delete(path, true); }
        }

        private static void ClearReadOnly(string path)
        {
            try
            {
                string[] files = Directory.GetFiles(path, "*", System.IO.SearchOption.AllDirectories);
                for (int i = 0; i < files.Length; i++)
                {
                    try { File.SetAttributes(files[i], FileAttributes.Normal); }
                    catch { }
                }
                string[] dirs = Directory.GetDirectories(path, "*", System.IO.SearchOption.AllDirectories);
                for (int i = 0; i < dirs.Length; i++)
                {
                    try { File.SetAttributes(dirs[i], FileAttributes.Directory); }
                    catch { }
                }
            }
            catch { }
        }

        internal static void RecycleTree(string path)
        {
            try
            {
                FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs,
                    RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
            }
            catch (OperationCanceledException) { }
        }

        internal static void TryRecreate(string path)
        {
            try
            {
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
            }
            catch { }
        }

        // ================= 界面辅助 =================
        private void SetBusy(bool busy)
        {
            _btnScan.Enabled = !busy;
            _btnClean.Enabled = !busy;
            _btnAll.Enabled = !busy;
            _btnNone.Enabled = !busy;
            _rbDelete.Enabled = !busy;
            _rbRecycle.Enabled = !busy;
            _list.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }

        private void SetAllChecked(bool state)
        {
            for (int i = 0; i < _targets.Count; i++)
            {
                CacheTarget t = _targets[i];
                if (t.Row != null && t.Existing > 0) t.Row.Checked = state;
            }
            RefreshSelectionInfo();
        }

        private void AppendLog(string text)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke((MethodInvoker)delegate { AppendLog(text); }); }
                catch { }
                return;
            }
            if (_log == null) return;
            _log.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + "\r\n");
        }

        private static string FormatSize(long bytes)
        {
            if (bytes <= 0) return "0 B";
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / 1048576.0).ToString("0.0") + " MB";
            return (bytes / 1073741824.0).ToString("0.00") + " GB";
        }
    }
}