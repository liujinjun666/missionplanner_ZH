# notch-panel —— 谐波滤波器调试控件

ArduPilot **谐波陷波滤波器（INS_HNTCH_\*）** + **静态陷波（INS_NOTCH_\*）** 配置，
以及 IMU 振动实时监视（MAVLink `VIBRATION` 241）。

## 能做什么

- 振动实时值 X/Y/Z + 加速度计削波计数（`clipping_0/1/2`）+ 60 秒三轴曲线
- 基频助手：ECU 转速 → 基频（`f = RPM ÷ 60`），自动算出 1/2/3/4 阶频率
  - 「取当前转速」直接读 ECU 遥测上报的转速（`NAMED_VALUE_FLOAT` 251）
  - 名字容错：主用 `ECU_RPM`（我们自己维护的 `ecu-panel/swiwin_ecu_bridge.lua`，
    前缀 `ECU_` + `RPM`，全大写）；另兼容 `ecu_rpm` / `ECU_RMP` / `RPM` / `ECU_N1` 等写法
  - 也可手填转速算基频
- 读写 `INS_HNTCH_*` 全套参数、`INS_GYRO_FILTER`、`INS_ACCEL_FILTER`、`FFT_ENABLE`、`INS_NOTCH_*`
- 参数存在性检查：读不到 `INS_HNTCH_ENABLE` 就明确提示并**禁用写入**，不会假装读到 0
- 位掩码防误删：`HMNCS`/`OPTS` 只有着你动过勾选才写，避免把 5~16 阶或「全 IMU」等高位抹掉

## 参数速查

| 参数 | 含义 | 取值 / 建议 |
|---|---|---|
| `INS_HNTCH_ENABLE` | 总开关 | 0 关 / 1 开 |
| `INS_HNTCH_MODE` | 频率跟踪模式 | 0 固定频率、1 油门、2 转速传感器、**3 ESC 遥测（推荐）** |
| `INS_HNTCH_FREQ` | 基频（Hz） | 悬停时基频，或按转速算 `RPM/60` |
| `INS_HNTCH_BW` | 带宽（Hz） | 取基频的 1/4 ~ 1/2；开多源时 ≤ 1/4 |
| `INS_HNTCH_ATT` | 衰减（dB） | 一般 20~40，够用就行，别盲目加大 |
| `INS_HNTCH_REF` | 参考值 | 油门模式 = 悬停油门 `MOT_THST_HOVER`；ESC 模式 = 1 |
| `INS_HNTCH_FM_RAT` | 最小频率比 | 默认 1；低油门振动大再小幅下调，**不得低于陀螺低通截止频率** |
| `INS_HNTCH_HMNCS` | 谐波位掩码 | bit0=1阶、bit1=2阶、bit2=3阶、bit3=4阶 …… bit15=16阶；界面只做 1~4 阶快捷勾选 |
| `INS_HNTCH_OPTS` | 选项位掩码 | 1=双陷波、2=多源、4=循环率更新、8=全 IMU、16=三陷波；多电机通常要 2+4 |

低通：`INS_GYRO_FILTER` / `INS_ACCEL_FILTER`（默认 20Hz）。

## 涡喷机型注意

涡喷的振动源不是螺旋桨，而是发动机转子/油泵，转速常在 2 万~10 万转/分：

- 基频 = `RPM ÷ 60`。3 万转 → 500Hz，10 万转 → 1667Hz（界面上限 2000Hz）
- 基频高于陀螺低通截止频率时，陷波才有意义；先把 `INS_GYRO_FILTER` 提上来，
  再用陷波压窄带峰值，两者配合，别指望陷波解决宽带噪声
- 如果 ECU 转速能稳定上报，`MODE=2`（转速传感器）跟踪最准；只有电调遥测时用 `MODE=3`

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
3. 核对打印的字节数（v1.0 = **44,266**）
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
