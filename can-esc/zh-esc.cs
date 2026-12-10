// zh-esc.cs —— CAN 电调遥测显示插件 v1.1（只读）
//
// 适用：好盈 Hobbywing / T-Motor TMOTOR 的 CAN(DroneCAN) 电调。
// 数据源：ArduPilot 把各路电调遥测聚合成 MAVLink ESC_TELEMETRY_1_TO_4 .. 29_TO_32
//         （本机 MP 1.3.83 的 MAVLink.dll 里存在这 8 个消息类，msgid 11030 起）。
//         插件订阅 MainV2.comPort.OnPacketReceived，按 msgid 反射读字段，不写任何 CAN 帧。
//
// 注意：本机 MAVLink.dll 里【没有】ESC_STATUS(291)，不要照网上通用示例写。
//       CAN_FRAME / CANFD_FRAME / MAV_CMD_CAN_FORWARD 是存在的，留作下一轮调试功能用。
//
// v1.1：界面最多同时显示 8 个电机；面板宽度/列数/高度随主窗口与路数自适应。
// 版本范围：只做显示，不做油门下发、参数配置、固件升级等任何写操作。
// =========================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MissionPlanner;

namespace ZhCanEsc
{
    public class ZhCanEscPlugin : MissionPlanner.Plugin.Plugin
    {
        public override string Name { get { return "ZhCanEsc"; } }
        public override string Version { get { return "1.1"; } }
        public override string Author { get { return "local"; } }

        const int MAX_ESC = 32;     // 数据源：MAVLink 8 条消息 × 4 路
        const int MAX_SHOW = 8;     // 界面最多同时显示 8 个电机
        const int BASE_W = 420;     // 初始/最小面板宽度（LayoutPanel 会向上自适应）
        const int CARD_MIN_W = 178; // 卡片最小宽度，决定自动列数
        const int CARD_H = 104;
        const int HEAD_H = 128;     // 标题/品牌/提示区高度（卡片区顶部）
        const int FOOT_H = 26;      // 底部状态行

        // ───────── 生命周期 ─────────
        public override bool Init() { return true; }

        public override bool Loaded()
        {
            loopratehz = 4;
            BuildMsgMap();
            try { MainV2.comPort.OnPacketReceived += OnPacket; }
            catch { }
            return true;
        }

        public override bool Exit()
        {
            try { MainV2.comPort.OnPacketReceived -= OnPacket; }
            catch { }
            try { if (uiTimer != null) uiTimer.Stop(); }
            catch { }
            return true;
        }

        Size lastMfSize = new Size(0, 0);
        bool userMoved = false;   // 用户手动拖过面板后不再自动贴右下角

        public override bool Loop()
        {
            try
            {
                Control mf = Host.MainForm;
                if (mf == null || mf.IsDisposed) return true;
                if (mf.InvokeRequired) mf.BeginInvoke((Action)delegate { TickUI(mf); });
                else TickUI(mf);
            }
            catch { }
            return true;
        }

        void TickUI(Control mf)
        {
            EnsureUI();
            // MP 主窗口大小变了（最大化/拖动窗口/换分辨率）→ 重新自适应
            if (escPanel != null && !escPanel.IsDisposed && escPanel.Visible &&
                mf.ClientSize != lastMfSize)
            {
                lastMfSize = mf.ClientSize;
                LayoutPanel(true);
            }
        }

        // ───────── 数据源：MAVLink ESC_TELEMETRY ─────────

        // msgid -> 该消息的起始 ESC 序号（1/5/9/13/17/21/25/29）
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
                    string tail = n.Substring("ESC_TELEMETRY_".Length);
                    string[] parts = tail.Split('_');
                    int start;
                    if (parts.Length > 0 && int.TryParse(parts[0], out start))
                    {
                        uint id = Convert.ToUInt32(v);
                        if (!d.ContainsKey(id)) d[id] = start;
                    }
                }
            }
            catch { }
            // 兜底：若枚举名与预期不符（不同 MP 版本可能加前缀），按 ArduPilot 固定 msgid 补上。
            // OnPacket 里还会校验字段是否存在，误匹配也不会误显示。
            if (d.Count == 0)
            {
                for (int k = 0; k < 8; k++) d[(uint)(11030 + k)] = 1 + k * 4;
            }
            escMsgStart = d;
        }

        struct EscData
        {
            public bool Seen;
            public DateTime Last;
            public float Rpm, Volt, Amp, Temp, Mah;
            public uint Count;
        }

        readonly object snapLock = new object();
        readonly EscData[] snap = new EscData[MAX_ESC];
        long pktTotal = 0;

        void OnPacket(object sender, MAVLink.MAVLinkMessage m)
        {
            try
            {
                if (m == null || escMsgStart == null) return;
                int start;
                if (!escMsgStart.TryGetValue((uint)m.msgid, out start)) return;
                object d = m.data;
                if (d == null) return;

                FieldInfo[] fs = d.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance);
                float[] rpm = Arr(d, fs, "rpm");
                float[] volt = Arr(d, fs, "voltage");
                float[] amp = Arr(d, fs, "current");
                float[] mah = Arr(d, fs, "totalcurrent");
                float[] temp = Arr(d, fs, "temperature");
                float[] cnt = Arr(d, fs, "count");
                if (rpm == null && volt == null && amp == null && temp == null) return;

                DateTime now = DateTime.Now;
                lock (snapLock)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        int i = start - 1 + k;
                        if (i < 0 || i >= MAX_ESC) continue;
                        EscData e = snap[i];
                        e.Seen = true;
                        e.Last = now;
                        e.Rpm = Get(rpm, k, 0f);
                        // ArduPilot 该消息里电压/电流单位为 cV / cA（百分之一）
                        e.Volt = Get(volt, k, 0f) / 100f;
                        e.Amp = Get(amp, k, 0f) / 100f;
                        e.Mah = Get(mah, k, 0f);
                        // temperature 字段在 ardupilotmega.xml 标为 cdegC，但 ArduPilot 实际填的是摄氏度，
                        // 直接按摄氏度显示（若你的固件确实发 cdegC，可在下面改成 /100f）
                        e.Temp = Get(temp, k, 0f);
                        e.Count = (uint)Get(cnt, k, 0f);
                        snap[i] = e;
                    }
                    pktTotal++;
                }
            }
            catch { }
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

        static float Get(float[] a, int i, float def)
        {
            if (a == null || i < 0 || i >= a.Length) return def;
            return a[i];
        }

        // ───────── 工具栏勾选框注入 ─────────
        CheckBox chkEsc;
        Panel escPanel;
        bool uiAdded = false;
        int retries = 0;

        void EnsureUI()
        {
            if (uiAdded) return;
            Form mf = Host.MainForm as Form;
            if (mf == null || mf.IsDisposed) return;
            retries++;

            // 排在「遥测通信监听」右侧；必须等它出现，否则几个插件会抢同一个位置叠在一起。
            CheckBox anchor = FindControl<CheckBox>(mf, "CHK_serial");
            if (anchor == null && retries < 12) return;   // loopratehz=4，约等 3 秒
            if (anchor == null) anchor = FindControl<CheckBox>(mf, "CHK_net");
            if (anchor == null) anchor = FindControl<CheckBox>(mf, "CHK_ecu");
            if (anchor == null) anchor = FindControl<CheckBox>(mf, "CHK_autopan");
            if (anchor == null) anchor = FindCheckByText(mf, "自动平移");

            if (anchor == null)
            {
                if (retries < 60) return;
                try
                {
                    ToolStripMenuItem mi = new ToolStripMenuItem("CAN电调遥测");
                    mi.Click += delegate { ToggleFromMenu(); };
                    Host.FDMenuMap.Items.Add(mi);
                }
                catch { }
                uiAdded = true;
                return;
            }

            chkEsc = new CheckBox();
            chkEsc.Text = "CAN电调";
            chkEsc.AutoSize = true;
            chkEsc.Name = "CHK_can_esc";
            chkEsc.Checked = false;
            chkEsc.CheckedChanged += OnEntryChecked;
            // 跟随相邻勾选框的前景色，避免 MP 深色主题把新控件刷成白字
            chkEsc.ForeColor = anchor.ForeColor;
            chkEsc.BackColor = anchor.BackColor;
            chkEsc.Font = anchor.Font;

            Control parent = anchor.Parent;
            parent.Controls.Add(chkEsc);
            chkEsc.BringToFront();
            int x = anchor.Right + 8;
            if (x + 90 > parent.ClientSize.Width)
                x = Math.Max(0, parent.ClientSize.Width - 90);
            chkEsc.Location = new Point(x, anchor.Top);
            uiAdded = true;
        }

        void ToggleFromMenu()
        {
            if (escPanel != null && !escPanel.IsDisposed && escPanel.Visible) ClosePanel();
            else ShowPanel();
        }

        void OnEntryChecked(object sender, EventArgs e)
        {
            if (chkEsc.Checked) ShowPanel();
            else HidePanel();
        }

        void HidePanel()
        {
            if (escPanel != null && !escPanel.IsDisposed) escPanel.Visible = false;
        }

        // 面板右上角「关闭」：隐藏面板 + 同步取消工具栏勾选框（否则要点两次才能重开）
        void ClosePanel()
        {
            HidePanel();
            if (chkEsc != null && !chkEsc.IsDisposed && chkEsc.Checked)
                chkEsc.Checked = false;
        }

        void ShowPanel()
        {
            if (escPanel != null && !escPanel.IsDisposed)
            {
                escPanel.Visible = true;
                escPanel.BringToFront();
                LayoutPanel(true);   // 重新打开时按当前窗口尺寸重排
                return;
            }
            escPanel = BuildPanel();
            Form mf = Host.MainForm as Form;
            if (mf != null) mf.Controls.Add(escPanel);
            escPanel.Visible = true;
            escPanel.BringToFront();
            LayoutPanel(true);   // 尺寸、列数、位置统一在这里自适应
        }

        // ───────── 拖动 ─────────
        bool dragging = false;
        Point dragOffset;

        void OnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            dragOffset = e.Location;
            if (sender != escPanel && sender is Control)
            {
                Control c = (Control)sender;
                dragOffset = new Point(e.X + c.Left, e.Y + c.Top);
            }
        }

        void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!dragging || escPanel == null || escPanel.IsDisposed) return;
            try
            {
                Point p = escPanel.PointToScreen(new Point(e.X, e.Y));
                Point np = escPanel.Parent.PointToClient(p);
                escPanel.Location = new Point(np.X - dragOffset.X, np.Y - dragOffset.Y);
                userMoved = true;
            }
            catch { }
        }

        void OnMouseUp(object sender, MouseEventArgs e) { dragging = false; }

        // ───────── 主题配色 ─────────
        enum R { Bg, Card, Text, Sub, Good, Warn, Bad }

        readonly Dictionary<Control, R> foreRole = new Dictionary<Control, R>();
        readonly Dictionary<Control, R> backRole = new Dictionary<Control, R>();
        readonly Dictionary<Control, Color> foreOverride = new Dictionary<Control, Color>();

        Color themeBg, themeFore, themeSub, cardBg, colGood, colWarn, colBad;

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
            if (lum < 110)
            {
                themeBg = b;
                themeFore = Color.FromArgb(232, 232, 232);
                themeSub = Color.FromArgb(155, 155, 155);
                cardBg = Lighten(b, 16);
                colGood = Color.FromArgb(110, 225, 145);
                colWarn = Color.FromArgb(240, 180, 90);
                colBad = Color.FromArgb(255, 115, 115);
            }
            else
            {
                themeBg = Color.White;
                themeFore = Color.Black;
                themeSub = Color.FromArgb(90, 90, 90);
                cardBg = Color.FromArgb(247, 250, 253);
                colGood = Color.FromArgb(0, 140, 60);
                colWarn = Color.FromArgb(185, 110, 0);
                colBad = Color.FromArgb(190, 30, 30);
            }
        }

        static Color Lighten(Color c, int d)
        {
            return Color.FromArgb(
                Math.Min(255, c.R + d),
                Math.Min(255, c.G + d),
                Math.Min(255, c.B + d));
        }

        Color ForeOf(R r)
        {
            switch (r)
            {
                case R.Sub: return themeSub;
                case R.Good: return colGood;
                case R.Warn: return colWarn;
                case R.Bad: return colBad;
                default: return themeFore;
            }
        }

        Color BackOf(R r)
        {
            if (r == R.Card) return cardBg;
            return themeBg;
        }

        void Reg(Control c, R f, R b)
        {
            if (c == null) return;
            foreRole[c] = f;
            backRole[c] = b;
            ApplyColor(c);
        }

        void ApplyColor(Control c)
        {
            if (c == null || c.IsDisposed) return;
            try
            {
                R f, b;
                if (!foreRole.TryGetValue(c, out f)) f = R.Text;
                if (!backRole.TryGetValue(c, out b)) b = R.Bg;
                Color fc;
                if (!foreOverride.TryGetValue(c, out fc)) fc = ForeOf(f);
                c.ForeColor = fc;
                c.BackColor = BackOf(b);
            }
            catch { }
        }

        void EnforceColors()
        {
            ComputeTheme();
            if (escPanel != null && !escPanel.IsDisposed)
            {
                escPanel.BackColor = themeBg;
                escPanel.ForeColor = themeFore;
            }
            List<Control> dead = null;
            foreach (KeyValuePair<Control, R> kv in foreRole)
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
                    foreRole.Remove(c);
                    backRole.Remove(c);
                    foreOverride.Remove(c);
                }
        }

        // ───────── 面板构建 ─────────
        ComboBox cmbBrand, cmbShow;
        Label lblState, lblHint, lblFoot;
        Button btnClose;
        FlowLayoutPanel cardsHost;
        System.Windows.Forms.Timer uiTimer;
        readonly List<EscCard> cards = new List<EscCard>();
        int shownSignature = -1;
        long lastPktCount = 0;
        DateTime lastRateAt = DateTime.Now;
        double pktRate = 0;

        // 自适应布局状态
        int curCols = 2, curCardW = 190;
        static readonly Font fontRow = new Font("微软雅黑", 8.5f);
        static readonly Font fontRowBig = new Font("微软雅黑", 9.5f);
        static readonly Font fontFoot = new Font("微软雅黑", 8f);

        class EscCard
        {
            public int Index;                 // 0-based
            public Panel Box;
            public Label Head, Dot, L1, L2, L3, L4, Foot;
        }

        const string HINT_AUTO =
            "遥测由飞控聚合为 ESC_TELEMETRY_1_TO_4 … 29_TO_32（msgid 11030 起），与电调品牌无关；本页只读。";
        const string HINT_HW =
            "好盈 DroneCAN：CAN_P1_DRIVER=1、CAN_D1_PROTOCOL=1、CAN_D1_UC_OPTION=128(HobbyWingESC)；出厂 500kbps，所有电调 ID 默认都是 1，需逐个改；确认买的是 CAN 版。";
        const string HINT_TM =
            "T-Motor TM-UAVCAN V2.3：CAN_P1_DRIVER=1、CAN_D1_PROTOCOL=1、CAN_P1_BITRATE=1000000(1Mbps)；电调 ID 与电机通道一一对应，部分型号需先收到油门指令才开始上报。";
        const string HINT_NODATA =
            "未收到遥测时检查：① 电调接的是飞控 CAN1/CAN2 且已上电；② 买的是 CAN/DroneCAN 版本（PWM 版不回传）；③ CAN 参数改完必须重启飞控；④ 部分电调要先收到油门指令才上报；⑤ 安全开关未解除时可能无输出。";

        Panel BuildPanel()
        {
            ComputeTheme();
            Panel p = new Panel();
            p.Name = "escTlmPanel";
            p.BorderStyle = BorderStyle.FixedSingle;
            p.Size = new Size(BASE_W, 470);   // 初值，LayoutPanel 会重算
            p.BackColor = themeBg;
            p.ForeColor = themeFore;
            p.MouseDown += OnMouseDown;
            p.MouseMove += OnMouseMove;
            p.MouseUp += OnMouseUp;

            int y = 8;
            Label title = new Label();
            title.Text = "CAN 电调遥测 v1.1";
            title.Font = new Font("微软雅黑", 10f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(10, y);
            p.Controls.Add(title);
            Reg(title, R.Text, R.Bg);

            lblState = new Label();
            lblState.Text = "● 等待遥测…";
            lblState.AutoSize = true;
            lblState.Location = new Point(BASE_W - 165, y + 2);
            p.Controls.Add(lblState);
            Reg(lblState, R.Sub, R.Bg);

            btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.Name = "btnCloseEsc";
            btnClose.Location = new Point(BASE_W - 62, 6);
            btnClose.Size = new Size(52, 22);
            btnClose.Font = new Font("微软雅黑", 9f);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.FlatAppearance.BorderColor = Color.FromArgb(180, 60, 60);
            btnClose.BackColor = Color.FromArgb(255, 244, 244);
            btnClose.ForeColor = Color.FromArgb(160, 40, 40);
            btnClose.Click += delegate { ClosePanel(); };
            p.Controls.Add(btnClose);
            // 关闭按钮固定红字，不参与主题校正
            y += 26;

            cmbBrand = new ComboBox();
            cmbBrand.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBrand.Font = new Font("微软雅黑", 9f);
            cmbBrand.Location = new Point(10, y);
            cmbBrand.Size = new Size(150, 24);
            cmbBrand.Items.Add("自动（品牌无关）");
            cmbBrand.Items.Add("好盈 Hobbywing");
            cmbBrand.Items.Add("T-Motor TMOTOR");
            cmbBrand.SelectedIndex = 0;
            cmbBrand.SelectedIndexChanged += delegate { UpdateHint(); };
            p.Controls.Add(cmbBrand);
            Reg(cmbBrand, R.Text, R.Bg);

            Label lShow = new Label();
            lShow.Text = "显示路数";
            lShow.AutoSize = true;
            lShow.Location = new Point(170, y + 4);
            p.Controls.Add(lShow);
            Reg(lShow, R.Sub, R.Bg);

            cmbShow = new ComboBox();
            cmbShow.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbShow.Font = new Font("微软雅黑", 9f);
            cmbShow.Location = new Point(232, y);
            cmbShow.Size = new Size(110, 24);
            cmbShow.Items.Add("自动（最多 8 路）");
            cmbShow.Items.Add("固定 4 路");
            cmbShow.Items.Add("固定 8 路");
            cmbShow.SelectedIndex = 0;
            cmbShow.SelectedIndexChanged += delegate { shownSignature = -1; LayoutPanel(true); };
            p.Controls.Add(cmbShow);
            Reg(cmbShow, R.Text, R.Bg);
            y += 30;

            lblHint = new Label();
            lblHint.Text = HINT_AUTO;
            lblHint.AutoSize = true;
            lblHint.MaximumSize = new Size(BASE_W - 20, 0);
            lblHint.Location = new Point(10, y);
            p.Controls.Add(lblHint);
            Reg(lblHint, R.Sub, R.Bg);
            // 提示文字最长会折 3~4 行，留足高度，别压到下面的卡片区
            y += 64;

            cardsHost = new FlowLayoutPanel();
            cardsHost.Name = "escCardsHost";
            cardsHost.Location = new Point(8, y);
            cardsHost.Size = new Size(BASE_W - 24, 306);
            cardsHost.FlowDirection = FlowDirection.LeftToRight;
            cardsHost.WrapContents = true;
            cardsHost.AutoScroll = true;
            cardsHost.BackColor = themeBg;
            cardsHost.ForeColor = themeFore;
            p.Controls.Add(cardsHost);
            Reg(cardsHost, R.Text, R.Bg);
            y += 312;

            lblFoot = new Label();
            lblFoot.Text = "只读显示 · 数据来源 MAVLink ESC_TELEMETRY · 包计数 0";
            lblFoot.AutoSize = true;
            lblFoot.Location = new Point(10, y);
            p.Controls.Add(lblFoot);
            Reg(lblFoot, R.Sub, R.Bg);

            // 标题与提示作为拖动把手
            title.MouseDown += OnMouseDown;
            title.MouseMove += OnMouseMove;
            title.MouseUp += OnMouseUp;
            lblHint.MouseDown += OnMouseDown;
            lblHint.MouseMove += OnMouseMove;
            lblHint.MouseUp += OnMouseUp;
            lblState.MouseDown += OnMouseDown;
            lblState.MouseMove += OnMouseMove;
            lblState.MouseUp += OnMouseUp;

            EnsureTimer();
            return p;
        }

        // ───────── 自适应布局 ─────────
        // 宽度随 MP 主窗口（420~820），列数随宽度（1~4 列），
        // 高度随「显示路数 × 行数」与主窗口高度；放不下时卡片区自动滚动。
        // 触发点：面板首次显示、主窗口尺寸变化、显示路数/模式变化。
        void LayoutPanel(bool force)
        {
            if (escPanel == null || escPanel.IsDisposed ||
                cardsHost == null || cardsHost.IsDisposed) return;

            Form mf = Host.MainForm as Form;
            int mw = (mf != null && !mf.IsDisposed) ? mf.ClientSize.Width : 1280;
            int mh = (mf != null && !mf.IsDisposed) ? mf.ClientSize.Height : 800;
            if (mw < 400) mw = 400;
            if (mh < 300) mh = 300;

            // 目标宽度取主窗口的 45%，夹在 420~820；窄窗口再收
            int wantW = (int)(mw * 0.45);
            if (wantW < BASE_W) wantW = BASE_W;
            if (wantW > 820) wantW = 820;
            if (wantW > mw - 40) wantW = Math.Max(300, mw - 40);

            int availW = wantW - 24;
            int innerW = availW - 18;             // 预留垂直滚动条宽度
            int cols = innerW / (CARD_MIN_W + 6);
            if (cols < 1) cols = 1;
            if (cols > 4) cols = 4;
            int cardW = innerW / cols - 6;        // 含 Margin(3)×2
            if (cardW < 150) cardW = 150;

            int n = cards.Count;
            if (n < 1) n = 1;
            int rows = (n + cols - 1) / cols;
            int needH = rows * (CARD_H + 6) + 8;

            int wantH = HEAD_H + needH + FOOT_H;
            int maxH = Math.Max(260, mh - 40);
            if (wantH > maxH) wantH = maxH;
            if (wantH < 260) wantH = 260;

            if (escPanel.Width != wantW || escPanel.Height != wantH)
                escPanel.Size = new Size(wantW, wantH);

            // 顶部右侧控件跟随面板宽度
            if (lblState != null && !lblState.IsDisposed)
                lblState.Location = new Point(wantW - 165, 10);
            if (btnClose != null && !btnClose.IsDisposed)
                btnClose.Location = new Point(wantW - 62, 6);
            if (lblHint != null && !lblHint.IsDisposed)
                lblHint.MaximumSize = new Size(wantW - 20, 0);

            int hostH = wantH - HEAD_H - FOOT_H;
            if (hostH < 80) hostH = 80;
            cardsHost.Location = new Point(8, HEAD_H);
            cardsHost.Size = new Size(availW, hostH);
            if (lblFoot != null && !lblFoot.IsDisposed)
                lblFoot.Location = new Point(10, wantH - FOOT_H + 4);

            // 卡片宽度与字号随列数变化；FlowLayoutPanel 会自动换行重排
            if (curCols != cols || curCardW != cardW || force)
            {
                curCols = cols;
                curCardW = cardW;
                Font f = cardW >= 230 ? fontRowBig : fontRow;
                foreach (EscCard c in cards)
                {
                    if (c.Box == null || c.Box.IsDisposed) continue;
                    c.Box.Size = new Size(cardW, CARD_H);
                    c.Dot.Location = new Point(cardW - 30, 6);
                    c.L1.Font = f;
                    c.L2.Font = f;
                    c.L3.Font = f;
                    c.L4.Font = f;
                }
            }

            // 未手动拖过时贴右下角；ECU / 网口面板可见则往左让位
            if (!userMoved && mf != null && !mf.IsDisposed)
            {
                int x = Math.Max(0, mw - wantW - 20);
                int y = Math.Max(0, mh - wantH - 20);
                foreach (Control c in mf.Controls)
                {
                    if (c is Panel && c.Visible &&
                        (c.Name == "netPanel" || c.Name == "ecuPanel"))
                    {
                        x = Math.Max(0, c.Left - wantW - 10);
                        break;
                    }
                }
                escPanel.Location = new Point(x, y);
            }
        }

        void EnsureTimer()
        {
            if (uiTimer != null) return;
            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 200;
            uiTimer.Tick += delegate
            {
                try { EnforceColors(); FlushUI(); }
                catch { }
            };
            uiTimer.Start();
        }

        void UpdateHint()
        {
            if (lblHint == null || lblHint.IsDisposed) return;
            int i = cmbBrand != null && !cmbBrand.IsDisposed ? cmbBrand.SelectedIndex : 0;
            if (i == 1) lblHint.Text = HINT_HW;
            else if (i == 2) lblHint.Text = HINT_TM;
            else lblHint.Text = HINT_AUTO;
        }

        // ───────── 卡片 ─────────
        EscCard MakeCard(int idx)
        {
            EscCard c = new EscCard();
            c.Index = idx;
            Panel box = new Panel();
            box.Size = new Size(curCardW, CARD_H);
            box.Margin = new Padding(3);
            box.BorderStyle = BorderStyle.FixedSingle;
            c.Box = box;

            c.Head = new Label();
            c.Head.Text = "ESC " + (idx + 1).ToString();
            c.Head.Font = new Font("微软雅黑", 9f, FontStyle.Bold);
            c.Head.AutoSize = true;
            c.Head.Location = new Point(8, 6);
            box.Controls.Add(c.Head);
            Reg(c.Head, R.Text, R.Card);

            c.Dot = new Label();
            c.Dot.Text = "●";
            c.Dot.AutoSize = true;
            c.Dot.Location = new Point(curCardW - 30, 6);
            box.Controls.Add(c.Dot);
            Reg(c.Dot, R.Sub, R.Card);

            c.L1 = Row(box, 26);
            c.L2 = Row(box, 43);
            c.L3 = Row(box, 60);
            c.L4 = Row(box, 77);

            c.Foot = new Label();
            c.Foot.Text = "累计 0 mAh";
            c.Foot.AutoSize = true;
            c.Foot.Font = fontFoot;
            c.Foot.Location = new Point(8, 90);
            box.Controls.Add(c.Foot);
            Reg(c.Foot, R.Sub, R.Card);

            // 用 Reg 登记卡片容器本身，否则 EnforceColors 不会刷新它的背景
            Reg(box, R.Text, R.Card);
            return c;
        }

        Label Row(Panel box, int y)
        {
            Label l = new Label();
            l.Text = "—";
            l.AutoSize = true;
            l.Font = (curCardW >= 230 ? fontRowBig : fontRow);
            l.Location = new Point(8, y);
            box.Controls.Add(l);
            Reg(l, R.Text, R.Card);
            return l;
        }

        // ───────── 批量上屏（UI 线程，200ms 一次）─────────
        void FlushUI()
        {
            if (escPanel == null || escPanel.IsDisposed || !escPanel.Visible) return;
            if (cardsHost == null || cardsHost.IsDisposed) return;

            EscData[] cur;
            long total;
            lock (snapLock)
            {
                cur = (EscData[])snap.Clone();
                total = pktTotal;
            }

            DateTime now = DateTime.Now;
            double secs = (now - lastRateAt).TotalSeconds;
            if (secs >= 1.0)
            {
                pktRate = (total - lastPktCount) / secs;
                lastPktCount = total;
                lastRateAt = now;
            }
            List<int> show = new List<int>();
            int mode = cmbShow != null && !cmbShow.IsDisposed ? cmbShow.SelectedIndex : 0;
            if (mode == 0)
            {
                for (int i = 0; i < MAX_ESC; i++)
                    if (cur[i].Seen && (now - cur[i].Last).TotalSeconds < 8) show.Add(i);
                if (show.Count == 0) show.Add(0);   // 没数据时至少给一张提示卡
                if (show.Count > MAX_SHOW) show.RemoveRange(MAX_SHOW, show.Count - MAX_SHOW);
            }
            else
            {
                int n = mode == 1 ? 4 : MAX_SHOW;
                for (int i = 0; i < n; i++) show.Add(i);
            }

            int sig = mode * 100000 + show.Count * 100 + (show.Count > 0 ? show[0] : 0);
            if (sig != shownSignature)
            {
                RebuildCards(show);
                shownSignature = sig;
                LayoutPanel(true);   // 卡片数变了 → 行数/面板高度跟着变
            }

            for (int k = 0; k < cards.Count && k < show.Count; k++)
            {
                EscCard c = cards[k];
                EscData e = cur[show[k]];
                bool alive = e.Seen && (now - e.Last).TotalSeconds < 3;

                c.Head.Text = "ESC " + (show[k] + 1).ToString();
                SetOverride(c.Dot, alive ? colGood : themeSub);
                c.L1.Text = alive ? string.Format("转速  {0} rpm", e.Rpm.ToString("0")) : "转速  —";
                c.L2.Text = alive ? string.Format("电压  {0} V", e.Volt.ToString("0.00")) : "电压  —";
                c.L3.Text = alive ? string.Format("电流  {0} A", e.Amp.ToString("0.00")) : "电流  —";
                c.L4.Text = alive ? string.Format("温度  {0} ℃", e.Temp.ToString("0")) : "温度  —";
                c.Foot.Text = alive ? string.Format("累计 {0} mAh · 包 {1}", e.Mah.ToString("0"), e.Count) : "无数据";
                SetOverride(c.L4, !alive ? ForeOf(R.Text)
                    : (e.Temp >= 100f ? colBad : (e.Temp >= 80f ? colWarn : ForeOf(R.Text))));
                ApplyColor(c.Dot);
                ApplyColor(c.L4);
            }

            int live = 0;
            DateTime oldest = now;
            for (int i = 0; i < MAX_ESC; i++)
            {
                if (cur[i].Seen && (now - cur[i].Last).TotalSeconds < 8)
                {
                    live++;
                    if (cur[i].Last < oldest) oldest = cur[i].Last;
                }
            }
            if (lblState != null && !lblState.IsDisposed)
            {
                lblState.Text = live > 0
                    ? string.Format("● {0} 路在线", live)
                    : "● 未收到遥测";
                SetOverride(lblState, live > 0 ? colGood : colWarn);
                ApplyColor(lblState);
            }
            if (lblFoot != null && !lblFoot.IsDisposed)
                lblFoot.Text = string.Format("只读 · {0} 包/秒 · 累计 {1} 包 · 显示 {2}/{3} 路 · {4} 列",
                    pktRate.ToString("0.0"), total, cards.Count, MAX_SHOW, curCols);
            if (lblHint != null && !lblHint.IsDisposed && live == 0 && total == 0)
            {
                int bi = cmbBrand != null && !cmbBrand.IsDisposed ? cmbBrand.SelectedIndex : 0;
                if (bi == 0) lblHint.Text = HINT_NODATA;
            }
            else UpdateHint();
        }

        void SetOverride(Control c, Color col)
        {
            if (c == null || c.IsDisposed) return;
            foreOverride[c] = col;
        }

        void RebuildCards(List<int> show)
        {
            cardsHost.SuspendLayout();
            try
            {
                foreach (EscCard c in cards)
                {
                    if (c.Box != null && !c.Box.IsDisposed) c.Box.Dispose();
                    foreRole.Remove(c.Head); backRole.Remove(c.Head); foreOverride.Remove(c.Head);
                    foreRole.Remove(c.Dot); backRole.Remove(c.Dot); foreOverride.Remove(c.Dot);
                    foreRole.Remove(c.L1); backRole.Remove(c.L1);
                    foreRole.Remove(c.L2); backRole.Remove(c.L2);
                    foreRole.Remove(c.L3); backRole.Remove(c.L3);
                    foreRole.Remove(c.L4); backRole.Remove(c.L4); foreOverride.Remove(c.L4);
                    foreRole.Remove(c.Foot); backRole.Remove(c.Foot);
                    foreRole.Remove(c.Box); backRole.Remove(c.Box); foreOverride.Remove(c.Box);
                }
                cards.Clear();
                cardsHost.Controls.Clear();
                foreach (int i in show)
                {
                    EscCard c = MakeCard(i);
                    cards.Add(c);
                    cardsHost.Controls.Add(c.Box);
                }
                EnforceColors();
            }
            finally { cardsHost.ResumeLayout(); }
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
}
