using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ZhModeCn
{
    // 飞行数据页「设置模式」下拉（CMB_modes）飞行模式名中文化，显示「原名（中文）」。
    // 只改 OwnerDraw 绘制与下拉宽度，不改 Text / DataSource / SelectedValue：
    // MP 的 BUT_setmode_Click 用 MainV2.comPort.setMode(CMB_modes.Text) 反查模式，
    // CMB_modes_Click 也会重绑 DataSource 后还原 CMB_modes.Text，故控件值必须保持英文原名。
    // 事件驱动、无 Timer、无轮询，Loop 挂上后完全空转。
    public class ZhModePlugin : MissionPlanner.Plugin.Plugin
    {
        public override string Name { get { return "ZhModeCn"; } }
        public override string Version { get { return "1.1"; } }
        public override string Author { get { return "local"; } }

        // 键统一大写，查表时对原名做 Trim + ToUpperInvariant 容错
        //（Plane 用全大写、Copter 用 PascalCase，个别模式名带尾部空格）
        static readonly Dictionary<string, string> ModeZh = new Dictionary<string, string>
        {
            // ===== Plane / QuadPlane（本机 getModesList 实际项，2026-12-21 截图核对）=====
            {"MANUAL", "手动"},
            {"CIRCLE", "绕圈"},
            {"STABILIZE", "自稳"},
            {"TRAINING", "训练"},
            {"ACRO", "特技"},
            {"FBWA", "线控增稳A"},
            {"FBWB", "线控增稳B"},
            {"CRUISE", "巡航"},
            {"AUTOTUNE", "自动调参"},
            {"AUTO", "自动"},
            {"RTL", "返航"},
            {"LOITER", "盘旋"},
            {"TAKEOFF", "起飞"},
            {"AVOID_ADSB", "ADSB 避让"},
            {"GUIDED", "引导"},
            {"GUIDED_", "引导"},
            {"QSTABILIZE", "多旋翼自稳"},
            {"QHOVER", "多旋翼定高"},
            {"QLOITER", "多旋翼盘旋"},
            {"QLAND", "多旋翼降落"},
            {"QRTL", "多旋翼返航"},
            {"QAUTOTUNE", "多旋翼自动调参"},
            {"QACRO", "多旋翼特技"},
            {"QTHERMAL", "热气流"},
            {"LOITER TO QLAND", "盘旋待降"},
            {"AUTOLAND", "自动降落"},
            {"INITIALISING", "初始化中"},
            {"INITIALIZING", "初始化中"},

            // ===== Copter / Rover / Sub 常见模式（换机型时同样生效）=====
            {"ALTHOLD", "定高"},
            {"POSHOLD", "定点"},
            {"LAND", "降落"},
            {"DRIFT", "漂移"},
            {"SPORT", "运动"},
            {"FLIP", "翻滚"},
            {"BRAKE", "刹车"},
            {"THROW", "抛飞"},
            {"SMARTRTL", "智能返航"},
            {"SMART_RTL", "智能返航"},
            {"FOLLOW", "跟随"},
            {"ZIGZAG", "之字"},
            {"SYSTEMID", "系统辨识"},
            {"FLOWHOLD", "光流定点"},
            {"TERRAIN", "地形跟随"},
            {"TURTLE", "翻正"},
            {"HELI_AUTOROTATE", "直升机自旋"},
            {"STEERING", "转向"},
            {"HOLD", "保持"},
            {"SIMPLE", "简单"},
            {"DOCK", "停靠"},
            {"SURFACE", "上浮"},
            {"MOTORDETECT", "电机检测"}
        };

        // 下拉列表悬停全文：GetComboBoxInfo 取原生 ListBox 句柄，NativeWindow 只挂 WM_MOUSEMOVE，零轮询
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetComboBoxInfo(IntPtr hwnd, ref COMBOBOXINFO pcbi);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        const int LB_ITEMFROMPOINT = 0x01A9;
        const int WM_MOUSEMOVE = 0x0200;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct COMBOBOXINFO
        {
            public int cbSize;
            public RECT rcItem;
            public RECT rcButton;
            public int stateButton;
            public IntPtr hwndCombo;
            public IntPtr hwndItem;
            public IntPtr hwndList;
        }

        ToolTip modeTip;
        DropListHook listHook;

        class DropListHook : NativeWindow
        {
            public ComboBox Cb;
            public ToolTip Tip;
            public int LastIdx = -1;

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg != WM_MOUSEMOVE || Cb == null || Tip == null) return;
                try
                {
                    int r = SendMessage(Handle, LB_ITEMFROMPOINT, IntPtr.Zero, m.LParam).ToInt32();
                    if ((r >> 16) != 0) return;
                    int idx = r & 0xFFFF;
                    if (idx == LastIdx) return;
                    LastIdx = idx;
                    if (idx < 0 || idx >= Cb.Items.Count) return;
                    string t = DisplayText(Cb.GetItemText(Cb.Items[idx]));
                    Point pt = Cb.PointToClient(Control.MousePosition);
                    Tip.Hide(Cb);
                    Tip.Show(t, Cb, pt.X + 12, pt.Y + 18, 4000);
                }
                catch { }
            }
        }

        volatile bool pending;
        bool hooked;
        ComboBox modeCb;

        public override bool Init() { return true; }

        public override bool Loaded()
        {
            loopratehz = 1; // 挂上后 Loop 完全空转
            pending = false;
            QueueHook();
            return true;
        }

        // 线程铁律：Loaded()/Loop() 都在 MainV2.PluginThread 后台线程，
        // 任何控件操作必须 BeginInvoke 排回 UI 线程，pending 防堆积。
        void QueueHook()
        {
            if (hooked || pending) return;
            try
            {
                Control mf = Host.MainForm;
                if (mf == null || mf.IsDisposed) return;
                pending = true;
                mf.BeginInvoke((Action)HookOnce);
            }
            catch { pending = false; }
        }

        static Control FindByName(Control c, string name)
        {
            if (c == null) return null;
            if (c.Name == name) return c;
            foreach (Control ch in c.Controls)
            {
                Control r = FindByName(ch, name);
                if (r != null) return r;
            }
            return null;
        }

        // CMB_modes 的 Items 是 getModesList 返回的键值对（DisplayMember = "Value"），
        // 必须用 GetItemText 取显示文本；直接 ToString() 会得到 "[0, Manual]"。
        static string ZhOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string zh;
            return ModeZh.TryGetValue(name.Trim().ToUpperInvariant(), out zh) ? zh : "";
        }

        // 与 Display This / 航点命令下拉一致：原名（中文）；未收录的模式只显示英文原文
        static string DisplayText(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string zh = ZhOf(name);
            return zh.Length > 0 ? name + "（" + zh + "）" : name;
        }

        // 字符估宽自适应下拉宽度（中文 1×字高、英数 0.55×，+26 边距），夹 260~620。
        // 不用 TextRenderer.MeasureText 逐项量，纯算术循环，不拖慢下拉打开。
        static void RecalcWidth(ComboBox cb)
        {
            if (cb == null || cb.IsDisposed) return;
            int ch = (int)(cb.Font.Size * 1.5f + 0.5f);
            if (ch < 12) ch = 12;
            int ca = (int)(ch * 0.55f);
            int mw = 0;
            foreach (object it in cb.Items)
            {
                string t = DisplayText(cb.GetItemText(it));
                int w = 26;
                for (int i = 0; i < t.Length; i++) w += (t[i] > 0x2E80) ? ch : ca;
                if (w > mw) mw = w;
            }
            if (mw < 260) mw = 260;
            if (mw > 620) mw = 620;
            if (cb.DropDownWidth != mw) cb.DropDownWidth = mw;
        }

        void HookOnce()
        {
            pending = false;
            if (hooked) return;
            try
            {
                Control mf = Host.MainForm;
                if (mf == null || mf.IsDisposed) return;
                ComboBox cb = FindByName(mf, "CMB_modes") as ComboBox;
                if (cb == null) return; // 飞行数据页还没建好，下个 Loop 再轻试一次

                cb.DrawMode = DrawMode.OwnerDrawFixed;
                cb.DrawItem -= OnDrawMode;
                cb.DrawItem += OnDrawMode;
                cb.DropDown -= OnModeDropDown;
                cb.DropDown += OnModeDropDown;
                cb.DropDownClosed -= OnModeDropDownClosed;
                cb.DropDownClosed += OnModeDropDownClosed;
                if (modeTip == null) { modeTip = new ToolTip(); modeTip.ShowAlways = true; }
                modeCb = cb;
                hooked = true;
                RecalcWidth(cb);
                cb.Invalidate();
            }
            catch { }
        }

        void OnDrawMode(object sender, DrawItemEventArgs e)
        {
            try
            {
                if (e.Index < 0) return;
                ComboBox cb = sender as ComboBox;
                if (cb == null || e.Index >= cb.Items.Count) return;
                string text = DisplayText(cb.GetItemText(cb.Items[e.Index]));
                if (text.Length == 0) return;
                e.DrawBackground();
                using (SolidBrush br = new SolidBrush(e.ForeColor))
                    e.Graphics.DrawString(text, e.Font, br, e.Bounds.X + 2, e.Bounds.Y + 1);
                e.DrawFocusRectangle();
            }
            catch { }
        }

        void OnModeDropDown(object sender, EventArgs e)
        {
            try
            {
                ComboBox cb = sender as ComboBox;
                if (cb == null) return;
                // CMB_modes_Click 会重绑 DataSource，Items 可能随固件/机型变化，展开时重算宽度
                RecalcWidth(cb);
                COMBOBOXINFO ci = new COMBOBOXINFO();
                ci.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(COMBOBOXINFO));
                if (!GetComboBoxInfo(cb.Handle, ref ci) || ci.hwndList == IntPtr.Zero) return;
                if (listHook == null) listHook = new DropListHook();
                listHook.Cb = cb;
                listHook.Tip = modeTip;
                listHook.LastIdx = -1;
                if (listHook.Handle != ci.hwndList)
                {
                    if (listHook.Handle != IntPtr.Zero) listHook.ReleaseHandle();
                    listHook.AssignHandle(ci.hwndList);
                }
            }
            catch { }
        }

        void OnModeDropDownClosed(object sender, EventArgs e)
        {
            try
            {
                if (modeTip != null && modeCb != null) modeTip.Hide(modeCb);
                if (listHook != null && listHook.Handle != IntPtr.Zero) listHook.ReleaseHandle();
            }
            catch { }
        }

        public override bool Loop()
        {
            if (!hooked) QueueHook();
            return true;
        }

        public override bool Exit()
        {
            try
            {
                if (listHook != null && listHook.Handle != IntPtr.Zero) listHook.ReleaseHandle();
                if (modeTip != null) modeTip.Dispose();
                if (modeCb != null && !modeCb.IsDisposed)
                {
                    modeCb.DrawItem -= OnDrawMode;
                    modeCb.DropDown -= OnModeDropDown;
                    modeCb.DropDownClosed -= OnModeDropDownClosed;
                }
            }
            catch { }
            return true;
        }
    }
}
