# can-esc —— CAN 电调遥测显示（只读）

适用电调：**好盈 Hobbywing** / **T-Motor TMOTOR** 的 CAN（DroneCAN）版本。

## 本期范围：只做显示

按用户要求，v1.1 **只读**：不做油门下发、不做参数配置、不做固件升级，插件里没有任何
`doCommand` / `setParam` / CAN 写帧。所有数据来自飞控主动上报的 MAVLink 遥测。

## 数据源（重要，别照网上通用示例写）

ArduPilot 把各路电调遥测聚合成 MAVLink `ESC_TELEMETRY_1_TO_4` … `29_TO_32`
（8 个消息，msgid 11030 起，数据源覆盖 32 路，界面最多同屏 8 路），插件订阅 `MainV2.comPort.OnPacketReceived`，
按 msgid 匹配后用反射读字段，不引用具体消息类，因此与 MP 版本无关。

**本机 MP 1.3.83 的 `MAVLink.dll` 里没有 `ESC_STATUS`(291)**，网上通用的 291 示例在这里收不到。
（dll 里确认存在：`ESC_TELEMETRY_1_TO_4`~`29_TO_32`、`CAN_FRAME`、`CANFD_FRAME`、
`MAV_CMD_CAN_FORWARD`，后三个留给下一轮调试功能。）

字段与单位换算：

| 字段 | 消息内单位 | 界面显示 |
|---|---|---|
| `voltage` | cV（百分之一伏） | `V = 值 / 100` |
| `current` | cA（百分之一安） | `A = 值 / 100` |
| `totalcurrent` | mAh | 直接显示 |
| `rpm` | rpm | 直接显示 |
| `temperature` | xml 标注 cdegC，但 ArduPilot 实际填摄氏度 | 直接按 ℃ 显示；若你的固件确实发 cdegC，把 `OnPacket` 里那行改成 `/100f` |
| `count` | 该路收到的遥测包计数 | 直接显示 |

## 界面

- 工具栏勾选框「CAN电调」，排在「遥测通信监听」右侧（会等 `CHK_serial` 出现再注入，避免抢位置叠在一起）
- 面板标题栏右上角「关闭」按钮：隐藏面板 **并同步取消勾选框**（否则要点两次才能重开）
- 品牌下拉：自动 / 好盈 / T-Motor，切换后显示对应的飞控 CAN 参数提示
- 显示路数：自动（只列 8 秒内有数据的路，最多 8 路）/ 固定 4 路 / 固定 8 路
- 每路卡片：转速、电压、电流、温度、累计 mAh、包计数；温度 ≥80℃ 橙、≥100℃ 红；3 秒无更新置灰
- 配色跟随 MP 主题（深底浅字 / 白底黑字），200ms 校正一次容器与控件颜色
- 收包线程只写缓存（`lock` + `struct` 数组快照），所有控件更新在 200ms 定时器里批量上屏
- **自适应大小（v1.1）**：面板宽度取 MP 主窗口的 45%（夹在 420~820px），列数按可用宽度
  自动取 1~4 列，卡片宽度随之伸缩（字号同步微调）；面板高度按「路数 ÷ 列数」的行数计算，
  受主窗口高度限制，放不下时卡片区自动滚动。MP 窗口最大化/换分辨率/切换显示路数都会即时
  重排；面板仍可拖动，手动拖过之后不再自动贴右下角。底部状态行显示当前列数与包率

## 收不到遥测时的排查（界面里也有提示）

1. 电调接的是飞控 CAN1/CAN2 且已上电，CAN_H/CAN_L 没接反，末端有 120Ω 终端电阻
2. 确认买的是 **CAN/DroneCAN 版本**，PWM 版不回传遥测
3. 飞控参数（改完**必须重启飞控**）：
   - 通用：`CAN_P1_DRIVER=1`、`CAN_D1_PROTOCOL=1`(DroneCAN)
   - 好盈：`CAN_D1_UC_OPTION=128`(HobbyWingESC)，出厂波特率 500000，出厂所有电调 ID 默认都是 1，需逐个改
   - T-Motor：`CAN_P1_BITRATE=1000000`(1Mbps)，电调 ID 与电机通道一一对应
4. 部分电调要先收到油门指令才开始周期上报，没做电机测试前看不到数据属正常
5. 安全开关未解除时可能无输出

## 部署

1. 完全退出 Mission Planner（任务管理器确认无 `MissionPlanner.exe` 残留）
2. 右键 `一键部署zh-esc插件.bat` → **以管理员身份运行**；或手工把 `zh-esc.cs` 复制到
   `C:\Program Files (x86)\Mission Planner\plugins\`
3. 核对打印的字节数（v1.1 = **36,932**）
4. 启动 MP，飞行数据页工具栏应出现第四个勾选框「CAN电调」

插件只在 MP **启动时**用 Roslyn 现场编译，热替换不生效。编译失败是静默的，
勾选框/面板不出现时先看 `C:\ProgramData\Mission Planner\zh_plugin_errors.txt`。

> 注意：`plugins\` 目录里由管理员 bat 创建的文件 owner 是 `BUILTIN\Administrators`，
> 普通权限改不动（和 `zh-net.cs` 一样）。以后更新这个插件仍要管理员运行 bat。

## 下一轮（未实现，先记着）

- **调试**：T-Motor TM-UAVCAN 帧 1030 `RawCommand`（油门）、1033 `ParamCfg` / 1332 `ParamGet`
  （ESC ID、转向、过压/过流/过温阈值、加减速、波特率、上报频率、保存）；
  好盈走 DroneCAN 标准参数服务
- **数据源**：USB-CAN / SLCAN 直连（脱离飞控做台架调试）；
  MAVLink `CAN_FRAME` + `MAV_CMD_CAN_FORWARD`（需飞控开启 CAN 帧转发）
- 转速/温度迷你曲线、日志导出

协议资料：

- T-Motor `TM-UAVCAN V2.3`：<https://cn.tmotor.com/uploadfile/2025/0411/20250411031105641.pdf>
- T-Motor `TM-UAVCAN V2.2`（英文）：<https://en.tmotor.com/uploadfile/2024/1101/20241101030256910.pdf>
- CUAV 好盈 CAN 动力套：<https://doc.cuav.net/controller/apm/config/esc-telemetry-hobbywing.html>
- CUAV T-Motor DroneCAN 动力套：<https://doc.cuav.net/controller/apm/config/esc-telemetry-tmotor.html>

## 版本记录

| 日期 | 版本 | 说明 |
|---|---|---|
| 2026-12-10 | v1.1 | 最多同屏 8 路；面板宽度/列数/高度随主窗口与路数自适应；底部加包率与列数显示 |
| 2026-12-10 | v1.0 | 首版：好盈 / T-Motor CAN 电调遥测只读显示（最多 32 路） |
