using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ZhModeCn
{
    // 飞行数据页「设置模式」下拉（CMB_modes）飞行模式名中文化。
    // 只改 OwnerDraw 绘制，不改 Text / DataSource / SelectedValue：
    // MP 的 BUT_setmode_Click 用 MainV2.comPort.setMode(CMB_modes.Text) 反查模式，
    // CMB_modes_Click 也会重绑 DataSource 后还原 CMB_modes.Text，故显示文本必须保持英文原名。
    // 事件驱动、无 Timer、无轮询，Loop 挂上后完全空转。
    public class ZhModePlugin : MissionPlanner.Plugin.Plugin
    {
        public override string Name { get { return "ZhModeCn"; } }
        public override string Version { get { return "1.0"; } }
        public override string Author { get { return "local"; } }

        // 键统一大写，查表时对原名做 ToUpperInvariant 容错（Plane 用全大写、Copter 用 PascalCase）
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
                modeCb = cb;
                hooked = true;
                cb.Invalidate();
            }
            catch { }
        }

        // CMB_modes 的 Items 是 getModesList 返回的键值对（DisplayMember = "Value"），
        // 必须用 GetItemText 取显示文本；直接 ToString() 会得到 "[0, Manual]"。
        // 未收录的模式保持英文原文，绝不显示空白或改变控件值。
        void OnDrawMode(object sender, DrawItemEventArgs e)
        {
            try
            {
                if (e.Index < 0) return;
                ComboBox cb = sender as ComboBox;
                if (cb == null || e.Index >= cb.Items.Count) return;
                string name = cb.GetItemText(cb.Items[e.Index]);
                if (string.IsNullOrEmpty(name)) return;
                string zh;
                if (!ModeZh.TryGetValue(name.ToUpperInvariant(), out zh)) zh = name;
                e.DrawBackground();
                using (SolidBrush br = new SolidBrush(e.ForeColor))
                    e.Graphics.DrawString(zh, e.Font, br, e.Bounds.X + 2, e.Bounds.Y + 1);
                e.DrawFocusRectangle();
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
                if (modeCb != null && !modeCb.IsDisposed) modeCb.DrawItem -= OnDrawMode;
            }
            catch { }
            return true;
        }
    }
}
