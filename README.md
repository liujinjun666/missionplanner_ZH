# 涡喷项目 · Mission Planner 二次开发

面向玄云 SW400Pro 涡喷动力 + ZeroOneX6 飞控的 Mission Planner 定制，包含多个独立开发项。
各模块最终打包进同一个 MP 安装包（MSI），但**分分支维护**。

仓库采用**按模块分子目录**的结构：每个模块独占一个子目录，因此 `feature/*` 分支可以只放本模块子目录，
既能在分支上单独阅读/编译，也能安全地 `checkout 分支 -- 子目录` 合并回 `main`，不会误覆盖别人的文件。

## 分支模型

| 分支 | 开发项 | 独占子目录 | 当前版本 |
|---|---|---|---|
| `main` | 集成基线（各模块合并，可直接部署本机验证） | 全部 | — |
| `release` | **打包专用**：只接收合并、不直接改代码，出包与打版本标签都在这里 | 全部（打包时剔除 `zh-diag.cs`） | 按发布记录 |
| `feature/mp-cn` | **MP 中文化**：界面汉化、品牌替换、中文参数表、菜单汉化、快捷视图汉化 | `mp-cn/` | v1.1 |
| `feature/ecu-panel` | **玄云 ECU 控件**：飞行数据页 ECU 面板（转速/排气温度/推力/油量等遥测 + 双向控制） | `ecu-panel/` | v1.3 |
| `feature/net-panel` | **飞控网口调试控件**：NET_P1~P4 四个网口读写、高亮、通讯指示、抓包监听 | `net-panel/` | v1.2 |
| `feature/serial-monitor` | **遥测通信监听**：监听 MP 当前连接的收发报文、字段/十六进制详情、消息类型单选+多选、STATUSTEXT 打印着色、过滤/保存/导出、发送页（22 条 MAV_CMD，每条命令自带专属参数控件 + 写参数） | `serial-monitor/` | v1.4 |
| `feature/can-esc` | **CAN 电调遥测**：好盈 / T-Motor CAN(DroneCAN) 电调只读显示（最多 8 路同屏，面板尺寸自适应，转速/电压/电流/温度/累计电量） | `can-esc/` | v1.1 |
| `feature/notch-panel` | **谐波滤波调试**：振动监视（VIBRATION 241）+ 多源基频助手（ESC/RPM1/RPM2/EFI）+ INS_HNTCH_*/INS_NOTCH_*/低通 + FFT_* 动态参数，四页按钮式标签 + 紧凑可缩放面板 + UI 照抄 MP 黄绿渐变按钮 | `notch-panel/` | v1.8 |
| `feature/output-panel` | **输出通道显示**：读参数判定机型（Copter/QuadPlane/Plane）+ ArduPilot 官网 45 种机架电机顺序图 + 16 路 PWM/百分比 + 螺旋桨/舵面/油门运转动图 | `output-panel/` | v1.1 |

工作方式：

- 单独改某一项 → 切到对应 `feature/*` 分支改，改完 `git commit`，再合并回 `main` 做集成验证；
- 打包 → `main` 验证通过后合并到 `release`，在 `release` 上出包并打发布标签（流程见 `RELEASE.md`）；
- 每个分支根目录有 `FEATURE.md`，写明职责、涉及文件、验收点，避免改串模块。

**分支内容互相独立**：三个 `feature/*` 分支只有本模块的子目录（打开分支只看到该模块源码与说明），
不是"各复制一份完整集成版"。从分支同步到 `main` 用子目录路径即可，天然不冲突：

```bash
git switch main
git checkout feature/net-panel -- net-panel/
git commit -m "net: 同步网口控件改动"
```

完整集成版（全部目录）只在 `main`，打包在 `release`。

### 提交信息规范

统一 `<模块>: <做了什么>`，模块前缀如下：

| 前缀 | 适用 |
|---|---|
| `mpcn:` | MP 中文化（汉化词条、品牌、参数表）→ `mp-cn/` |
| `ecu:` | 玄云 ECU 控件 → `ecu-panel/` |
| `net:` | 飞控网口调试控件 → `net-panel/` |
| `serial:` | 遥测通信监听 → `serial-monitor/` |
| `esc:` | CAN 电调遥测 → `can-esc/` |
| `notch:` | 谐波滤波器调试 → `notch-panel/` |
| `out:` | 输出通道显示 → `output-panel/` |
| `docs:` / `chore:` | 文档、脚本（`docs/`、`packages/`）、仓库维护 |

示例：

```
net: 监听输出改为 200ms 批量上屏，修复长时间开启闪退
ecu: 面板宽度 415→395，遥测列重排
mpcn: 补全 Config/Tuning 菜单 37 条词条
```

提交模板已配置（`git config commit.template .gitmessage`），`git commit` 时会自动带出提示。

## 目录说明

```
mp-cn/                        【feature/mp-cn】MP 中文化
  zh-brand.cs                 品牌/关于页替换
  zh-menu-cn.cs               主菜单汉化
  zh-quickview-rf.cs          快捷视图汉化

ecu-panel/                    【feature/ecu-panel】玄云 ECU 控件
  zh-ecu.cs                   面板插件（v1.3，宽 395px，标题栏带「关闭」按钮）
  swiwin_ecu_bridge.lua       ECU 通讯桥接脚本（跑在飞控上）
  LHY_motor.lua               发动机控制脚本
  玄云ECU双向控制方案_部署与使用说明.md

net-panel/                    【feature/net-panel】飞控网口调试控件
  zh-net.cs                   NET_P1~P4 读写/高亮/通讯指示/抓包（v1.2，49,284 字节，标题栏带「关闭」按钮）
  一键部署zh-net插件.bat        本机部署（拷贝+校验+可选自动重启 MP）

serial-monitor/               【feature/serial-monitor】遥测通信监听
  zh-serial.cs                只监听 MP 连接：报文/发送/打印三页（v1.4）
  一键部署zh-serial插件.bat     本机部署（拷贝+校验+可选自动重启 MP）
  README.md                   使用说明与坑位

can-esc/                     【feature/can-esc】CAN 电调遥测（只读）
  zh-esc.cs                   好盈 / T-Motor DroneCAN 电调遥测显示（v1.1，最多 8 路 + 自适应）
  一键部署zh-esc插件.bat       本机部署（拷贝+校验+可选自动重启 MP）
  README.md                   数据源说明、排查清单与下一轮计划

notch-panel/                 【feature/notch-panel】谐波滤波器调试
  zh-notch.cs                 振动监视 + 四页按钮式标签（谐波/FFT/静态/日志）+ 紧凑可缩放面板 + 每页摘要 + MP 原生按钮配色（v1.8）
  一键部署zh-notch插件.bat     本机部署（拷贝+校验+可选自动重启 MP）
  README.md                   参数速查、涡喷机型注意事项、调参流程

output-panel/                【feature/output-panel】输出通道显示（只读）
  zh-output.cs               参数判机型 + 官网 45 种机架框架图 + 16 路输出量 + 运转动图（v1.0）
  一键部署zh-output插件.bat   本机部署（自提权 + 拷贝 + 校验 + 自动重启 MP）
  README.md                   机型判定、框架图数据来源、输出源与排查

docs/                         文档与参考资料
  *.html                      调试指导手册、发动机说明书、参数详解
  *.pdf                       官方技术说明书 / 尺寸图 / ZK 通讯协议
  原参数.param                 飞控原始参数备份

packages/                     发布物归档
  ECU双向控制方案/             最新 ECU 方案安装包（v1.2）；旧版本与 zip/rar 不推送

zh-diag.cs                    临时诊断插件（导出插件编译错误；仅本地调试用，不推送）
test_script.lua               调试脚本（不推送）
verify_lua_v12.py             调试脚本（不推送）
图片/                         产品实拍图 —— 仅本地保留，不推送（隐私）
官网文件/                     厂商工具（ZK 软件、驱动、升级工具）—— 仅本地保留，不推送
```

## 部署（本机验证）

MP 只从安装目录的 `plugins` 子目录加载 `.cs` 插件：

```
C:\Program Files (x86)\Mission Planner\plugins\
```

- `net-panel/zh-net.cs`：双击运行 `net-panel/一键部署zh-net插件.bat`（右键以管理员身份运行），
  脚本会拷贝、打印实际字节数并询问是否自动重启 MP。
- `can-esc/zh-esc.cs`：双击运行 `can-esc/一键部署zh-esc插件.bat`（右键以管理员身份运行）。
- `notch-panel/zh-notch.cs`：直接点开 `notch-panel/一键部署zh-notch插件.bat`，脚本会自动提权（UAC 点「是」），只拷这一个 `.cs` 并打印源/目标字节数、自动重启 MP。
- `output-panel/zh-output.cs`：直接点开 `output-panel/一键部署zh-output插件.bat`，同样自动提权、只拷一个 `.cs`、打印源/目标字节数、自动重启 MP。
- `ecu-panel/zh-ecu.cs`、`mp-cn/*.cs`、`serial-monitor/zh-serial.cs`：同样复制到上述目录后重启 MP。

验证入口：MP「飞行数据」页工具栏 →「玄云ECU」「飞控网口」「遥测通信监听」「CAN电调」「谐波滤波」「输出通道」六个勾选框。

注意：`.cs` 插件由 MP 启动时用 Roslyn 现场编译，**编译失败不会报错，只会静默不加载**。
排查时看 `zh-diag.cs` 导出的 `C:\ProgramData\Mission Planner\zh_plugin_errors.txt`（含 Roslyn 报错原文）。

## 已知限制

- 网口「监听」用 raw socket 抓包，**Windows 强制要求管理员权限**，无法绕过；无权限时面板会弹窗并提供「以管理员身份重启 MP」。建议给 MP 快捷方式勾选「以管理员身份运行」。
- 所有 `NET_*` 参数均为 RebootRequired，写入后需重启飞控才生效。
- 固件中协议值 51~54 为厂商自定义协议，界面显示为「自定义（51）」等。

## 相关外部资产

- 中文化交接包（834MB，不入库）：`C:\Users\245420122\Doubao\chats\2026-09-08\new-chat\MP中文化_交接包_1.3.9679.3015\`
  - `00_HANDOFF交接说明_必读.md`、`01_最终安装包`、`02_中文参数表_pdef`、`03_插件源码`、`04_打包工程`

## 版本记录

| 日期 | 项目 | 版本 | 说明 |
|---|---|---|---|
| 2026-12-13 | 输出通道显示 | v1.1 | 复合翼只参考布局：独立横/纵尺度 + 四电机矩形对称 + 两条纵向机臂，视觉仍 MP 构型图风格（蓝色剪影/亮蓝点描边/绿中心块/虚线旋向弧/黄桨叶弧）；71,360 字节 |
| 2026-12-13 | 输出通道显示 | v1.0 | 构型图风格重绘：按 MP「机架类型」页参考图改蓝色实心剪影 + 亮蓝点描边 + 绿色中心块 + 绿/蓝虚线旋向弧 + 黄色同心桨叶弧；删掉线框轮廓、紫色机臂、画布十字线与图例文字，机臂改细亮蓝线且只在纯多旋翼画；63,596 字节 |
| 2026-12-11 | 谐波滤波调试 | v1.8 | 按 MP 动作按钮区截图取色重做 UI：所有按钮 = 黄绿渐变实心块 + 深绿边 + 黑字（一眼可辨），输入框/未选中页签 = MP 深灰块；弃用系统 TabControl 页签条，改自绘按钮栏 + 4 个普通 Panel 用 Visible 切换 |
| 2026-12-11 | 输出通道显示 | v1.0 | 新模块：参数判定机型 + 解析 ArduPilot 官网 45 个电机顺序图 SVG 生成框架图 + 固定翼/飞翼/V尾轮廓 + 16 路输出 PWM/百分比 + 螺旋桨旋转/舵面偏转/油门推力条动图 |
| 2026-12-11 | 输出通道显示 | v1.0 | 布局修正：复合翼机臂与固定翼轮廓分流、升力电机摆到机翼、舵面/油门节点分散、标签朝外、图例只留一行 |
| 2026-12-11 | 谐波滤波调试 | v1.7 | 按用户反馈「和 MP 保持一致」收敛配色：删掉全部自定义灰阶与边框，所有控件底色 = MP 主窗口 BackColor，按钮零边框只靠文字色/字重分主次；页签 FillToRight + 末尾补画防白条，常驻校正 TabPage/Label 底色；状态行改单行 + 悬停全文；面板缩放加主窗口尺寸上限，修「下方显示不全」 |
| 2026-12-10 | 谐波滤波调试 | v1.6 | UI 风格重做：Fluent 2 surface/stroke/accent + Ant Design 按钮四层级（主/次/文本/危险），输入框与按钮不再同色；明暗主题 token 全套切换，200ms 常驻校正；FFT 动态参数区不再固定白底 |
| 2026-12-10 | 谐波滤波调试 | v1.0 | 新模块：振动监视（VIBRATION 241，三轴 60s 曲线）+ ECU 转速算基频 + INS_HNTCH_*/INS_NOTCH_*/低通/FFT 读写；参数存在性检查与位掩码防误删 |
| 2026-12-10 | CAN 电调遥测 | v1.1 | 最多同屏 8 路；面板宽度/列数/高度随主窗口与路数自适应（1~4 列，放不下自动滚动）；加包率显示 |
| 2026-12-10 | CAN 电调遥测 | v1.0 | 新模块：好盈 / T-Motor CAN(DroneCAN) 电调只读显示（MAVLink ESC_TELEMETRY，最多 32 路）；本期不做任何写操作 |
| 2026-12-10 | ECU 控件 | v1.3 | 面板标题栏右上角加「关闭」按钮（隐藏面板并同步取消工具栏勾选框）；标题与 `Version` 统一为 v1.3 |
| 2026-12-10 | 网口调试控件 | v1.2 | 面板标题栏右上角加「关闭」按钮（隐藏面板并同步取消工具栏勾选框） |
| 2026-11-05 | ECU 控件 | v1.2 | 面板收窄至 395px，遥测列重排 |
| 2026-11-08 | 网口调试控件 | v1.1 | 四网口读写/高亮/通讯指示/监听抓包；修文字底色、框线、监听卡死与闪退 |
| 2026-11-09 | 发布 | 加固版5 | 首个含「遥测通信监听 v1.4」的安装包（216,142,152 字节）；6 插件 + 10 pdef；已剔除 zh-diag |
| 2026-11-08 | 遥测通信监听 | v1.4 | 参数区配色跟随 MP 主题（深底浅字/白底黑字自适应），废弃白卡片 |
| 2026-11-08 | 遥测通信监听 | v1.3 | 发送页参数区固定白底黑字卡片（主题刷深容器后黑字糊底） |
| 2026-11-08 | 遥测通信监听 | v1.2 | 显示修复：状态移底部状态栏、发方向行/STATUSTEXT 行深字+浅底、消息类型下拉放宽 |
| 2026-11-08 | 遥测通信监听 | v1.1 | 发送页改版：22 条命令每条自带专属参数控件（下拉/带单位数值/勾选），不再手填 P1~P7；新增模式、任务、ROI、校准等命令；修 CS1503 |
| 2026-11-08 | 遥测通信监听 | v1.0 | 只监听 MP 连接（收/发双向）、字段与 hex 详情、STATUSTEXT 打印着色、消息类型单选+多选、过滤/保存/导出 |
| 2026-11-08 | 仓库 | — | 目录结构改为按模块分子目录（`mp-cn/` `ecu-panel/` `net-panel/`） |

## 仓库内容边界（重要）

本仓库**只推送最新成果**，以下内容仅保留在本地、不入库（见 `.gitignore`）：

| 不推送的内容 | 原因 |
|---|---|
| `zh-diag.cs` | 临时诊断插件，导出 MP 插件编译错误用 |
| `test_script.lua`、`verify_lua_v12.py` | 调试/校验脚本 |
| `packages/ECU双向控制方案/…_v1.1/`、`*_v1.1.rar` | 旧版本安装包（只保留最新 v1.2） |
| `packages/**/*.zip`、`*.rar` | 发布归档压缩包（源文件已在 `packages/…_v1.2/`） |
| `官网文件/` | 厂商第三方工具（ZK 软件、驱动、升级工具），非本项目成果 |
| `图片/` | 产品实拍图，涉及隐私，仅本地保留 |
