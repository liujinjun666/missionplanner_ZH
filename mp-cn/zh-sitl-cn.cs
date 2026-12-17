using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Windows.Forms;

namespace ZhSitlCn
{
    // 仿真页（GCSViews.SITL）汉化 + 起始经纬度设置框。
    // 官方 exe 一字不动：控件文本按「英文原文精确替换」幂等汉化，
    // 版本下拉只改绘制不改值；经纬度框只改地图标记 Position，不碰数据源、不写飞控参数。
    // 注意：MP 的 Plugin.Loop() 跑在独立后台线程，所有控件操作必须排队回 UI 线程执行，
    // 否则新建控件句柄挂在没有消息循环的线程上 → 控件不显示、界面卡死。
    public class ZhSitlCnPlugin : MissionPlanner.Plugin.Plugin
    {
        public override string Name { get { return "ZhSitlCn"; } }
        public override string Version { get { return "1.5"; } }
        public override string Author { get { return "local"; } }

        // 控件名 -> "英文原文|中文"（只有当前文本等于英文原文时才替换，保护官方已有中文）
        static readonly Dictionary<string, string> UiZh = new Dictionary<string, string>
        {
            {"groupBox1", "Home Location - Drag Me|起始位置 - 拖动标记"},
            {"groupBox2", "Please select a firmware to run|请选择要运行的固件"},
            {"groupBox3", "Options|选项"},
            {"groupBox4", "Advanced users only|高级用户专用"},
            {"label1", "Heading|航向"},
            {"label2", "Sim Speed|仿真倍速"},
            {"label7", "Model|机型"},
            {"label8", "Extra command line|附加命令行"},
            {"label3", "Helicopter|直升机"},
            {"label4", "Multirotor|多旋翼"},
            {"label5", "Rover|无人车"},
            {"label6", "Plane|固定翼"},
            {"chk_wipe", "Wipe|清除参数"},
            {"but_swarmseq", "Copter Swarm - Single link|多旋翼集群 - 单链路"},
            {"but_swarmlink", "Copter Swarm - Multilink|多旋翼集群 - 多链路"},
            {"but_swarmplane", "Plane Swarm - Multilink|固定翼集群 - 多链路"},
            {"but_swarmrover", "Rover Swarm - Multilink|无人车集群 - 多链路"}
        };

        // cmb_version 绑定的是 Dictionary<string, RELEASE_TYPES?>，DisplayMember="Key"；
        // 只改 DrawItem 绘制，不改 Items / SelectedValue（值反查依赖英文 Key）。
        static readonly Dictionary<string, string> VerZh = new Dictionary<string, string>
        {
            {"Latest (Dev)", "最新（开发版）"},
            {"Beta", "测试版"},
            {"Stable", "稳定版"},
            {"Skip Download", "跳过下载"}
        };

        volatile bool done;
        volatile bool hookPending;
        Control sitlPage;
        Panel homeBox;
        TextBox txtLat, txtLng;
        Button btnApply;
        Label lblTitle;
        Control wipeBox;
        Timer themeTimer;
        bool hasUserPos;
        double userLat, userLng;
        int pendingRestore;

        // v1.5：起始经纬度持久化。存到 文档\Mission Planner\zh_sitl_home.txt，
        // 重启 MP 后自动读回并应用，不再回退到 MP 自己的 home 值。
        string posFile;

        // v1.5：图标 Click 前置拦截。MP 的 StartSITL() 只 kill 自己 simulator 列表里的进程，
        // MP 重启后该列表为空，上次残留 Ardu*.exe 仍占 5760 → 新实例报 "already started"。
        readonly Dictionary<Control, EventHandler> origIconHandlers = new Dictionary<Control, EventHandler>();
        readonly Dictionary<Control, EventHandler> hookedIconHandlers = new Dictionary<Control, EventHandler>();
        DateTime lastLaunch = DateTime.MinValue;
        const int LaunchCooldownMs = 6000;   // 启动含联网检查+2s连接等待，连点会多实例抢端口

        // v1.5：启动进度提示窗口，告诉用户"仿真正在后台启动，请勿重复点击"
        Form progressForm;
        Label progressLabel;
        Timer progressTimer;
        DateTime progressStart;
        bool progressClosing;
        const int ProgressMaxMs = 45000;     // 最长等 45s，之后提示可关闭，绝不永久挂住

        public override bool Init() { return true; }

        public override bool Loaded()
        {
            loopratehz = 1;
            QueueHook();
            return true;
        }

        // 把挂载动作排进 UI 线程消息队列（后台线程绝不直接碰控件）
        void QueueHook()
        {
            if (done || hookPending) return;
            try
            {
                Control mf = Host.MainForm;
                if (mf == null || mf.IsDisposed || !mf.IsHandleCreated) return;
                hookPending = true;
                mf.BeginInvoke((Action)HookOnce);
            }
            catch { hookPending = false; }
        }

        // 只在 UI 线程执行
        void HookOnce()
        {
            hookPending = false;
            if (done) return;
            try
            {
                if (TryHook()) done = true;
            }
            catch { }
        }

        bool TryHook()
        {
            Control mf = Host.MainForm;
            if (mf == null || mf.IsDisposed) return false;
            Control page = FindSitl(mf);
            if (page == null) return false;          // 仿真页还没创建，等下一次 Loop
            sitlPage = page;

            Translate(page);
            HookVersion(page);
            HookLaunchIcons(page);                    // v1.5：四个机型图标 Click 前置清理 + 节流 + 进度提示
            if (!AddHomeBox(page)) return false;      // 经纬度框没挂上就下个 tick 重试

            page.VisibleChanged -= OnPageVisible;
            page.VisibleChanged += OnPageVisible;

            if (themeTimer == null)
            {
                themeTimer = new Timer();
                themeTimer.Interval = 200;
                themeTimer.Tick += OnTick;
            }
            if (!themeTimer.Enabled) themeTimer.Start();
            return true;
        }

        // ───────── 汉化 ─────────
        void Translate(Control root)
        {
            foreach (Control c in All(root))
            {
                string pair;
                if (!UiZh.TryGetValue(c.Name, out pair)) continue;
                int k = pair.IndexOf('|');
                if (k < 0) continue;
                string en = pair.Substring(0, k), zh = pair.Substring(k + 1);
                if (c.Text == en) c.Text = zh;
            }
        }

        void HookVersion(Control page)
        {
            ComboBox cb = FindByName(page, "cmb_version") as ComboBox;
            if (cb == null) return;
            cb.DrawMode = DrawMode.OwnerDrawFixed;
            cb.DrawItem -= OnDrawVersion;
            cb.DrawItem += OnDrawVersion;
        }

        // ───────── v1.5 启动防冲突：点机型前清残留 + 节流连点 + 进度提示 ─────────
        // designer.cs 里四个图标都是 Click += new EventHandler(xxx_Click)。
        // 用反射从 Control.Events(EventHandlerList) 取出 MP 原 handler 暂存，
        // 换成我们的 OnLaunchIconClick：先杀残留 Ardu*，再节流，最后转发给原 handler。
        // 只在 UI 线程执行（由 TryHook 调用），与经纬度框同一条线程铁律。
        void HookLaunchIcons(Control page)
        {
            string[] names = { "pictureBoxplane", "pictureBoxrover", "pictureBoxquad", "pictureBoxheli" };
            foreach (string n in names)
            {
                Control c = FindByName(page, n);
                if (c == null || origIconHandlers.ContainsKey(c)) continue;
                try
                {
                    FieldInfo kf = typeof(Control).GetField("EventClick",
                        BindingFlags.Static | BindingFlags.NonPublic);
                    PropertyInfo ep = typeof(Control).GetProperty("Events",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    if (kf == null || ep == null) continue;
                    object key = kf.GetValue(null);
                    EventHandlerList list = ep.GetValue(c, null) as EventHandlerList;
                    if (list == null) continue;
                    EventHandler orig = list[key] as EventHandler;
                    if (orig == null) continue;                 // 没挂 Click 就不动，避免误伤

                    EventHandler mine = new EventHandler(OnLaunchIconClick);
                    list.RemoveHandler(key, orig);
                    list.AddHandler(key, mine);
                    hookedIconHandlers[c] = mine;
                    origIconHandlers[c] = orig;
                }
                catch { }
            }
        }

        void OnLaunchIconClick(object sender, EventArgs e)
        {
            Control c = sender as Control;
            EventHandler orig = null;
            if (c == null || !origIconHandlers.TryGetValue(c, out orig)) return;

            // 连点节流：启动过程含联网检查 + 2s 连接等待，连点会让多个实例抢 5760
            DateTime now = DateTime.Now;
            if ((now - lastLaunch).TotalMilliseconds < LaunchCooldownMs) return;
            lastLaunch = now;

            try { KillSitlProcesses(); }
            catch { }

            // v1.5：先弹进度提示，让用户知道"后台正在启动，别再点"，再交回 MP 原 handler
            ShowProgress();

            if (orig != null) orig(sender, e);          // 交回 MP 原 pictureBox*_Click
        }

        // ───────── v1.5 启动进度提示窗口 ─────────
        // MP 启动 SITL 要联网检查 + 2s 连接等待，期间界面没反馈，用户会以为没点上而连点。
        // 独立 Form 非模态显示，Timer 在 UI 线程轮询：进程起来/端口通 → 自动关；超时给提示。
        void ShowProgress()
        {
            try
            {
                Control mf = Host.MainForm;
                if (mf == null || mf.IsDisposed) return;

                if (progressForm != null && !progressForm.IsDisposed)
                {
                    // 已在显示：只把文案和计时刷新一下，不重复开窗
                    progressStart = DateTime.Now;
                    progressClosing = false;
                    if (progressLabel != null) progressLabel.Text = "仿真正在后台启动，请稍候…";
                    try { progressForm.Activate(); } catch { }
                    return;
                }

                progressForm = new Form();
                progressForm.Text = "仿真启动中";
                progressForm.FormBorderStyle = FormBorderStyle.FixedToolWindow;
                progressForm.StartPosition = FormStartPosition.CenterParent;
                progressForm.Size = new Size(340, 132);
                progressForm.ControlBox = false;         // 不允许用户点 X，靠自动关闭，避免误关后仍连点
                progressForm.ShowInTaskbar = false;
                progressForm.TopMost = true;

                Color bg = Color.FromArgb(45, 45, 48), fg = Color.White;
                try { bg = mf.BackColor; fg = mf.ForeColor; } catch { }
                progressForm.BackColor = bg;
                progressForm.ForeColor = fg;

                Label title = new Label();
                title.Text = "正在启动仿真，请稍候…";
                title.AutoSize = false;
                title.Bounds = new Rectangle(14, 14, 312, 22);
                title.Font = new Font(title.Font, FontStyle.Bold);
                title.ForeColor = fg;

                progressLabel = new Label();
                progressLabel.Text = "仿真正在后台启动，请勿重复点击机型图标";
                progressLabel.AutoSize = false;
                progressLabel.Bounds = new Rectangle(14, 42, 312, 34);
                progressLabel.ForeColor = fg;

                Label hint = new Label();
                hint.Text = "启动完成后本窗口会自动关闭";
                hint.AutoSize = false;
                hint.Bounds = new Rectangle(14, 80, 312, 18);
                hint.ForeColor = fg;

                progressForm.Controls.Add(title);
                progressForm.Controls.Add(progressLabel);
                progressForm.Controls.Add(hint);

                progressStart = DateTime.Now;
                progressClosing = false;

                if (progressTimer == null)
                {
                    progressTimer = new Timer();
                    progressTimer.Interval = 700;
                    progressTimer.Tick += OnProgressTick;
                }
                progressTimer.Start();

                try { progressForm.Show(mf); }
                catch { progressForm.Show(); }
            }
            catch { }
        }

        void OnProgressTick(object sender, EventArgs e)
        {
            try
            {
                if (progressForm == null || progressForm.IsDisposed) { CloseProgress(); return; }
                int elapsed = (int)(DateTime.Now - progressStart).TotalMilliseconds;

                if (!progressClosing)
                {
                    // v1.4：只检测进程，**绝不连接 5760**！
                    // SITL 的 tcp:0 只接受单个 GCS 客户端，旧版用 TcpClient 探测端口会抢占
                    // MP 自己的连接 → 报"无法连接到SITL实例"。进程起来即视为启动成功。
                    bool proc = SitlProcessRunning();
                    if (proc)
                    {
                        // 进程起来了 → 提示即将关闭，给 1.4s 让用户看到"已启动"
                        progressClosing = true;
                        progressStart = DateTime.Now;
                        if (progressLabel != null) progressLabel.Text = "仿真已启动，正在连接…";
                        return;
                    }
                    if (elapsed >= ProgressMaxMs)
                    {
                        // 超时：不永久挂住，提示后可关
                        progressClosing = true;
                        progressStart = DateTime.Now;
                        if (progressLabel != null)
                            progressLabel.Text = "启动较慢，请检查本地 SITL 文件或网络。\n本窗口即将关闭。";
                    }
                }
                else
                {
                    // 关闭态停留 1.4s 后收掉窗口
                    if ((DateTime.Now - progressStart).TotalMilliseconds >= 1400) CloseProgress();
                }
            }
            catch { CloseProgress(); }
        }

        bool SitlProcessRunning()
        {
            string[] names = { "ArduCopter", "ArduPlane", "ArduRover", "ArduHeli" };
            foreach (string name in names)
            {
                try { if (Process.GetProcessesByName(name).Length > 0) return true; }
                catch { }
            }
            return false;
        }

        void CloseProgress()
        {
            try { if (progressTimer != null) progressTimer.Stop(); } catch { }
            try
            {
                if (progressForm != null && !progressForm.IsDisposed)
                {
                    if (progressForm.InvokeRequired)
                        progressForm.BeginInvoke((Action)(() => { try { progressForm.Close(); progressForm.Dispose(); } catch { } }));
                    else { progressForm.Close(); progressForm.Dispose(); }
                }
            }
            catch { }
            progressForm = null;
            progressLabel = null;
        }

        // 清掉所有上次残留的 SITL 进程（含 MP 自己 simulator 列表之外的孤儿进程）。
        // p.Kill() 后必须 WaitForExit，否则 5760 还没释放，新进程照样 "already started"。
        void KillSitlProcesses()
        {
            string[] names = { "ArduCopter", "ArduPlane", "ArduRover", "ArduHeli" };
            foreach (string name in names)
            {
                Process[] ps = Process.GetProcessesByName(name);
                foreach (Process p in ps)
                {
                    try { p.Kill(); p.WaitForExit(3000); }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
        }

        // 插件退出时还原原 handler，避免 MP 退出流程里再触发图标点击时错位
        void RestoreLaunchIcons()
        {
            try
            {
                FieldInfo kf = typeof(Control).GetField("EventClick",
                    BindingFlags.Static | BindingFlags.NonPublic);
                PropertyInfo ep = typeof(Control).GetProperty("Events",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (kf == null || ep == null) return;
                object key = kf.GetValue(null);
                foreach (KeyValuePair<Control, EventHandler> kv in hookedIconHandlers)
                {
                    try
                    {
                        if (kv.Key == null || kv.Key.IsDisposed) continue;
                        EventHandlerList list = ep.GetValue(kv.Key, null) as EventHandlerList;
                        if (list == null) continue;
                        if (kv.Value != null) list.RemoveHandler(key, kv.Value);
                        EventHandler orig;
                        if (origIconHandlers.TryGetValue(kv.Key, out orig) && orig != null)
                            list.AddHandler(key, orig);
                    }
                    catch { }
                }
            }
            catch { }
            hookedIconHandlers.Clear();
            origIconHandlers.Clear();
        }

        void OnDrawVersion(object sender, DrawItemEventArgs e)
        {
            try
            {
                if (e.Index < 0) return;
                ComboBox cb = sender as ComboBox;
                if (cb == null) return;
                object it = cb.Items[e.Index];
                string key = "";
                if (it is DictionaryEntry)
                    key = Convert.ToString(((DictionaryEntry)it).Key);
                else if (it != null)
                {
                    PropertyInfo pi = it.GetType().GetProperty("Key");
                    key = pi != null ? Convert.ToString(pi.GetValue(it, null)) : it.ToString();
                }
                string zh;
                if (!VerZh.TryGetValue(key, out zh)) zh = key;
                e.DrawBackground();
                using (SolidBrush br = new SolidBrush(e.ForeColor))
                    e.Graphics.DrawString(zh, e.Font, br, e.Bounds.X + 2, e.Bounds.Y + 1);
                e.DrawFocusRectangle();
            }
            catch { }
        }

        // ───────── 起始经纬度设置框 ─────────
        bool AddHomeBox(Control page)
        {
            // 按用户要求放到「清除参数」(chk_wipe) 右边：父容器是 groupBox4（高级用户区），
            // 该容器 Anchor=Left|Right 会随窗口拉宽，chk_wipe 固定不动，其右侧正好是空白
            Control gb4 = FindByName(page, "groupBox4");
            wipeBox = FindByName(page, "chk_wipe");
            if (gb4 == null) return false;

            Control exist = FindByName(gb4, "zhSitlHome");
            if (exist != null)
            {
                homeBox = exist as Panel;
                return homeBox != null;
            }

            homeBox = new Panel();
            homeBox.Name = "zhSitlHome";
            homeBox.Size = new Size(334, 46);
            homeBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            homeBox.BorderStyle = BorderStyle.FixedSingle;

            lblTitle = new Label();
            lblTitle.Text = "起始经纬度（仿真起点）";
            lblTitle.AutoSize = false;
            lblTitle.Bounds = new Rectangle(6, 2, 300, 15);

            Label la = new Label();
            la.Text = "纬度";
            la.AutoSize = false;
            la.Bounds = new Rectangle(6, 21, 30, 18);
            txtLat = new TextBox();
            txtLat.Bounds = new Rectangle(36, 19, 96, 21);
            txtLat.BorderStyle = BorderStyle.FixedSingle;

            Label lo = new Label();
            lo.Text = "经度";
            lo.AutoSize = false;
            lo.Bounds = new Rectangle(138, 21, 30, 18);
            txtLng = new TextBox();
            txtLng.Bounds = new Rectangle(168, 19, 96, 21);
            txtLng.BorderStyle = BorderStyle.FixedSingle;

            btnApply = new Button();
            btnApply.Text = "应用";
            btnApply.Bounds = new Rectangle(272, 18, 54, 22);
            btnApply.FlatStyle = FlatStyle.Flat;
            btnApply.Click += OnApply;

            homeBox.Controls.Add(lblTitle);
            homeBox.Controls.Add(la);
            homeBox.Controls.Add(txtLat);
            homeBox.Controls.Add(lo);
            homeBox.Controls.Add(txtLng);
            homeBox.Controls.Add(btnApply);
            gb4.Controls.Add(homeBox);
            homeBox.BringToFront();
            PlaceHomeBox(gb4);
            gb4.Resize -= OnGbResize;
            gb4.Resize += OnGbResize;

            ApplyTheme();
            // v1.5：优先读保存的经纬度；没有保存记录才用 MP 默认 home 值
            if (LoadSavedPos())
            {
                txtLat.Text = userLat.ToString("0.0000000", CultureInfo.InvariantCulture);
                txtLng.Text = userLng.ToString("0.0000000", CultureInfo.InvariantCulture);
                ApplyPos(userLat, userLng);
                pendingRestore = 3;   // Activate() 会重置 homemarker，稍后静默恢复
            }
            else
            {
                FillFromMarker();
            }
            return true;
        }

        void PlaceHomeBox(Control gb4)
        {
            if (homeBox == null) return;
            int w = gb4.ClientSize.Width;
            int x = (wipeBox != null) ? wipeBox.Right + 8 : 8;
            // 位置按用户要求在「清除参数」右边；右边空间不够时贴容器右侧，保证整个框可见可点
            if (w > 0 && x + homeBox.Width > w - 4) x = w - homeBox.Width - 4;
            if (x < 8) x = 8;
            homeBox.Location = new Point(x, 6);
        }

        void OnGbResize(object sender, EventArgs e)
        {
            try { PlaceHomeBox((Control)sender); }
            catch { }
        }

        // ───────── v1.5 经纬度持久化 ─────────
        // 存到 文档\Mission Planner\zh_sitl_home.txt，重启 MP 自动读回。
        // 用 MP 自己的用户目录（Settings.GetUserDataDirectory 的 Windows 值），与 config.xml 同处。
        string PosFilePath()
        {
            try
            {
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                return System.IO.Path.Combine(docs, "Mission Planner", "zh_sitl_home.txt");
            }
            catch { return null; }
        }

        bool LoadSavedPos()
        {
            try
            {
                string pf = PosFilePath();
                if (pf == null || !System.IO.File.Exists(pf)) return false;
                string[] lines = System.IO.File.ReadAllLines(pf);
                double la, lo;
                if (lines.Length < 2 ||
                    !double.TryParse(lines[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out la) ||
                    !double.TryParse(lines[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out lo) ||
                    la < -90 || la > 90 || lo < -180 || lo > 180)
                    return false;
                userLat = la;
                userLng = lo;
                hasUserPos = true;
                txtLat.Text = la.ToString("0.0000000", CultureInfo.InvariantCulture);
                txtLng.Text = lo.ToString("0.0000000", CultureInfo.InvariantCulture);
                return true;
            }
            catch { return false; }
        }

        void SavePos(double lat, double lng)
        {
            try
            {
                string pf = PosFilePath();
                if (pf == null) return;
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(pf));
                string[] lines = {
                    lat.ToString("0.0000000", CultureInfo.InvariantCulture),
                    lng.ToString("0.0000000", CultureInfo.InvariantCulture)
                };
                System.IO.File.WriteAllLines(pf, lines);
            }
            catch { }
        }

        // 从地图标记读当前起始位置填入输入框（Activate 会把 homemarker 设为规划家位置或默认值）
        void FillFromMarker()
        {
            try
            {
                object marker = GetHomeMarker();
                if (marker == null) return;
                PropertyInfo pp = marker.GetType().GetProperty("Position");
                if (pp == null) return;
                object pos = pp.GetValue(marker, null);
                if (pos == null) return;
                PropertyInfo pla = pos.GetType().GetProperty("Lat");
                PropertyInfo plo = pos.GetType().GetProperty("Lng");
                if (pla == null || plo == null) return;
                double la = Convert.ToDouble(pla.GetValue(pos, null), CultureInfo.InvariantCulture);
                double lo = Convert.ToDouble(plo.GetValue(pos, null), CultureInfo.InvariantCulture);
                txtLat.Text = la.ToString("0.0000000", CultureInfo.InvariantCulture);
                txtLng.Text = lo.ToString("0.0000000", CultureInfo.InvariantCulture);
            }
            catch { }
        }

        object GetHomeMarker()
        {
            if (sitlPage == null) return null;
            FieldInfo fi = sitlPage.GetType().GetField("homemarker",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return fi == null ? null : fi.GetValue(sitlPage);
        }

        void OnApply(object sender, EventArgs e)
        {
            double lat, lng;
            if (!double.TryParse(txtLat.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out lat) ||
                !double.TryParse(txtLng.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out lng) ||
                lat < -90 || lat > 90 || lng < -180 || lng > 180)
            {
                MessageBox.Show("请输入有效纬度 (-90~90) 和经度 (-180~180)", "起始经纬度");
                return;
            }
            hasUserPos = true;
            userLat = lat;
            userLng = lng;
            pendingRestore = 0;
            ApplyPos(lat, lng);
            SavePos(lat, lng);          // v1.5：持久化，重启 MP 后自动读回
        }

        // 只改地图标记 Position：BuildHomeLocation(markeroverlay.Markers[0].Position) 直接用它
        void ApplyPos(double lat, double lng)
        {
            try
            {
                object marker = GetHomeMarker();
                if (marker == null) return;
                PropertyInfo pp = marker.GetType().GetProperty("Position");
                if (pp == null) return;
                object pos = Activator.CreateInstance(pp.PropertyType, new object[] { lat, lng });
                pp.SetValue(marker, pos, null);
                Control map = FindByName(sitlPage, "myGMAP1");
                if (map != null)
                {
                    PropertyInfo mp = map.GetType().GetProperty("Position");
                    if (mp != null) mp.SetValue(map, pos, null);
                    map.Invalidate();
                }
            }
            catch { }
        }

        // 切回仿真页时 MP 的 Activate() 会重置 homemarker；延迟 600ms 静默恢复用户设定值
        void OnPageVisible(object sender, EventArgs e)
        {
            try
            {
                if (sitlPage != null && sitlPage.Visible && hasUserPos) pendingRestore = 3;
            }
            catch { }
        }

        // MP 深色主题会周期性回刷子控件，200ms 常驻校正（仅面板可见时）
        void ApplyTheme()
        {
            if (homeBox == null) return;
            Color bg = Color.FromArgb(45, 45, 48);
            Color fg = Color.White;
            Color field = Color.FromArgb(67, 68, 69);
            try
            {
                Control mf = Host.MainForm;
                if (mf != null) { bg = mf.BackColor; fg = mf.ForeColor; }
            }
            catch { }
            if (homeBox.BackColor != bg) homeBox.BackColor = bg;
            foreach (Control c in homeBox.Controls)
            {
                if (c is TextBox)
                {
                    if (c.BackColor != field) c.BackColor = field;
                    if (c.ForeColor != Color.White) c.ForeColor = Color.White;
                }
                else if (c is Button)
                {
                    if (c.BackColor != Color.FromArgb(173, 215, 60)) c.BackColor = Color.FromArgb(173, 215, 60);
                    if (c.ForeColor != Color.Black) c.ForeColor = Color.Black;
                    Button b = (Button)c;
                    if (b.FlatAppearance.BorderColor != Color.FromArgb(64, 87, 4))
                        b.FlatAppearance.BorderColor = Color.FromArgb(64, 87, 4);
                }
                else if (c is Label)
                {
                    if (c.ForeColor != fg) c.ForeColor = fg;
                }
            }
        }

        void OnTick(object sender, EventArgs e)
        {
            try
            {
                if (homeBox != null && homeBox.Visible) ApplyTheme();
                if (pendingRestore > 0 && --pendingRestore == 0 && hasUserPos)
                {
                    ApplyPos(userLat, userLng);
                    FillFromMarker();
                }
            }
            catch { }
        }

        // ───────── 控件树工具 ─────────
        IEnumerable<Control> All(Control root)
        {
            if (root == null) yield break;
            yield return root;
            foreach (Control c in root.Controls)
                foreach (Control x in All(c)) yield return x;
        }

        Control FindSitl(Control root)
        {
            foreach (Control c in All(root))
                if (c.GetType().Name == "SITL" && c.Name == "SITL") return c;
            return null;
        }

        Control FindByName(Control root, string name)
        {
            foreach (Control c in All(root))
                if (c.Name == name) return c;
            return null;
        }

        public override bool Loop()
        {
            // 1Hz 只负责把挂载排回 UI 线程，挂上后完全空转，不碰控件
            if (!done) QueueHook();
            return true;
        }

        public override bool Exit()
        {
            try
            {
                if (themeTimer != null) { themeTimer.Stop(); themeTimer.Dispose(); themeTimer = null; }
                if (progressTimer != null) { progressTimer.Stop(); progressTimer.Dispose(); progressTimer = null; }
                if (progressForm != null && !progressForm.IsDisposed) { progressForm.Close(); progressForm.Dispose(); progressForm = null; }
                RestoreLaunchIcons();
            }
            catch { }
            return true;
        }
    }
}
