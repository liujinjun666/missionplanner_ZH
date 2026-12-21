# MP 中文化模块（mp-cn/）

运行时插件路线：**官方 exe 逐字节不动**，MP 启动时由 Roslyn 编译 `plugins\*.cs`，
只在显示层做文本替换，不改数据源、不写任何飞控参数。

## 插件清单

| 文件 | 作用 |
|---|---|
| `zh-brand.cs` | 窗口标题追加「- MP中文调参版（亿展刘工）」、隐藏帮助页更新按钮 |
| `zh-menu-cn.cs` | 飞行数据/飞行计划页地图右键菜单汉化（英文原文精确替换） |
| `zh-quickview-rf.cs` | 快速栏测距仪 `RangeFinderN (cm)` → 「测距仪N (m)」，显示层厘米÷米换算 |
| **`zh-display-cn.cs`（v1.0）** | **快速栏英文项全汉化 + Display This 选择窗「原名（中文名）」+ 航点命令下拉括号中文** |
| `zh-mode-cn.cs`（v1.1） | 「设置模式」下拉飞行模式名中文化「原名（中文）」+ 悬停全文（只改 OwnerDraw 绘制，不改模式值） |

## zh-display-cn.cs v1.0

按用户 2026-12-13 要求：

1. **快速栏**：`QuickView.desc` 里未显示中文的项全部汉化，格式照官方已有中文项
   （中文名 + 原单位后缀，如 `Altitude (m)` → `高度 (m)`、`Time in Air (min.sec)` →
   `飞行时间 (min.sec)`、`ch3percent` → `通道3百分比`、`esc5_volt` → `电调5电压`）。
2. **Display This 选择窗**（双击快速栏项弹出，`Name="select"`）：每个 CheckBox 文本改为
   **「原字段名（中文名）」**，例如 `battery_temp（电池温度）`、`esc5_rpm（电调5转速）`。

实现要点：

- 字段名从 `QuickView` 的 `number` 绑定 `BindingMemberInfo.BindingField` 取，兜底 `Tag`；
  选择窗用 `CheckBox.Name`（源码里 `Name = fields[i].name`，即原字段名）。
- 字典 `FieldZh` 由 **`gen_display_dict.py`** 从交接包缓存的官方 `CurrentState.cs` 解析
  （`[DisplayText]` + 数值属性），**显式表 + 规则化**生成，覆盖 **516 个字段**。
  重新生成：`python mp-cn/gen_display_dict.py`（产出 UTF-8 + LF 的 `.cs`）。
- **排版重排**：官方按英文描述宽度算 `max_length` 列宽，中文变长后复选框互相压叠。
  插件按字符估宽（中文/全角 1×字高、英数 0.55×字高、+20 给勾选框）**每列独立算列宽**
  （原实现全表统一最宽列，短列留大片空白），取可用宽度内最大列数，按列优先重设
  `Location`/`Size`，并 `AutoSize=false`（否则文本撑开又压到相邻列）、设 `AutoScrollMinSize`
  让放不下的行走纵向滚动；行高 17px、列间距 4px，窗体用 `Tag="zhdisplay"` 标记一窗只排一次。
  **性能 / 不闪英文**：不用 `TextRenderer.MeasureText` 逐控件量（500 次 GDI 调用会卡住
  ShowDialog），改字符估宽；整批 **`WM_SETREDRAW` 禁止重绘 + `SuspendLayout()` 挂起布局**，
  改完 `ResumeLayout(false)` → 恢复重绘 → `Invalidate(true)` + `Update()` 一次性画完，
  避免几百次重绘把窗口打开卡两秒 / 出现白色横条；先关 `AutoSize` 再改文本，
  用一次 `Bounds` 赋值代替 `Size` + `Location` 两次，属性赋值前比对。
  **事件驱动，零轮询**：`HookOnce()` 只递归找一次 `tabQuick` 并缓存，挂
  `tabQuick.VisibleChanged`、`tableLayoutPanelQuick.ControlAdded`、
  `tabControlactions.SelectedIndexChanged`（反射挂）、`MainForm.Deactivate`（模态选择窗打开时主窗体失焦）
  四个事件，事件触发时只扫快速栏这几十个控件并立即翻译；`Loaded()` 里先抢译一次。
  `loopratehz = 1` 且只在事件尚未挂上时做一次极轻重试，挂上后 Loop 完全空转 —— 不增加启动/切页负担。
  **为什么不改卫星资源 DLL**：官方 exe 逐字节不动的发行路线下，真正的源头替换要重建
  `zh-Hans\*.resources.dll`，需要 .NET Framework SDK 的 `resgen`/`al`（目标机一般没有），
  且会破坏「免编译」约定；事件驱动在效果上等价于「控件一出现就是中文」，且零运行时开销。
- 幂等：快速栏 `desc` 已含中文则跳过（保护测距仪插件的「测距仪N (m)」）；
  选择窗文本已含全角「（…）」或已含中文则跳过。
- **指定改名**：用户 2026-12-13 要求 `ch3percent` → 「油门」、`wpno` → 「目标航点」、
  `wp_dist` → 「目标距离」。这三项官方 zh-Hans 已译中文，普通跳过逻辑碰不到，
  故加 `ForceZh` 集合强制覆盖（仍保留原单位后缀，赋值前比对避免闪烁）。
- `loopratehz = 1` 且挂上事件后 Loop 完全空转；只做文本替换，
  **不碰 `DataBindings` 的数值换算**，避免历史上「除 100 误伤全栏」的 bug。
- 保留 `GPS` 等通用缩写不强行翻译，`QNH` 按行业名译「修正海压」。

## 航点命令下拉（飞行计划页 Cmd 列）

按用户 2026-12-13 要求，命令下拉也用「原名称（中文）」格式，如 `WAYPOINT（航点）`、`TAKEOFF（起飞）`。

**只改绘制、绝不改值**：查官方 `FlightPlanner.cs`（commit `980d2b8`）确认，命令列是
`DataGridViewComboBoxCell`，MP 大量用 `ComboBox.Text` / `Value.ToString()` 做字符串反查
（`getCmdID(...)`、`ChangeColumnHeader(...)`、`== "TAKEOFF"` / `"LAND"` / `"DO_DIGICAM_CONTROL"` / `"UNKNOWN"`），
把项文本改成中文会让任务写入、列头、起飞/降落判断全部失效（同项目「翻译铁律」）。
因此实现为：`HookPlanner()` 找 `Commands` DataGridView 挂 `EditingControlShowing`，
识别命令列（Items 含 `WAYPOINT`）后设 `DrawMode.OwnerDrawFixed`，
在 `DrawItem` 里用 `CmdZh` 绘制 `原名（中文）`，`e.DrawBackground()` 保持主题原配色。
单元格值、下拉项、写入任务的命令名全部保持英文。

**`CmdZh` 共 251 条**（`gen_display_dict.py` 生成，显式表 + 词表规则化，零重复键、零英文残留）：
键集合取「**本机 `MAVLink.dll` 的 `MAV_CMD` 枚举字段（206 项，用 `dnfile` 读 .NET 元数据精确提取）
∪ mavlink `common.xml`/`ardupilotmega.xml` 全量 entry ∪ 旧版字典键**」的并集 ——
不能只按 master 版 XML 猜名字，本机枚举里有一批 `FENCE_*` / `STORM32_*` / `PRS_*` 等旧名，
漏掉就会「翻译不全」。除 `VTOL` / `CAN` / `UAVCAN` / `GPS` 等专业缩写外全部有可读中文。

**解决显示不全（2026-12-13 反馈）**：
① **列级 `DataGridViewComboBoxColumn.DropDownWidth = 620` 才是源头**：只在
`EditingControlShowing` 里设编辑控件的 `DropDownWidth` 会被 DataGridView 重设（实测下拉仍约 200px），
另在 `OnEditingControlShowing` 用字符估宽（中文 1×字高、英数 0.55×，+26，夹 280~620）做双保险，
覆盖最长项 `STORM32_DO_GIMBAL_MANAGER_CONTROL_PITCHYAW（…）`；
② **悬停全文**：`CellToolTipTextNeeded` 在 MP 里不触发，改用
`CellMouseEnter` + `ToolTip.Show` 显示单元格 `原名（中文）` 全文；下拉项则用
`GetComboBoxInfo` 取原生 ListBox 句柄、`NativeWindow` 子类化只接 `WM_MOUSEMOVE`，
用 `LB_ITEMFROMPOINT` 定位当前项后 `ToolTip.Show` 显示该项全文（`DropDownClosed` 释放句柄）。
全程事件驱动、零轮询，估宽是纯算术循环（约 1 万次），不用 `TextRenderer.MeasureText`。

飞行计划页懒加载：`mf.ControlAdded` 事件触发挂钩 + 1Hz Loop 只在未挂上时轻试一次，挂上后空转。

**译名约定（用户 2026-12-13 指定）**：`VTOL` → 「多旋翼」（`VTOL_TAKEOFF`→多旋翼起飞、
`DO_VTOL_TRANSITION`→多旋翼过渡）；Plane/飞行计划语境下 `LOITER` → 「盘旋」，
`TURNS`/`TURN` → 「圈数」（`LOITER_TURNS`→盘旋圈数、`LOITER_UNLIM`→无限盘旋）。

## 部署

对话里直接点 **`一键部署zh-display插件.bat`** 文件卡片 → UAC 点「是」。
bat 自提权、只拷 `zh-display-cn.cs` 一个文件、打印源/目标字节数、10 秒倒计时自动重启 MP。

1. 核对打印的 **目标 60,304 字节** 与源码一致（不一致说明没拷成功）。
2. 完全退出 Mission Planner 再启动（插件只在启动时编译，热替换不生效）。
3. 验证：飞行数据页「快速」栏无英文项；双击任一快速栏项，Display This 里显示
   「原字段名（中文名）」且各列不重叠，勾选后快速栏数值仍正常（不能被除 100 或错位）。
4. 面板/翻译不生效：`C:\ProgramData\Mission Planner\zh_plugin_errors.txt` 看 Roslyn 报错原文。

## SITL 仿真离线本地化（v1.0）

官方 exe 一字不动。`MenuSimulation` 只是切到 `GCSViews.SITL` 页，仿真进程本就是本机
`Process.Start`；官方默认会联网从 `firmware.ardupilot.org/Tools/MissionPlanner/sitl/...`
下载 ArduCopter/Plane/Rover/Heli 的 elf + 10 个 Cygwin DLL 到
`%ProgramData%\Mission Planner\sitl\`。

MP 自带两个离线入口（本机 1.3.83 exe 元数据已确认）：

- `GCSViews.SITL.BundledPath`（public static string）：非空时优先从该本地目录找
  `ArduCopter(.exe/.elf/.so)`，**完全不联网**；
- `cmb_version` 选 `Skip Download`：release_type=null，跳过下载用本地已有文件。

`zh-sitl-local.cs`（3,090 字节）：`Loaded()` 里反射设 `SITL.BundledPath` 指向本地 `sitl`
目录（三个候选位置，必须确认 `ArduCopter.exe` 存在才设，避免指向空目录让仿真报错）；
`loopratehz = 1` 且挂上后 Loop 完全空转，零轮询，不影响启动/切页速度。

部署：点 **`一键部署SITL本地化.bat`** → UAC 点「是」。bat 做三件事：

1. 拷 `zh-sitl-local.cs` → `plugins\`，打印源/目标字节数；
2. 用 curl 断点续传把 4 个机型 exe + 10 个 Cygwin DLL + `vehicleinfo.py` / `sim_vehicle.py`
   预置到 `%ProgramData%\Mission Planner\sitl\`（同目录 `sitl-local\` 已有文件先复用），
   每个文件用 HEAD 的 `Content-Length` 与本地大小比对，相同即跳过、不同则 `-C -` 续传；
3. 10 秒倒计时自动重启 MP。

沙箱到 firmware.ardupilot.org 只有约 10KB/s 且会超时，所以**不把约 50MB 二进制塞进仓库**
（`.gitignore` 排除 `mp-cn/sitl-local/`）；下载放在部署 bat 里由用户本机网络完成，
网络慢或断线时**再点一次脚本即可续传**，不用重头下。出 MSI 时把 `sitl-local\` 一起打包。

验证：启动后点「模拟」页，点机型图标应直接用本地 SITL 启动（不再出现 Downloading 弹窗），
`C:\ProgramData\Mission Planner\zh_plugin_errors.txt` 无 `zh-sitl-local.cs` 报错。
边角：`GetDefaultConfig()` 每次仍会尝试联网取 `sim_vehicle.py` / 默认参数，本地已有则兜底；
地图瓦片与 SRTM 地形高度要完全离线还需预置缓存。

## 仿真页汉化 + 起始经纬度设置框（v1.0，B）

`zh-sitl-cn.cs`（**15,004 字节** / 394 行），仍是运行时显示层插件，官方 exe 一字不动。

**汉化**（字典来源：官方 `GCSViews/SITL.resx`，用 jsdelivr CDN 取到完整 190KB 文件解析）：
17 个控件按「控件名 + 英文原文精确替换」幂等汉化，只有当前文本等于英文原文才替换，
保护官方 zh-Hans 已有中文。覆盖 4 个机型标签（Plane/Rover/Multirotor/Helicopter →
固定翼/无人车/多旋翼/直升机）、4 个 GroupBox 标题、Heading/Sim Speed/Model/
Extra command line/Wipe、4 个集群按钮、以及 cmb_version 的
`Latest (Dev)`/`Beta`/`Stable`/`Skip Download`。
`cmb_version` 绑定的是 `Dictionary<string, RELEASE_TYPES?>`（`DisplayMember="Key"`），
**只改 OwnerDraw 绘制、绝不改 Items/SelectedValue**（值反查依赖英文 Key），
与航点命令「只改绘制不改值」同一套铁律。
边界：`Downloading`/`Failed to start the simulator` 等是代码里硬编码的
MessageBox/LoadingBox 文本，不改 exe 就汉化不到，本次不做。

**起始经纬度设置框**：按用户要求放在「清除参数」(`chk_wipe`) **右边** ——
父容器改为 `groupBox4`（Advanced users only / 高级用户专用），叠加 `Panel`（334×46，
`Anchor=Top|Left`，`Location = chk_wipe.Right + 8`，挂 `groupBox4.Resize` 重定位）。
该容器 `Anchor=Left|Right` 会随主窗口拉宽，而 `chk_wipe` 固定不动，其右侧正好是空白；
设计尺寸下也做了 `maxX` 夹取，避免面板跑到可视区外。含标题、纬度/经度输入框与「应用」按钮。
按钮照 MP 原生外观（黄绿实心 + 深绿边 + 黑字），输入框深灰 `(67,68,69)` + 白字；
MP 深色主题周期回刷子控件，用 200ms Timer **仅面板可见时**常驻校正配色。
点「应用」→ 反射设 `SITL.homemarker.Position`（`PointLatLng(lat,lng)`），
`markeroverlay.Markers[0]` 就是同一个对象，`BuildHomeLocation()` 直接读它，
所以仿真起始位置立即生效；同时把地图 `myGMAP1.Position` 居中刷新。
输入框初值从当前 marker 读；切回仿真页时 MP 的 `Activate()` 会重置 homemarker，
插件用 `VisibleChanged` + 600ms 延迟静默恢复用户设定值，允许地图拖动照常使用。
不碰数据源、不写飞控参数。

**部署**：点 `一键部署SITL汉化插件.bat` → UAC 点「是」，核对打印的 **15,004 字节**，
完全退出 MP 再启动。仿真页懒加载：1Hz Loop 只试到挂上为止，之后完全空转。

## 打包提醒

出 MSI 时 `04_打包工程` 脚本的 `must` 清单需补 `zh-display-cn.cs`
（交接说明第 223 行：「脚本的 must 清单若新增插件要手动补进去」）。
调试期只本地提交，不 push。


## 2026-12-15 11:10 修复：重启后经纬度框消失 + 仿真卡死（v1.1）

**现象**：安装/重启 MP 后进仿真页，中文在但「清除参数」右边的经纬度框不见了；点仿真后主界面灰屏卡死。

**根因（日志 + MP 源码）**：
- `MainV2.PluginThread()` 是**独立后台线程**按 `1/loopratehz` 调 `Plugin.Loop()`；`Loaded()` 也在加载线程里。
  原 `zh-sitl-cn` 只在 `Loaded()` 里 `BeginInvoke` 一次，若那时 SITL 页还没创建（重启后常见），
  之后 1Hz 的 `Loop()` 重试就在**后台线程**执行 `gb4.Controls.Add(homeBox)` →
  新控件句柄挂在没有消息循环的后台线程上 → **控件显示不出来，且 UI 线程 SendMessage 阻塞 → 整窗灰屏卡死**。
  中文能显示只是因为改 `Text` 不需要新句柄。
- `zh-sitl-local` 之前用 `BundledPath` 指向 `ProgramData\Mission Planner\sitl`，
  但 MP 的 `sitldirectory` 在 Windows 上固定是 `文档\Mission Planner\sitl\`（`Settings.GetUserDataDirectory()`），
  本机该目录本来就有 MP 下载的整套 SITL 文件 → exe 从 ProgramData 起、HOME/参数/工作目录在 Documents，**两个目录混用**。

**修复**：
- `zh-sitl-cn.cs` **v1.1（16,369 字节）**：`QueueHook()`（Loaded/Loop 后台线程只做这一个动作）→
  `mf.BeginInvoke((Action)HookOnce)` → `TryHook()` 里 Translate/HookVersion/AddHomeBox/themeTimer
  全部在 UI 线程执行；`volatile bool hookPending` 防重复堆积；`TryHook()` 返回 bool，
  经纬度框真正挂上才 `done=true`；`PlaceHomeBox` 右侧放不下时贴容器右侧，保证整个框可见可点。
- `zh-sitl-local.cs` **v1.1（6,895 字节）**：SITL 页出现后（同样经 UI 线程）读实例字段 `sitldirectory`，
  里面有 `ArduCopter.exe` 就把 `cmb_version.SelectedIndex` 设到第 4 项 `Skip Download`（index 3）→
  `CheckandGetSITLImage` 走 `release_type=null` 的原生离线分支，直接用同目录
  `文档\Mission Planner\sitl\ArduPlane.exe` 等，不下载不混目录；`sitldirectory` 缺 exe 时才退回 `BundledPath`。

**部署**：`一键修复仿真与经纬度框.bat`（自提权 → 拷两个插件 → 显示字节数 →
结束 MissionPlanner.exe 与残留 ArduCopter/ArduPlane/ArduRover/ArduHeli 进程 → 重启 MP）。


## 飞行模式下拉中文化（zh-mode-cn.cs v1.1，2026-12-21）

**为什么以前没翻**：`CMB_modes` 的 `DataSource = ArduPilot.Common.getModesList(firmware)`，
`DisplayMember = "Value"`；点「设置模式」走 `MainV2.comPort.setMode(CMB_modes.Text)`，
**下拉文本就是发给飞控的模式标识**，`CMB_modes_Click` 也会重绑 DataSource 后还原 `Text`。
直接把项文本换成中文会让模式切换失效，所以中文 pdef 一直用 `ENUM_KEEP_EN` 把
`MODE1-12` / `FLTMODE1-6` 的枚举值保留英文（见 2026-11-02 日志），模式名从未汉化过。

**做法（与航点命令下拉同一套「只改绘制不改值」铁律）**：
找到 `Name="CMB_modes"` 的 ComboBox，设 `DrawMode = OwnerDrawFixed`，
`DrawItem` 里用 `GetItemText` 取原模式名（Items 是键值对，直接 `ToString()` 会得到 `[0, Manual]`），
查全大写键的 `ModeZh` 字典画「原名（中文）」；`e.DrawBackground()` 保持主题配色。
`Text` / `DataSource` / `ValueMember` / `DropDownStyle` 一个字节不动，未收录的模式保持英文原文。

- 译名表覆盖本机 Plane/QuadPlane 全部 27 项（Manual/CIRCLE/STABILIZE/…/QSTABILIZE/…/
  Loiter to Qland/AUTOLAND/INITIALISING）+ Copter/Rover/Sub 常见模式兜底；
  按既有约定 `LOITER`→盘旋、`VTOL` 语境用多旋翼，缩写如 `ADSB` 保留。
- **原文保留**：显示格式与 Display This / 航点命令下拉一致，为 `原名（中文）`
  （如 `Loiter（盘旋）`）；未收录的模式只显示英文原文，不显示空白。
- **翻译不全时悬停显示全文**：`GetComboBoxInfo` 取原生 ListBox 句柄，
  `NativeWindow` 子类化只接 `WM_MOUSEMOVE`，`LB_ITEMFROMPOINT` 定位项后 `ToolTip.Show` 全文；
  `DropDown` 时按字符估宽重算 `DropDownWidth`（夹 260~620），仍是事件驱动、零轮询。
- **不加运行时负担**：无 Timer、无轮询，`Loaded()` 里 `BeginInvoke` 挂一次（遵守线程铁律），
  `loopratehz = 1` 且挂上后 `Loop()` 完全空转，页面晚加载才每 1Hz 轻试一次。
- 官方 exe 逐字节不动，不写任何飞控参数。

**部署**：点 `一键部署zh-mode插件.bat` → UAC 点「是」，自提权只拷 `zh-mode-cn.cs` 一个文件、
打印源/目标字节数、10 秒倒计时自动重启 MP。核对打印的 **12,142 字节** 与源码一致。

**验证**：飞行数据页展开「设置模式」下拉应显示「原名（中文）」；点「设置模式」按钮仍能正常切换模式；
若下拉不出现中文，先看 `C:\ProgramData\Mission Planner\zh_plugin_errors.txt` 的 Roslyn 报错原文。
