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
        public override string Version { get { return "1.2"; } }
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

        // v1.2：图标 Click 前置拦截。MP 的 StartSITL() 只 kill 自己 simulator 列表里的进程，
        // MP 重启后该列表为空，上次残留 Ardu*.exe 仍占 5760 → 新实例报 "already started"。
        readonly Dictionary<Control, EventHandler> origIconHandlers = new Dictionary<Control, EventHandler>();
        readonly Dictionary<Control, EventHandler> hookedIconHandlers = new Dictionary<Control, EventHandler>();
        DateTime lastLaunch = DateTime.MinValue;
        const int LaunchCooldownMs = 6000;   // 启动含联网检查+2s连接等待，连点会多实例抢端口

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
            HookLaunchIcons(page);                    // v1.2：四个机型图标 Click 前置清理 + 节流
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

        // ───────── v1.2 启动防冲突：点机型前清残留 + 节流连点 ─────────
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

            if (orig != null) orig(sender, e);          // 交回 MP 原 pictureBox*_Click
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
            FillFromMarker();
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
                RestoreLaunchIcons();
            }
            catch { }
            return true;
        }
    }
}
