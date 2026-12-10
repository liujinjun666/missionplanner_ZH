# notch-panel —— 谐波滤波器调试控件

ArduPilot **谐波陷波滤波器（INS_HNTCH_\*）** + **静态陷波（INS_NOTCH_\*）** 配置，
以及 IMU 振动实时监视（MAVLink `VIBRATION` 241）。

**主要用途是多旋翼和复合翼（QuadPlane）**：这类机型的振动几乎全部来自电机转动基频及其谐波，
陷波跟住转速就能把窄带峰值压下去。油动（含涡喷）同样适用，只是转速来源换成发动机转速。

## 界面：四页标签

| 页 | 内容 |
|---|---|
| **谐波滤波设置** | 基频助手（多源转速 → 基频/各阶）、`INS_HNTCH_*`、低通 `INS_GYRO_FILTER`/`INS_ACCEL_FILTER` |
| **FFT 设置** | `FFT_ENABLE` + 动态生成的 `FFT_*` 参数（启用并重启后才出现） |
| **静态滤波设置** | `INS_NOTCH_*`，压结构共振用，不跟转速走 |
| **日志分析参数** | `INS_LOG_BAT_MASK` / `INS_LOG_BAT_OPT` / `INS_RAW_LOG_OPT` + 取数流程 |

振动实时值和曲线放在页签上方，四页共用，翻页时一直在。“读取参数 / 写入修改”固定在底部，改哪页都一起提交。

**紧凑尺寸**：分页后默认 **470 × 510**（曲线压到 72px、页签区高 300），不再占满主窗口。
右下角有缩放把手，按住拖动可放大到看清整页；松手后页签、按钮、状态行、曲线会跟着重排。

**每页顶部两行摘要**（实时刷新，不用翻来翻去找数值）：

| 页 | 摘要内容 |
|---|---|
| 谐波滤波 | `MODE / FREQ / BW / ATT / 谐波阶数 / OPTS` + 估算滤波器个数 + `参数已读 N/总 M 项（缺 X）` |
| FFT | `FFT_ENABLE` + 已发现 `FFT_*` 项数 + 需重启提示 |
| 静态滤波 | 启用状态 + 频率/带宽/衰减当前值 |
| 日志分析 | `BAT_MASK / BAT_OPT / RAW_OPT` + 「采样已配置 / 尚未配置」 |

削波计数一旦 >0，顶部振动行会标红（加速度计打满是机械问题，滤波器救不了）。

## 能做什么

- 振动实时值 X/Y/Z + 加速度计削波计数（`clipping_0/1/2`）+ 60 秒三轴曲线
- 基频助手：转速 → 基频（`f = RPM ÷ 60`），自动算出 1/2/3/4 阶频率
  - **转速来源可切换**：ESC 遥测（多旋翼主用，多路取平均/峰值）/ RPM1 / RPM2 传感器 / EFI 串口 ECU / 自家 ECU 桥接脚本 / 自动（ESC 优先）
  - 界面上一直显示四个源的实时值，哪一项是「—」就说明那一段没配好
  - 也可手填转速算基频
- 读写 `INS_HNTCH_*` 全套参数、`INS_GYRO_FILTER`、`INS_ACCEL_FILTER`、`FFT_ENABLE`、`INS_NOTCH_*`
- 参数存在性检查：读不到 `INS_HNTCH_ENABLE` 就明确提示并**禁用写入**，不会假装读到 0
- 位掩码防误删：`HMNCS`/`OPTS` 只有你动过勾选才写，避免把 5~16 阶或「全 IMU」等高位抹掉
- 来源与跟踪模式不匹配时给一句提醒（例如源选 ESC 但 `MODE` 还是 2）
- FFT_* 参数**动态生成**：`FFT_ENABLE=1` + 重启飞控后出现，跟着读取/写入一起走

## 参数速查

| 参数 | 含义 | 取值 / 建议 |
|---|---|---|
| `INS_HNTCH_ENABLE` | 总开关 | 0 关 / 1 开 |
| `INS_HNTCH_MODE` | 频率跟踪模式 | 0 固定频率、1 油门、**2 转速传感器 RPM1**、**3 ESC 遥测（多旋翼首选）**、4 飞行中 FFT、**5 转速传感器 RPM2** |
| `INS_HNTCH_FREQ` | 基频（Hz） | 转速源失效时的兜底频率，也是日志分析出的峰值频率 |
| `INS_HNTCH_BW` | 带宽（Hz） | 取基频的 1/4 ~ 1/2；开多源时 ≤ 1/4 |
| `INS_HNTCH_ATT` | 衰减（dB） | 一般 20~40，够用就行，别盲目加大 |
| `INS_HNTCH_REF` | 参考值 | **只有油门模式要填** = 悬停油门 `MOT_THST_HOVER`；ESC / 转速传感器 / FFT 模式填 **1** |
| `INS_HNTCH_FM_RAT` | 最小频率比 | 默认 1；低油门振动大再小幅下调，**不得低于陀螺低通截止频率** |
| `INS_HNTCH_HMNCS` | 谐波位掩码 | bit0=1阶、bit1=2阶、bit2=3阶、bit3=4阶 …… bit15=16阶；界面只做 1~4 阶快捷勾选 |
| `INS_HNTCH_OPTS` | 选项位掩码 | 1=双陷波、2=多源、4=循环率更新、8=全 IMU、16=三陷波；多电机通常要 2+4 |

低通：`INS_GYRO_FILTER` / `INS_ACCEL_FILTER`（默认 20Hz）。

## FFT（飞行中频谱）：为什么勾了「FFT 使能」什么都没变

**这是 ArduPilot 的参数分组机制，不是插件没生效。** `FFT_*` 属于「启用后才存在」的参数组
（`AP_PARAM_FLAG_ENABLE`），流程是：

```
勾选 FFT_ENABLE=1 → 写入 → 重启飞控 → FFT_* 参数才会出现在参数表 → 面板点「重扫 FFT 参数」
```

没重启之前，飞控的参数表里根本没有 `FFT_MINHZ` 这些名字，任何地面站都列不出来。

v1.2 起面板会**按飞控实际下载到的 `FFT_*` 动态生成行**（名字 + 数值 + 说明），
跟着「读取参数」和「写入修改」一起走；参数表里没有就显示提示，不会假装有。

| 参数 | 含义 | 参考 |
|---|---|---|
| `FFT_ENABLE` | 总开关 | 1 启用（需重启） |
| `FFT_MINHZ` / `FFT_MAXHZ` | 检测频率范围 | 20~495；多旋翼 50~250 够用，涡喷要拉到 400+ |
| `FFT_SAMPLE_MODE` | 采样率来源 | 0 陀螺率 / 1 快循环 / 2 快循环÷2 / 3 快循环÷3（需重启） |
| `FFT_WINDOW_SIZE` | 窗口点数 | 32~512，2 的幂；越大频率分辨率越高、延迟越大（需重启） |
| `FFT_WINDOW_OLAP` | 帧重叠 | 0~0.9，默认 0.5（需重启） |
| `FFT_SNR_REF` | 有信号的 SNR 门限 | 默认 25 dB；噪声干净可提高 |
| `FFT_ATT_REF` | 算带宽的衰减电平 | 默认 15 dB |
| `FFT_HMNC_PEAK` | 峰值选择策略 | 0 自动 / 1 中心 / 2 下肩 / 3 上肩 / 4 滚转轴 / 5 俯仰轴 |
| `FFT_NUM_FRAMES` | 帧平均 | 0 不平均；4 左右更稳但更慢（需重启） |

FFT 的两种用法：① `INS_HNTCH_MODE=4` 直接用 FFT 峰值驱动陷波（F7/H7 才算得动）；
② 用 FFT 在飞行中核对「ESC/RPM 给的基频」对不对上电机噪声。

## 日志分析用的三个采样参数

| 参数 | 位 | 含义 |
|---|---|---|
| `INS_LOG_BAT_MASK` | 0=IMU1, 1=IMU2, 2=IMU3 | 给哪几个 IMU 采样（重启生效）；一般填 **1** |
| `INS_LOG_BAT_OPT` | 1=传感器全速采样, 2=滤波后, 4=滤波前后都采 | 看频谱一般填 **4** |
| `INS_RAW_LOG_OPT` | 1=仅主陀螺, 2=全部陀螺, 4=滤波后, 8=滤波前后 | 4.5+ 用这个；推荐 **10**（全部陀螺 + 前后都采） |

旧固件用 `INS_LOG_BAT_*`，4.5+ 用 `INS_RAW_LOG_OPT`；两者都在时以 `RAW_LOG_OPT` 为准。

## 基频来源怎么配（按机型选）

### 多旋翼 / 复合翼 → ESC 遥测（`MODE=3`）

- BLHeli_32 / BLHeli_S 串口遥测，或 DroneCAN（好盈、T-Motor 等）电调
- 多电机必须开 **多源**：`INS_HNTCH_OPTS` 加 2（bit1），这样每台电机各自一套陷波；
  不开就是按所有电机的**平均**转速设中心频率
- 阶数要克制：8 电机 × 3 阶 = 24 个滤波器，再加三陷波会吃满 CPU（F4 更危险）
- `INS_HNTCH_REF` 填 1（ESC 模式的参考值是常数，不是悬停油门）

### 油动 / 涡喷 → 发动机转速（`MODE=2` 用 RPM1，`MODE=5` 用 RPM2）

**路子一：点火器/霍尔 → 飞控中断口**

| 参数 | 设置 |
|---|---|
| `SERVOx_FUNCTION` | `-1`，把该输出脚变成 GPIO |
| `RPM1_TYPE` | `2`（GPIO 中断计数） |
| `RPM1_PIN` | `50~55` 对应 AUX1~AUX6（按板子 GPIO 编号，也可能是 54 这种） |
| `RPM1_SCALING` | 每转脉冲数的**倒数**：单磁钢=1，20 极电机（10 极对）=0.1 |
| `RPM1_MIN` / `RPM1_MAX` | 先留默认；超范围会**直接报 0**，调之前别乱改 |

数据经 MAVLink `RPM`(226) 的 `rpm1` 出来 → 面板来源选「RPM1 传感器」。

**路子二：ECU 串口 / EFI**

| 参数 | 设置 |
|---|---|
| `EFI_TYPE` | 按 ECU 选：1 Serial-MS、2 NWPMU、3 Serial-Lutan、4 Loweheiser、5 DroneCAN、6 Currawong、7 Scripting、8 Hirth、9 MAVLink |
| `RPM1_TYPE` | `3`（EFI），让 RPM 库直接吃 EFI 的 `engine_speed_rpm` |

数据经 `EFI_STATUS`(225) 的 `rpm` → 面板来源选「EFI / 串口 ECU」；
也可以让我们自己的 `ecu-panel/swiwin_ecu_bridge.lua` 上报 `ECU_RPM` → 选「ECU 桥接脚本」。

> `RPMx_TYPE` 全表：0 关闭、1 保留（等同 GPIO）、2 GPIO 中断、3 EFI、4 谐波陷波中心频率（伪传感器）、
> 5 ESC 遥测平均（配 `RPMx_ESC_MASK` 位掩码选电机）、6 Generator、7 DroneCAN。

### 转速 → 基频的量级参考

| 机型 | 转速 | 基频 |
|---|---|---|
| 多旋翼（5" ~ 30" 桨） | 5,000 ~ 12,000 rpm | 83 ~ 200 Hz |
| 复合翼巡航电机 | 4,000 ~ 10,000 rpm | 67 ~ 167 Hz |
| 涡喷（怠速 ~ 满转） | 38,000 ~ 100,000 rpm | 633 ~ 1,667 Hz |

基频高于陀螺低通截止频率时陷波才有意义：先把 `INS_GYRO_FILTER` 提上来，再用陷波压窄带峰值，
两者配合，别指望陷波解决宽带噪声。

### 面板上那行「源 …」一直是「—」

`RPM`(226) / `EFI_STATUS`(225) 不在默认高频流里。飞控侧参数（`RPM1_TYPE`、`EFI_TYPE`）确认配好
且重启过之后，如果还是「—」，去 MP 的参数树把 `SRx_EXTRA*` 类速率调高，或用「消息速率」页单独把
RPM / EFI_STATUS 打开。

## 调参流程（照这个顺序，别跳步）

1. 先完成 PID 调参，飞机能平稳悬停/平飞
2. 开日志采样：`INS_LOG_BAT_MASK=1`、`INS_LOG_BAT_OPT=4`（4.5+ 用 `INS_RAW_LOG_OPT=10`）
3. 飞一段，落地取日志，用 ArduPilot **FilterReview** 工具看 IMU 频谱，找基频峰值
4. 回本面板填 `FREQ`（基频）、`BW`（1/4~1/2 基频）、`ATT`、`HMNCS`（1+2 阶起步）
5. 写入后飞一段复测，振幅降到 -40dB 以下即可，不要为了好看无限加大衰减

**本页不能替代日志频谱分析**：MAVLink 没有实时频谱，界面里的振动曲线只能看趋势和量级。

## 已知情况：参数表里没有 INS_HNTCH_\*

仓库 `docs/原参数.param` 只有 1061 行，且没有 `INS_HNTCH_*` / `INS_NOTCH_*`，
判断是「改过的参数」备份而不是全量导出，所以不能据此认为固件不支持。
插件读取时会做存在性检查：真不支持会明确提示，不会显示假的 0。

## 附：我们自己桥接脚本上报的 NAMED_VALUE_FLOAT

来源 `ecu-panel/swiwin_ecu_bridge.lua`（`PARAM_PREFIX = "ECU_"`，全大写）。
`ECU_RPM` 的单位就是**实际 rpm**（`(B2×256+B1)×10`），所以 `f = RPM ÷ 60` 直接成立：
怠速 ≈ 38,000 rpm → 633 Hz，满转 ≈ 100,000 rpm → 1667 Hz。

| 名字 | 含义 | 本面板用途 |
|---|---|---|
| `ECU_RPM` | 发动机转速 | **基频助手取这个** |
| `ECU_EGT` | 排气温度 | 暂未用 |
| `ECU_ECUT` | ECU 温度 | 暂未用 |
| `ECU_STATE` / `ECU_ERR` | 运行状态 / 故障码 | 暂未用 |
| `ECU_PUMP` / `ECU_VBAT` / `ECU_VRX` | 油泵 / 电池 / 接收电压 | 暂未用 |
| `ECU_THR` / `ECU_PRES` | 油门 / 油压 | 暂未用 |
| `ECU_FUEL` / `ECU_FLOW` | 油量 / 流量 | 暂未用 |
| `ECU_ESTFUEL` / `ECU_ESTRATE` | 估算累计 / 瞬时油耗 | 暂未用 |
| `ECU_MAXRPM` / `ECU_IDLERPM` / `ECU_MAXPMP` | 上限转速 / 怠速 / 最大泵压 | 暂未用 |
| `ECU_THRUST` / `ECU_CURR` / `ECU_ACC` / `ECU_DEC` | 推力 / 电流 / 加减速 | 暂未用 |
| `ECU_IGNP` / `ECU_STARTIME` / `ECU_SWST` / `ECU_ESR` / `ECU_SCL` / `ECU_PROTO` | 点火泵 / 启动时间 / 开关状态 / 扩展状态 / 标定 / 协议版本 | 暂未用 |

> 玄云原厂脚本 `LHY_motor.lua` 发的是小写 `ecu_rpm` 等，仓库里仅作对照资料保留，
> 不参与本项目运行，也不做修改。本面板的大小写容错只是顺手兼容两者。

## 部署

1. 完全退出 Mission Planner（任务管理器确认无 `MissionPlanner.exe`）
2. 右键 `一键部署zh-notch插件.bat` → **以管理员身份运行**；或手工把 `zh-notch.cs` 复制到
   `C:\Program Files (x86)\Mission Planner\plugins\`
3. 核对打印的字节数（v1.4 = **74,400**）
4. 启动 MP，飞行数据页工具栏应出现第五个勾选框「谐波滤波」

插件只在 MP 启动时用 Roslyn 现场编译，热替换不生效；编译失败是静默的，
勾选框不出现时先看 `C:\ProgramData\Mission Planner\zh_plugin_errors.txt`。

> `plugins\` 目录里由管理员 bat 创建的文件 owner 是 `BUILTIN\Administrators`，
> 普通权限覆盖不了，后续更新仍需管理员运行 bat。

## 下一轮

- 第二路陷波 `INS_HNTCH2_*`（固定频率，用于结构共振）
- 频谱：解析飞控日志 FFT 数据（或 `FFT_*` 参数 + 日志导出分析），做个内置频谱图
- 一键建议值：按基频自动算 BW/ATT/HMNCS 的推荐组合（只填不发，仍要人工确认）

## 版本记录

| 日期 | 版本 | 说明 |
|---|---|---|
| 2026-12-10 | v1.0 | 首版：振动监视 + 基频助手 + INS_HNTCH_\*/INS_NOTCH_\*/低通/FFT 参数读写 |
| 2026-12-10 | v1.1 | 基频来源扩到四种（ESC 遥测 / RPM1 / RPM2 / EFI·ECU 脚本），加来源下拉与四源实时诊断行；MODE 补 5（RPM2）；来源与模式不匹配时提醒；文档改为「多旋翼/复合翼为主」 |
| 2026-12-10 | v1.2 | FFT_* 参数改为动态生成（FFT_ENABLE=1 重启后才出现），可读可写；修 INS_HNTCH_MODE 回填上限 3→5，MODE=5 不再被吃成 0 |
| 2026-12-10 | v1.3 | 面板改成四页标签（谐波/FFT/静态滤波/日志参数）；新增 INS_LOG_BAT_MASK、INS_LOG_BAT_OPT、INS_RAW_LOG_OPT 读写 |
| 2026-12-10 | v1.4 | 分页后外框缩到 470×510（曲线 72px、页签 300px）；右下角可拖动改大小；每页顶部加两行实时摘要；削波告警标红 |
