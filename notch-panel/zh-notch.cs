// zh-notch.cs —— 谐波滤波器调试控件 v1.8
//
// 用途：ArduPilot 谐波陷波滤波器（INS_HNTCH_*）+ 静态陷波（INS_NOTCH_*）配置，
//       以及 IMU 振动实时监视（MAVLink VIBRATION 241）。
//
// 主战场是**多旋翼 / 复合翼（QuadPlane）**：振动几乎全部来自电机转动频率及其谐波，
// 所以「基频来源」按 ArduPilot 的 INS_HNTCH_MODE 对齐，支持四种：
//   1) ESC 遥测       —— 多旋翼主用，读 ESC_TELEMETRY_* 的每路 rpm，取平均/最大；
//   2) 转速传感器 RPM1 —— 点火器/霍尔接飞控中断口，RPM1_TYPE=2 (GPIO)，经 MAVLink RPM(226) rpm1；
//   3) 转速传感器 RPM2 —— 同上第二路，RPM2_*，经 RPM(226) rpm2；
//   4) 串口 ECU / EFI  —— EFI_TYPE 接 ECU，RPM1_TYPE=3 (EFI)，读 EFI_STATUS(225) rpm；
//      另有自家桥接脚本 ecu-panel/swiwin_ecu_bridge.lua 上报的 NAMED_VALUE_FLOAT ECU_RPM。
// 基频 f = 转速 ÷ 60，再按阶数展开 1/2/3/4 阶。
//
// 参数来源：ArduPilot 4.x，详见 notch-panel/README.md
//   INS_HNTCH_ENABLE / MODE / FREQ / BW / ATT / REF / FM_RAT / HMNCS / OPTS
//   INS_NOTCH_ENABLE / FREQ / BW / ATT
//   INS_GYRO_FILTER / INS_ACCEL_FILTER / FFT_ENABLE
//
// 重要：这台飞控的「原参数.param」里没有 INS_HNTCH_*，说明是"改过的参数"备份而非全量，
//       无法据此判断固件支持性 → 读取时做参数存在性检查，缺参数就明确提示并禁止写入。
//
// 写操作有风险：写错滤波器参数会影响姿态控制，写入前有二次确认。
//
// UI（v1.8）：照抄 MP 原生控件配色（取自 MP 深色主题「动作按钮区」截图）。
//   按钮 = 黄绿渐变实心块（#C9E08E → #96C223）+ 深绿边框 #405704 + 黑字，
//   和 MP 的「执行动作 / 设定航点 / 解锁锁定」一致，一眼能认出是按钮。
//   输入框 / 未选中页签 = MP 深灰块 #434445 + 白字；标签 / 卡片 / 曲线 = 主窗口底色。
//   弃用系统 TabControl 页签条（深色主题下固定画成白底黑字，自绘也盖不住），
//   改为自绘按钮栏 + 4 个普通 Panel 页面，切换靠 Visible。
//   状态行固定单行 + AutoEllipsis，全文放悬停提示；缩放按主窗口客户区夹尺寸。
// =========================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using MissionPlanner;

namespace ZhNotch
{
    public class ZhNotchPlugin : MissionPlanner.Plugin.Plugin
    {
        public override string Name { get { return "ZhNotch"; } }
        public override string Version { get { return "1.8"; } }
        public override string Author { get { return "local"; } }

        const int PW = 470;
        const uint MSG_VIBRATION = 241;
        const uint MSG_NAMED_VALUE_FLOAT = 251;
        const uint MSG_RPM = 226;
        const uint MSG_EFI_STATUS = 225;

        // ───────── 生命周期 ─────────
        public override bool Init() { BuildMsgMap(); return true; }

        public override bool Loaded()
        {
            loopratehz = 4;
            try { MainV2.comPort.OnPacketReceived += OnPacket; }
            catch { }
            return true;
        }

        public override bool Exit()
        {
            try { MainV2.comPort.OnPacketReceived -= OnPacket; }
            catch { }
            try { if (timer != null) timer.Stop(); }
            catch { }
            return true;
        }

        public override bool Loop()
        {
            try
            {
                Control mf = Host.MainForm;
                if (mf == null || mf.IsDisposed) return true;
                if (mf.InvokeRequired) mf.BeginInvoke((Action)delegate { EnsureUI(); });
                else EnsureUI();
            }
            catch { }
            return true;
        }

        // ───────── 数据缓存（收包线程写）─────────
        volatile float vX, vY, vZ;
        volatile int clip0, clip1, clip2;
        volatile float ecuRpm;                       // 自家桥接脚本 NAMED_VALUE_FLOAT ECU_RPM
        volatile string rpmSrcName = "";
        volatile float rpm1, rpm2;                   // MAVLink RPM 226：RPM1_/RPM2_ 传感器
        volatile float efiRpm;                       // EFI_STATUS 225：串口 ECU 转速
        volatile float escRpmMax, escRpmAvg;          // ESC_TELEMETRY_*：本包内各路电机的最大/平均
        volatile int escRpmN;
        DateTime lastVibe = DateTime.MinValue;
        DateTime lastRpm = DateTime.MinValue;
        DateTime lastRpmMsg = DateTime.MinValue;
        DateTime lastEfi = DateTime.MinValue;
        DateTime lastEsc = DateTime.MinValue;

        const double ALIVE_SEC = 3.0;   // 超过这个时间没更新就认为该源掉了

        void OnPacket(object sender, MAVLink.MAVLinkMessage m)
        {
            try
            {
                if (m == null) return;
                uint id = (uint)m.msgid;
                object d = m.data;
                if (d == null) return;

                if (id == MSG_VIBRATION)
                {
                    FieldInfo[] fs = Fields(d);
                    vX = F(d, fs, "vibration_x");
                    vY = F(d, fs, "vibration_y");
                    vZ = F(d, fs, "vibration_z");
                    clip0 = (int)F(d, fs, "clipping_0");
                    clip1 = (int)F(d, fs, "clipping_1");
                    clip2 = (int)F(d, fs, "clipping_2");
                    lastVibe = DateTime.Now;
                }
                else if (id == MSG_NAMED_VALUE_FLOAT)
                {
                    FieldInfo[] fs = Fields(d);
                    string n = Str(d, fs, "name");
                    if (IsRpmName(n))
                    {
                        ecuRpm = F(d, fs, "value");
                        rpmSrcName = n.Trim().TrimEnd('\0').ToUpperInvariant();
                        lastRpm = DateTime.Now;
                    }
                }
                else if (id == MSG_RPM)
                {
                    // RPM1_/RPM2_ 传感器（点火器接中断口 → RPM1_TYPE=2，或 EFI → =3）。
                    // 字段名 rpm1/rpm2；老固件可能只填 rpm1。
                    FieldInfo[] fs = Fields(d);
                    rpm1 = F(d, fs, "rpm1");
                    rpm2 = F(d, fs, "rpm2");
                    lastRpmMsg = DateTime.Now;
                }
                else if (id == MSG_EFI_STATUS)
                {
                    FieldInfo[] fs = Fields(d);
                    float r = F(d, fs, "rpm");
                    if (r >= 0)
                    {
                        efiRpm = r;
                        lastEfi = DateTime.Now;
                    }
                }
                else if (escMsgStart != null)
                {
                    int start;
                    if (!escMsgStart.TryGetValue(id, out start)) return;
                    FieldInfo[] fs = Fields(d);
                    float[] rp = Arr(d, fs, "rpm");
                    if (rp == null || rp.Length == 0) return;
                    float mx = 0f, sum = 0f;
                    int n = 0;
                    for (int k = 0; k < rp.Length; k++)
                    {
                        if (rp[k] <= 0f) continue;      // 该路没接或没上报
                        if (rp[k] > mx) mx = rp[k];
                        sum += rp[k];
                        n++;
                    }
                    if (n > 0)
                    {
                        escRpmMax = mx;
                        escRpmAvg = sum / n;
                        escRpmN = n;
                        lastEsc = DateTime.Now;
                    }
                }
            }
            catch { }
        }

        static readonly Dictionary<Type, FieldInfo[]> fieldCache = new Dictionary<Type, FieldInfo[]>();

        // ECU 转速的名字匹配做容错：
        //   · 我们自己维护的桥接脚本 ecu-panel/swiwin_ecu_bridge.lua 发的是全大写 ECU_RPM
        //     （PARAM_PREFIX="ECU_" + "RPM"），这是主用路径；
        //   · NAMED_VALUE_FLOAT.name 是定长 char 数组，比较区分大小写，所以别处脚本
        //     写成 ecu_rpm / ECU_RMP 时会读不到；
        // 统一转大写再比，主用名字精确命中，别名顺带兼容。
        static bool IsRpmName(string n)
        {
            if (string.IsNullOrEmpty(n)) return false;
            string u = n.Trim().TrimEnd('\0').ToUpperInvariant();
            if (u.Length == 0) return false;
            if (u == "RPM" || u == "N1" || u == "ENGINE_RPM" || u == "TURBINE_RPM") return true;
            if (u == "ECU_RPM" || u == "ECU_RMP" || u == "ECU_N1") return true;
            if (u.StartsWith("ECU_") && (u.Contains("RPM") || u.Contains("RMP"))) return true;
            return false;
        }

        static FieldInfo[] Fields(object d)
        {
            Type t = d.GetType();
            lock (fieldCache)
            {
                FieldInfo[] f;
                if (fieldCache.TryGetValue(t, out f)) return f;
                try { f = t.GetFields(BindingFlags.Public | BindingFlags.Instance); }
                catch { f = new FieldInfo[0]; }
                fieldCache[t] = f;
                return f;
            }
        }

        static float F(object d, FieldInfo[] fs, string name)
        {
            for (int i = 0; i < fs.Length; i++)
            {
                if (!string.Equals(fs[i].Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                try { return Convert.ToSingle(fs[i].GetValue(d)); }
                catch { return 0f; }
            }
            return 0f;
        }

        static string Str(object d, FieldInfo[] fs, string name)
        {
            for (int i = 0; i < fs.Length; i++)
            {
                if (!string.Equals(fs[i].Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    object v = fs[i].GetValue(d);
                    byte[] b = v as byte[];
                    if (b != null)
                    {
                        int n = b.Length;
                        while (n > 0 && b[n - 1] == 0) n--;
                        return Encoding.ASCII.GetString(b, 0, n).Trim();
                    }
                    char[] c = v as char[];
                    if (c != null)
                    {
                        int n = c.Length;
                        while (n > 0 && c[n - 1] == '\0') n--;
                        return new string(c, 0, n).Trim();
                    }
                    string s = v as string;
                    return s != null ? s.Trim() : "";
                }
                catch { return ""; }
            }
            return "";
        }

        static float[] Arr(object d, FieldInfo[] fs, string name)
        {
            for (int i = 0; i < fs.Length; i++)
            {
                if (!string.Equals(fs[i].Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    Array a = fs[i].GetValue(d) as Array;
                    if (a == null) return null;
                    float[] r = new float[a.Length];
                    for (int k = 0; k < a.Length; k++)
                    {
                        try { r[k] = Convert.ToSingle(a.GetValue(k)); }
                        catch { r[k] = 0f; }
                    }
                    return r;
                }
                catch { return null; }
            }
            return null;
        }

        // ESC_TELEMETRY_1_TO_4 … 29_TO_32 的 msgid → 起始电机号。本机 MAVLink.dll 没有 ESC_STATUS(291)。
        static Dictionary<uint, int> escMsgStart;

        static void BuildMsgMap()
        {
            Dictionary<uint, int> d = new Dictionary<uint, int>();
            try
            {
                foreach (object v in Enum.GetValues(typeof(MAVLink.MAVLINK_MSG_ID)))
                {
                    string n = v.ToString();
                    if (!n.StartsWith("ESC_TELEMETRY_")) continue;
                    string[] parts = n.Substring("ESC_TELEMETRY_".Length).Split('_');
                    int start;
                    if (parts.Length > 0 && int.TryParse(parts[0], out start))
                    {
                        uint id = Convert.ToUInt32(v);
                        if (!d.ContainsKey(id)) d[id] = start;
                    }
                }
            }
            catch { }
            if (d.Count == 0)
                for (int k = 0; k < 8; k++) d[(uint)(11030 + k)] = 1 + k * 4;
            escMsgStart = d;
        }

        // ───────── 工具栏勾选框 ─────────
        CheckBox chkEntry;
        Panel panel;
        bool uiAdded = false;
        int retries = 0;

        void EnsureUI()
        {
            if (uiAdded) return;
            Form mf = Host.MainForm as Form;
            if (mf == null || mf.IsDisposed) return;
            retries++;

            // 排在「CAN电调」右侧；依次回退
            CheckBox anchor = FindControl<CheckBox>(mf, "CHK_can_esc");
            if (anchor == null && retries < 12) return;
            if (anchor == null) anchor = FindControl<CheckBox>(mf, "CHK_serial");
            if (anchor == null) anchor = FindControl<CheckBox>(mf, "CHK_net");
            if (anchor == null) anchor = FindControl<CheckBox>(mf, "CHK_ecu");
            if (anchor == null) anchor = FindCheckByText(mf, "自动平移");

            if (anchor == null)
            {
                if (retries < 60) return;
                try
                {
                    ToolStripMenuItem mi = new ToolStripMenuItem("谐波滤波");
                    mi.Click += delegate { ToggleFromMenu(); };
                    Host.FDMenuMap.Items.Add(mi);
                }
                catch { }
                uiAdded = true;
                return;
            }

            chkEntry = new CheckBox();
            chkEntry.Text = "谐波滤波";
            chkEntry.AutoSize = true;
            chkEntry.Name = "CHK_notch";
            chkEntry.Checked = false;
            chkEntry.CheckedChanged += OnEntryChecked;
            chkEntry.ForeColor = anchor.ForeColor;
            chkEntry.BackColor = anchor.BackColor;
            chkEntry.Font = anchor.Font;

            Control parent = anchor.Parent;
            parent.Controls.Add(chkEntry);
            chkEntry.BringToFront();
            int x = anchor.Right + 8;
            if (x + 90 > parent.ClientSize.Width)
                x = Math.Max(0, parent.ClientSize.Width - 90);
            chkEntry.Location = new Point(x, anchor.Top);
            uiAdded = true;
        }

        void ToggleFromMenu()
        {
            if (panel != null && !panel.IsDisposed && panel.Visible) ClosePanel();
            else ShowPanel();
        }

        void OnEntryChecked(object sender, EventArgs e)
        {
            if (chkEntry.Checked) ShowPanel();
            else HidePanel();
        }

        void HidePanel()
        {
            if (panel != null && !panel.IsDisposed) panel.Visible = false;
        }

        void ClosePanel()
        {
            HidePanel();
            if (chkEntry != null && !chkEntry.IsDisposed && chkEntry.Checked)
                chkEntry.Checked = false;
        }

        void ShowPanel()
        {
            if (panel != null && !panel.IsDisposed)
            {
                panel.Visible = true;
                panel.BringToFront();
                return;
            }
            panel = BuildPanel();
            Form mf = Host.MainForm as Form;
            if (mf == null) return;
            mf.Controls.Add(panel);
            int maxH = Math.Max(380, mf.ClientSize.Height - 24);
            if (panel.Height > maxH) panel.Height = maxH;   // 窗口变小时也别让底部出界
            int x = Math.Max(0, mf.ClientSize.Width - panel.Width - 20);
            int y = Math.Max(0, mf.ClientSize.Height - panel.Height - 20);
            foreach (Control c in mf.Controls)
            {
                if (c is Panel && c.Visible && c != panel &&
                    (c.Name == "netPanel" || c.Name == "ecuPanel" || c.Name == "escTlmPanel"))
                {
                    x = Math.Max(0, c.Left - panel.Width - 10);
                    break;
                }
            }
            panel.Location = new Point(x, y);
            panel.Visible = true;
            panel.BringToFront();
            LoadParams();   // 打开即读取
        }

        // ───────── 拖动 ─────────
        bool dragging = false;
        Point dragOffset;

        void OnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            dragOffset = e.Location;
            if (sender != panel && sender is Control)
            {
                Control c = (Control)sender;
                dragOffset = new Point(e.X + c.Left, e.Y + c.Top);
            }
        }

        void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!dragging || panel == null || panel.IsDisposed) return;
            try
            {
                Point p = panel.PointToScreen(new Point(e.X, e.Y));
                Point np = panel.Parent.PointToClient(p);
                panel.Location = new Point(np.X - dragOffset.X, np.Y - dragOffset.Y);
            }
            catch { }
        }

        void OnMouseUp(object sender, MouseEventArgs e) { dragging = false; }

        // ───────── 主题 ─────────
        // MP 原生配色（取自 MP 深色主题「动作按钮区」截图，不是自造色）
        static readonly Color MP_BTN_TOP  = Color.FromArgb(201, 224, 142);  // 按钮渐变浅端
        static readonly Color MP_BTN_BOT  = Color.FromArgb(150, 194, 35);   // 按钮渐变深端
        static readonly Color MP_BTN_EDGE = Color.FromArgb(64, 87, 4);      // 按钮深绿边框
        static readonly Color MP_BTN_TEXT = Color.FromArgb(20, 24, 10);     // 按钮近黑字
        static readonly Color MP_FIELD    = Color.FromArgb(67, 68, 69);     // 输入框 / 未选中页签
        static readonly Color MP_BTN_OFF  = Color.FromArgb(88, 90, 86);     // 禁用按钮

        enum UiRole { Card, Primary, Default, Subtle, Danger, Input, Check }

        Color themeBg = Color.White, themeFore = Color.Black, themeSub = Color.FromArgb(90, 90, 90);
        Color uiAccent, uiDangerText;
        static readonly Font FONT_BTN = new Font("微软雅黑", 9f);
        static readonly Font FONT_BTN_PRIMARY = new Font("微软雅黑", 9f, FontStyle.Bold);
        static Bitmap mpBtnBg;      // 所有按钮共享一张 1×32 垂直渐变图，避免逐控件重建

        readonly Dictionary<Control, bool> foreMap = new Dictionary<Control, bool>();   // true=次要色
        readonly Dictionary<Control, Color> overrides = new Dictionary<Control, Color>();
        readonly Dictionary<Control, UiRole> roleMap = new Dictionary<Control, UiRole>();
        ToolTip tipStatus;

        // 1×32 垂直渐变图，Button.BackgroundImage 拉伸到按钮尺寸即 MP 风格
        static Bitmap MpBtnBg()
        {
            if (mpBtnBg != null) return mpBtnBg;
            Bitmap bmp = new Bitmap(1, 32);
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (LinearGradientBrush br = new LinearGradientBrush(
                    new Rectangle(0, 0, 1, 32), MP_BTN_TOP, MP_BTN_BOT, LinearGradientMode.Vertical))
                    g.FillRectangle(br, 0, 0, 1, 32);
            }
            catch { }
            mpBtnBg = bmp;
            return bmp;
        }

        void ComputeTheme()
        {
            Color b = Color.White;
            try
            {
                Form mf = Host.MainForm as Form;
                if (mf != null && !mf.IsDisposed) b = mf.BackColor;
            }
            catch { }
            int lum = (b.R * 299 + b.G * 587 + b.B * 114) / 1000;
            themeBg = b;                                  // 直接用 MP 主窗口底色，不自造灰阶
            if (lum < 110)
            {
                themeFore = Color.FromArgb(236, 236, 238);
                themeSub  = Color.FromArgb(186, 190, 198);
                uiAccent     = Color.FromArgb(60, 158, 222);
                uiDangerText = Color.FromArgb(255, 168, 174);
            }
            else
            {
                themeFore = Color.FromArgb(27, 27, 31);
                themeSub  = Color.FromArgb(92, 92, 102);
                uiAccent     = Color.FromArgb(15, 108, 189);
                uiDangerText = Color.FromArgb(168, 40, 48);
            }
        }

        void Reg(Control c, bool sub)
        {
            if (c == null) return;
            foreMap[c] = sub;
            ApplyColor(c);
        }

        void ApplyColor(Control c)
        {
            if (c == null || c.IsDisposed) return;
            try
            {
                c.BackColor = themeBg;      // MP 深色主题会把 Label / CheckBox 回刷成白，这里一并校正
                Color col;
                if (overrides.TryGetValue(c, out col)) { c.ForeColor = col; return; }
                bool sub;
                if (!foreMap.TryGetValue(c, out sub)) sub = false;
                c.ForeColor = sub ? themeSub : themeFore;
            }
            catch { }
        }

        void SetRole(Control c, UiRole role)
        {
            if (c == null) return;
            roleMap[c] = role;
            StyleControl(c, role);
        }

        // 按 MP 原生控件样式刷新：按钮 = 黄绿渐变实心块 + 深绿边 + 黑字；
        // 输入框 = 深灰块 + 白字；标签 / 卡片 / 曲线 = 主窗口底色。
        // MP 会周期性回刷子控件，由 200ms Timer 常驻校正。
        void StyleControl(Control c, UiRole role)
        {
            if (c == null || c.IsDisposed) return;
            try
            {
                Button b = c as Button;
                if (b != null)
                {
                    b.FlatStyle = FlatStyle.Flat;
                    b.FlatAppearance.BorderSize = 1;
                    b.FlatAppearance.BorderColor = MP_BTN_EDGE;
                    b.Font = (role == UiRole.Primary) ? FONT_BTN_PRIMARY : FONT_BTN;
                    b.ForeColor = MP_BTN_TEXT;
                    if (!b.Enabled)
                    {
                        b.BackgroundImage = null;
                        b.BackColor = MP_BTN_OFF;
                        b.ForeColor = themeSub;
                        return;
                    }
                    // 未选中页签：MP 深灰块 + 白字；其余所有按钮：黄绿渐变块
                    string tag = b.Tag as string;
                    if (tag == "tabidle")
                    {
                        b.BackgroundImage = null;
                        b.BackColor = MP_FIELD;
                        b.ForeColor = themeFore;
                        b.FlatAppearance.BorderColor = ControlPaint.Light(MP_FIELD);
                    }
                    else
                    {
                        Bitmap bg = MpBtnBg();
                        if (!object.ReferenceEquals(b.BackgroundImage, bg)) b.BackgroundImage = bg;
                        b.BackgroundImageLayout = ImageLayout.Stretch;
                        b.BackColor = MP_BTN_BOT;   // 渐变图未覆盖时的兜底
                    }
                    return;
                }

                ComboBox cb = c as ComboBox;
                if (cb != null)
                {
                    cb.FlatStyle = FlatStyle.Flat;
                    cb.BackColor = MP_FIELD;
                    cb.ForeColor = themeFore;
                    return;
                }

                NumericUpDown n = c as NumericUpDown;
                if (n != null)
                {
                    n.BorderStyle = BorderStyle.FixedSingle;
                    n.BackColor = MP_FIELD;
                    n.ForeColor = themeFore;
                    foreach (Control sub in n.Controls)        // 内部 TextBox 有时不跟随
                    {
                        sub.BackColor = MP_FIELD;
                        sub.ForeColor = themeFore;
                    }
                    return;
                }

                CheckBox ck = c as CheckBox;
                if (ck != null)
                {
                    ck.BackColor = themeBg;
                    ck.ForeColor = themeFore;
                    return;
                }

                Panel card = c as Panel;
                if (card != null) card.BackColor = themeBg;
            }
            catch { }
        }

        void ApplyTheme()
        {
            ComputeTheme();
            bool dk = themeBg.GetBrightness() < 0.5f;
            if (panel != null && !panel.IsDisposed)
            {
                panel.BackColor = themeBg;
                panel.ForeColor = themeFore;
            }
            if (chart != null && !chart.IsDisposed)
            {
                chart.SetSurface(themeBg);
                chart.SetDark(dk);
            }
            if (tabBar != null && !tabBar.IsDisposed) tabBar.BackColor = themeBg;
            if (pageHost != null && !pageHost.IsDisposed) pageHost.BackColor = themeBg;
            if (pages != null)
                foreach (Panel pg in pages)
                    if (pg != null && !pg.IsDisposed) { pg.BackColor = themeBg; pg.ForeColor = themeFore; }
            StyleTabButtons();
            if (grip != null && !grip.IsDisposed) grip.BackColor = ControlPaint.Light(themeBg);
            if (fftHost != null && !fftHost.IsDisposed) fftHost.BackColor = themeBg;

            // 先按角色刷背景 / 边框，再刷文字色（foreMap 只管 ForeColor）
            List<Control> deadRoles = null;
            foreach (KeyValuePair<Control, UiRole> kv in roleMap)
            {
                if (kv.Key.IsDisposed)
                {
                    if (deadRoles == null) deadRoles = new List<Control>();
                    deadRoles.Add(kv.Key);
                    continue;
                }
                StyleControl(kv.Key, kv.Value);
            }
            if (deadRoles != null) foreach (Control c in deadRoles) roleMap.Remove(c);

            List<Control> dead = null;
            foreach (KeyValuePair<Control, bool> kv in foreMap)
            {
                if (kv.Key.IsDisposed)
                {
                    if (dead == null) dead = new List<Control>();
                    dead.Add(kv.Key);
                    continue;
                }
                ApplyColor(kv.Key);
            }
            if (dead != null)
                foreach (Control c in dead)
                {
                    foreMap.Remove(c);
                    overrides.Remove(c);
                }
        }

        // ───────── 控件工厂 ─────────
        Label MakeLabel(Panel p, string text, int x, int y, bool sub)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = new Font("微软雅黑", 9f);
            l.Location = new Point(x, y);
            p.Controls.Add(l);
            Reg(l, sub);
            return l;
        }

        // 表单标签统一 8.5pt：9pt 下「频率比 FM_RAT」「谐波 HMNCS」「4.5+ 原始日志」
        // 会顶到后面的输入框/复选框上，缩小字号并留足间距
        Label MakeFieldLabel(Panel p, string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = new Font("微软雅黑", 8.5f);
            l.Location = new Point(x, y);
            p.Controls.Add(l);
            Reg(l, false);
            return l;
        }

        // 每页顶部的摘要区：同 MP 底色、无自定义边框，只靠文字与位置分组
        Label MakeSummaryCard(Panel pg, out Panel card)
        {
            card = new Panel();
            card.Location = new Point(6, 4);
            card.Size = new Size(PW - 44, 38);
            pg.Controls.Add(card);
            SetRole(card, UiRole.Card);

            Label l = new Label();
            l.AutoSize = false;
            l.Size = new Size(card.Width - 12, 34);
            l.Location = new Point(6, 2);
            l.Font = new Font("微软雅黑", 8f);
            card.Controls.Add(l);
            Reg(l, false);
            return l;
        }

        Label MakeSection(Panel p, string text, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("微软雅黑", 9f, FontStyle.Bold);
            l.AutoSize = true;
            l.Location = new Point(10, y);
            p.Controls.Add(l);
            Reg(l, false);
            return l;
        }

        NumericUpDown MakeNum(Panel p, int x, int y, int w, decimal min, decimal max, decimal val, int dec)
        {
            NumericUpDown n = new NumericUpDown();
            n.Minimum = min;
            n.Maximum = max;
            n.Value = Math.Min(max, Math.Max(min, val));
            n.DecimalPlaces = dec;
            n.Increment = dec > 0 ? 0.1m : 1m;
            n.Width = w;
            n.Location = new Point(x, y);
            p.Controls.Add(n);
            SetRole(n, UiRole.Input);
            return n;
        }

        ComboBox MakeCombo(Panel p, int x, int y, int w, string[] items, int sel)
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.Font = new Font("微软雅黑", 9f);
            c.Width = w;
            c.Location = new Point(x, y);
            for (int i = 0; i < items.Length; i++) c.Items.Add(items[i]);
            if (sel >= 0 && sel < c.Items.Count) c.SelectedIndex = sel;
            p.Controls.Add(c);
            SetRole(c, UiRole.Input);
            return c;
        }

        CheckBox MakeCheck(Panel p, string text, int x, int y, bool chk)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            c.Checked = chk;
            c.Font = new Font("微软雅黑", 9f);
            c.Location = new Point(x, y);
            p.Controls.Add(c);
            Reg(c, false);
            SetRole(c, UiRole.Check);
            return c;
        }

        Button MakeButton(Panel p, string text, int x, int y, int w, int h, EventHandler onClick)
        {
            return MakeButton(p, text, x, y, w, h, onClick, UiRole.Default);
        }

        Button MakeButton(Panel p, string text, int x, int y, int w, int h, EventHandler onClick, UiRole role)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.Font = FONT_BTN;
            b.Click += onClick;
            p.Controls.Add(b);
            SetRole(b, role);
            return b;
        }

        // ───────── 面板 ─────────
        VibeChart chart;
        Label lblState, lblVibe, lblRpm, lblHarm, lblStatus;
        ComboBox cmbEnable, cmbMode, cmbSrc;
        NumericUpDown numFreq, numBw, numAtt, numRef, numFmRat;
        NumericUpDown numGyro, numAccel;
        NumericUpDown numNotchFreq, numNotchBw, numNotchAtt;
        NumericUpDown numManualRpm;
        NumericUpDown numLogMask, numLogOpt, numRawOpt;
        Panel tabBar, pageHost;
        Panel pgHntch, pgFft, pgNotch, pgLog;
        Panel[] pages;
        Button[] tabBtns;
        int curPage = 0;
        const int TABBAR_H = 30;
        Label lblSumH, lblSumF, lblSumN, lblSumL;
        Panel sumCardH, sumCardF, sumCardN, sumCardL;
        Button btnClose;
        Panel grip;
        bool resizing;
        Point resizeStart;
        Size resizeStartSize;
        CheckBox chkH1, chkH2, chkH3, chkH4;
        CheckBox chkOptMulti, chkOptLoop, chkOptDouble;
        CheckBox chkFft, chkNotchEnable;
        Panel fftHost;
        Label lblFftHint;
        readonly Dictionary<string, NumericUpDown> fftNums = new Dictionary<string, NumericUpDown>();
        Button btnRead, btnWrite;
        System.Windows.Forms.Timer timer;

        bool hmncsTouched = false, optsTouched = false;

        // 转速来源：0 自动 / 1 ESC 遥测 / 2 RPM1 / 3 RPM2 / 4 EFI(串口ECU) / 5 ECU 桥接脚本
        static readonly string[] SRC_ITEMS = new string[] {
            "自动（ESC 优先）", "ESC 遥测", "RPM1 传感器", "RPM2 传感器", "EFI / 串口 ECU", "ECU 桥接脚本" };

        // FFT_* 参数（ArduPilot AP_GyroFFT）。取值区间取自官方参数定义。
        // 名字 - 最小 - 最大 - 小数位 - 说明
        static readonly string[][] FFT_SPEC = new string[][] {
            new string[] { "FFT_MINHZ",         "20", "400", "0", "检测下限 Hz" },
            new string[] { "FFT_MAXHZ",         "20", "495", "0", "检测上限 Hz（Nyquist 内）" },
            new string[] { "FFT_SAMPLE_MODE",   "0",  "4",   "0", "0陀螺率/1快循环/2半/3三分" },
            new string[] { "FFT_WINDOW_SIZE",   "32", "1024","0", "窗口点数（2 的幂）" },
            new string[] { "FFT_WINDOW_OLAP",   "0",  "0.9", "2", "相邻帧重叠比例" },
            new string[] { "FFT_HMNC_FIT",      "0",  "100", "0", "谐波匹配容差 %（0=不匹配）" },
            new string[] { "FFT_HMNC_PEAK",     "0",  "5",   "0", "0自动/1中心/2下肩/3上肩/4滚/5俯仰" },
            new string[] { "FFT_NUM_FRAMES",    "0",  "8",   "0", "保留并平均的帧数" },
            new string[] { "FFT_SNR_REF",       "0",  "100", "1", "判定有信号的 SNR 门限 dB" },
            new string[] { "FFT_ATT_REF",       "0",  "100", "0", "算带宽用的衰减电平 dB" },
            new string[] { "FFT_OPTIONS",       "0",  "3",   "0", "1滤波后FFT / 2核对电机噪声" },
        };

        const string HINT_TEXT =
            "多旋翼/复合翼：源用 ESC 遥测（MODE=3）最省事，8 电机时每电机一套陷波，"
            + "阶数别超过 3；油动/涡喷：点火器接中断口用 RPM1_TYPE=2，或 ECU 串口用 RPM1_TYPE=3(EFI)，"
            + "跟踪模式选 2 或 5。频谱分析仍要走日志：INS_LOG_BAT_MASK=1 + INS_LOG_BAT_OPT=4"
            + "（4.5+ 用 INS_RAW_LOG_OPT=10），落地用 FilterReview 看 IMU 频谱，本页不能替代日志分析。";

        Panel BuildPanel()
        {
            ComputeTheme();
            Panel p = new Panel();
            p.Name = "notchPanel";
            p.BorderStyle = BorderStyle.FixedSingle;
            p.BackColor = themeBg;
            p.ForeColor = themeFore;
            p.MouseDown += OnMouseDown;
            p.MouseMove += OnMouseMove;
            p.MouseUp += OnMouseUp;

            int y = 8;
            Label title = new Label();
            title.Text = "谐波滤波调试 v1.8";
            title.Font = new Font("微软雅黑", 10f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(10, y);
            p.Controls.Add(title);
            Reg(title, false);

            lblState = new Label();
            lblState.Text = "● 未连接";
            lblState.AutoSize = true;
            lblState.Location = new Point(PW - 165, y + 2);
            p.Controls.Add(lblState);
            Reg(lblState, true);

            btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.Name = "btnCloseNotch";
            btnClose.Location = new Point(PW - 62, 6);
            btnClose.Size = new Size(52, 22);
            btnClose.Font = FONT_BTN;
            btnClose.Click += delegate { ClosePanel(); };
            p.Controls.Add(btnClose);
            SetRole(btnClose, UiRole.Danger);
            y += 26;

            // 振动实时值 + 曲线：四页共用，切页时也能一直看。分页后曲线压缩到 72px 省高度
            lblVibe = MakeLabel(p, "振动 X —  Y —  Z —   削波 0/0/0", 10, y, false);
            y += 22;

            chart = new VibeChart();
            chart.Location = new Point(10, y);
            chart.Size = new Size(PW - 44, 72);
            chart.BackColor = themeBg;
            p.Controls.Add(chart);
            y += 78;

            // ---- 页签栏：MP 按钮风格。系统 TabControl 页签条在深色主题下固定白底黑字，弃用 ----
            tabBar = new Panel();
            tabBar.Location = new Point(6, y);
            tabBar.Size = new Size(PW - 12, TABBAR_H);
            tabBar.BackColor = themeBg;
            p.Controls.Add(tabBar);
            SetRole(tabBar, UiRole.Card);

            string[] tabNames = new string[] { "谐波滤波设置", "FFT 设置", "静态滤波设置", "日志分析参数" };
            tabBtns = new Button[tabNames.Length];
            int bw = (PW - 12) / tabNames.Length;
            for (int i = 0; i < tabNames.Length; i++)
            {
                int idx = i;
                tabBtns[i] = MakeButton(tabBar, tabNames[i], i * bw, 1, bw - 2, TABBAR_H - 3,
                    delegate { SelectPage(idx); }, UiRole.Default);
            }

            pageHost = new Panel();
            pageHost.Location = new Point(6, y + TABBAR_H);
            pageHost.BackColor = themeBg;
            p.Controls.Add(pageHost);
            SetRole(pageHost, UiRole.Card);

            pgHntch = MakePage("谐波滤波设置");
            pgFft = MakePage("FFT 设置");
            pgNotch = MakePage("静态滤波设置");
            pgLog = MakePage("日志分析参数");
            pages = new Panel[] { pgHntch, pgFft, pgNotch, pgLog };

            BuildHntchPage(pgHntch);
            BuildFftPage(pgFft);
            BuildNotchPage(pgNotch);
            BuildLogPage(pgLog);
            BuildFftRows();
            SelectPage(0);

            // ---- 底部：四页共用的读取/写入、状态行、右下角缩放把手 ----
            int availH = 760;
            try
            {
                Form mf = Host.MainForm as Form;
                if (mf != null && !mf.IsDisposed) availH = Math.Max(420, mf.ClientSize.Height - 40);
            }
            catch { }
            int tabsH = Math.Min(300, availH - y - 76);   // 默认紧凑：高 300，不再占满主窗口
            if (tabsH < 220) tabsH = 220;
            pageHost.Size = new Size(PW - 12, tabsH - TABBAR_H);

            int fy = y + tabsH + 4;
            btnRead = MakeButton(p, "读取参数", 10, fy, 100, 28, delegate { LoadParams(); }, UiRole.Default);
            btnWrite = MakeButton(p, "写入修改", 118, fy, 100, 28, delegate { WriteParams(); }, UiRole.Primary);
            btnWrite.Enabled = false;
            StyleControl(btnWrite, UiRole.Primary);   // 禁用态立刻落成灰字，不等 Timer

            // 状态行固定单行：长文本（缺失参数清单）不再换行撑破面板底部，全文放悬停提示
            lblStatus = MakeLabel(p, "连接飞控后点「读取参数」。", 10, fy + 32, true);
            lblStatus.AutoSize = false;
            lblStatus.Size = new Size(PW - 24, 20);
            lblStatus.AutoEllipsis = true;
            tipStatus = new ToolTip();
            tipStatus.SetToolTip(lblStatus, lblStatus.Text);

            grip = new Panel();
            grip.Size = new Size(12, 12);
            grip.BackColor = ControlPaint.Light(themeBg);
            grip.Cursor = Cursors.SizeNWSE;
            grip.Location = new Point(PW - 18, fy + 58);
            grip.MouseDown += OnGripDown;
            grip.MouseMove += OnGripMove;
            grip.MouseUp += OnGripUp;
            p.Controls.Add(grip);

            // 拖动把手
            title.MouseDown += OnMouseDown;
            title.MouseMove += OnMouseMove;
            title.MouseUp += OnMouseUp;
            lblVibe.MouseDown += OnMouseDown;
            lblVibe.MouseMove += OnMouseMove;
            lblVibe.MouseUp += OnMouseUp;

            p.Size = new Size(PW, fy + 72);
            p.SizeChanged += delegate { RelayoutPanel(); };

            EnsureTimer();
            return p;
        }

        // 右下角拖动改大小：外框变小后，分页/按钮/状态行/曲线跟着重排
        const int HEAD_H = 134;
        const int FOOT_H = 76;

        void RelayoutPanel()
        {
            if (panel == null || panel.IsDisposed || pageHost == null || pageHost.IsDisposed) return;
            int w = panel.ClientSize.Width;
            int h = panel.ClientSize.Height;
            int th = h - HEAD_H - FOOT_H;
            if (th < 120) th = 120;
            if (tabBar != null && !tabBar.IsDisposed)
            {
                tabBar.Location = new Point(6, HEAD_H);
                tabBar.Size = new Size(w - 12, TABBAR_H);
                if (tabBtns != null)
                {
                    int bw = (w - 12) / tabBtns.Length;
                    for (int k = 0; k < tabBtns.Length; k++)
                        if (tabBtns[k] != null && !tabBtns[k].IsDisposed)
                        {
                            tabBtns[k].Location = new Point(k * bw, 1);
                            tabBtns[k].Size = new Size(bw - 2, TABBAR_H - 3);
                        }
                }
            }
            pageHost.Location = new Point(6, HEAD_H + TABBAR_H);
            pageHost.Size = new Size(w - 12, Math.Max(60, th - TABBAR_H));
            int fy = HEAD_H + th + 4;
            if (btnRead != null && !btnRead.IsDisposed) btnRead.Location = new Point(10, fy);
            if (btnWrite != null && !btnWrite.IsDisposed) btnWrite.Location = new Point(118, fy);
            if (lblStatus != null && !lblStatus.IsDisposed)
            {
                lblStatus.Location = new Point(10, fy + 32);
                lblStatus.Size = new Size(w - 24, 20);
            }
            if (grip != null && !grip.IsDisposed) grip.Location = new Point(w - 18, h - 14);
            if (lblState != null && !lblState.IsDisposed) lblState.Location = new Point(w - 165, 10);
            if (btnClose != null && !btnClose.IsDisposed) btnClose.Location = new Point(w - 62, 6);
            if (chart != null && !chart.IsDisposed) chart.Size = new Size(w - 44, 72);
        }

        void OnGripDown(object sender, MouseEventArgs e)
        {
            resizing = true;
            resizeStart = Control.MousePosition;
            if (panel != null && !panel.IsDisposed) resizeStartSize = panel.Size;
        }

        void OnGripMove(object sender, MouseEventArgs e)
        {
            if (!resizing || panel == null || panel.IsDisposed) return;
            Point cur = Control.MousePosition;
            int w = resizeStartSize.Width + cur.X - resizeStart.X;
            int h = resizeStartSize.Height + cur.Y - resizeStart.Y;
            if (w < 400) w = 400;
            if (h < 380) h = 380;
            try
            {
                Control host = panel.Parent;
                if (host != null)
                {
                    int maxW = Math.Max(400, host.ClientSize.Width - 16);
                    int maxH = Math.Max(380, host.ClientSize.Height - 24);
                    if (w > maxW) w = maxW;
                    if (h > maxH) h = maxH;   // 不许拖出主窗口，否则底部会被窗口裁掉
                }
            }
            catch { }
            panel.Size = new Size(w, h);
        }

        void OnGripUp(object sender, MouseEventArgs e) { resizing = false; }


        Panel MakePage(string text)
        {
            Panel tp = new Panel();
            tp.Name = text;
            tp.BackColor = themeBg;
            tp.ForeColor = themeFore;
            tp.AutoScroll = true;
            tp.Padding = new Padding(2);
            tp.Dock = DockStyle.Fill;
            pageHost.Controls.Add(tp);
            return tp;
        }

        void SelectPage(int i)
        {
            if (pages == null || i < 0 || i >= pages.Length) return;
            curPage = i;
            for (int k = 0; k < pages.Length; k++)
                if (pages[k] != null && !pages[k].IsDisposed) pages[k].Visible = (k == i);
            StyleTabButtons();
        }

        void StyleTabButtons()
        {
            if (tabBtns == null) return;
            for (int k = 0; k < tabBtns.Length; k++)
            {
                Button b = tabBtns[k];
                if (b == null || b.IsDisposed) continue;
                b.Tag = (k == curPage) ? "tabsel" : "tabidle";
                StyleControl(b, UiRole.Default);
            }
        }

        // 说明文字（小字灰），用于每页底部的提示
        Label MakeNote(Panel pg, string text, int y, int w)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.MaximumSize = new Size(w, 0);
            l.Font = new Font("微软雅黑", 8.5f);
            l.Location = new Point(10, y);
            pg.Controls.Add(l);
            Reg(l, true);
            return l;
        }

        // ───── 第 1 页：谐波滤波设置 ─────
        void BuildHntchPage(Panel pg)
        {
            lblSumH = MakeSummaryCard(pg, out sumCardH);
            int y = 48;
            MakeSection(pg, "基频助手（f = 转速 ÷ 60）", y);
            y += 24;

            MakeFieldLabel(pg, "来源", 10, y + 4);
            cmbSrc = MakeCombo(pg, 46, y, 150, SRC_ITEMS, 0);
            cmbSrc.Name = "cmbSrc";
            Button btnUseRpm = MakeButton(pg, "取当前转速", 204, y - 1, 104, 24, delegate { UseRpm(cmbSrc.SelectedIndex); }, UiRole.Subtle);
            btnUseRpm.Name = "btnUseRpm";
            y += 28;

            MakeFieldLabel(pg, "手动转速", 10, y + 4);
            numManualRpm = MakeNum(pg, 74, y, 90, 0, 200000, 0, 0);
            MakeButton(pg, "算基频", 170, y - 1, 66, 24, delegate { CalcFromManual(); }, UiRole.Subtle);
            y += 28;

            lblRpm = MakeLabel(pg, "转速 —", 10, y, false);
            lblRpm.MaximumSize = new Size(PW - 60, 0);
            y += 54;   // 摘要 + 诊断行，最多折三行

            lblHarm = MakeLabel(pg, "1阶 —  2阶 —  3阶 —  4阶 —", 10, y, false);
            y += 26;

            // ---- 谐波陷波 ----
            MakeSection(pg, "谐波陷波 INS_HNTCH_*", y);
            y += 24;

            MakeFieldLabel(pg, "启用", 10, y + 4);
            cmbEnable = MakeCombo(pg, 46, y, 90, new string[] { "0 关闭", "1 启用" }, 0);
            MakeFieldLabel(pg, "跟踪模式", 150, y + 4);
            cmbMode = MakeCombo(pg, 216, y, 176, new string[] {
                "0 固定频率", "1 油门", "2 转速传感器1", "3 ESC 遥测（推荐）",
                "4 飞行中 FFT", "5 转速传感器2" }, 0);
            y += 28;

            MakeFieldLabel(pg, "基频 FREQ", 10, y + 4);
            numFreq = MakeNum(pg, 78, y, 70, 10, 2000, 80, 0);
            MakeFieldLabel(pg, "Hz", 152, y + 4);
            MakeFieldLabel(pg, "带宽 BW", 200, y + 4);
            numBw = MakeNum(pg, 262, y, 70, 1, 500, 20, 0);
            MakeFieldLabel(pg, "Hz", 336, y + 4);
            y += 28;

            MakeFieldLabel(pg, "衰减 ATT", 10, y + 4);
            numAtt = MakeNum(pg, 78, y, 70, 5, 80, 40, 0);
            MakeFieldLabel(pg, "dB", 152, y + 4);
            MakeFieldLabel(pg, "参考 REF", 200, y + 4);
            numRef = MakeNum(pg, 262, y, 70, 0, 1, 1, 2);
            y += 28;

            MakeFieldLabel(pg, "频率比 FM_RAT", 10, y + 4);
            numFmRat = MakeNum(pg, 108, y, 60, 0.1m, 2, 1, 2);
            MakeFieldLabel(pg, "谐波 HMNCS", 180, y + 4);
            chkH1 = MakeCheck(pg, "1阶", 258, y, true);
            chkH2 = MakeCheck(pg, "2阶", 300, y, false);
            chkH3 = MakeCheck(pg, "3阶", 342, y, false);
            chkH4 = MakeCheck(pg, "4阶", 386, y, false);
            chkH1.CheckedChanged += delegate { hmncsTouched = true; };
            chkH2.CheckedChanged += delegate { hmncsTouched = true; };
            chkH3.CheckedChanged += delegate { hmncsTouched = true; };
            chkH4.CheckedChanged += delegate { hmncsTouched = true; };
            y += 28;

            MakeFieldLabel(pg, "选项 OPTS", 10, y + 4);
            chkOptMulti = MakeCheck(pg, "多源", 78, y, false);
            chkOptLoop = MakeCheck(pg, "循环率", 134, y, false);
            chkOptDouble = MakeCheck(pg, "双陷波", 196, y, false);
            chkOptMulti.CheckedChanged += delegate { optsTouched = true; };
            chkOptLoop.CheckedChanged += delegate { optsTouched = true; };
            chkOptDouble.CheckedChanged += delegate { optsTouched = true; };
            y += 30;

            // ---- 低通（和陷波配合，放同一页）----
            MakeSection(pg, "低通 INS_GYRO_FILTER / INS_ACCEL_FILTER", y);
            y += 24;

            MakeFieldLabel(pg, "陀螺低通", 10, y + 4);
            numGyro = MakeNum(pg, 74, y, 60, 5, 200, 20, 0);
            MakeFieldLabel(pg, "Hz", 138, y + 4);
            MakeFieldLabel(pg, "加速度低通", 176, y + 4);
            numAccel = MakeNum(pg, 250, y, 60, 5, 200, 20, 0);
            MakeFieldLabel(pg, "Hz", 314, y + 4);
            y += 30;

            Label note = MakeNote(pg,
                "陷波只压窄带峰值，宽带噪声靠低通。基频高于低通截止频率时，先把低通提上来再设陷波。",
                y, PW - 48);
            y += Math.Max(34, note.Height) + 8;
        }

        // ───── 第 2 页：FFT 设置 ─────
        void BuildFftPage(Panel pg)
        {
            lblSumF = MakeSummaryCard(pg, out sumCardF);
            int y = 48;
            MakeSection(pg, "飞行中 FFT（FFT_*）", y);
            y += 24;

            chkFft = MakeCheck(pg, "FFT 使能（FFT_ENABLE）", 10, y, false);
            chkFft.CheckedChanged += delegate
            {
                Status("FFT 使能改完要重启飞控；重启后 FFT_* 参数才会出现在参数表，再点「重扫 FFT 参数」。");
            };
            Button btnFftScan = MakeButton(pg, "重扫 FFT 参数", 190, y - 2, 108, 22, delegate { BuildFftRows(); LoadFftValues(); }, UiRole.Subtle);
            btnFftScan.Name = "btnFftScan";
            y += 24;

            lblFftHint = MakeLabel(pg, "FFT_* 是「启用后才存在」的参数：FFT_ENABLE=1 并重启飞控，才会被下载到。", 10, y, false);
            lblFftHint.MaximumSize = new Size(PW - 32, 0);
            y += 36;

            // 参数行按飞控实际下载到的 FFT_* 动态生成，容器高度跟着内容走（本页可滚动）
            fftHost = new Panel();
            fftHost.Location = new Point(10, y);
            fftHost.Size = new Size(PW - 50, 96);
            fftHost.BorderStyle = BorderStyle.FixedSingle;
            fftHost.BackColor = themeBg;   // 跟 MP 底色，不再固定白底
            pg.Controls.Add(fftHost);
            SetRole(fftHost, UiRole.Card);
            y += 102;

            MakeNote(pg,
                "用法一：INS_HNTCH_MODE=4 直接用 FFT 峰值驱动陷波（F7/H7 才算得动）。\n"
                + "用法二：用 FFT 在飞行中核对 ESC/转速传感器给的基频对不对上电机噪声（FFT_OPTIONS 位 1=滤波后 FFT，2=核对电机噪声）。",
                y, PW - 48);
        }

        // ───── 第 3 页：静态滤波设置 ─────
        void BuildNotchPage(Panel pg)
        {
            lblSumN = MakeSummaryCard(pg, out sumCardN);
            int y = 48;
            MakeSection(pg, "静态陷波 INS_NOTCH_*", y);
            y += 24;

            chkNotchEnable = MakeCheck(pg, "启用", 10, y, false);
            MakeFieldLabel(pg, "频率", 76, y + 4);
            numNotchFreq = MakeNum(pg, 108, y, 64, 10, 2000, 80, 0);
            MakeFieldLabel(pg, "带宽", 182, y + 4);
            numNotchBw = MakeNum(pg, 214, y, 60, 1, 500, 20, 0);
            MakeFieldLabel(pg, "衰减", 282, y + 4);
            numNotchAtt = MakeNum(pg, 314, y, 60, 5, 80, 40, 0);
            y += 32;

            MakeNote(pg,
                "静态陷波频率固定，不跟转速走 —— 只用来压「结构共振」（机架、起落架、负载的固定频率），"
                + "不解决电机基频。电机噪声请用第 1 页的谐波陷波。\n\n"
                + "频率从日志频谱（FilterReview）里读：找一条不随油门移动的尖峰。带宽取 ±5~10 Hz，"
                + "衰减 20~40 dB 足够，别和动态陷波叠在同一频率上。", y, PW - 48);
        }

        // ───── 第 4 页：日志分析参数 ─────
        void BuildLogPage(Panel pg)
        {
            lblSumL = MakeSummaryCard(pg, out sumCardL);
            int y = 48;
            MakeSection(pg, "IMU 频谱日志采样", y);
            y += 24;

            MakeFieldLabel(pg, "采样 IMU", 10, y + 4);
            numLogMask = MakeNum(pg, 96, y, 44, 0, 7, 1, 0);
            MakeFieldLabel(pg, "INS_LOG_BAT_MASK", 148, y + 4);
            y += 24;
            Label h1 = MakeNote(pg, "位 0=IMU1 / 1=IMU2 / 2=IMU3，一般填 1；改完需重启。", y, PW - 48);
            y += Math.Max(20, h1.Height) + 6;

            MakeFieldLabel(pg, "采样选项", 10, y + 4);
            numLogOpt = MakeNum(pg, 96, y, 44, 0, 7, 4, 0);
            MakeFieldLabel(pg, "INS_LOG_BAT_OPT", 148, y + 4);
            y += 24;
            Label h2 = MakeNote(pg, "位 1=传感器全速采样 / 2=滤波后 / 4=滤波前后都采。看频谱一般填 4。", y, PW - 48);
            y += Math.Max(20, h2.Height) + 6;

            MakeFieldLabel(pg, "4.5+ 原始日志", 10, y + 4);
            numRawOpt = MakeNum(pg, 96, y, 44, 0, 15, 0, 0);
            MakeFieldLabel(pg, "INS_RAW_LOG_OPT", 148, y + 4);
            y += 24;
            Label h3 = MakeNote(pg, "位 1=仅主陀螺 / 2=全部陀螺 / 4=滤波后 / 8=滤波前后。4.5+ 推荐 10（全部陀螺 + 前后都采）。",
                y, PW - 48);
            y += Math.Max(20, h3.Height) + 10;

            MakeSection(pg, "取数流程", y);
            y += 24;

            Label steps = MakeNote(pg,
                "1. 先完成 PID 调参，飞机能平稳悬停/平飞\n"
                + "2. 本页设好采样参数（旧固件用 BAT_*，4.5+ 用 RAW_LOG_OPT）\n"
                + "3. 飞一段有代表性的动作，落地 disarm 后取日志\n"
                + "4. 用 ArduPilot FilterReview（或 MP 的「日志分析」页）看 IMU 频谱\n"
                + "5. 把基频/带宽/衰减填回第 1 页，再飞一段复测，-40dB 以下就够",
                y, PW - 48);
            y += Math.Max(96, steps.Height) + 8;

            Label hint = MakeNote(pg, HINT_TEXT, y, PW - 48);
            y += Math.Max(34, hint.Height) + 8;
        }

        void EnsureTimer()
        {
            if (timer != null) return;
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 200;
            timer.Tick += delegate
            {
                try
                {
                    ApplyTheme();
                    FlushUI();
                }
                catch { }
            };
            timer.Start();
        }

        // ───────── 刷新显示 ─────────
        void FlushUI()
        {
            if (panel == null || panel.IsDisposed || !panel.Visible) return;

            bool conn = Connected();
            DateTime now = DateTime.Now;
            bool vibeAlive = (now - lastVibe).TotalSeconds < 2.0;

            if (lblState != null && !lblState.IsDisposed)
            {
                lblState.Text = conn ? (vibeAlive ? "● 振动数据正常" : "● 无振动数据") : "● 未连接";
                overrides[lblState] = conn ? (vibeAlive ? Color.FromArgb(0, 150, 60) : Color.FromArgb(185, 110, 0))
                                           : themeSub;
                ApplyColor(lblState);
            }

            if (lblVibe != null && !lblVibe.IsDisposed)
            {
                lblVibe.Text = vibeAlive
                    ? string.Format("振动 X {0:0.0}  Y {1:0.0}  Z {2:0.0}   削波 {3}/{4}/{5}",
                        vX, vY, vZ, clip0, clip1, clip2)
                    : "振动 X —  Y —  Z —   削波 —";
                // 削波 > 0 说明加速度计已打满，是机械安装问题，滤波器救不了 → 直接标红
                if (vibeAlive && clip0 + clip1 + clip2 > 0)
                    overrides[lblVibe] = Color.FromArgb(235, 105, 60);
                else
                    overrides.Remove(lblVibe);
                ApplyColor(lblVibe);
            }

            if (lblRpm != null && !lblRpm.IsDisposed)
            {
                DateTime t = now;
                bool escOk = (t - lastEsc).TotalSeconds < ALIVE_SEC && escRpmN > 0;
                bool rpOk = (t - lastRpmMsg).TotalSeconds < ALIVE_SEC;
                bool efiOk = (t - lastEfi).TotalSeconds < ALIVE_SEC;
                bool ecuOk = (t - lastRpm).TotalSeconds < ALIVE_SEC;

                double sel; string how;
                bool ok = PickRpm(cmbSrc == null ? 0 : cmbSrc.SelectedIndex, out sel, out how);

                // 第二行是诊断：四个源都列出来，掉线的显示「—」，一眼看出该去查哪一段
                string diag = string.Format("ESC {0} · R1 {1} · R2 {2} · EFI {3} · ECU {4}",
                    escOk ? string.Format("{0}路 {1:0}/{2:0}", escRpmN, escRpmAvg, escRpmMax) : "—",
                    rpOk ? string.Format("{0:0}", rpm1) : "—",
                    rpOk ? string.Format("{0:0}", rpm2) : "—",
                    efiOk ? string.Format("{0:0}", efiRpm) : "—",
                    ecuOk ? string.Format("{0:0}", ecuRpm) : "—");

                lblRpm.Text = (ok
                        ? string.Format("{0} {1:0} rpm → 基频 {2:0.0} Hz", how, sel, sel / 60.0)
                        : "转速 —（当前来源没有数据，看下行哪一项是「—」）")
                    + "\r\n" + diag;
            }

            // ───── 每页顶部一行摘要：外框缩小后，靠这行把本页关键值一眼看全 ─────
            int nMotor = 4;
            if ((now - lastEsc).TotalSeconds < ALIVE_SEC && escRpmN > 0) nMotor = escRpmN;
            int harmCnt = (chkH1 != null && chkH1.Checked ? 1 : 0) + (chkH2 != null && chkH2.Checked ? 1 : 0)
                        + (chkH3 != null && chkH3.Checked ? 1 : 0) + (chkH4 != null && chkH4.Checked ? 1 : 0);
            if (harmCnt == 0) harmCnt = 1;
            int optsVal = (chkOptDouble != null && chkOptDouble.Checked ? 1 : 0)
                        | (chkOptMulti != null && chkOptMulti.Checked ? 2 : 0)
                        | (chkOptLoop != null && chkOptLoop.Checked ? 4 : 0);
            int perSet = ((optsVal & 2) != 0 && cmbMode != null && cmbMode.SelectedIndex == 3) ? nMotor : 1;
            int missCnt = 0;
            if (conn) foreach (string nm in PARAM_NAMES) if (!HasParam(nm)) missCnt++;

            string paramInfo = conn
                ? string.Format("参数 {0}/{1} 项（缺 {2}）", snap.Count, PARAM_NAMES.Length, missCnt)
                : "未连接 · 参数表未下载";
            if (lblSumH != null && !lblSumH.IsDisposed)
                lblSumH.Text = string.Format(
                    "MODE {0} · {1:0}/{2:0}Hz · {3:0}dB · {4}阶 · OPTS {5} · ≈{6} 个滤波器\n{7}",
                    cmbMode == null ? 0 : cmbMode.SelectedIndex,
                    numFreq == null ? 0 : (double)numFreq.Value,
                    numBw == null ? 0 : (double)numBw.Value,
                    numAtt == null ? 0 : (double)numAtt.Value,
                    harmCnt, optsVal, perSet * harmCnt, paramInfo);

            int fftNeedReboot = 0;
            foreach (string[] sp in FFT_SPEC) if (HasParam(sp[0])) fftNeedReboot++;
            if (lblSumF != null && !lblSumF.IsDisposed)
                lblSumF.Text = string.Format(
                    "FFT_ENABLE {0} · FFT_* {1} 项 · 7 项需重启\n{2}",
                    chkFft != null && chkFft.Checked ? 1 : 0, fftNeedReboot,
                    fftNeedReboot == 0 ? "参数未出现：先写 ENABLE=1 并重启飞控，再点「重扫 FFT 参数」。" : "改完 ENABLE 后必须重启才会出现这些参数。");

            if (lblSumN != null && !lblSumN.IsDisposed)
                lblSumN.Text = string.Format(
                    "INS_NOTCH_ENABLE {0} · {1:0}Hz / {2:0}Hz / {3:0}dB\n固定频率，只压结构共振，不跟转速走",
                    chkNotchEnable != null && chkNotchEnable.Checked ? 1 : 0,
                    numNotchFreq == null ? 0 : (double)numNotchFreq.Value,
                    numNotchBw == null ? 0 : (double)numNotchBw.Value,
                    numNotchAtt == null ? 0 : (double)numNotchAtt.Value);

            bool logReady = numLogMask != null && (double)numLogMask.Value > 0 &&
                (numLogOpt != null && ((int)numLogOpt.Value & 4) != 0 ||
                 numRawOpt != null && ((int)numRawOpt.Value & 8) != 0);
            if (lblSumL != null && !lblSumL.IsDisposed)
                lblSumL.Text = string.Format(
                    "BAT_MASK {0:0} · BAT_OPT {1:0} · RAW_OPT {2:0}  →  {3}\n旧固件用 BAT_*，4.5+ 用 RAW_LOG_OPT；落地日志用 FilterReview 看频谱",
                    numLogMask == null ? 0 : (double)numLogMask.Value,
                    numLogOpt == null ? 0 : (double)numLogOpt.Value,
                    numRawOpt == null ? 0 : (double)numRawOpt.Value,
                    logReady ? "采样已配置" : "尚未配置");

            // 连上飞控后自动读一次（参数表下载需要时间，最多重试 10 次 × 2 秒）
            if (!loadedOnce && conn && autoTries < 10 &&
                (now - lastAutoLoad).TotalSeconds >= 2.0)
            {
                lastAutoLoad = now;
                autoTries++;
                LoadParams();
            }

            // 曲线：有数据才采样，避免长时间重复同一个点
            if (chart != null && !chart.IsDisposed && vibeAlive)
                chart.Add(vX, vY, vZ);
        }

        // ───────── 基频助手 ─────────
        // 按选中的来源取转速；0=自动，其余对应 SRC_ITEMS。取不到返回 false。
        bool PickRpm(int srcIdx, out double rpm, out string how)
        {
            rpm = 0; how = "";
            DateTime now = DateTime.Now;
            bool escOk = (now - lastEsc).TotalSeconds < ALIVE_SEC && escRpmN > 0;
            bool rpOk = (now - lastRpmMsg).TotalSeconds < ALIVE_SEC;
            bool efiOk = (now - lastEfi).TotalSeconds < ALIVE_SEC;
            bool ecuOk = (now - lastRpm).TotalSeconds < ALIVE_SEC;

            switch (srcIdx)
            {
                case 1:
                    if (escOk) { rpm = escRpmAvg; how = "ESC 平均"; return true; }
                    return false;
                case 2:
                    if (rpOk && rpm1 > 1) { rpm = rpm1; how = "RPM1 传感器"; return true; }
                    return false;
                case 3:
                    if (rpOk && rpm2 > 1) { rpm = rpm2; how = "RPM2 传感器"; return true; }
                    return false;
                case 4:
                    if (efiOk && efiRpm > 1) { rpm = efiRpm; how = "EFI 发动机"; return true; }
                    return false;
                case 5:
                    if (ecuOk && ecuRpm > 1) { rpm = ecuRpm; how = "ECU 脚本"; return true; }
                    return false;
            }
            // 自动：ESC 优先（多旋翼主用），再 RPM1、RPM2、EFI、桥接脚本
            if (escOk) { rpm = escRpmAvg; how = "ESC 平均"; return true; }
            if (rpOk && rpm1 > 1) { rpm = rpm1; how = "RPM1 传感器"; return true; }
            if (rpOk && rpm2 > 1) { rpm = rpm2; how = "RPM2 传感器"; return true; }
            if (efiOk && efiRpm > 1) { rpm = efiRpm; how = "EFI 发动机"; return true; }
            if (ecuOk && ecuRpm > 1) { rpm = ecuRpm; how = "ECU 脚本（" + rpmSrcName + "）"; return true; }
            return false;
        }

        void UseRpm(int srcIdx)
        {
            double rpm; string how;
            if (!PickRpm(srcIdx, out rpm, out how) || rpm <= 1)
            {
                Status("当前来源没有转速数据：检查 ESC 遥测 / RPM1_TYPE / EFI_TYPE 是否已配好。");
                return;
            }
            double f = rpm / 60.0;
            SetFreq(f);
            Status(string.Format("已按 {0} {1:0} rpm 填入基频 {2:0.0} Hz。", how, rpm, f));
            WarnModeMismatch(srcIdx);
        }

        // 来源和 INS_HNTCH_MODE 不匹配时提醒一句（不阻止操作，只提示）
        void WarnModeMismatch(int srcIdx)
        {
            if (cmbMode == null || cmbMode.IsDisposed) return;
            int mode = cmbMode.SelectedIndex;
            string want = null;
            if ((srcIdx == 0 || srcIdx == 1) && mode != 3) want = "3 ESC 遥测";
            else if (srcIdx == 2 && mode != 2) want = "2 转速传感器1";
            else if (srcIdx == 3 && mode != 5) want = "5 转速传感器2";
            else if (srcIdx == 4 && mode != 2) want = "2 转速传感器1（RPM1_TYPE=3 EFI）";
            else if (srcIdx == 5 && mode != 2) want = "2 转速传感器1（RPM1_TYPE=3 EFI）";
            if (want != null)
                Status(string.Format("基频已按 {0:0.0} Hz 填入；但跟踪模式现在是「{1}」，用这个源应在模式 {2}。",
                    (double)numFreq.Value, cmbMode.Text, want));
        }

        void CalcFromManual()
        {
            double rpm = (double)numManualRpm.Value;
            if (rpm <= 0) { Status("请先填手动转速（rpm）。"); return; }
            double f = rpm / 60.0;
            SetFreq(f);
            Status(string.Format("手动转速 {0:0} rpm → 基频 {1:0.0} Hz。", rpm, f));
        }

        void SetFreq(double f)
        {
            double v = Math.Min((double)numFreq.Maximum, Math.Max((double)numFreq.Minimum, Math.Round(f)));
            numFreq.Value = (decimal)v;
            UpdateHarm(v);
        }

        void UpdateHarm(double f)
        {
            if (lblHarm == null || lblHarm.IsDisposed) return;
            lblHarm.Text = string.Format("各阶 {0:0}/{1:0}/{2:0}/{3:0} Hz",
                f, f * 2, f * 3, f * 4);
        }

        // ───────── 参数读写 ─────────
        readonly Dictionary<string, double> snap = new Dictionary<string, double>();
        bool hasHntch = false;
        bool loadedOnce = false;
        int autoTries = 0;
        DateTime lastAutoLoad = DateTime.MinValue;

        static readonly string[] PARAM_NAMES = new string[] {
            "INS_HNTCH_ENABLE", "INS_HNTCH_MODE", "INS_HNTCH_FREQ", "INS_HNTCH_BW",
            "INS_HNTCH_ATT", "INS_HNTCH_REF", "INS_HNTCH_FM_RAT", "INS_HNTCH_HMNCS",
            "INS_HNTCH_OPTS",
            "INS_GYRO_FILTER", "INS_ACCEL_FILTER", "FFT_ENABLE",
            "INS_NOTCH_ENABLE", "INS_NOTCH_FREQ", "INS_NOTCH_BW", "INS_NOTCH_ATT",
            "INS_LOG_BAT_MASK", "INS_LOG_BAT_OPT", "INS_RAW_LOG_OPT"
        };

        static bool Connected()
        {
            try
            {
                return MainV2.comPort != null && MainV2.comPort.BaseStream != null &&
                    MainV2.comPort.BaseStream.IsOpen;
            }
            catch { return false; }
        }

        static bool HasParam(string name)
        {
            try
            {
                var prms = MainV2.comPort.MAV.param;
                return prms != null && prms.ContainsKey(name);
            }
            catch { return false; }
        }

        static double P(string name)
        {
            try
            {
                var prms = MainV2.comPort.MAV.param;
                if (prms == null || !prms.ContainsKey(name)) return 0;
                return (float)prms[name];
            }
            catch { return 0; }
        }

        void LoadParams()
        {
            if (!Connected()) { Status("未连接飞控，无法读取参数。"); btnWrite.Enabled = false; return; }
            snap.Clear();
            List<string> missing = new List<string>();
            foreach (string n in PARAM_NAMES)
            {
                if (HasParam(n)) snap[n] = P(n);
                else missing.Add(n);
            }
            hasHntch = snap.ContainsKey("INS_HNTCH_ENABLE");
            btnWrite.Enabled = hasHntch;

            double v;
            if (hasHntch)
            {
                cmbEnable.SelectedIndex = ToInt(snap, "INS_HNTCH_ENABLE") > 0 ? 1 : 0;
                int mode = ToInt(snap, "INS_HNTCH_MODE");
                if (mode < 0 || mode > 5) mode = 0;   // 0~5：0 固定 / 1 油门 / 2 RPM1 / 3 ESC / 4 FFT / 5 RPM2
                cmbMode.SelectedIndex = mode;
                SetNum(numFreq, "INS_HNTCH_FREQ", 80);
                SetNum(numBw, "INS_HNTCH_BW", 20);
                SetNum(numAtt, "INS_HNTCH_ATT", 40);
                SetNum(numRef, "INS_HNTCH_REF", 1);
                SetNum(numFmRat, "INS_HNTCH_FM_RAT", 1);
                int hm = ToInt(snap, "INS_HNTCH_HMNCS");
                hmncsTouched = false;
                chkH1.Checked = (hm & 1) != 0;
                chkH2.Checked = (hm & 2) != 0;
                chkH3.Checked = (hm & 4) != 0;
                chkH4.Checked = (hm & 8) != 0;
                hmncsTouched = false;
                int op = ToInt(snap, "INS_HNTCH_OPTS");
                optsTouched = false;
                chkOptDouble.Checked = (op & 1) != 0;
                chkOptMulti.Checked = (op & 2) != 0;
                chkOptLoop.Checked = (op & 4) != 0;
                optsTouched = false;
                UpdateHarm((double)numFreq.Value);
            }
            else
            {
                Status("未找到 INS_HNTCH_* 参数：飞控可能未连接、参数表未下载，或固件不支持谐波陷波。");
            }

            if (snap.ContainsKey("INS_GYRO_FILTER")) SetNum(numGyro, "INS_GYRO_FILTER", 20);
            if (snap.ContainsKey("INS_ACCEL_FILTER")) SetNum(numAccel, "INS_ACCEL_FILTER", 20);
            if (snap.ContainsKey("FFT_ENABLE")) chkFft.Checked = ToInt(snap, "FFT_ENABLE") > 0;
            if (snap.ContainsKey("INS_NOTCH_ENABLE")) chkNotchEnable.Checked = ToInt(snap, "INS_NOTCH_ENABLE") > 0;
            if (snap.ContainsKey("INS_NOTCH_FREQ")) SetNum(numNotchFreq, "INS_NOTCH_FREQ", 80);
            if (snap.ContainsKey("INS_NOTCH_BW")) SetNum(numNotchBw, "INS_NOTCH_BW", 20);
            if (snap.ContainsKey("INS_NOTCH_ATT")) SetNum(numNotchAtt, "INS_NOTCH_ATT", 40);
            if (snap.ContainsKey("INS_LOG_BAT_MASK")) SetNum(numLogMask, "INS_LOG_BAT_MASK", 1);
            if (snap.ContainsKey("INS_LOG_BAT_OPT")) SetNum(numLogOpt, "INS_LOG_BAT_OPT", 4);
            if (snap.ContainsKey("INS_RAW_LOG_OPT")) SetNum(numRawOpt, "INS_RAW_LOG_OPT", 10);

            // FFT_* 是否出现取决于固件 + FFT_ENABLE + 重启，每次读取都重扫一遍
            BuildFftRows();
            LoadFftValues();

            if (hasHntch)
            {
                loadedOnce = true;
                string s = string.Format("已读取 {0}/{1} 项", snap.Count, PARAM_NAMES.Length);
                if (missing.Count > 0) s += string.Format("，缺 {0} 项（悬停看清单）", missing.Count);
                if (fftNums.Count > 0) s += string.Format("，FFT {0} 项", fftNums.Count);
                Status(s);
                if (tipStatus != null && missing.Count > 0 && lblStatus != null && !lblStatus.IsDisposed)
                    tipStatus.SetToolTip(lblStatus, "缺失参数：\n" + string.Join("\n", missing.ToArray()));
            }
        }

        // ───────── FFT_* 动态参数 ─────────
        void AddFftText(string text, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.MaximumSize = new Size(fftHost.ClientSize.Width - 10, 0);
            l.Location = new Point(4, y);
            l.Font = new Font("微软雅黑", 8.5f);
            l.ForeColor = themeSub;
            fftHost.Controls.Add(l);
            Reg(l, true);
        }

        string fftSig = "";   // 当前已生成的 FFT 参数名集合签名

        // 清空 FFT 行并真正 Dispose，避免反复重扫攒下 GDI 句柄
        void ClearFftRows()
        {
            while (fftHost.Controls.Count > 0)
            {
                Control c = fftHost.Controls[0];
                fftHost.Controls.RemoveAt(0);
                try { c.Dispose(); } catch { }
            }
            fftNums.Clear();
            fftHost.Height = 96;
        }

        // 按飞控实际下载到的参数生成 FFT 行；没有参数就给出下一步该做什么。
        void BuildFftRows()
        {
            if (fftHost == null || fftHost.IsDisposed) return;
            fftHost.SuspendLayout();
            try
            {
                if (!Connected()) { ClearFftRows(); AddFftText("未连接飞控。", 4); return; }
                if (!HasParam("FFT_ENABLE")) { ClearFftRows(); AddFftText("飞控没有 FFT_ENABLE：固件未开 FFT，或参数表还没下载。", 4); return; }

                // 参数集合没变就不重建控件：自动读取会重试 10 次，避免反复重建把焦点和输入冲掉
                string sig = "";
                foreach (string[] sp in FFT_SPEC) if (HasParam(sp[0])) sig += sp[0] + ",";
                if (sig.Length == 0)
                {
                    ClearFftRows();
                    AddFftText("参数表里没有 FFT_*：先勾选「FFT 使能」→ 写入 → 重启飞控，"
                        + "重启后点「重扫 FFT 参数」。", 4);
                    fftSig = sig;
                    return;
                }
                if (sig == fftSig && fftNums.Count > 0) return;
                ClearFftRows();

                int yy = 4;
                foreach (string[] sp in FFT_SPEC)
                {
                    if (!HasParam(sp[0])) continue;

                    Label l = new Label();
                    l.Text = sp[0].Substring(4);
                    l.AutoSize = false;
                    l.Size = new Size(124, 20);
                    l.Location = new Point(4, yy + 3);
                    l.Font = new Font("微软雅黑", 8.5f);
                    l.ForeColor = themeFore;
                    fftHost.Controls.Add(l);
                    Reg(l, false);

                    NumericUpDown nb = new NumericUpDown();
                    nb.Minimum = decimal.Parse(sp[1]);
                    nb.Maximum = decimal.Parse(sp[2]);
                    nb.DecimalPlaces = int.Parse(sp[3]);
                    nb.Increment = nb.DecimalPlaces > 0 ? 0.1m : 1m;
                    nb.Width = 64;
                    nb.Location = new Point(130, yy);
                    fftHost.Controls.Add(nb);
                    SetRole(nb, UiRole.Input);
                    fftNums[sp[0]] = nb;

                    Label h = new Label();
                    h.Text = sp[4];
                    h.AutoSize = false;
                    h.Size = new Size(196, 18);
                    h.Location = new Point(200, yy + 4);
                    h.Font = new Font("微软雅黑", 7.5f);
                    h.ForeColor = themeSub;
                    fftHost.Controls.Add(h);
                    Reg(h, true);

                    yy += 24;
                }

                fftHost.Height = yy + 6;
                fftSig = sig;
            }
            catch { }
            finally { fftHost.ResumeLayout(); }
        }

        void LoadFftValues()
        {
            foreach (KeyValuePair<string, NumericUpDown> kv in fftNums)
            {
                if (kv.Value == null || kv.Value.IsDisposed) continue;
                double v = P(kv.Key);
                snap[kv.Key] = v;           // 让 AddChg 能看到这些参数
                try
                {
                    decimal d = (decimal)v;
                    if (d < kv.Value.Minimum) d = kv.Value.Minimum;
                    if (d > kv.Value.Maximum) d = kv.Value.Maximum;
                    kv.Value.Value = d;
                }
                catch { }
            }
        }

        static int ToInt(Dictionary<string, double> d, string k)
        {
            double v;
            return d.TryGetValue(k, out v) ? (int)Math.Round(v) : 0;
        }

        void SetNum(NumericUpDown n, string key, double def)
        {
            if (n == null || n.IsDisposed) return;
            double v;
            if (!snap.TryGetValue(key, out v)) v = def;
            try
            {
                decimal d = (decimal)v;
                if (d < n.Minimum) d = n.Minimum;
                if (d > n.Maximum) d = n.Maximum;
                n.Value = d;
            }
            catch { }
        }

        class Chg
        {
            public string Name;
            public double Value;
            public Chg(string n, double v) { Name = n; Value = v; }
        }

        void AddChg(List<Chg> list, string name, double v)
        {
            double old;
            if (!snap.TryGetValue(name, out old)) return;   // 飞控没这个参数就不写
            if (Math.Abs(old - v) < 1e-6) return;
            list.Add(new Chg(name, v));
        }

        void WriteParams()
        {
            if (!Connected()) { Status("未连接飞控，无法写入。"); return; }
            if (!hasHntch) { Status("没有 INS_HNTCH_* 参数，禁止写入。"); return; }

            List<Chg> changes = new List<Chg>();
            AddChg(changes, "INS_HNTCH_ENABLE", cmbEnable.SelectedIndex);
            AddChg(changes, "INS_HNTCH_MODE", cmbMode.SelectedIndex);
            AddChg(changes, "INS_HNTCH_FREQ", (double)numFreq.Value);
            AddChg(changes, "INS_HNTCH_BW", (double)numBw.Value);
            AddChg(changes, "INS_HNTCH_ATT", (double)numAtt.Value);
            AddChg(changes, "INS_HNTCH_REF", (double)numRef.Value);
            AddChg(changes, "INS_HNTCH_FM_RAT", (double)numFmRat.Value);
            if (hmncsTouched)
            {
                int hm = (chkH1.Checked ? 1 : 0) | (chkH2.Checked ? 2 : 0) |
                         (chkH3.Checked ? 4 : 0) | (chkH4.Checked ? 8 : 0);
                AddChg(changes, "INS_HNTCH_HMNCS", hm);
            }
            if (optsTouched)
            {
                int op = (chkOptDouble.Checked ? 1 : 0) | (chkOptMulti.Checked ? 2 : 0) |
                         (chkOptLoop.Checked ? 4 : 0);
                AddChg(changes, "INS_HNTCH_OPTS", op);
            }
            AddChg(changes, "INS_GYRO_FILTER", (double)numGyro.Value);
            AddChg(changes, "INS_ACCEL_FILTER", (double)numAccel.Value);
            AddChg(changes, "FFT_ENABLE", chkFft.Checked ? 1 : 0);
            foreach (KeyValuePair<string, NumericUpDown> kv in fftNums)
            {
                if (kv.Value == null || kv.Value.IsDisposed) continue;
                AddChg(changes, kv.Key, (double)kv.Value.Value);
            }
            AddChg(changes, "INS_NOTCH_ENABLE", chkNotchEnable.Checked ? 1 : 0);
            AddChg(changes, "INS_NOTCH_FREQ", (double)numNotchFreq.Value);
            AddChg(changes, "INS_NOTCH_BW", (double)numNotchBw.Value);
            AddChg(changes, "INS_NOTCH_ATT", (double)numNotchAtt.Value);
            AddChg(changes, "INS_LOG_BAT_MASK", (double)numLogMask.Value);
            AddChg(changes, "INS_LOG_BAT_OPT", (double)numLogOpt.Value);
            AddChg(changes, "INS_RAW_LOG_OPT", (double)numRawOpt.Value);

            if (changes.Count == 0) { Status("没有修改，无需写入。"); return; }

            StringBuilder sb = new StringBuilder();
            sb.Append("即将写入 ").Append(changes.Count).Append(" 项参数：\n");
            int k = 0;
            foreach (Chg c in changes)
            {
                if (k++ >= 16) { sb.Append("…（其余省略）\n"); break; }
                sb.Append("  ").Append(c.Name).Append(" = ").Append(c.Value.ToString("0.###")).Append("\n");
            }
            sb.Append("\n滤波器参数写错会影响姿态控制，确认写入吗？");
            DialogResult r = MessageBox.Show(sb.ToString(), "谐波滤波 — 写入确认",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;

            int ok = 0, fail = 0;
            foreach (Chg c in changes)
            {
                try
                {
                    // 2 参重载：自动用当前 sysid/compid，避免 byte/uint 签名差异
                    if (MainV2.comPort.setParam(c.Name, c.Value)) ok++;
                    else fail++;
                }
                catch { fail++; }
            }
            Status(string.Format("写入完成：成功 {0} 项，失败 {1} 项。多数滤波器参数即时生效，异常时重启飞控。", ok, fail));
            LoadParams();
        }

        void Status(string s)
        {
            if (lblStatus == null || lblStatus.IsDisposed) return;
            lblStatus.Text = s;
            if (tipStatus != null) tipStatus.SetToolTip(lblStatus, s);   // 全文悬停可见
        }

        // ───────── 工具 ─────────
        static T FindControl<T>(Control root, string name) where T : Control
        {
            if (root == null) return null;
            if (root.Name == name && root is T) return (T)root;
            foreach (Control c in root.Controls)
            {
                T r = FindControl<T>(c, name);
                if (r != null) return r;
            }
            return null;
        }

        static CheckBox FindCheckByText(Control root, string text)
        {
            if (root == null) return null;
            CheckBox cb = root as CheckBox;
            if (cb != null && cb.Text != null && cb.Text.Contains(text)) return cb;
            foreach (Control c in root.Controls)
            {
                CheckBox r = FindCheckByText(c, text);
                if (r != null) return r;
            }
            return null;
        }
    }

    // ───────── 振动曲线（X/Y/Z 三轴，60 秒）─────────
    internal class VibeChart : Panel
    {
        const int CAP = 300;   // 5Hz × 60s
        readonly float[] bx = new float[CAP];
        readonly float[] by = new float[CAP];
        readonly float[] bz = new float[CAP];
        int head = 0, count = 0;
        bool dark = false;

        public VibeChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(250, 250, 250);
        }

        public void SetSurface(Color c)
        {
            if (BackColor != c) { BackColor = c; Invalidate(); }
        }

        public void SetDark(bool d)
        {
            if (dark == d) return;
            dark = d;
            Invalidate();
        }

        public void Add(float x, float y, float z)
        {
            bx[head] = x;
            by[head] = y;
            bz[head] = z;
            head = (head + 1) % CAP;
            if (count < CAP) count++;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            int w = Width - 1, h = Height - 1;
            if (w < 20 || h < 20) return;

            Color grid = dark ? Color.FromArgb(96, 100, 108) : Color.FromArgb(224, 224, 224);
            Color txt = dark ? Color.FromArgb(212, 212, 212) : Color.FromArgb(110, 110, 110);
            using (Pen pg = new Pen(grid))
            {
                for (int i = 1; i < 4; i++)
                    g.DrawLine(pg, 0, h * i / 4, w, h * i / 4);
                for (int i = 1; i < 6; i++)
                    g.DrawLine(pg, w * i / 6, 0, w * i / 6, h);
            }

            // 自动量程：至少 50，按最大值的 1.2 倍
            float max = 50f;
            for (int i = 0; i < count; i++)
            {
                if (bx[i] > max) max = bx[i];
                if (by[i] > max) max = by[i];
                if (bz[i] > max) max = bz[i];
            }
            max *= 1.2f;

            DrawSeries(g, bx, max, w, h, Color.FromArgb(210, 60, 60));
            DrawSeries(g, by, max, w, h, Color.FromArgb(40, 150, 70));
            DrawSeries(g, bz, max, w, h, Color.FromArgb(50, 110, 210));

            using (Font f = new Font("微软雅黑", 7.5f))
            using (Brush b = new SolidBrush(txt))
            using (Brush bx2 = new SolidBrush(dark ? Color.FromArgb(238, 100, 100) : Color.FromArgb(210, 60, 60)))
            using (Brush by2 = new SolidBrush(dark ? Color.FromArgb(90, 205, 120) : Color.FromArgb(40, 150, 70)))
            using (Brush bz2 = new SolidBrush(dark ? Color.FromArgb(100, 160, 245) : Color.FromArgb(50, 110, 210)))
            {
                g.DrawString("X", f, bx2, 4, 3);
                g.DrawString("Y", f, by2, 18, 3);
                g.DrawString("Z", f, bz2, 32, 3);
                g.DrawString(max.ToString("0"), f, b, 4, h - 14);
                g.DrawString("60s", f, b, w - 26, h - 14);
            }
        }

        void DrawSeries(Graphics g, float[] buf, float max, int w, int h, Color c)
        {
            if (count < 2) return;
            using (Pen pen = new Pen(c, 1.2f))
            {
                PointF prev = PointOf(buf, 0, max, w, h);
                for (int i = 1; i < count; i++)
                {
                    PointF cur = PointOf(buf, i, max, w, h);
                    g.DrawLine(pen, prev, cur);
                    prev = cur;
                }
            }
        }

        PointF PointOf(float[] buf, int i, float max, int w, int h)
        {
            int idx = (head - count + i + CAP * 2) % CAP;
            float v = buf[idx];
            if (v < 0) v = 0;
            float y = h - 2 - (v / max) * (h - 6);
            if (y < 1) y = 1;
            float x = 1 + (float)i * (w - 2) / Math.Max(1, count - 1);
            return new PointF(x, y);
        }
    }
}
