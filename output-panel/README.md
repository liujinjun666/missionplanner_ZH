# 输出通道显示控件（zh-output.cs v1.0）

读取飞控参数判断机型 → 画出对应框架图 → 在图上每个电机 / 舵面位置显示该通道的实时输出量，
并叠加运转动图（螺旋桨旋转、舵面偏转、油门推力条）。**只读，不写任何飞控参数。**

## 机型判定（全部读参数，不猜）

| 参数 | 判定 | 画什么 |
|---|---|---|
| `FRAME_CLASS` / `FRAME_TYPE` | Copter 多旋翼 | 官网电机顺序图（机臂 + 电机） |
| `Q_ENABLE=1` + `Q_FRAME_CLASS` / `Q_FRAME_TYPE` | QuadPlane 复合翼 | 固定翼轮廓 + VTOL 电机（两者同图） |
| 以上都没有 | Plane 固定翼 | 固定翼轮廓，舵面位置按 `SERVOx_FUNCTION` 推断 |
| `SERVO1_FUNCTION` … `SERVO16_FUNCTION` | 通道功能 | 决定每个节点画在图上的哪个位置 |
| `SERVOn_MIN` / `MAX` / `TRIM` | 行程 | PWM → 百分比 / 舵面偏角换算 |

固定翼轮廓按功能组合自动切换：有 `77/78` 升降副翼 → 飞翼；有 `79/80` V 尾 → V 尾；否则常规四通道。
这对应 ArduPilot 官方 `servo-functions` 的默认 1 副翼 / 2 升降 / 3 油门 / 4 方向。

## 框架图数据来源（参考 ArduPilot 官网）

- 官方电机顺序图页面：<https://ardupilot.org/copter/docs/connect-escs-and-motors.html>
- 直接解析该页 **45 个官方 SVG**（`m_<class>_<type>_*.svg`）里的 `<use>` 电机坐标、
  `CW/CCW/NYT` 颜色与红色编号，归一化后固化成 `FRAMES` 表。
- 表覆盖 `FRAME_CLASS` 1/2/3/4/5/7/10/12/14/17 与 `FRAME_TYPE` 0…18，
  即 Quad / Hexa / Octa / OctaQuad(X8) / Y6 / Tri / Bicopter / DodecaHexa / Deca / Corotating X。
- 配色沿用官网：**绿色 = CW 顺时针，蓝色 = CCW 逆时针，紫色 = NYT 无偏航**；
  X8 同轴双电机按「上层 / 下层」分圈并略偏移，避免重叠。
- Tricopter 的尾倾转舵机（官网编号 7）也作为舵机节点画在图上。
- 查不到对应机架图时回退同类布局（`class-1` → `class-0`），再不行按电机数均匀环形排布。
- QuadPlane 电机顺序与 Copter 相同，但官方默认从输出 5 开始；本控件以
  `SERVOx_FUNCTION` 实际映射为准，不假设通道号。

复合翼 / 固定翼的机身轮廓（机头朝上、主翼、平尾、垂尾 / V 尾 / 飞翼三角翼）参考
官方 `guide-four-channel-plane` / `guide-elevon-plane` / `guide-vtail-plane` 的结构自绘，
因为官网没有提供可解析的固定翼 SVG 框架图。

### 构型图风格（v1.0 最新，参考 MP「机架类型」页图标）

用户给的参考图是 MP 机架类型页那种构型图，不是自绘飞机轮廓 + 紫色机臂 + 普通节点圈：

| 元素 | 配色 / 画法 |
|---|---|
| 机身 / 多旋翼中心剪影 | 蓝色实心 `C_BODY (28,126,205)` + 亮蓝**点状**描边 `C_BODY_EDGE (96,192,255)` |
| 中心 hub 方块、电机圆心 | 绿色 `C_HUB (150,194,35)` |
| 旋向弧 | 绿 CW / 蓝 CCW / 紫 NYT，`DashStyle.Dash` 虚线弧 |
| 桨叶 / 旋转弧 | 黄色 `C_PROP (240,214,90)` 两片同心弧 |
| 机臂 | 细亮蓝线，**只在纯多旋翼画**；复合翼升力电机在机翼上，不拉中心对角线 |

画布里不画坐标轴、十字线、参考椭圆、图例文字、前/FRONT 说明；节点标签一律朝
**远离画布中心**的方向摆放且只有一行。MP 自带的 `APMotorLayout.json`（63,380 字节）
是这套构型图 / 电机矩阵的实际数据源，本控件暂用源码内固化的 45 条 `FRAMES` 表。

## 输出量

- 主数据源：MAVLink `SERVO_OUTPUT_RAW`(36) 的 `servo1_raw` … `servo16_raw`。
  按 `port` 字段处理 bank：`port=0` → MAIN 1…8，`port=1` → AUX 9…16（有 IOMCU 的板子分两条发）。
- 备用 / 优先校正：`MainV2.comPort.MAV.cs` 的 `ch1out` … `ch16out`（MP 自己已按 bank 映射好）。
- 每个节点显示：`CHn` + 功能名 + PWM 值 + 百分比（按 `SERVOn_MIN/MAX` 换算）。
  未收到输出时显示「—」，参数未下载时不显示误导百分比。
- 收包线程只写缓存，`ushort[]` 整体替换；50ms Timer 在 UI 线程合并两源、批量上屏。

## 运转动图

- **电机**：黄色同心旋转弧随该通道输出量加速转动，方向按官网 CW/CCW；无输出时弧线变暗。
- **舵面**：按 `(PWM-TRIM)/(半行程)` 偏转 ±30°，叠加轻微伺服摆动。
- **油门 / 发动机**：推力条随输出量伸缩。
- 「暂停动画」按钮可冻结；输出值本身仍继续刷新。

## 部署

1. 在对话里直接点 `一键部署zh-output插件.bat` 文件卡片 → UAC 点「是」。
2. 核对打印的 **目标 63,596 字节** 与源码一致（不一致说明没拷成功）。
3. 完全退出 Mission Planner 再启动（`.cs` 插件只在 MP 启动时用 Roslyn 现场编译，热替换不生效）。
4. 「飞行数据」页勾选 **输出通道** 打开面板；打开时自动重扫参数，或点「读取机型」。
5. 若面板不出现：`C:\ProgramData\Mission Planner\zh_plugin_errors.txt` 看 Roslyn 报错原文。

bat 自提权、只拷 `zh-output.cs` 一个文件、打印源/目标字节数、10 秒倒计时自动重启 MP。
沙箱对 `Program Files (x86)` 无写权限，UAC 必须由用户点。

## 排查

固定次序：① 比对 `plugins\zh-output.cs` 字节数 → ② 看 `zh_plugin_errors.txt` → ③ 确认 MP 完全重启过。
- 全图「—」：参数表未下载 / 没收到 `SERVO_OUTPUT_RAW`(36)，检查 MP 消息速率 `SRx_RAW_SERVO` 或飞控是否解锁。
- 节点位置不对：查 `SERVOn_FUNCTION` 实际值，或该机架 `FRAME_CLASS/TYPE` 组合官网是否有图。
- 颜色 / 文字被刷白：MP 深色主题会周期性回刷控件，配色由 50ms Timer 常驻校正。

## 已知限制

- 只读显示，不做电机测试、不写参数（不做 `doCommand` / `setParam`）。
- 参数表必须已下载；未识别机型时按固定翼 + 均匀环形电机兜底。
- 官网 SVG 里 V-Tail / A-Tail 只标注 1、3 号电机，解析时按标准顺序补齐 2、4。
- 真实 Roslyn 编译校验被沙箱禁止（csc.exe / Add-Type），只能部署后看 `zh_plugin_errors.txt`；
  静态检查用 `mp-plugin-dev` 技能的 `scripts/check_plugin.py`。
- 调试期只本地提交，不 push；打包时统一处理。

## 版本记录

- **v1.0**：首版。参数判定机型 + 官网 45 种机架电机顺序图 + 固定翼/飞翼/V尾轮廓 +
  16 通道输出量显示（PWM / 百分比）+ 螺旋桨/舵面/油门运转动图；MP 原生按钮配色、
  自绘双缓冲画布、状态行单行 + ToolTip、右下角可拖动缩放。
- **v1.0 编译修复**：`FRAMES` 表补 `new M(...)`（286×CS1955）、`volatile DateTime` 改
  `volatile int lastPktMs`（CS0677）、`OnGripMove` 改指向 `OnDragMove`（CS0103）。
- **v1.0 布局修正**：复合翼不再画多旋翼 X 框架的紫色机臂（与固定翼轮廓交叉），
  升力电机坐标映射到机翼前后两排；舵面/油门节点左右前后分散；节点标签一律朝远离画布中心
  的方向摆放；画布内图例只留一行，说明文字移到面板底部。65,217 字节，部署后
  `zh_plugin_errors.txt` 显示 `ZhOutput v1.0` 已加载、编译错误（无）。
- **v1.0 构型图风格（2026-12-13）**：按用户给的 MP「机架类型」页参考图重绘 —— 蓝色实心剪影 +
  亮蓝点描边 + 绿色中心块 + 绿/蓝虚线旋向弧 + 黄色同心桨叶弧；删掉飞机轮廓线框、
  紫色机臂、画布十字线、图例与「前/FRONT」文字；机臂改细亮蓝线且只在纯多旋翼画；
  节点标签朝外单行。63,596 字节 / 1,238 行，静态检查 0 ERROR。
