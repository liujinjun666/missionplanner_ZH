// zh-output.cs —— 输出通道显示控件 v1.1
//
// 用途：读取飞控参数判断机型，按 ArduPilot 官网「电机顺序图」绘制对应框架图，
//       在图上每个电机 / 舵面位置显示该通道的实时输出量，并叠加运转动图
//       （螺旋桨按输出量旋转、舵面按输出量偏转、油门按输出量伸缩）。
//
// 机型判定（全部来自参数表，不猜）：
//   FRAME_CLASS / FRAME_TYPE            → Copter 多旋翼
//   Q_ENABLE=1 + Q_FRAME_CLASS/TYPE     → QuadPlane 复合翼（固定翼轮廓 + VTOL 电机）
//   都没有                             → Plane 固定翼（按 SERVOx_FUNCTION 推断常规/飞翼/V尾）
//   SERVO1_FUNCTION … SERVO16_FUNCTION  → 通道功能，决定节点画在图的哪个位置
//   SERVOn_MIN/MAX/TRIM                 → 输出量百分比换算
//
// 框架图数据来源：ArduPilot 官方 connect-escs-and-motors 页面 SVG
//   https://ardupilot.org/copter/docs/connect-escs-and-motors.html
//   由脚本解析每个机架的 <use> 电机坐标 / CW-CCW 颜色 / 红色编号，
//   归一化后固化在 FRAMES 表（45 种机架）。绿色=CW，蓝色=CCW，紫色=NYT。
//   固定翼轮廓参考官方 servo-functions 默认通道（1副翼 2升降 3油门 4方向）。
//
// 输出量数据源：MAVLink SERVO_OUTPUT_RAW(36) 的 servo1_raw..servo16_raw；
//   备用 MainV2.comPort.MAV.cs 的 ch1out..ch16out（MP 自己解析好的输出值）。
//   收包线程只写缓存，UI 线程 50ms Timer 批量上屏 + 动画 + 主题校正。
//
// UI：照抄 MP 原生控件外观（黄绿渐变按钮 + 深绿边 + 黑字，深灰输入框），
//   弃用系统 TabControl；状态行固定单行 + AutoEllipsis + ToolTip。
// =========================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;
using MissionPlanner;

namespace ZhOutput
{
    public class ZhOutputPlugin : MissionPlanner.Plugin.Plugin
    {
        public override string Name { get { return "ZhOutput"; } }
        public override string Version { get { return "1.1"; } }
        public override string Author { get { return "local"; } }

        const int PW = 640;
        const int PH = 610;
        const uint MSG_SERVO_OUTPUT_RAW = 36;
        const float SPIN_K = 0.55f;      // 每 50ms tick、100% 输入量对应的桨叶角速度（弧度）
        const float THROT_SPIN_MULT = 2.2f;  // 固定翼/油门桨单独提速倍率（仍与输入量线性）

        // MP 原生取色（深色主题「动作按钮区」截图）
        static readonly Color MP_BTN_TOP = Color.FromArgb(201, 224, 142);
        static readonly Color MP_BTN_BOT = Color.FromArgb(150, 194, 35);
        static readonly Color MP_BTN_EDGE = Color.FromArgb(64, 87, 4);
        static readonly Color MP_BTN_TEXT = Color.FromArgb(20, 24, 10);
        static readonly Color MP_FIELD = Color.FromArgb(67, 68, 69);
        static readonly Color C_CW = Color.FromArgb(51, 204, 51);      // 官网 CW 绿
        static readonly Color C_CCW = Color.FromArgb(0, 184, 230);     // 官网 CCW 蓝
        static readonly Color C_NYT = Color.FromArgb(96, 80, 127);     // 官网 NYT 紫
        static readonly Color C_SERVO = Color.FromArgb(224, 176, 92);  // 舵面/油门节点
        // 参考 MP「机架类型」页构型图：蓝色实心剪影 + 亮蓝点描边 + 绿色中心块 + 黄色桨叶弧
        static readonly Color C_BODY = Color.FromArgb(28, 126, 205);
        static readonly Color C_BODY_EDGE = Color.FromArgb(96, 192, 255);
        static readonly Color C_HUB = Color.FromArgb(150, 194, 35);
        static readonly Color C_PROP = Color.FromArgb(240, 214, 90);

        static readonly Font FONT_TITLE = new Font("微软雅黑", 10f, FontStyle.Bold);
        static readonly Font FONT_BTN = new Font("微软雅黑", 9f);
        static readonly Font FONT_LABEL = new Font("微软雅黑", 8.5f);
        static readonly Font FONT_NODE = new Font("微软雅黑", 9f, FontStyle.Bold);
        static readonly Font FONT_TINY = new Font("微软雅黑", 7.5f);

        // ───────── 机架布局表（官网 SVG 解析） ─────────
        struct M
        {
            public int Num;         // 电机编号（官网红色数字）
            public float X, Y;      // 归一化坐标：x 右为正，y 下为正（机头在上）
            public int Dir;         // +1 CW / -1 CCW / 0 NYT
            public int Layer;       // 0 上层 / 1 下层（X8 同轴双电机）
            public int Servo;       // 1 = 尾倾转舵机（Tricopter）
            public M(int n, float x, float y, int d, int l, int s)
            { Num = n; X = x; Y = y; Dir = d; Layer = l; Servo = s; }
        }

        static readonly Dictionary<string, M[]> FRAMES = new Dictionary<string, M[]>()
        {
            // 由 ArduPilot 官方电机顺序图 SVG 解析生成（ardupilot.org/copter/docs/connect-escs-and-motors.html）
            // key = FRAME_CLASS-FRAME_TYPE / Q_FRAME_CLASS-Q_FRAME_TYPE；M(编号,x,y,旋向,层,舵机)
            { "1-0", new M[] { new M(1,1.000f,0.000f,-1,0,0), new M(2,-1.000f,0.000f,-1,1,0), new M(3,0.000f,-1.000f,1,0,0), new M(4,0.000f,1.000f,1,1,0) } },  // QUAD PLUS
            { "1-1", new M[] { new M(1,1.000f,-1.000f,-1,0,0), new M(2,-1.000f,1.000f,-1,1,0), new M(3,-1.000f,-1.000f,1,0,0), new M(4,1.000f,1.000f,1,1,0) } },  // QUAD X
            { "1-2", new M[] { new M(1,1.000f,-0.909f,-1,0,0), new M(2,-0.636f,0.909f,-1,1,0), new M(3,-1.000f,-0.909f,1,0,0), new M(4,0.636f,0.909f,1,1,0) } },  // QUAD V
            { "1-3", new M[] { new M(1,1.000f,-1.000f,1,0,0), new M(2,-1.000f,1.000f,1,1,0), new M(3,-1.000f,-1.000f,-1,0,0), new M(4,1.000f,1.000f,-1,1,0) } },  // QUAD H
            { "1-4", new M[] { new M(1,1.000f,-0.532f,0,0,0), new M(2,-1.000f,1.000f,1,1,0), new M(3,-1.000f,-0.532f,0,0,0), new M(4,1.000f,1.000f,-1,1,0) } },  // QUAD V TAIL
            { "1-5", new M[] { new M(1,1.000f,-0.532f,0,0,0), new M(2,-0.600f,1.000f,-1,1,0), new M(3,-1.000f,-0.532f,0,0,0), new M(4,0.600f,1.000f,1,1,0) } },  // QUAD A TAIL
            { "1-6", new M[] { new M(1,1.000f,0.000f,1,0,0), new M(2,-1.000f,0.000f,1,1,0), new M(3,0.000f,-1.000f,-1,0,0), new M(4,0.000f,1.000f,-1,1,0) } },  // QUAD PLUS (REVERSED)
            { "1-12", new M[] { new M(1,1.000f,1.000f,1,1,0), new M(2,1.000f,-1.000f,-1,0,0), new M(3,-1.000f,1.000f,-1,1,0), new M(4,-1.000f,-1.000f,1,0,0) } },  // QUAD X (BETAFLIGHT)
            { "1-13", new M[] { new M(1,1.000f,-1.000f,-1,0,0), new M(2,-1.000f,-1.000f,1,0,0), new M(3,-1.000f,1.000f,-1,1,0), new M(4,1.000f,1.000f,1,1,0) } },  // QUAD X (DJI)
            { "1-14", new M[] { new M(1,1.000f,-1.000f,-1,0,0), new M(2,1.000f,1.000f,1,1,0), new M(3,-1.000f,1.000f,-1,1,0), new M(4,-1.000f,-1.000f,1,0,0) } },  // QUAD X (CLOCKWISE)
            { "1-16", new M[] { new M(1,1.000f,0.000f,0,0,0), new M(2,-1.000f,0.000f,0,1,0), new M(3,0.000f,-1.000f,0,0,0), new M(4,0.000f,1.000f,0,1,0) } },  // QUAD PLUS (NO YAW TORQUE)
            { "1-17", new M[] { new M(1,1.000f,-1.000f,0,0,0), new M(2,-1.000f,1.000f,0,1,0), new M(3,-1.000f,-1.000f,0,0,0), new M(4,1.000f,1.000f,0,1,0) } },  // QUAD X (NO YAW TORQUE)
            { "1-18", new M[] { new M(1,1.000f,1.000f,-1,1,0), new M(2,1.000f,-1.000f,1,0,0), new M(3,-1.000f,1.000f,1,1,0), new M(4,-1.000f,-1.000f,-1,0,0) } },  // QUAD X (BF REVERSED)
            { "1-19", new M[] { new M(1,0.682f,-0.403f,-1,0,0), new M(2,0.000f,1.000f,1,0,0), new M(3,0.000f,1.000f,-1,1,0), new M(4,-0.682f,-0.403f,1,0,0) } },  // QUAD Y4A
            { "2-0", new M[] { new M(1,0.000f,-1.000f,1,0,0), new M(2,0.000f,1.000f,-1,1,0), new M(3,-1.000f,0.500f,1,1,0), new M(4,1.000f,-0.500f,-1,0,0), new M(5,-1.000f,-0.500f,-1,0,0), new M(6,1.000f,0.500f,1,1,0) } },  // HEXA PLUS
            { "2-1", new M[] { new M(1,1.000f,0.000f,1,0,0), new M(2,-1.000f,0.000f,-1,1,0), new M(3,-0.500f,-1.000f,1,0,0), new M(4,0.500f,1.000f,-1,1,0), new M(5,0.500f,-1.000f,-1,0,0), new M(6,-0.500f,1.000f,1,1,0) } },  // HEXA X
            { "2-3", new M[] { new M(1,1.000f,-0.000f,1,0,0), new M(2,-1.000f,-0.000f,-1,0,0), new M(3,-1.000f,-1.000f,1,0,0), new M(4,1.000f,1.000f,-1,1,0), new M(5,1.000f,-1.000f,-1,0,0), new M(6,-1.000f,1.000f,1,1,0) } },  // HEXA H
            { "2-13", new M[] { new M(1,0.500f,-1.000f,-1,0,0), new M(2,-0.500f,-1.000f,1,0,0), new M(3,-1.000f,0.000f,-1,1,0), new M(4,-0.500f,1.000f,1,1,0), new M(5,0.500f,1.000f,-1,1,0), new M(6,1.000f,0.000f,1,0,0) } },  // HEXA X (DJI)
            { "2-14", new M[] { new M(1,0.500f,-1.000f,-1,0,0), new M(2,1.000f,0.000f,1,0,0), new M(3,0.500f,1.000f,-1,1,0), new M(4,-0.500f,1.000f,1,1,0), new M(5,-1.000f,0.000f,-1,1,0), new M(6,-0.500f,-1.000f,1,0,0) } },  // HEXA X (CLOCKWISE)
            { "3-0", new M[] { new M(1,0.000f,-1.000f,1,0,0), new M(2,0.000f,1.000f,1,1,0), new M(3,0.707f,-0.707f,-1,0,0), new M(4,0.707f,0.707f,-1,1,0), new M(5,-0.707f,-0.707f,-1,0,0), new M(6,-0.707f,0.707f,-1,1,0), new M(7,-1.000f,0.000f,1,1,0), new M(8,1.000f,0.000f,1,0,0) } },  // OCTO PLUS
            { "3-1", new M[] { new M(1,0.414f,-1.000f,1,0,0), new M(2,-0.414f,1.000f,1,1,0), new M(3,1.000f,-0.414f,-1,0,0), new M(4,0.414f,1.000f,-1,1,0), new M(5,-0.414f,-1.000f,-1,0,0), new M(6,-1.000f,0.414f,-1,1,0), new M(7,-1.000f,-0.414f,1,0,0), new M(8,1.000f,0.414f,1,1,0) } },  // OCTO X
            { "3-2", new M[] { new M(1,-0.830f,-0.340f,1,0,0), new M(2,0.670f,0.320f,1,1,0), new M(3,-0.670f,0.320f,-1,1,0), new M(4,0.500f,1.000f,-1,1,0), new M(5,-1.000f,-1.000f,-1,0,0), new M(6,0.830f,-0.340f,-1,0,0), new M(7,1.000f,-1.000f,1,0,0), new M(8,-0.500f,1.000f,1,1,0) } },  // OCTO V
            { "3-3", new M[] { new M(1,1.000f,-1.000f,1,0,0), new M(2,-1.000f,1.000f,1,1,0), new M(3,1.000f,-0.333f,-1,0,0), new M(4,1.000f,1.000f,-1,1,0), new M(5,-1.000f,-1.000f,-1,0,0), new M(6,-1.000f,0.333f,-1,1,0), new M(7,-1.000f,-0.333f,1,0,0), new M(8,1.000f,0.333f,1,1,0) } },  // OCTO H
            { "3-13", new M[] { new M(1,0.414f,-1.000f,-1,0,0), new M(2,-0.414f,-1.000f,1,0,0), new M(3,-1.000f,-0.414f,-1,0,0), new M(4,-1.000f,0.414f,1,1,0), new M(5,-0.414f,1.000f,-1,1,0), new M(6,0.414f,1.000f,1,1,0), new M(7,1.000f,0.414f,-1,1,0), new M(8,1.000f,-0.414f,1,0,0) } },  // OCTO X (DJI)
            { "3-14", new M[] { new M(1,0.414f,-1.000f,-1,0,0), new M(2,1.000f,-0.414f,1,0,0), new M(3,1.000f,0.414f,-1,1,0), new M(4,0.414f,1.000f,1,1,0), new M(5,-0.414f,1.000f,-1,1,0), new M(6,-1.000f,0.414f,1,1,0), new M(7,-1.000f,-0.414f,-1,0,0), new M(8,-0.414f,-1.000f,1,0,0) } },  // OCTO X (CLOCKWISE)
            { "3-15", new M[] { new M(1,-0.333f,1.000f,1,1,0), new M(2,0.333f,-1.000f,1,0,0), new M(3,-1.000f,1.000f,-1,1,0), new M(4,-0.333f,-1.000f,-1,0,0), new M(5,0.333f,1.000f,-1,1,0), new M(6,1.000f,-1.000f,-1,0,0), new M(7,1.000f,1.000f,1,1,0), new M(8,-1.000f,-1.000f,1,0,0) } },  // OCTO I
            { "4-0", new M[] { new M(1,0.000f,-1.000f,-1,0,0), new M(2,-0.846f,0.000f,1,0,0), new M(3,0.000f,1.000f,-1,0,0), new M(4,0.846f,0.000f,1,0,0), new M(5,-0.846f,0.000f,-1,1,0), new M(6,0.000f,-1.000f,1,1,0), new M(7,0.846f,0.000f,-1,1,0), new M(8,0.000f,1.000f,1,1,0) } },  // OCTO QUAD PLUS
            { "4-1", new M[] { new M(1,1.000f,-1.000f,-1,0,0), new M(2,-1.000f,-1.000f,1,0,0), new M(3,-1.000f,1.000f,-1,0,0), new M(4,1.000f,1.000f,1,0,0), new M(5,-1.000f,-1.000f,-1,1,0), new M(6,1.000f,-1.000f,1,1,0), new M(7,1.000f,1.000f,-1,1,0), new M(8,-1.000f,1.000f,1,1,0) } },  // OCTO QUAD X
            { "4-2", new M[] { new M(1,1.000f,-1.000f,-1,0,0), new M(2,-1.000f,-1.000f,1,0,0), new M(3,-0.700f,1.000f,-1,0,0), new M(4,0.700f,1.000f,1,0,0), new M(5,-1.000f,-1.000f,-1,1,0), new M(6,1.000f,-1.000f,1,1,0), new M(7,0.700f,1.000f,-1,1,0), new M(8,-0.700f,1.000f,1,1,0) } },  // OCTO QUAD V
            { "4-3", new M[] { new M(1,1.000f,-1.000f,1,0,0), new M(2,-1.000f,-1.000f,-1,0,0), new M(3,-1.000f,1.000f,1,0,0), new M(4,1.000f,1.000f,-1,0,0), new M(5,-1.000f,-1.000f,1,1,0), new M(6,1.000f,-1.000f,-1,1,0), new M(7,1.000f,1.000f,1,1,0), new M(8,-1.000f,1.000f,-1,1,0) } },  // OCTO QUAD H
            { "4-12", new M[] { new M(1,1.000f,1.000f,1,0,0), new M(2,1.000f,-1.000f,-1,0,0), new M(3,-1.000f,1.000f,-1,0,0), new M(4,-1.000f,-1.000f,1,0,0), new M(5,1.000f,1.000f,-1,1,0), new M(6,1.000f,-1.000f,1,1,0), new M(7,-1.000f,1.000f,1,1,0), new M(8,-1.000f,-1.000f,-1,1,0) } },  // OCTO QUAD X (BETAFLIGHT)
            { "4-14", new M[] { new M(1,1.000f,-1.000f,-1,0,0), new M(2,1.000f,-1.000f,1,1,0), new M(3,1.000f,1.000f,1,0,0), new M(4,1.000f,1.000f,-1,1,0), new M(5,-1.000f,1.000f,-1,0,0), new M(6,-1.000f,1.000f,1,1,0), new M(7,-1.000f,-1.000f,1,0,0), new M(8,-1.000f,-1.000f,-1,1,0) } },  // OCTO QUAD X (CLOCKWISE)
            { "4-18", new M[] { new M(1,1.000f,1.000f,-1,0,0), new M(2,1.000f,-1.000f,1,0,0), new M(3,-1.000f,1.000f,1,0,0), new M(4,-1.000f,-1.000f,-1,0,0), new M(5,1.000f,1.000f,1,1,0), new M(6,1.000f,-1.000f,-1,1,0), new M(7,-1.000f,1.000f,-1,1,0), new M(8,-1.000f,-1.000f,1,1,0) } },  // OCTO QUAD X (BF REVERSED)
            { "5-0", new M[] { new M(1,1.000f,-0.500f,-1,1,0), new M(2,-1.000f,-0.500f,1,0,0), new M(3,-1.000f,-0.500f,-1,1,0), new M(4,0.000f,1.000f,1,1,0), new M(5,1.000f,-0.500f,1,0,0), new M(6,0.000f,1.000f,-1,0,0) } },  // Y6 A
            { "5-10", new M[] { new M(1,1.000f,-0.500f,1,0,0), new M(2,1.000f,-0.500f,-1,1,0), new M(3,0.000f,1.000f,1,0,0), new M(4,0.000f,1.000f,-1,1,0), new M(5,-1.000f,-0.500f,1,0,0), new M(6,-1.000f,-0.500f,-1,1,0) } },  // Y6 B
            { "5-11", new M[] { new M(1,0.000f,1.000f,-1,0,0), new M(2,1.000f,-0.500f,-1,0,0), new M(3,-1.000f,-0.500f,-1,0,0), new M(4,0.000f,1.000f,1,1,0), new M(5,1.000f,-0.500f,1,1,0), new M(6,-1.000f,-0.500f,1,1,0) } },  // Y6 F
            { "7-0", new M[] { new M(1,0.909f,-0.455f,0,0,0), new M(2,-0.909f,-0.455f,0,0,0), new M(4,0.000f,1.000f,0,1,0), new M(7,0.182f,0.473f,0,1,1) } },  // TRICOPTER
            { "7-6", new M[] { new M(1,0.909f,0.455f,0,1,0), new M(2,-0.909f,0.455f,0,1,0), new M(4,0.000f,-1.000f,0,0,0), new M(7,0.182f,-0.473f,0,0,1) } },  // TRICOPTER PITCH REVERSED
            { "10-0", new M[] { new M(1,-1.000f,-0.000f,-1,0,0), new M(2,1.000f,-0.000f,1,0,0) } },  // BICOPTER
            { "12-0", new M[] { new M(1,0.000f,-1.000f,-1,0,0), new M(2,0.000f,-1.000f,1,1,0), new M(3,1.000f,-0.500f,1,0,0), new M(4,1.000f,-0.500f,-1,1,0), new M(5,1.000f,0.500f,-1,0,0), new M(6,1.000f,0.500f,1,1,0), new M(7,0.000f,1.000f,1,0,0), new M(8,0.000f,1.000f,-1,1,0), new M(9,-1.000f,0.500f,-1,0,0), new M(10,-1.000f,0.500f,1,1,0), new M(11,-1.000f,-0.500f,1,0,0), new M(12,-1.000f,-0.500f,-1,1,0) } },  // DODECAHEXA PLUS
            { "12-1", new M[] { new M(1,0.500f,-1.000f,-1,0,0), new M(2,0.500f,-1.000f,1,1,0), new M(3,1.000f,0.000f,1,0,0), new M(4,1.000f,0.000f,-1,1,0), new M(5,0.500f,1.000f,-1,0,0), new M(6,0.500f,1.000f,1,1,0), new M(7,-0.500f,1.000f,1,0,0), new M(8,-0.500f,1.000f,-1,1,0), new M(9,-1.000f,0.000f,-1,0,0), new M(10,-1.000f,0.000f,1,1,0), new M(11,-0.500f,-1.000f,1,0,0), new M(12,-0.500f,-1.000f,-1,1,0) } },  // DODECAHEXA X
            { "14-0", new M[] { new M(1,0.000f,-1.000f,-1,0,0), new M(2,0.618f,-0.809f,1,0,0), new M(3,1.000f,-0.309f,-1,0,0), new M(4,1.000f,0.309f,1,1,0), new M(5,0.618f,0.809f,-1,1,0), new M(6,0.000f,1.000f,1,1,0), new M(7,-0.618f,0.809f,-1,1,0), new M(8,-1.000f,0.309f,1,1,0), new M(9,-1.000f,-0.309f,-1,0,0), new M(10,-0.618f,-0.809f,1,0,0) } },  // DECA PLUS
            { "14-1", new M[] { new M(1,0.309f,-1.000f,-1,0,0), new M(2,0.809f,-0.618f,1,0,0), new M(3,1.000f,0.000f,-1,0,0), new M(4,0.809f,0.618f,1,1,0), new M(5,0.309f,1.000f,-1,1,0), new M(6,-0.309f,1.000f,1,1,0), new M(7,-0.809f,0.618f,-1,1,0), new M(8,-1.000f,0.000f,1,1,0), new M(9,-0.809f,-0.618f,-1,0,0), new M(10,-0.309f,-1.000f,1,0,0) } },  // DECA X (and  CW X)
            { "17-1", new M[] { new M(1,1.000f,-1.000f,-1,0,0), new M(2,-1.000f,-1.000f,1,0,0), new M(3,-1.000f,1.000f,-1,0,0), new M(4,1.000f,1.000f,1,0,0), new M(5,-1.000f,-1.000f,1,1,0), new M(6,1.000f,-1.000f,-1,1,0), new M(7,1.000f,1.000f,1,1,0), new M(8,-1.000f,1.000f,-1,1,0) } },  // COROTATING X
            { "17-14", new M[] { new M(1,1.000f,-1.000f,-1,0,0), new M(2,1.000f,-1.000f,-1,1,0), new M(3,1.000f,1.000f,1,0,0), new M(4,1.000f,1.000f,1,1,0), new M(5,-1.000f,1.000f,-1,0,0), new M(6,-1.000f,1.000f,-1,1,0), new M(7,-1.000f,-1.000f,1,0,0), new M(8,-1.000f,-1.000f,1,1,0) } },  // COROTATING X (CW)
        };

        static readonly string[] CLASS_NAME = {
            "未定义", "四旋翼", "六旋翼", "八旋翼", "八轴四旋翼", "Y6", "直升机", "三旋翼",
            "单旋翼", "共轴双桨", "尾座式", "双直升机", "十二旋翼", "直升四轴", "十旋翼",
            "脚本矩阵", "", "动态脚本矩阵"
        };
        static readonly string[] TYPE_NAME = {
            "Plus", "X", "V", "H", "V-Tail", "A-Tail", "", "", "", "",
            "Y6B", "Y6F", "BetaFlightX", "DJIX", "ClockwiseX", "I",
            "NYT Plus", "NYT X", "BetaFlightX Rev"
        };

        // ───────── 图上的输出节点 ─────────
        class Node
        {
            public int Ch;          // SERVO 通道号 1..16
            public int Func;        // SERVOn_FUNCTION 值
            public int Kind;        // 0 电机 / 1 舵面 / 2 油门
            public int Num;         // 电机编号
            public int Dir, Layer;
            public float X, Y;
            public string Label;    // 功能中文名
        }

        // ───────── 生命周期 ─────────
        public override bool Init() { return true; }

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

        // ───────── 收包线程：只写缓存 ─────────
        static readonly Dictionary<Type, FieldInfo[]> fieldCache = new Dictionary<Type, FieldInfo[]>();
        volatile ushort[] servoSnap = new ushort[17];
        volatile int pktCount;
        volatile int lastPktMs;             // volatile 只支持 int/引用等，DateTime/long 都不行（CS0677）
        volatile bool armed;              // 飞控解锁状态：未解锁桨叶不转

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

        void OnPacket(object sender, MAVLink.MAVLinkMessage m)
        {
            try
            {
                if (m == null || (uint)m.msgid != MSG_SERVO_OUTPUT_RAW) return;
                object d = m.data;
                if (d == null) return;
                FieldInfo[] fs = Fields(d);
                // port=0 → MAIN 1..8 / port=1 → AUX 9..16（有 IOMCU 的板子分两条发）
                float port = F(d, fs, "port");
                int off = port > 0.5f ? 8 : 0;
                int n = port > 0.5f ? 8 : 16;
                ushort[] prev = servoSnap;
                ushort[] a = new ushort[17];
                if (prev != null) Array.Copy(prev, a, 17);
                for (int i = 1; i <= n; i++)
                {
                    float v = F(d, fs, "servo" + i + "_raw");
                    if (v > 0f) a[off + i] = (ushort)v;
                }
                servoSnap = a;                       // 整体替换，UI 线程直接取快照
                pktCount++;
                lastPktMs = Environment.TickCount;
            }
            catch { }
        }

        // ───────── 字段 ─────────
        CheckBox chkEntry;
        Panel panel;
        CanvasPanel canvas;
        Label title, lblModel, lblSrc, lblOthers, lblStatus, grip;
        Button btnClose, btnRead, btnPause;
        ToolTip tipStatus;
        System.Windows.Forms.Timer timer;
        int ticks;
        bool uiAdded, animPaused;
        int retries;
        float anim;

        readonly int[] func = new int[17];
        readonly float[] pMin = new float[17];
        readonly float[] pMax = new float[17];
        readonly float[] pTrim = new float[17];
        readonly float[] outVal = new float[17];
        readonly float[] spin = new float[17];
        float spinMinPct = 15f;          // 起转门限（%）：对应 MOT_SPIN_MIN / Q_M_SPIN_MIN 怠速油门
        readonly List<Node> nodes = new List<Node>();
        readonly List<string> others = new List<string>();

        int frameClass, frameType, qEnable, qClass, qType;
        string frameKey = "", frameName = "未识别", modelKind = "等待参数";
        bool isCopter, isQuadPlane, isPlaneLike;
        int paramSig = int.MinValue;
        string statusText = "";
        MemberInfo[] csMembers;
        object csObj;
        Color themeBg, themeFore, themeSub;
        static Bitmap mpBtnBg;

        // ───────── 工具栏勾选框（排在 CHK_notch 之后） ─────────
        static Control[] All(Control root, List<Control> acc)
        {
            if (root == null) return acc.ToArray();
            foreach (Control c in root.Controls) { acc.Add(c); All(c, acc); }
            return acc.ToArray();
        }

        static T FindControl<T>(Control root, string name) where T : Control
        {
            if (root == null) return null;
            Control[] a = root.Controls.Find(name, true);
            if (a.Length > 0) return a[0] as T;
            return null;
        }

        static CheckBox LastCheckBox(Control root)
        {
            CheckBox best = null;
            List<Control> acc = new List<Control>();
            All(root, acc);
            foreach (Control c in acc)
            {
                CheckBox b = c as CheckBox;
                if (b == null || b.IsDisposed) continue;
                if (best == null || b.Right > best.Right) best = b;
            }
            return best;
        }

        void EnsureUI()
        {
            if (uiAdded) return;
            Form mf = Host.MainForm as Form;
            if (mf == null || mf.IsDisposed) return;
            retries++;
            CheckBox anchor = FindControl<CheckBox>(mf, "CHK_notch");
            if (anchor == null && retries < 12) return;
            if (anchor == null) anchor = FindControl<CheckBox>(mf, "CHK_can_esc");
            if (anchor == null) anchor = FindControl<CheckBox>(mf, "CHK_serial");
            if (anchor == null) anchor = FindControl<CheckBox>(mf, "CHK_net");
            if (anchor == null) anchor = FindControl<CheckBox>(mf, "CHK_ecu");
            if (anchor == null) anchor = LastCheckBox(mf);
            if (anchor == null)
            {
                if (retries < 60) return;
                try
                {
                    ToolStripMenuItem mi = new ToolStripMenuItem("输出通道");
                    mi.Click += delegate { ToggleFromMenu(); };
                    Host.FDMenuMap.Items.Add(mi);
                }
                catch { }
                uiAdded = true;
                return;
            }
            chkEntry = new CheckBox();
            chkEntry.Text = "输出通道";
            chkEntry.AutoSize = true;
            chkEntry.Name = "CHK_output";
            chkEntry.Checked = false;
            chkEntry.CheckedChanged += OnEntryChecked;
            chkEntry.ForeColor = anchor.ForeColor;
            chkEntry.BackColor = anchor.BackColor;
            chkEntry.Font = anchor.Font;
            Control parent = anchor.Parent;
            if (parent == null) return;
            parent.Controls.Add(chkEntry);
            chkEntry.BringToFront();
            int x = anchor.Right + 8;
            if (x + 96 > parent.ClientSize.Width) x = Math.Max(0, parent.ClientSize.Width - 96);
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
                ReadModel(true);
                return;
            }
            panel = BuildPanel();
            Form mf = Host.MainForm as Form;
            if (mf == null) return;
            mf.Controls.Add(panel);
            int maxH = Math.Max(400, mf.ClientSize.Height - 24);
            if (panel.Height > maxH) panel.Height = maxH;
            int x = Math.Max(0, mf.ClientSize.Width - panel.Width - 20);
            int y = Math.Max(0, mf.ClientSize.Height - panel.Height - 20);
            panel.Location = new Point(x, y);
            panel.Visible = true;
            panel.BringToFront();
            ReadModel(true);
        }

        // ───────── 面板构建 ─────────
        Panel BuildPanel()
        {
            ComputeTheme();
            Panel p = new Panel();
            p.Name = "PANEL_output";
            p.Size = new Size(PW, PH);
            p.BackColor = themeBg;
            p.ForeColor = themeFore;
            p.BorderStyle = BorderStyle.FixedSingle;

            title = new Label();
            title.Text = "输出通道显示 v1.1";
            title.Font = FONT_TITLE;
            title.Location = new Point(10, 7);
            title.Size = new Size(360, 22);
            title.BackColor = Color.Transparent;
            title.ForeColor = themeFore;
            title.MouseDown += OnDragDown;
            title.MouseMove += OnDragMove;
            title.MouseUp += OnDragUp;
            p.Controls.Add(title);

            btnClose = MakeButton(p, "关闭", PW - 72, 6, 60, 24, delegate { ClosePanel(); });

            lblModel = new Label();
            lblModel.Text = "机型：读取中…";
            lblModel.Font = FONT_LABEL;
            lblModel.Location = new Point(10, 34);
            lblModel.Size = new Size(PW - 20, 20);
            lblModel.ForeColor = themeSub;
            lblModel.BackColor = Color.Transparent;
            lblModel.MouseDown += OnDragDown;
            lblModel.MouseMove += OnDragMove;
            lblModel.MouseUp += OnDragUp;
            p.Controls.Add(lblModel);

            btnRead = MakeButton(p, "读取机型", 10, 60, 92, 25, delegate { ReadModel(true); });
            btnPause = MakeButton(p, "暂停动画", 108, 60, 92, 25, delegate
            {
                animPaused = !animPaused;
                btnPause.Text = animPaused ? "继续动画" : "暂停动画";
            });

            lblSrc = new Label();
            lblSrc.Text = "输出源：等待 SERVO_OUTPUT_RAW(36)";
            lblSrc.Font = FONT_LABEL;
            lblSrc.Location = new Point(210, 60);
            lblSrc.Size = new Size(PW - 220, 20);
            lblSrc.ForeColor = themeSub;
            lblSrc.BackColor = Color.Transparent;
            p.Controls.Add(lblSrc);

            canvas = new CanvasPanel(this);
            canvas.Location = new Point(8, 92);
            canvas.Size = new Size(PW - 16, PH - 196);
            canvas.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Bottom | AnchorStyles.Right;
            canvas.BackColor = themeBg;
            p.Controls.Add(canvas);

            lblOthers = new Label();
            lblOthers.Text = "其他输出：—";
            lblOthers.Font = FONT_LABEL;
            lblOthers.Location = new Point(10, PH - 96);
            lblOthers.Size = new Size(PW - 20, 20);
            lblOthers.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lblOthers.AutoEllipsis = true;
            lblOthers.ForeColor = themeSub;
            lblOthers.BackColor = Color.Transparent;
            p.Controls.Add(lblOthers);

            lblStatus = new Label();
            lblStatus.Text = "状态：等待参数表";
            lblStatus.Font = FONT_LABEL;
            lblStatus.Location = new Point(10, PH - 72);
            lblStatus.Size = new Size(PW - 20, 20);
            lblStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lblStatus.AutoSize = false;
            lblStatus.AutoEllipsis = true;
            lblStatus.ForeColor = themeFore;
            lblStatus.BackColor = MP_FIELD;
            p.Controls.Add(lblStatus);
            tipStatus = new ToolTip();

            Label legend = new Label();
            legend.Text = "绿=CW  蓝=CCW  紫=无偏航  黄=舵面/油门   ｜   电机编号来自官网，右下角可拖动缩放";
            legend.Font = FONT_TINY;
            legend.Location = new Point(10, PH - 48);
            legend.Size = new Size(PW - 40, 18);
            legend.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            legend.ForeColor = themeSub;
            legend.BackColor = Color.Transparent;
            p.Controls.Add(legend);

            grip = new Label();
            grip.Text = "◢";
            grip.Font = new Font("微软雅黑", 11f);
            grip.Size = new Size(18, 18);
            grip.Location = new Point(PW - 20, PH - 20);
            grip.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            grip.ForeColor = themeSub;
            grip.BackColor = Color.Transparent;
            grip.MouseDown += OnGripDown;
            grip.MouseMove += OnDragMove;
            grip.MouseUp += OnDragUp;
            p.Controls.Add(grip);

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 50;
            timer.Tick += OnTick;
            timer.Start();
            return p;
        }

        // ───────── 拖动 / 缩放 ─────────
        bool dragging, resizing;
        Point dragOff;
        Size resizeStart;

        void OnDragDown(object sender, MouseEventArgs e)
        {
            dragging = true;
            dragOff = new Point(e.X, e.Y);
        }
        void OnGripDown(object sender, MouseEventArgs e)
        {
            resizing = true;
            dragOff = new Point(e.X, e.Y);
            resizeStart = panel.Size;
        }
        void OnDragMove(object sender, MouseEventArgs e)
        {
            if (dragging && panel != null && !panel.IsDisposed)
            {
                Point pt = panel.Location;
                pt.X += e.X - dragOff.X;
                pt.Y += e.Y - dragOff.Y;
                panel.Location = pt;
            }
            else if (resizing && panel != null && !panel.IsDisposed)
            {
                Control par = panel.Parent;
                int maxW = par != null ? par.ClientSize.Width - 20 : 900;
                int maxH = par != null ? par.ClientSize.Height - 20 : 800;
                int w = Math.Max(420, Math.Min(maxW, resizeStart.Width + e.X - dragOff.X));
                int h = Math.Max(380, Math.Min(maxH, resizeStart.Height + e.Y - dragOff.Y));
                panel.Size = new Size(w, h);
            }
        }
        void OnDragUp(object sender, MouseEventArgs e)
        {
            dragging = false;
            resizing = false;
        }

        // ───────── 主题（200ms 常驻校正，这里由 50ms Timer 顺带做） ─────────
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
            themeBg = b;
            if (lum < 110)
            {
                themeFore = Color.FromArgb(236, 236, 238);
                themeSub = Color.FromArgb(186, 190, 198);
            }
            else
            {
                themeFore = Color.FromArgb(24, 24, 26);
                themeSub = Color.FromArgb(88, 88, 92);
            }
        }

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

        void ApplyTheme()
        {
            if (panel == null || panel.IsDisposed) return;
            ComputeTheme();
            panel.BackColor = themeBg;
            panel.ForeColor = themeFore;
            if (canvas != null && !canvas.IsDisposed) canvas.BackColor = themeBg;
            Color txt = themeFore;
            Label[] ls = { title, lblModel, lblSrc, lblOthers, grip };
            for (int i = 0; i < ls.Length; i++)
                if (ls[i] != null && !ls[i].IsDisposed) { ls[i].ForeColor = i == 0 ? txt : themeSub; ls[i].BackColor = Color.Transparent; }
            if (lblStatus != null && !lblStatus.IsDisposed)
            {
                lblStatus.ForeColor = txt;
                lblStatus.BackColor = MP_FIELD;
            }
            if (chkEntry != null && !chkEntry.IsDisposed)
            {
                Control par = chkEntry.Parent;
                if (par != null) { chkEntry.ForeColor = par.ForeColor; chkEntry.BackColor = par.BackColor; }
            }
            Button[] bs = { btnClose, btnRead, btnPause };
            for (int i = 0; i < bs.Length; i++) StyleButton(bs[i]);
        }

        void StyleButton(Button b)
        {
            if (b == null || b.IsDisposed) return;
            Bitmap bg = MpBtnBg();
            if (!object.ReferenceEquals(b.BackgroundImage, bg)) b.BackgroundImage = bg;
            b.BackgroundImageLayout = ImageLayout.Stretch;
            b.BackColor = MP_BTN_BOT;
            b.ForeColor = MP_BTN_TEXT;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = MP_BTN_EDGE;
        }

        Button MakeButton(Panel p, string text, int x, int y, int w, int h, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.Font = FONT_BTN;
            b.Click += onClick;
            p.Controls.Add(b);
            StyleButton(b);
            return b;
        }

        void Status(string s)
        {
            statusText = s;
            if (lblStatus == null || lblStatus.IsDisposed) return;
            lblStatus.Text = s;
            if (tipStatus != null) tipStatus.SetToolTip(lblStatus, s);
        }

        // ───────── 参数读取：判定机型 / 通道功能 ─────────
        // 与项目其它插件一致：var 推断 MAVLinkParamList，ContainsKey + (float)prms[name]
        static float GetParam(string name, float def)
        {
            try
            {
                var prms = MainV2.comPort.MAV.param;
                if (prms == null || !prms.ContainsKey(name)) return def;
                return (float)prms[name];
            }
            catch { return def; }
        }

        static int ParamCount()
        {
            try
            {
                var prms = MainV2.comPort.MAV.param;
                return prms == null ? 0 : prms.Count;
            }
            catch { return 0; }
        }

        void ReadModel(bool force)
        {
            int cnt = ParamCount();
            if (cnt == 0)
            {
                Status("参数表未下载：连上飞控并等待参数加载，或点「读取机型」");
                return;
            }
            int sig = cnt * 131
                    + (int)GetParam("FRAME_CLASS", 0) * 7
                    + (int)GetParam("FRAME_TYPE", 0)
                    + (int)GetParam("Q_ENABLE", 0) * 23
                    + (int)GetParam("Q_FRAME_CLASS", 0) * 3
                    + (int)GetParam("Q_FRAME_TYPE", 0)
                    + (int)GetParam("SERVO1_FUNCTION", 0);
            if (!force && sig == paramSig) return;
            paramSig = sig;

            frameClass = (int)GetParam("FRAME_CLASS", 0);
            frameType = (int)GetParam("FRAME_TYPE", 0);
            qEnable = (int)GetParam("Q_ENABLE", 0);
            qClass = (int)GetParam("Q_FRAME_CLASS", 0);
            qType = (int)GetParam("Q_FRAME_TYPE", 0);
            isCopter = frameClass > 0 && qEnable == 0;
            isQuadPlane = qEnable == 1 && qClass > 0;
            isPlaneLike = !isCopter;

            // 电机起转门限：ArduPilot 的 MOT_SPIN_MIN / Q_M_SPIN_MIN（默认 0.15 = 15% 怠速油门）
            string spinParam = isQuadPlane ? "Q_M_SPIN_MIN" : "MOT_SPIN_MIN";
            float sm = GetParam(spinParam, 0.15f) * 100f;
            if (sm < 5f || sm > 40f) sm = 15f;
            spinMinPct = sm;

            int fc = isQuadPlane ? qClass : frameClass;
            int ft = isQuadPlane ? qType : frameType;
            frameKey = fc + "-" + ft;
            frameName = FrameDisplayName(fc, ft);
            if (isQuadPlane) modelKind = "复合翼 QuadPlane";
            else if (isCopter) modelKind = "多旋翼 Copter";
            else modelKind = "固定翼 Plane";

            for (int i = 1; i <= 16; i++)
            {
                string s = "SERVO" + i + "_";
                func[i] = (int)GetParam(s + "FUNCTION", 0);
                pMin[i] = GetParam(s + "MIN", 1000f);
                pMax[i] = GetParam(s + "MAX", 2000f);
                pTrim[i] = GetParam(s + "TRIM", 1500f);
                if (pMax[i] <= pMin[i]) { pMin[i] = 1000f; pMax[i] = 2000f; }
            }
            BuildNodes();
            if (lblModel != null && !lblModel.IsDisposed)
                lblModel.Text = "机型：" + modelKind + " ｜ " + frameName
                    + " ｜ 机架 " + frameKey + " ｜ 已配置 " + nodes.Count + " 个图上输出";
        }

        string FrameDisplayName(int fc, int ft)
        {
            if (fc <= 0) return "由 SERVOx_FUNCTION 推断的固定翼";
            string c = fc < CLASS_NAME.Length ? CLASS_NAME[fc] : ("Class " + fc);
            string t = (ft >= 0 && ft < TYPE_NAME.Length && TYPE_NAME[ft] != "") ? TYPE_NAME[ft] : ("Type " + ft);
            M[] a;
            string svg = FRAMES.TryGetValue(fc + "-" + ft, out a) ? "" : "（官网无此图，按同类布局）";
            return c + " / " + t + svg;
        }

        static int MotorIndex(int f)
        {
            if (f >= 33 && f <= 40) return f - 32;      // Motor1..8
            if (f >= 82 && f <= 85) return f - 73;      // Motor9..12
            return 0;
        }

        static bool IsSurface(int f)
        {
            return f == 2 || f == 3 || f == 4 || f == 16 || f == 17 || f == 19 || f == 21
                || f == 24 || f == 25 || f == 26 || f == 77 || f == 78 || f == 79 || f == 80
                || f == 86 || f == 87 || f == 41 || f == 75 || f == 76 || f == 29;
        }

        static bool IsThrottle(int f)
        {
            return f == 70 || f == 73 || f == 74 || f == 81 || f == 30 || f == 67 || f == 69;
        }

        static string FuncName(int f)
        {
            if (f >= 33 && f <= 40) return "电机" + (f - 32);
            if (f >= 82 && f <= 85) return "电机" + (f - 73);
            if (f >= 51 && f <= 66) return "RCIN" + (f - 50);
            switch (f)
            {
                case 0: return "禁用";
                case 1: return "直通";
                case 2: return "襟翼";
                case 3: return "自动襟翼";
                case 4: return "副翼";
                case 6: return "云台偏航";
                case 7: return "云台俯仰";
                case 8: return "云台横滚";
                case 10: return "相机触发";
                case 16: return "左扰流板1";
                case 17: return "右扰流板1";
                case 19: return "升降舵";
                case 21: return "方向舵";
                case 24: return "左襟副翼";
                case 25: return "右襟副翼";
                case 26: return "前轮转向";
                case 29: return "起落架";
                case 30: return "发动机使能";
                case 41: return "电机倾斜";
                case 67: return "点火";
                case 69: return "启动机";
                case 70: return "油门";
                case 73: return "左油门";
                case 74: return "右油门";
                case 75: return "左倾转";
                case 76: return "右倾转";
                case 77: return "左升降副翼";
                case 78: return "右升降副翼";
                case 79: return "左V尾";
                case 80: return "右V尾";
                case 81: return "助推油门";
                case 86: return "左扰流板2";
                case 87: return "右扰流板2";
                case 88: return "绞盘";
                default: return "功能" + f;
            }
        }

        // 固定翼舵面在图上的位置（归一化，机头在上）
        static void PlanePoint(int f, int idx, out float x, out float y)
        {
            bool right = (idx % 2) == 1;   // 同功能第二个通道放右侧
            float sx = right ? 1f : -1f;
            x = 0f; y = 0f;
            switch (f)
            {
                case 4: case 24: case 25: case 2: case 3:
                case 16: case 17: case 86: case 87:
                case 77: case 78:
                    x = sx * 0.94f; y = 0.32f; break;      // 机翼后缘最外侧（避开升力电机）
                case 19: x = -0.36f; y = 0.88f; break;     // 平尾左，与方向舵水平分开
                case 21: x = 0.36f; y = 0.88f; break;      // 垂尾右
                case 79: case 80: x = sx * 0.36f; y = 0.88f; break;
                case 26: x = -0.34f; y = -0.86f; break;
                case 29: x = 0f; y = 0.46f; break;
                case 41: case 75: case 76: x = sx * 0.52f; y = -0.62f; break;
                default: x = sx * 0.94f; y = 0.32f; break;
            }
        }

        static void ThrottlePoint(int f, out float x, out float y)
        {
            if (f == 73) { x = -0.62f; y = -0.86f; }
            else if (f == 74) { x = 0.62f; y = -0.86f; }
            else if (f == 81) { x = 0f; y = 0.52f; }
            else if (f == 30 || f == 67 || f == 69) { x = -0.62f; y = 0.52f; }
            else { x = 0f; y = 0.18f; }
        }

        // ───────── 复合翼专用：参考用户给的 QuadPlane 平面布局图 ─────────
        const float QP_ARM_X = 0.32f;    // 左右电机间距的一半（左右间距中点是机身中轴）
        const float QP_ARM_Y = 0.50f;    // 前后电机间距的一半（前后间距中点是主翼面）

        // 电机严格左右镜像、前后等高：1 右前 / 2 左后 / 3 左前 / 4 右后（与官网 QUAD X 象限一致）
        static void QuadMotorPoint(int num, int total, out float x, out float y)
        {
            // 四个电机的中心点与固定翼中心点重合：前后等距、左右等距
            if (total <= 4 || num <= 4)
            {
                switch (num)
                {
                    case 1: x = QP_ARM_X; y = -QP_ARM_Y; break;
                    case 2: x = -QP_ARM_X; y = QP_ARM_Y; break;
                    case 3: x = -QP_ARM_X; y = -QP_ARM_Y; break;
                    default: x = QP_ARM_X; y = QP_ARM_Y; break;
                }
                return;
            }
            int perSide = (total + 1) / 2;
            bool left = num > perSide;
            int k = left ? num - perSide - 1 : num - 1;
            float step = perSide > 1 ? (2f * QP_ARM_Y) / (perSide - 1) : 0f;
            x = (left ? -1f : 1f) * QP_ARM_X;
            y = perSide > 1 ? -QP_ARM_Y + k * step : 0f;
        }

        // 复合翼舵面：主翼后缘 / 平尾，左右镜像，避开纵向机臂
        static void QuadPlanePoint(int f, int idx, out float x, out float y)
        {
            bool right = (idx % 2) == 1;
            float sx = right ? 1f : -1f;
            x = 0f; y = 0f;
            switch (f)
            {
                case 4: case 24: case 25: case 2: case 3:
                case 16: case 17: case 86: case 87:
                case 77: case 78:
                    x = sx * 0.82f; y = 0.10f; break;      // 主翼后缘小方块（机臂外侧）
                case 19: case 79: x = -0.24f; y = 0.92f; break;  // 平尾下方，标签不压图形
                case 21: case 80: x = 0.24f; y = 0.92f; break;
                case 26: x = 0f; y = -0.60f; break;
                case 29: x = 0f; y = 0.30f; break;
                case 41: case 75: case 76: x = sx * 0.32f; y = -QP_ARM_Y; break;
                default: x = sx * 0.82f; y = 0.10f; break;
            }
        }

        static void QuadThrottlePoint(int f, out float x, out float y)
        {
            if (f == 73) { x = -0.30f; y = -0.30f; }
            else if (f == 74) { x = 0.30f; y = -0.30f; }
            else if (f == 81) { x = 0f; y = 0.40f; }
            else if (f == 30 || f == 67 || f == 69) { x = -0.26f; y = 0.40f; }
            else { x = 0f; y = 0.18f; }
        }

        static bool IsWingSurface(int f)
        {
            switch (f)
            {
                case 4: case 24: case 25: case 2: case 3:
                case 16: case 17: case 86: case 87: case 77: case 78: return true;
                default: return false;
            }
        }

        void BuildNodes()
        {
            nodes.Clear();
            others.Clear();
            M[] layout = null;
            if (frameClass > 0 || isQuadPlane)
            {
                if (!FRAMES.TryGetValue(frameKey, out layout))
                {
                    M[] tmp;
                    if (FRAMES.TryGetValue(frameKey.Split('-')[0] + "-1", out tmp)) layout = tmp;
                    else if (FRAMES.TryGetValue(frameKey.Split('-')[0] + "-0", out tmp)) layout = tmp;
                }
            }
            int nMotor = 0;
            for (int i = 1; i <= 16; i++) if (MotorIndex(func[i]) > 0) nMotor++;
            if (layout == null && nMotor > 0)
            {
                layout = new M[nMotor];
                for (int k = 0; k < nMotor; k++)
                {
                    double a = -Math.PI / 2 + k * 2 * Math.PI / nMotor;
                    layout[k] = new M(k + 1, (float)Math.Cos(a), (float)Math.Sin(a),
                        (k % 2 == 0) ? -1 : 1, 0, 0);
                }
            }
            Dictionary<int, int> seen = new Dictionary<int, int>();
            for (int ch = 1; ch <= 16; ch++)
            {
                int f = func[ch];
                if (f == 0) continue;
                int mi = MotorIndex(f);
                if (mi > 0 && layout != null)
                {
                    M hit = new M(mi, 0f, 0f, 0, 0, 0);
                    bool found = false;
                    for (int k = 0; k < layout.Length; k++)
                        if (layout[k].Num == mi) { hit = layout[k]; found = true; break; }
                    if (!found && mi - 1 < layout.Length) hit = layout[mi - 1];
                    Node n = new Node();
                    n.Ch = ch; n.Func = f; n.Kind = 0; n.Num = mi;
                    n.Dir = hit.Dir; n.Layer = hit.Layer;
                    if (isQuadPlane)
                    {
                        // 复合翼：按参考图，升力电机固定在两条纵向机臂的前后端（左右镜像、前后等高）
                        QuadMotorPoint(mi, nMotor, out n.X, out n.Y);
                    }
                    else { n.X = hit.X; n.Y = hit.Y; }
                    n.Label = FuncName(f);
                    nodes.Add(n);
                }
                else if (IsSurface(f))
                {
                    int idx = seen.ContainsKey(f) ? seen[f] : 0;
                    seen[f] = idx + 1;
                    float x, y;
                    if (isQuadPlane) QuadPlanePoint(f, idx, out x, out y);
                    else PlanePoint(f, idx, out x, out y);
                    Node n = new Node();
                    n.Ch = ch; n.Func = f; n.Kind = 1; n.Num = 0;
                    n.X = x; n.Y = y; n.Label = FuncName(f);
                    nodes.Add(n);
                }
                else if (IsThrottle(f))
                {
                    float x, y;
                    if (isQuadPlane) QuadThrottlePoint(f, out x, out y);
                    else ThrottlePoint(f, out x, out y);
                    Node n = new Node();
                    n.Ch = ch; n.Func = f; n.Kind = 2; n.Num = 0;
                    n.X = x; n.Y = y; n.Label = FuncName(f);
                    nodes.Add(n);
                }
                else
                {
                    others.Add("CH" + ch + " " + FuncName(f));
                }
            }
            // 参考布局：副翼/襟副翼等机翼舵面左右对称显示；只有单侧通道时补一个镜像节点
            List<Node> mirror = new List<Node>();
            for (int i = 0; i < nodes.Count; i++)
            {
                Node n = nodes[i];
                if (n.Kind != 1 || n.Ch == 0 || !IsWingSurface(n.Func)) continue;
                bool has = false;
                for (int j = 0; j < nodes.Count; j++)
                    if (nodes[j].Kind == 1 && nodes[j].Func == n.Func
                        && Math.Abs(nodes[j].X + n.X) < 0.02f) { has = true; break; }
                if (!has)
                {
                    Node m = new Node();
                    m.Ch = 0; m.Func = n.Func; m.Kind = 1; m.Num = 0;
                    m.X = -n.X; m.Y = n.Y; m.Label = n.Label;
                    mirror.Add(m);
                }
            }
            nodes.AddRange(mirror);
            if (lblOthers != null && !lblOthers.IsDisposed)
            {
                string s = others.Count == 0 ? "其他输出：无" : "其他输出：" + string.Join(" ｜ ", others.ToArray());
                lblOthers.Text = s;
                if (tipStatus != null) tipStatus.SetToolTip(lblOthers, s);
            }
        }

        // ───────── 输出量：UI 线程合并两个数据源 ─────────
        static object GetMember(object o, string name)
        {
            if (o == null) return null;
            Type t = o.GetType();
            FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (f != null) return f.GetValue(o);
            PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (p != null) { try { return p.GetValue(o, null); } catch { } }
            return null;
        }

        static bool ReadArmed()
        {
            try
            {
                object cs = GetMember(MainV2.comPort.MAV, "cs");
                if (cs == null) return false;
                object a = GetMember(cs, "armed");
                if (a == null) a = GetMember(cs, "motor_armed");
                return Convert.ToBoolean(a);
            }
            catch { return false; }
        }

        void RefreshOutputs()
        {
            ushort[] snap = servoSnap;
            // 1) 先用 MAVLink 消息值打底
            for (int i = 1; i <= 16; i++) outVal[i] = snap != null ? snap[i] : 0f;
            // 2) MP 的 cs.chNout 已按 port/bank 正确映射，优先覆盖
            try
            {
                object mav = MainV2.comPort.MAV;
                if (mav != null)
                {
                    if (csObj == null) csObj = GetMember(mav, "cs");
                    if (csObj != null)
                    {
                        armed = ReadArmed();
                        if (csMembers == null)
                        {
                            csMembers = new MemberInfo[17];
                            Type t = csObj.GetType();
                            for (int i = 1; i <= 16; i++)
                            {
                                string nm = "ch" + i + "out";
                                FieldInfo fi = t.GetField(nm, BindingFlags.Public | BindingFlags.Instance);
                                csMembers[i] = fi != null ? (MemberInfo)fi
                                    : (MemberInfo)t.GetProperty(nm, BindingFlags.Public | BindingFlags.Instance);
                            }
                        }
                        for (int i = 1; i <= 16; i++)
                        {
                            MemberInfo mi = csMembers[i];
                            if (mi == null) continue;
                            object v = (mi is FieldInfo)
                                ? ((FieldInfo)mi).GetValue(csObj)
                                : ((PropertyInfo)mi).GetValue(csObj, null);
                            float fv = Convert.ToSingle(v);
                            if (fv > 0f) outVal[i] = fv;
                        }
                    }
                }
            }
            catch { }
        }

        float Pct(int ch, float pwm)
        {
            if (pwm <= 0f) return 0f;
            float span = pMax[ch] - pMin[ch];
            if (span <= 1f) return 0f;          // 参数未读时不除零，也不显示误导百分比
            float v = (pwm - pMin[ch]) / span * 100f;
            if (v < 0f) v = 0f;
            if (v > 100f) v = 100f;
            return v;
        }

        // 电机/油门桨是否起转：解锁 + 输出量达到怠速油门；未达到则桨叶静止变暗
        bool IsSpinning(int ch, float pwm)
        {
            return armed && Pct(ch, pwm) >= spinMinPct;
        }

        // ───────── Timer：动画 + 主题 + 参数/输出刷新 ─────────
        void OnTick(object sender, EventArgs e)
        {
            try
            {
                ticks++;
                if (!animPaused) anim += 0.20f;
                if ((ticks % 4) == 0) ApplyTheme();
                if ((ticks % 20) == 0) ReadModel(false);
                RefreshOutputs();
                if (!animPaused && armed)
                {
                    for (int i = 1; i <= 16; i++)
                    {
                        float v = Pct(i, outVal[i]);
                        if (v < spinMinPct) continue;          // 未到怠速油门：不推进，桨叶静止
                        spin[i] += v / 100f * SPIN_K;          // 角速度与输入量成线性（无常数项）
                    }
                }
                if ((ticks % 10) == 0)
                {
                    string src = (Environment.TickCount - lastPktMs) < 5000
                        ? "SERVO_OUTPUT_RAW(36) 已收到 " + pktCount + " 包"
                        : "SERVO_OUTPUT_RAW 未刷新（用 MP 状态备用值）";
                    if (lblSrc != null && !lblSrc.IsDisposed) lblSrc.Text = "输出源：" + src;
                    Status("状态：机型 " + modelKind + " / " + frameName + " ｜ " + src
                        + " ｜ 图上 " + nodes.Count + " 路 ｜ 点击「读取机型」可重扫参数");
                }
                if (canvas != null && !canvas.IsDisposed) canvas.Invalidate();
            }
            catch { }
        }

        // ───────── 绘图 ─────────
        class CanvasPanel : Panel
        {
            readonly ZhOutputPlugin owner;
            public CanvasPanel(ZhOutputPlugin o)
            {
                owner = o;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                try { owner.Draw(e.Graphics, ClientSize); }
                catch { try { e.Graphics.Clear(owner.themeBg); } catch { } }
            }
        }

        static Color Mix(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f; if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        static void Text(Graphics g, string s, Font f, Color c, float x, float y, bool center)
        {
            SizeF sz = g.MeasureString(s, f);
            if (center) x -= sz.Width / 2f;
            using (SolidBrush br = new SolidBrush(c)) g.DrawString(s, f, br, x, y);
        }

        void Draw(Graphics g, Size sz)
        {
            g.Clear(themeBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int w = sz.Width, h = sz.Height;
            if (w < 100 || h < 100) return;
            float R = Math.Min(w * 0.42f, h * 0.38f);
            float cx = w / 2f, cy = h / 2f - 4f;
            // 复合翼用独立的横/纵尺度，才能像参考图一样机身画满、机翼横展、四电机对称
            float RX = isQuadPlane ? w * 0.42f : R;
            float RY = isQuadPlane ? h * 0.44f : R;

            if (isQuadPlane) DrawQuadPlaneFrame(g, cx, cy, RX, RY);
            else if (isPlaneLike) DrawPlaneOutline(g, cx, cy, R, Color.Empty, Color.Empty);
            else DrawCopterFrame(g, cx, cy, R);

            // 节点：旋向虚线弧 / 桨叶 / 舵面 / 油门 + 朝外的一行输出量标签
            for (int i = 0; i < nodes.Count; i++)
            {
                Node n = nodes[i];
                float pwm = outVal[n.Ch];
                float pct = Pct(n.Ch, pwm);
                float sc = (n.Kind == 0 && !isQuadPlane) ? 0.73f : 1f;
                float x = cx + n.X * RX * sc, y = cy + n.Y * RY * sc;
                if (n.Kind == 0)
                {
                    if (n.Layer == 1 && !isQuadPlane) { x += R * 0.10f; y += R * 0.10f; }
                    if (isQuadPlane) DrawQuadMotor(g, x, y, RX, RY, cy, n, pwm, pct);
                    else DrawMotor(g, x, y, R * 0.43f, cy, n, pwm, pct);
                }
                else if (n.Kind == 1) DrawServo(g, x, y, RY * 0.08f, cy, n, pwm, pct);
                else DrawThrottle(g, x, y, RY * 0.09f, cy, n, pwm, pct);
            }
        }

        void NodeText(Graphics g, float x, float y, float r, float cy, string s, Color c)
        {
            bool up = y < cy;
            float ty = up ? y - r - 18f : y + r + 3f;
            Text(g, s, FONT_TINY, c, x, ty, true);
        }

        void DrawCopterBody(Graphics g, float cx, float cy, float R, Color faint)
        {
            float s = R * 0.14f;
            using (SolidBrush br = new SolidBrush(C_HUB))
                g.FillRectangle(br, cx - s, cy - s, s * 2f, s * 2f);
            using (SolidBrush br = new SolidBrush(C_BODY_EDGE))
                g.FillPolygon(br, new PointF[] {
                    new PointF(cx, cy - s * 2.4f), new PointF(cx - s * 0.55f, cy - s * 1.1f),
                    new PointF(cx + s * 0.55f, cy - s * 1.1f) });
        }

        void DrawPlaneOutline(Graphics g, float cx, float cy, float R, Color faint, Color mid)
        {
            bool flyingWing = false, vtail = false;
            for (int i = 1; i <= 16; i++)
            {
                if (func[i] == 77 || func[i] == 78) flyingWing = true;
                if (func[i] == 79 || func[i] == 80) vtail = true;
            }
            using (SolidBrush br = new SolidBrush(C_BODY))
            using (Pen p = new Pen(C_BODY_EDGE, 1.6f))
            {
                p.DashStyle = DashStyle.Dot;          // 参考图的点状亮蓝描边
                PointF[] body = {
                    new PointF(cx, cy - R * 1.02f), new PointF(cx + R * 0.10f, cy - R * 0.72f),
                    new PointF(cx + R * 0.12f, cy + R * 0.52f), new PointF(cx, cy + R * 0.86f),
                    new PointF(cx - R * 0.12f, cy + R * 0.52f), new PointF(cx - R * 0.10f, cy - R * 0.72f) };
                g.FillPolygon(br, body); g.DrawPolygon(p, body);
                if (flyingWing)
                {
                    PointF[] wing = {
                        new PointF(cx, cy - R * 0.98f), new PointF(cx + R * 1.00f, cy + R * 0.48f),
                        new PointF(cx, cy + R * 0.16f), new PointF(cx - R * 1.00f, cy + R * 0.48f) };
                    g.FillPolygon(br, wing); g.DrawPolygon(p, wing);
                }
                else
                {
                    PointF[] wl = {
                        new PointF(cx - R * 0.10f, cy - R * 0.12f), new PointF(cx - R * 0.98f, cy + R * 0.10f),
                        new PointF(cx - R * 0.94f, cy + R * 0.28f), new PointF(cx - R * 0.10f, cy + R * 0.18f) };
                    PointF[] wr = {
                        new PointF(cx + R * 0.10f, cy - R * 0.12f), new PointF(cx + R * 0.98f, cy + R * 0.10f),
                        new PointF(cx + R * 0.94f, cy + R * 0.28f), new PointF(cx + R * 0.10f, cy + R * 0.18f) };
                    g.FillPolygon(br, wl); g.DrawPolygon(p, wl);
                    g.FillPolygon(br, wr); g.DrawPolygon(p, wr);
                    if (vtail)
                    {
                        PointF[] vl = { new PointF(cx, cy + R * 0.55f), new PointF(cx - R * 0.48f, cy + R * 0.98f),
                            new PointF(cx - R * 0.40f, cy + R * 0.98f), new PointF(cx, cy + R * 0.70f) };
                        PointF[] vr = { new PointF(cx, cy + R * 0.55f), new PointF(cx + R * 0.48f, cy + R * 0.98f),
                            new PointF(cx + R * 0.40f, cy + R * 0.98f), new PointF(cx, cy + R * 0.70f) };
                        g.FillPolygon(br, vl); g.DrawPolygon(p, vl);
                        g.FillPolygon(br, vr); g.DrawPolygon(p, vr);
                    }
                    else
                    {
                        PointF[] tl = { new PointF(cx - R * 0.44f, cy + R * 0.70f), new PointF(cx - R * 0.10f, cy + R * 0.64f),
                            new PointF(cx - R * 0.10f, cy + R * 0.84f), new PointF(cx - R * 0.44f, cy + R * 0.88f) };
                        PointF[] tr = { new PointF(cx + R * 0.44f, cy + R * 0.70f), new PointF(cx + R * 0.10f, cy + R * 0.64f),
                            new PointF(cx + R * 0.10f, cy + R * 0.84f), new PointF(cx + R * 0.44f, cy + R * 0.88f) };
                        g.FillPolygon(br, tl); g.DrawPolygon(p, tl);
                        g.FillPolygon(br, tr); g.DrawPolygon(p, tr);
                        g.DrawLine(p, cx, cy + R * 0.42f, cx, cy + R * 0.94f);
                    }
                }
                float s = R * 0.085f;
                using (SolidBrush hb = new SolidBrush(C_HUB))
                    g.FillRectangle(hb, cx - s, cy - s, s * 2f, s * 2f);
            }
        }

        // 多旋翼：照 MP 机架类型页构型图原图 —— 蓝色实心机臂 + 亮蓝点描边 + 绿色中心块 +
        // 绿/蓝虚线旋向圈 + 黄色同心桨叶弧；电机上只额外叠加螺旋桨旋转动画（DrawMotor）
        // 多旋翼：严格照 MP「机架类型」页构型图原图 —— 绿色五边形中心块（亮蓝点描边）、
        // 绿色细机臂连到电机圆心、绿(CW)/蓝(CCW) 点状虚线圆 + 中心绿点；无黄弧、无文字
        void DrawCopterFrame(Graphics g, float cx, float cy, float R)
        {
            // 原图实测比例（以四电机中心间距为 1）：圈直径 0.59、中心块 0.26×0.44、
            // 机臂线宽 0.022、圈线宽 0.026、中心点直径 0.11。画布中心间距 2*R*0.73 ≈ 230px
            float r = R * 0.43f;
            using (Pen arm = new Pen(C_HUB, 8f))
            using (Pen edge = new Pen(C_BODY_EDGE, 3f))
            {
                edge.DashStyle = DashStyle.Dot;
                for (int i = 0; i < nodes.Count; i++)
                {
                    Node n = nodes[i];
                    if (n.Kind != 0) continue;
                    float x = cx + n.X * R * 0.73f, y = cy + n.Y * R * 0.73f;
                    g.DrawLine(arm, cx, cy, x, y);
                }
                float s = R * 0.38f;
                PointF[] hub = {
                    new PointF(cx, cy - s * 0.84f),
                    new PointF(cx + s * 0.50f, cy - s * 0.34f),
                    new PointF(cx + s * 0.50f, cy + s * 0.84f),
                    new PointF(cx - s * 0.50f, cy + s * 0.84f),
                    new PointF(cx - s * 0.50f, cy - s * 0.34f) };
                using (SolidBrush hb = new SolidBrush(C_HUB))
                    g.FillPolygon(hb, hub);
                g.DrawPolygon(edge, hub);
                // 中心块内显示飞控型号
                Text(g, "ZeroOne", FONT_TINY, MP_BTN_TEXT, cx, cy - s * 0.10f, true);
                Text(g, "X6", FONT_TINY, MP_BTN_TEXT, cx, cy + s * 0.12f, true);
                for (int i = 0; i < nodes.Count; i++)
                {
                    Node n = nodes[i];
                    if (n.Kind != 0) continue;
                    float x = cx + n.X * R * 0.73f, y = cy + n.Y * R * 0.73f;
                    Color dc = n.Dir > 0 ? C_CW : (n.Dir < 0 ? C_CCW : C_NYT);
                    // 旋向圈照 MP 机架类型页：两段粗圆弧 + 末端大三角箭头尖（对角缺口）
                    float dir = n.Dir >= 0 ? 1f : -1f;
                    float arcW = r * 0.12f;
                    using (Pen arcPen = new Pen(dc, arcW))
                    using (SolidBrush ab = new SolidBrush(dc))
                    {
                        for (int k = 0; k < 2; k++)
                        {
                            float st = 10f + k * 180f;
                            float sw = 168f;
                            g.DrawArc(arcPen, x - r, y - r, r * 2f, r * 2f, st, sw);
                            // CW 尖在弧末端（顺时针），CCW 尖在弧起点（逆时针）
                            float aa = dir > 0 ? st + sw : st;
                            float ar = aa * 3.14159265f / 180f;
                            float ca = (float)Math.Cos(ar), sa = (float)Math.Sin(ar);
                            float tx = dir * -sa, ty = dir * ca;
                            float nx = -ty, ny = tx;
                            float px = x + r * ca, py = y + r * sa;
                            float HL = r * 0.30f, HW = r * 0.17f;
                            PointF[] tri = {
                                new PointF(px + tx * HL * 0.6f, py + ty * HL * 0.6f),
                                new PointF(px - tx * HL * 0.4f + nx * HW, py - ty * HL * 0.4f + ny * HW),
                                new PointF(px - tx * HL * 0.4f - nx * HW, py - ty * HL * 0.4f - ny * HW) };
                            g.FillPolygon(ab, tri);
                        }
                    }
                    using (SolidBrush hb = new SolidBrush(C_HUB))
                        g.FillEllipse(hb, x - r * 0.20f, y - r * 0.20f, r * 0.40f, r * 0.40f);
                    g.DrawEllipse(edge, x - r * 0.20f, y - r * 0.20f, r * 0.40f, r * 0.40f);
                }
            }
        }

        // 复合翼：只参考用户给的 QuadPlane 平面图的「布局」（机身/主翼/平尾/两条纵向机臂/对称四电机），
        // 视觉仍是 MP 构型图风格：蓝色实心剪影 + 亮蓝点描边 + 绿色中心块
        void DrawQuadPlaneFrame(Graphics g, float cx, float cy, float RX, float RY)
        {
            using (SolidBrush body = new SolidBrush(C_BODY))
            using (Pen edge = new Pen(C_BODY_EDGE, 1.6f))
            using (Pen arm = new Pen(C_BODY_EDGE, 3f))
            using (Pen link = new Pen(C_BODY_EDGE, 1.2f))
            {
                edge.DashStyle = DashStyle.Dot;
                for (int s = -1; s <= 1; s += 2)
                {
                    // 主翼横梁：以固定翼中心点为中点（前后电机间距的中间），贯穿机身
                    PointF[] wing = {
                        new PointF(cx, cy - RY * 0.06f),
                        new PointF(cx + s * RX * 0.96f, cy - RY * 0.05f),
                        new PointF(cx + s * RX * 0.98f, cy),
                        new PointF(cx + s * RX * 0.96f, cy + RY * 0.06f),
                        new PointF(cx, cy + RY * 0.06f) };
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        gp.AddLine(wing[0], wing[1]);
                        gp.AddCurve(new PointF[] { wing[1],
                            new PointF(cx + s * RX * 1.00f, cy), wing[3] });
                        gp.AddLine(wing[3], wing[4]);
                        gp.AddLine(wing[4], wing[0]);
                        g.FillPath(body, gp);
                        g.DrawPath(edge, gp);
                    }
                    for (int k = 0; k < 2; k++)
                    {
                        float bx = cx + s * RX * (0.60f + k * 0.22f);
                        float bw = RX * 0.10f, bh = RY * 0.06f;
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(120, C_SERVO.R, C_SERVO.G, C_SERVO.B)))
                            g.FillRectangle(sb, bx - bw * 0.5f, cy + RY * 0.01f, bw, bh);
                        g.DrawRectangle(edge, bx - bw * 0.5f, cy + RY * 0.01f, bw, bh);
                    }
                    // 平尾：在两条纵向机臂之间、后排电机下方
                    PointF[] tail = {
                        new PointF(cx + s * RX * 0.03f, cy + RY * 0.78f),
                        new PointF(cx + s * RX * 0.35f, cy + RY * 0.78f),
                        new PointF(cx + s * RX * 0.35f, cy + RY * 0.86f),
                        new PointF(cx + s * RX * 0.03f, cy + RY * 0.86f) };
                    g.FillPolygon(body, tail);
                    g.DrawPolygon(edge, tail);
                    for (int k = 0; k < 2; k++)
                    {
                        float bx = cx + s * RX * (0.10f + k * 0.14f);
                        float bw = RX * 0.08f, bh = RY * 0.05f;
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(120, C_SERVO.R, C_SERVO.G, C_SERVO.B)))
                            g.FillRectangle(sb, bx - bw * 0.5f, cy + RY * 0.80f, bw, bh);
                        g.DrawRectangle(edge, bx - bw * 0.5f, cy + RY * 0.80f, bw, bh);
                    }
                    // 纵向机臂：前排电机 -> 后排电机，再细线延伸到平尾
                    float ax = cx + s * RX * QP_ARM_X;
                    g.DrawLine(arm, ax, cy - RY * QP_ARM_Y, ax, cy + RY * QP_ARM_Y);
                    g.DrawLine(link, ax, cy + RY * QP_ARM_Y, ax, cy + RY * 0.83f);
                }
                // 机身椭圆最后画，压在机翼横梁上；左右电机间距的中点就是机身中轴
                g.FillEllipse(body, cx - RX * 0.08f, cy - RY * 0.80f, RX * 0.16f, RY * 0.80f);
                g.DrawEllipse(edge, cx - RX * 0.08f, cy - RY * 0.80f, RX * 0.16f, RY * 0.80f);
                // 机身中轴延伸到油门螺旋桨，使桨与机身相连
                g.DrawLine(link, cx, cy, cx, cy + RY * 0.18f);
                using (SolidBrush hb = new SolidBrush(C_HUB))
                    g.FillRectangle(hb, cx - RX * 0.035f, cy - RY * 0.035f, RX * 0.07f, RY * 0.07f);
            }
        }

        // 复合翼电机：仍是 MP 构型图风格（蓝底圆 + 绿/蓝虚线旋向弧 + 黄色旋转弧 + 绿中心块），
        // 只有「位置」按参考布局对称摆放到两条纵向机臂端点
        void DrawQuadMotor(Graphics g, float x, float y, float RX, float RY, float cy,
            Node n, float pwm, float pct)
        {
            float r = RX * 0.115f;
            Color dirC = n.Dir > 0 ? C_CW : (n.Dir < 0 ? C_CCW : C_NYT);
            bool alive = IsSpinning(n.Ch, pwm);
            using (SolidBrush br = new SolidBrush(Color.FromArgb(46, C_BODY.R, C_BODY.G, C_BODY.B)))
                g.FillEllipse(br, x - r, y - r, r * 2f, r * 2f);
            using (Pen p = new Pen(dirC, 2.8f))
            {
                p.DashStyle = DashStyle.Dash;
                g.DrawEllipse(p, x - r, y - r, r * 2f, r * 2f);
            }
            float ang = (spin[n.Ch] * (n.Dir >= 0 ? 1f : -1f) * 57.3f + n.Num * 40f) % 360f;
            // CCW 蓝、CW 绿、NYT 紫；未解锁变暗
            DrawBlade(g, x, y, r, ang,
                Color.FromArgb(alive ? 220 : 60, dirC.R, dirC.G, dirC.B));
            using (SolidBrush br = new SolidBrush(C_HUB))
                g.FillEllipse(br, x - r * 0.20f, y - r * 0.20f, r * 0.40f, r * 0.40f);
            Text(g, n.Num.ToString(), FONT_TINY, MP_BTN_TEXT, x, y - 6f, true);
            float ox = x + (n.X >= 0 ? 1f : -1f) * RX * 0.34f;
            string s = "CH" + n.Ch + " " + (pwm > 0f ? ((int)pwm + "·" + pct.ToString("0") + "%") : "—");
            NodeText(g, ox, y, RX * 0.06f, cy, s, alive ? MP_BTN_TOP : themeSub);
        }

        // 两片柳叶形螺旋桨，随输出旋转；未解锁时静止变暗
        // 第一版螺旋桨造型：两片细长椭圆，整体落在电机虚线圈内，随输出旋转
        void DrawBlade(Graphics g, float x, float y, float r, float ang, Color c)
        {
            System.Drawing.Drawing2D.GraphicsState st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(ang);
            using (SolidBrush br = new SolidBrush(c))
                g.FillEllipse(br, -r * 0.86f, -r * 0.11f, r * 1.72f, r * 0.22f);
            g.Restore(st);
        }

        void DrawMotor(Graphics g, float x, float y, float r, float cy, Node n, float pwm, float pct)
        {
            Color dirC = n.Dir > 0 ? C_CW : (n.Dir < 0 ? C_CCW : C_NYT);
            bool alive = IsSpinning(n.Ch, pwm);
            float ang = (spin[n.Ch] * (n.Dir >= 0 ? 1f : -1f) * 57.3f + n.Num * 40f) % 360f;
            // 原图上唯一的新增元素：电机螺旋桨旋转动画（CCW 蓝 / CW 绿 / NYT 紫）
            DrawBlade(g, x, y, r, ang,
                Color.FromArgb(alive ? 220 : 60, dirC.R, dirC.G, dirC.B));
            string s = "CH" + n.Ch + (n.Layer == 1 ? "下 " : " ")
                + (pwm > 0f ? ((int)pwm + "·" + pct.ToString("0") + "%") : "—");
            NodeText(g, x, y, r, cy, s, alive ? MP_BTN_TOP : themeSub);
        }

        void DrawServo(Graphics g, float x, float y, float r, float cy, Node n, float pwm, float pct)
        {
            bool alive = pwm > 0f;
            float def = 0f;
            float span = (pMax[n.Ch] - pMin[n.Ch]) * 0.5f;
            if (alive && span > 1f)
            {
                def = (pwm - pTrim[n.Ch]) / span;
                if (def < -1f) def = -1f; if (def > 1f) def = 1f;
                if (!animPaused) def += (float)Math.Sin(anim + n.Ch) * 0.04f;
            }
            using (SolidBrush br = new SolidBrush(Color.FromArgb(alive ? 230 : 90, C_SERVO.R, C_SERVO.G, C_SERVO.B)))
                g.FillEllipse(br, x - r * 0.55f, y - r * 0.55f, r * 1.1f, r * 1.1f);
            // 舵面绕铰链摆动
            System.Drawing.Drawing2D.GraphicsState st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(def * 30f);
            using (SolidBrush br = new SolidBrush(alive ? C_SERVO : Color.FromArgb(110, themeFore.R, themeFore.G, themeFore.B)))
                g.FillRectangle(br, -r * 1.6f, -r * 0.18f, r * 3.2f, r * 0.36f);
            g.Restore(st);
            if (n.Ch > 0)
            {
                string s = "CH" + n.Ch + " " + n.Label + " "
                    + (pwm > 0f ? ((int)pwm + "·" + pct.ToString("0") + "%") : "—");
                NodeText(g, x, y, r, cy, s, alive ? MP_BTN_TOP : themeSub);
            }
        }

        void DrawThrottle(Graphics g, float x, float y, float r, float cy, Node n, float pwm, float pct)
        {
            bool alive = IsSpinning(n.Ch, pwm);
            float ang = (spin[n.Ch] * 57.3f * THROT_SPIN_MULT + n.Ch * 30f) % 360f;
            using (SolidBrush br = new SolidBrush(Color.FromArgb(46, C_BODY.R, C_BODY.G, C_BODY.B)))
                g.FillEllipse(br, x - r, y - r, r * 2f, r * 2f);
            DrawBlade(g, x, y, r, ang,
                Color.FromArgb(alive ? 220 : 60, C_PROP.R, C_PROP.G, C_PROP.B));
            using (SolidBrush hb = new SolidBrush(alive ? C_HUB : C_SERVO))
                g.FillEllipse(hb, x - r * 0.24f, y - r * 0.24f, r * 0.48f, r * 0.48f);
            string s = "CH" + n.Ch + " " + n.Label + " "
                + (pwm > 0f ? ((int)pwm + "·" + pct.ToString("0") + "%") : "—");
            NodeText(g, x, y, r, cy, s, alive ? MP_BTN_TOP : themeSub);
        }

    }
}
