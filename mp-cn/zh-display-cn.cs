using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using MissionPlanner;
using MissionPlanner.Controls;

namespace ZhDisplayCn
{
    // 快速栏 / Display This 中文化（运行时按字段名精确替换，幂等，不改任何数据源与绑定）
    // 1) 快速栏 QuickView.desc：英文描述 -> 中文名 + 原单位后缀（已有中文的项不碰，保护测距仪插件）
    // 2) Display This 选择窗（Name="select"）：CheckBox.Text -> 「原字段名（中文名）」，并按实际文本宽度重排列宽
    // 字典由 gen_display_dict.py 从官方 CurrentState.cs 解析生成，覆盖约 500 个数值字段。
    public class ZhDisplayCnPlugin : MissionPlanner.Plugin.Plugin
    {
        public override string Name { get { return "ZhDisplayCn"; } }
        public override string Version { get { return "1.0"; } }
        public override string Author { get { return "local"; } }

        static readonly Dictionary<string, string> FieldZh = new Dictionary<string, string>
        {
            {"AOA", "迎角"},
            {"AZToMAV", "到飞行器方位"},
            {"DistFromMovingBase", "到移动基站距离"},
            {"DistRSSIRemain", "数传估算剩余距离"},
            {"DistToHome", "回家距离"},
            {"ELToMAV", "到飞行器仰角"},
            {"GROUND_TRUTH", "真值"},
            {"GeoFenceDist", "地理围栏距离"},
            {"HomeAlt", "家高度"},
            {"KIndex", "K指数"},
            {"LASER_POSITION", "激光定位"},
            {"QNH", "修正海压"},
            {"SSA", "侧滑角"},
            {"VISION_POSITION", "视觉定位"},
            {"Value", "数值"},
            {"accel2", "加速度2"},
            {"accelerometer", "加速度计"},
            {"accelsq", "加速度平方"},
            {"accelsq2", "加速度2平方"},
            {"accelsq3", "加速度3平方"},
            {"ahrs", "姿态解算"},
            {"ahrs2_alt", "姿态2 高度"},
            {"ahrs2_lat", "姿态2 纬度"},
            {"ahrs2_lng", "姿态2 经度"},
            {"ahrs2_pitch", "姿态2 俯仰"},
            {"ahrs2_roll", "姿态2 横滚"},
            {"ahrs2_yaw", "姿态2 航向"},
            {"airspeed", "空速"},
            {"airspeed1_temp", "空速计1温度"},
            {"airspeed2_temp", "空速计2温度"},
            {"alt", "高度"},
            {"alt_error", "高度误差"},
            {"altasl", "海拔高度"},
            {"altasl2", "海拔高度2"},
            {"altd100", "高度除100"},
            {"altd1000", "高度除1000"},
            {"altitude_control", "高度控制"},
            {"altoffsethome", "家高度偏移"},
            {"armed", "已解锁"},
            {"aspd_error", "空速误差"},
            {"asratio", "空速比"},
            {"attitude_stabilization", "姿态稳定"},
            {"ax", "加速度X"},
            {"ax2", "加速度2 X"},
            {"ax3", "加速度3 X"},
            {"ay", "加速度Y"},
            {"ay2", "加速度2 Y"},
            {"ay3", "加速度3 Y"},
            {"az", "加速度Z"},
            {"az2", "加速度2 Z"},
            {"az3", "加速度3 Z"},
            {"barometer", "气压计"},
            {"battery", "电池"},
            {"battery_cell1", "电池电芯1"},
            {"battery_cell10", "电池电芯10"},
            {"battery_cell11", "电池电芯11"},
            {"battery_cell12", "电池电芯12"},
            {"battery_cell13", "电池电芯13"},
            {"battery_cell14", "电池电芯14"},
            {"battery_cell2", "电池电芯2"},
            {"battery_cell3", "电池电芯3"},
            {"battery_cell4", "电池电芯4"},
            {"battery_cell5", "电池电芯5"},
            {"battery_cell6", "电池电芯6"},
            {"battery_cell7", "电池电芯7"},
            {"battery_cell8", "电池电芯8"},
            {"battery_cell9", "电池电芯9"},
            {"battery_kmleft", "电池剩余里程"},
            {"battery_mahperkm", "电池每公里耗电"},
            {"battery_remaining", "电池剩余"},
            {"battery_remaining2", "电池2剩余"},
            {"battery_remaining3", "电池3剩余"},
            {"battery_remaining4", "电池4剩余"},
            {"battery_remaining5", "电池5剩余"},
            {"battery_remaining6", "电池6剩余"},
            {"battery_remaining7", "电池7剩余"},
            {"battery_remaining8", "电池8剩余"},
            {"battery_remaining9", "电池9剩余"},
            {"battery_remainmin", "电池剩余时间"},
            {"battery_remainmin2", "电池2剩余时间"},
            {"battery_remainmin3", "电池3剩余时间"},
            {"battery_remainmin4", "电池4剩余时间"},
            {"battery_remainmin5", "电池5剩余时间"},
            {"battery_remainmin6", "电池6剩余时间"},
            {"battery_remainmin7", "电池7剩余时间"},
            {"battery_remainmin8", "电池8剩余时间"},
            {"battery_remainmin9", "电池9剩余时间"},
            {"battery_temp", "电池温度"},
            {"battery_temp2", "电池2温度"},
            {"battery_temp3", "电池3温度"},
            {"battery_temp4", "电池4温度"},
            {"battery_temp5", "电池5温度"},
            {"battery_temp6", "电池6温度"},
            {"battery_temp7", "电池7温度"},
            {"battery_temp8", "电池8温度"},
            {"battery_temp9", "电池9温度"},
            {"battery_usedmah", "电池已用容量"},
            {"battery_usedmah2", "电池2已用容量"},
            {"battery_usedmah3", "电池3已用容量"},
            {"battery_usedmah4", "电池4已用容量"},
            {"battery_usedmah5", "电池5已用容量"},
            {"battery_usedmah6", "电池6已用容量"},
            {"battery_usedmah7", "电池7已用容量"},
            {"battery_usedmah8", "电池8已用容量"},
            {"battery_usedmah9", "电池9已用容量"},
            {"battery_voltage", "电池电压"},
            {"battery_voltage2", "电池2电压"},
            {"battery_voltage3", "电池3电压"},
            {"battery_voltage4", "电池4电压"},
            {"battery_voltage5", "电池5电压"},
            {"battery_voltage6", "电池6电压"},
            {"battery_voltage7", "电池7电压"},
            {"battery_voltage8", "电池8电压"},
            {"battery_voltage9", "电池9电压"},
            {"ber_error", "方位误差"},
            {"boardvoltage", "主板电压"},
            {"brklevel", "刹车量"},
            {"campointa", "相机点A"},
            {"campointb", "相机点B"},
            {"campointc", "相机点C"},
            {"capabilities", "能力标志"},
            {"ch10in", "通道10输入"},
            {"ch10out", "通道10输出"},
            {"ch11in", "通道11输入"},
            {"ch11out", "通道11输出"},
            {"ch12in", "通道12输入"},
            {"ch12out", "通道12输出"},
            {"ch13in", "通道13输入"},
            {"ch13out", "通道13输出"},
            {"ch14in", "通道14输入"},
            {"ch14out", "通道14输出"},
            {"ch15in", "通道15输入"},
            {"ch15out", "通道15输出"},
            {"ch16in", "通道16输入"},
            {"ch16out", "通道16输出"},
            {"ch17out", "通道17输出"},
            {"ch18out", "通道18输出"},
            {"ch19out", "通道19输出"},
            {"ch1in", "通道1输入"},
            {"ch1out", "通道1输出"},
            {"ch1percent", "通道1百分比"},
            {"ch20out", "通道20输出"},
            {"ch21out", "通道21输出"},
            {"ch22out", "通道22输出"},
            {"ch23out", "通道23输出"},
            {"ch24out", "通道24输出"},
            {"ch25out", "通道25输出"},
            {"ch26out", "通道26输出"},
            {"ch27out", "通道27输出"},
            {"ch28out", "通道28输出"},
            {"ch29out", "通道29输出"},
            {"ch2in", "通道2输入"},
            {"ch2out", "通道2输出"},
            {"ch30out", "通道30输出"},
            {"ch31out", "通道31输出"},
            {"ch32out", "通道32输出"},
            {"ch3in", "通道3输入"},
            {"ch3out", "通道3输出"},
            {"ch3percent", "油门"},
            {"ch4in", "通道4输入"},
            {"ch4out", "通道4输出"},
            {"ch5in", "通道5输入"},
            {"ch5out", "通道5输出"},
            {"ch6in", "通道6输入"},
            {"ch6out", "通道6输出"},
            {"ch7in", "通道7输入"},
            {"ch7out", "通道7输出"},
            {"ch8in", "通道8输入"},
            {"ch8out", "通道8输出"},
            {"ch9in", "通道9输入"},
            {"ch9out", "通道9输出"},
            {"climbrate", "爬升率"},
            {"compass", "罗盘"},
            {"connected", "已连接"},
            {"crit_AOA", "临界迎角"},
            {"current", "电池电流"},
            {"current2", "电池2电流"},
            {"current3", "电池3电流"},
            {"current4", "电池4电流"},
            {"current5", "电池5电流"},
            {"current6", "电池6电流"},
            {"current7", "电池7电流"},
            {"current8", "电池8电流"},
            {"current9", "电池9电流"},
            {"customfield0", "自定义字段0"},
            {"customfield1", "自定义字段1"},
            {"customfield10", "自定义字段10"},
            {"customfield11", "自定义字段11"},
            {"customfield12", "自定义字段12"},
            {"customfield13", "自定义字段13"},
            {"customfield14", "自定义字段14"},
            {"customfield15", "自定义字段15"},
            {"customfield16", "自定义字段16"},
            {"customfield17", "自定义字段17"},
            {"customfield18", "自定义字段18"},
            {"customfield19", "自定义字段19"},
            {"customfield2", "自定义字段2"},
            {"customfield3", "自定义字段3"},
            {"customfield4", "自定义字段4"},
            {"customfield5", "自定义字段5"},
            {"customfield6", "自定义字段6"},
            {"customfield7", "自定义字段7"},
            {"customfield8", "自定义字段8"},
            {"customfield9", "自定义字段9"},
            {"differential_pressure", "差压"},
            {"distTraveled", "行驶距离"},
            {"efi_baro", "EFI 大气压"},
            {"efi_exhasttemp", "EFI 排气温度"},
            {"efi_fuelconsumed", "EFI 已耗燃油"},
            {"efi_fuelflow", "EFI 燃油流量"},
            {"efi_fuelpressure", "EFI 燃油压力"},
            {"efi_headtemp", "EFI 缸头温度"},
            {"efi_health", "EFI 健康状态"},
            {"efi_intaketemp", "EFI 进气温度"},
            {"efi_load", "EFI 负载"},
            {"efi_rpm", "EFI 转速"},
            {"ekfcompv", "EKF罗盘方差"},
            {"ekfflags", "EKF标志"},
            {"ekfposhor", "EKF水平位置"},
            {"ekfposvert", "EKF垂直位置"},
            {"ekfstatus", "EKF状态"},
            {"ekfteralt", "EKF地形高度"},
            {"ekfvelv", "EKF垂直速度"},
            {"errors_count1", "错误类型1"},
            {"errors_count2", "错误类型2"},
            {"errors_count3", "错误类型3"},
            {"errors_count4", "错误计数4"},
            {"esc10_curr", "电调10电流"},
            {"esc10_rpm", "电调10转速"},
            {"esc10_temp", "电调10温度"},
            {"esc10_volt", "电调10电压"},
            {"esc11_curr", "电调11电流"},
            {"esc11_rpm", "电调11转速"},
            {"esc11_temp", "电调11温度"},
            {"esc11_volt", "电调11电压"},
            {"esc12_curr", "电调12电流"},
            {"esc12_rpm", "电调12转速"},
            {"esc12_temp", "电调12温度"},
            {"esc12_volt", "电调12电压"},
            {"esc13_curr", "电调13电流"},
            {"esc13_rpm", "电调13转速"},
            {"esc13_temp", "电调13温度"},
            {"esc13_volt", "电调13电压"},
            {"esc14_curr", "电调14电流"},
            {"esc14_rpm", "电调14转速"},
            {"esc14_temp", "电调14温度"},
            {"esc14_volt", "电调14电压"},
            {"esc15_curr", "电调15电流"},
            {"esc15_rpm", "电调15转速"},
            {"esc15_temp", "电调15温度"},
            {"esc15_volt", "电调15电压"},
            {"esc16_curr", "电调16电流"},
            {"esc16_rpm", "电调16转速"},
            {"esc16_temp", "电调16温度"},
            {"esc16_volt", "电调16电压"},
            {"esc1_curr", "电调1电流"},
            {"esc1_rpm", "电调1转速"},
            {"esc1_temp", "电调1温度"},
            {"esc1_volt", "电调1电压"},
            {"esc2_curr", "电调2电流"},
            {"esc2_rpm", "电调2转速"},
            {"esc2_temp", "电调2温度"},
            {"esc2_volt", "电调2电压"},
            {"esc3_curr", "电调3电流"},
            {"esc3_rpm", "电调3转速"},
            {"esc3_temp", "电调3温度"},
            {"esc3_volt", "电调3电压"},
            {"esc4_curr", "电调4电流"},
            {"esc4_rpm", "电调4转速"},
            {"esc4_temp", "电调4温度"},
            {"esc4_volt", "电调4电压"},
            {"esc5_curr", "电调5电流"},
            {"esc5_rpm", "电调5转速"},
            {"esc5_temp", "电调5温度"},
            {"esc5_volt", "电调5电压"},
            {"esc6_curr", "电调6电流"},
            {"esc6_rpm", "电调6转速"},
            {"esc6_temp", "电调6温度"},
            {"esc6_volt", "电调6电压"},
            {"esc7_curr", "电调7电流"},
            {"esc7_rpm", "电调7转速"},
            {"esc7_temp", "电调7温度"},
            {"esc7_volt", "电调7电压"},
            {"esc8_curr", "电调8电流"},
            {"esc8_rpm", "电调8转速"},
            {"esc8_temp", "电调8温度"},
            {"esc8_volt", "电调8电压"},
            {"esc9_curr", "电调9电流"},
            {"esc9_rpm", "电调9转速"},
            {"esc9_temp", "电调9温度"},
            {"esc9_volt", "电调9电压"},
            {"failsafe", "失控保护"},
            {"fenceb_count", "围栏越界次数"},
            {"fenceb_status", "围栏越界状态"},
            {"fenceb_type", "围栏越界类型"},
            {"fixedp", "定点"},
            {"freemem", "空闲内存"},
            {"gen_current", "发电机电流"},
            {"gen_maint_time", "发电机维护时间"},
            {"gen_runtime", "发电机运行时间"},
            {"gen_speed", "发电机转速"},
            {"gen_status", "发电机状态"},
            {"gen_voltage", "发电机电压"},
            {"geofence", "地理围栏"},
            {"gimballat", "云台纬度"},
            {"gimballng", "云台经度"},
            {"glide_ratio", "滑翔比"},
            {"gps", "GPS"},
            {"gpsh_acc", "GPS水平精度"},
            {"gpsh_acc2", "GPS水平精度2"},
            {"gpshdg_acc", "GPS航向精度"},
            {"gpshdg_acc2", "GPS航向精度2"},
            {"gpshdop", "GPS水平精度因子"},
            {"gpshdop2", "GPS水平精度因子2"},
            {"gpsstatus", "GPS状态"},
            {"gpsstatus2", "GPS状态2"},
            {"gpsv_acc", "GPS垂直精度"},
            {"gpsv_acc2", "GPS垂直精度2"},
            {"gpsvel_acc", "GPS速度精度"},
            {"gpsvel_acc2", "GPS速度精度2"},
            {"gpsyaw", "GPS航向"},
            {"gpsyaw2", "GPS航向2"},
            {"groundcourse", "地面航向"},
            {"groundcourse2", "地面航向2"},
            {"groundspeed", "地速"},
            {"groundspeed2", "地速2"},
            {"gx", "陀螺X"},
            {"gx2", "陀螺2 X"},
            {"gx3", "陀螺3 X"},
            {"gy", "陀螺Y"},
            {"gy2", "陀螺2 Y"},
            {"gy3", "陀螺3 Y"},
            {"gyro", "陀螺"},
            {"gyro2", "陀螺2"},
            {"gyrosq", "陀螺平方"},
            {"gyrosq2", "陀螺2平方"},
            {"gyrosq3", "陀螺3平方"},
            {"gz", "陀螺Z"},
            {"gz2", "陀螺2 Z"},
            {"gz3", "陀螺3 Z"},
            {"horizondist", "地平线距离"},
            {"hwvoltage", "硬件电压"},
            {"hygrohumi1", "温湿度1湿度"},
            {"hygrohumi2", "温湿度2湿度"},
            {"hygrotemp1", "温湿度1温度"},
            {"hygrotemp2", "温湿度2温度"},
            {"i2cerrors", "I2C错误数"},
            {"imu1_temp", "IMU1温度"},
            {"imu2_temp", "IMU2温度"},
            {"imu3_temp", "IMU3温度"},
            {"landed", "已着陆"},
            {"landed_state", "着陆状态"},
            {"lat", "纬度"},
            {"lat2", "纬度2"},
            {"linkqualitygcs", "地面站链路质量"},
            {"lng", "经度"},
            {"lng2", "经度2"},
            {"load", "负载"},
            {"localsnrdb", "数传本地信噪比"},
            {"logging", "日志记录"},
            {"lowairspeed", "低空速"},
            {"lowgroundspeed", "低地速"},
            {"mag2", "磁力计2"},
            {"magfield", "磁场强度"},
            {"magfield2", "磁场强度2"},
            {"magfield3", "磁场强度3"},
            {"mcumaxvolt", "MCU最大电压"},
            {"mcuminvolt", "MCU最小电压"},
            {"mcutemp", "MCU温度"},
            {"mcuvoltage", "MCU电压"},
            {"motor_control", "电机控制"},
            {"mx", "磁力计X"},
            {"mx2", "磁力计2 X"},
            {"mx3", "磁力计3 X"},
            {"my", "磁力计Y"},
            {"my2", "磁力计2 Y"},
            {"my3", "磁力计3 Y"},
            {"mz", "磁力计Z"},
            {"mz2", "磁力计2 Z"},
            {"mz3", "磁力计3 Z"},
            {"nav_bearing", "目标方位"},
            {"nav_pitch", "目标俯仰"},
            {"nav_roll", "目标横滚"},
            {"noise", "数传噪声"},
            {"opt_m_x", "光流补偿X"},
            {"opt_m_y", "光流补偿Y"},
            {"opt_qua", "光流质量"},
            {"opt_x", "光流X"},
            {"opt_y", "光流Y"},
            {"optical_flow", "光流"},
            {"packetdropremote", "远端丢包数"},
            {"pidD", "PID 微分"},
            {"pidI", "PID 积分"},
            {"pidP", "PID 比例"},
            {"pidPDmod", "PID PD修正"},
            {"pidSRate", "PID 目标角速率"},
            {"pidSRateAccZ", "PID Z轴加速度目标"},
            {"pidSRateLanding", "PID 着陆目标速率"},
            {"pidSRatePitch", "PID 俯仰目标速率"},
            {"pidSRateRoll", "PID 横滚目标速率"},
            {"pidSRateSteer", "PID 转向目标速率"},
            {"pidSRateYaw", "PID 航向目标速率"},
            {"pidachieved", "PID 实际值"},
            {"pidaxis", "PID 轴"},
            {"piddesired", "PID 期望值"},
            {"pidff", "PID 前馈"},
            {"pitch", "俯仰"},
            {"posd", "下向位置"},
            {"pose", "东向位置"},
            {"posn", "北向位置"},
            {"prearm", "预解锁"},
            {"prearmstatus", "预解锁状态"},
            {"press_abs", "绝对气压"},
            {"press_abs2", "绝对气压2"},
            {"press_temp", "气压计温度"},
            {"press_temp2", "气压计温度2"},
            {"proximity", "接近传感器"},
            {"radius", "转弯半径"},
            {"rangefinder1", "测距仪1"},
            {"rangefinder10", "测距仪10"},
            {"rangefinder2", "测距仪2"},
            {"rangefinder3", "测距仪3"},
            {"rangefinder4", "测距仪4"},
            {"rangefinder5", "测距仪5"},
            {"rangefinder6", "测距仪6"},
            {"rangefinder7", "测距仪7"},
            {"rangefinder8", "测距仪8"},
            {"rangefinder9", "测距仪9"},
            {"rate_control", "速率控制"},
            {"rateattitude", "姿态速率"},
            {"rateposition", "位置速率"},
            {"raterc", "RC速率"},
            {"ratesensors", "传感器速率"},
            {"ratestatus", "状态速率"},
            {"rc_receiver", "RC接收机"},
            {"remnoise", "远端数传噪声"},
            {"remotesnrdb", "数传远端信噪比"},
            {"remrssi", "远端数传信号强度"},
            {"revthrottle", "反推油门"},
            {"roll", "横滚"},
            {"rpm1", "转速1"},
            {"rpm2", "转速2"},
            {"rssi", "数传信号强度"},
            {"rxerrors", "接收错误数"},
            {"rxrssi", "接收机信号强度"},
            {"safetyactive", "安全开关生效"},
            {"satcom", "卫星通信"},
            {"satcount", "卫星数"},
            {"satcount2", "卫星数2"},
            {"satcountB", "卫星数B"},
            {"servovoltage", "舵机轨电压"},
            {"sonarrange", "声呐测距"},
            {"sonarvoltage", "声呐电压"},
            {"speedup", "加速倍率"},
            {"target_bearing", "目标方位"},
            {"targetairspeed", "目标空速"},
            {"targetalt", "目标高度"},
            {"targetaltd100", "目标高度除100"},
            {"ter_alt", "地形高度"},
            {"ter_curalt", "地形当前高度"},
            {"ter_load", "地形加载"},
            {"ter_pend", "地形待处理"},
            {"ter_space", "地形空间"},
            {"terrain", "地形"},
            {"terrainactive", "地形数据生效"},
            {"timeInAir", "飞行时间"},
            {"timeInAirMinSec", "飞行时间"},
            {"timeSinceArmInAir", "解锁后飞行时间"},
            {"timesincelastshot", "上次拍照至今"},
            {"toh", "到家剩余时间"},
            {"tot", "到目标剩余时间"},
            {"turng", "转弯过载"},
            {"turnrate", "转弯率"},
            {"txbuffer", "发送缓冲"},
            {"verticalspeed", "升降速度"},
            {"verticalspeed_fpm", "升降速度英尺每分"},
            {"vibeclip0", "振动削波0"},
            {"vibeclip1", "振动削波1"},
            {"vibeclip2", "振动削波2"},
            {"vibex", "振动X"},
            {"vibey", "振动Y"},
            {"vibez", "振动Z"},
            {"vlen", "速度矢量长度"},
            {"voltageflag", "电压标志"},
            {"vtol_state", "VTOL状态"},
            {"vx", "X轴速度"},
            {"vy", "Y轴速度"},
            {"vz", "Z轴速度"},
            {"watts", "功率"},
            {"wind_dir", "风向"},
            {"wind_vel", "风速"},
            {"wp_dist", "目标距离"},
            {"wpno", "目标航点"},
            {"xpdr_adsb_tx_sys_fail", "应答机ADSB发射故障"},
            {"xpdr_airborne_status", "应答机空中状态"},
            {"xpdr_board_temperature", "应答机板温度"},
            {"xpdr_es1090_tx_enabled", "应答机1090ES发射启用"},
            {"xpdr_gps_no_fix", "应答机GPS无定位"},
            {"xpdr_gps_unavail", "应答机GPS不可用"},
            {"xpdr_ident_active", "应答机识别激活"},
            {"xpdr_interrogated_since_last", "应答机上次以来被询问"},
            {"xpdr_maint_req", "应答机需要维护"},
            {"xpdr_mode_A_enabled", "应答机A模式应答启用"},
            {"xpdr_mode_A_squawk_code", "应答机A模式应答码"},
            {"xpdr_mode_C_enabled", "应答机C模式应答启用"},
            {"xpdr_mode_S_enabled", "应答机S模式应答启用"},
            {"xpdr_nacp", "应答机NACp"},
            {"xpdr_nic", "应答机NIC"},
            {"xpdr_status_pending", "应答机状态待更新"},
            {"xpdr_status_unavail", "应答机状态不可用"},
            {"xpdr_x_bit_status", "应答机X位状态"},
            {"xtrack_error", "偏航距误差"},
            {"xy_position_control", "水平位置控制"},
            {"yaw", "航向"},
            {"yaw_position", "航向位置"},
            {"pidi", "PID 积分"},
        };

        // 航点命令（MAV_CMD 名）→ 中文。只用于「绘制时」追加括号注释，
        // 绝不改下拉项的值：MP 用命令名文本反查 ID（getCmdID / ChangeColumnHeader /
        // == "TAKEOFF" 等），改值会让任务写入与列头全部失效（见项目翻译铁律）。
        static readonly Dictionary<string, string> CmdZh = new Dictionary<string, string>
        {
            {"ACCELCAL_VEHICLE_POS", "加速度校准飞行器位置"},
            {"ACTUATOR_TEST", "作动器测试"},
            {"AIRFRAME_CONFIGURATION", "机架配置"},
            {"ALTITUDE_WAIT", "等待高度"},
            {"ARC_WAYPOINT", "弧线航点"},
            {"ARM_AUTHORIZATION_REQUEST", "解锁授权请求"},
            {"ATTITUDE_TIME", "姿态时间"},
            {"BATTERY_RESET", "电池复位"},
            {"CAMERA_STOP_TRACKING", "相机停止跟踪"},
            {"CAMERA_TRACK_POINT", "相机跟踪点"},
            {"CAMERA_TRACK_RECTANGLE", "相机跟踪矩形"},
            {"CAN_FORWARD", "CAN转发"},
            {"COMPONENT_ARM_DISARM", "解锁/加锁"},
            {"CONDITION_CHANGE_ALT", "条件改高度"},
            {"CONDITION_DELAY", "条件延时"},
            {"CONDITION_DISTANCE", "条件距离"},
            {"CONDITION_GATE", "条件门"},
            {"CONDITION_LAST", "条件末尾"},
            {"CONDITION_YAW", "条件偏航"},
            {"CONFIGURE_ACTUATOR", "配置作动器"},
            {"CONTINUE_AND_CHANGE_ALT", "继续并改高度"},
            {"CONTROL_HIGH_LATENCY", "控制高延迟"},
            {"DEBUG_TRAP", "调试陷阱"},
            {"DELAY", "延时"},
            {"DO_ACCEPT_MAG_CAL", "执行接受磁校准"},
            {"DO_ADSB_OUT_IDENT", "执行广播监视输出识别"},
            {"DO_AUTOTUNE_ENABLE", "自动调参使能"},
            {"DO_AUX_FUNCTION", "辅助功能"},
            {"DO_CAM_TRIGG_DIST", "定距拍照"},
            {"DO_CANCEL_MAG_CAL", "执行取消磁校准"},
            {"DO_CHANGE_ALTITUDE", "执行改变高度"},
            {"DO_CHANGE_SPEED", "改变速度"},
            {"DO_CONTROL_VIDEO", "执行控制视频"},
            {"DO_DIGICAM_CONFIGURE", "执行相机配置"},
            {"DO_DIGICAM_CONTROL", "相机控制"},
            {"DO_ENGINE_CONTROL", "发动机控制"},
            {"DO_FENCE_ENABLE", "围栏使能"},
            {"DO_FIGURE_EIGHT", "八字飞行"},
            {"DO_FLIGHTTERMINATION", "飞行终止"},
            {"DO_FOLLOW", "跟随"},
            {"DO_FOLLOW_REPOSITION", "跟随重定位"},
            {"DO_GIMBAL_MANAGER_CONFIGURE", "执行云台管理器配置"},
            {"DO_GIMBAL_MANAGER_PITCHYAW", "执行云台管理器俯仰偏航"},
            {"DO_GO_AROUND", "复飞"},
            {"DO_GRIPPER", "夹爪"},
            {"DO_GUIDED_LIMITS", "引导限制"},
            {"DO_GUIDED_MASTER", "执行引导主控"},
            {"DO_ILLUMINATOR_CONFIGURE", "执行照明灯配置"},
            {"DO_INVERTED_FLIGHT", "倒飞"},
            {"DO_JUMP", "跳转航点"},
            {"DO_JUMP_TAG", "执行跳转标签"},
            {"DO_LAND_START", "降落起始"},
            {"DO_LAST", "执行末尾"},
            {"DO_MOTOR_TEST", "执行电机测试"},
            {"DO_MOUNT_CONFIGURE", "执行云台配置"},
            {"DO_MOUNT_CONTROL", "云台控制"},
            {"DO_MOUNT_CONTROL_QUAT", "执行云台控制四元数"},
            {"DO_ORBIT", "绕圈飞行"},
            {"DO_PARACHUTE", "开伞"},
            {"DO_PAUSE_CONTINUE", "执行暂停继续"},
            {"DO_RALLY_LAND", "集结点降落"},
            {"DO_REPEAT_RELAY", "重复继电器"},
            {"DO_REPEAT_SERVO", "重复舵机"},
            {"DO_REPOSITION", "执行重定位"},
            {"DO_RETURN_PATH_START", "开始返航路径"},
            {"DO_SEND_BANNER", "执行发送横幅"},
            {"DO_SEND_SCRIPT_MESSAGE", "发送脚本消息"},
            {"DO_SET_ACTUATOR", "设置作动器"},
            {"DO_SET_CAM_TRIGG_DIST", "设置定距拍照"},
            {"DO_SET_CAM_TRIGG_INTERVAL", "设置定时拍照"},
            {"DO_SET_GLOBAL_ORIGIN", "执行设置全局原点"},
            {"DO_SET_HOME", "设置家位置"},
            {"DO_SET_MISSION_CURRENT", "设置当前任务项"},
            {"DO_SET_MODE", "设置模式"},
            {"DO_SET_PARAMETER", "设置参数"},
            {"DO_SET_RELAY", "设置继电器"},
            {"DO_SET_RESUME_REPEAT_DIST", "设置恢复重复距离"},
            {"DO_SET_REVERSE", "设置倒退"},
            {"DO_SET_ROI", "设置兴趣点"},
            {"DO_SET_ROI_LOCATION", "设置兴趣点位置"},
            {"DO_SET_ROI_NONE", "清除兴趣点"},
            {"DO_SET_ROI_SYSID", "设置兴趣点系统"},
            {"DO_SET_ROI_WPNEXT_OFFSET", "设置下一点兴趣点偏移"},
            {"DO_SET_SAFETY_SWITCH_STATE", "执行设置安全开关状态"},
            {"DO_SET_SERVO", "设置舵机"},
            {"DO_SET_STANDARD_MODE", "设置标准模式"},
            {"DO_SET_SYS_CMP_ID", "执行设置系统组件标识"},
            {"DO_SPRAYER", "喷洒"},
            {"DO_START_MAG_CAL", "执行开始磁校准"},
            {"DO_TRIGGER_CONTROL", "执行触发控制"},
            {"DO_VTOL_TRANSITION", "多旋翼过渡"},
            {"DO_WINCH", "执行绞车"},
            {"EXTERNAL_POSITION_ESTIMATE", "外部位置估计"},
            {"EXTERNAL_WIND_ESTIMATE", "外部风估计"},
            {"FENCE_CIRCLE_EXCLUSION", "围栏圆形排除"},
            {"FENCE_CIRCLE_INCLUSION", "围栏圆形包含"},
            {"FENCE_HOME_CIRCLE_INCLUSION", "围栏家圆形包含"},
            {"FENCE_POLYGON_VERTEX_EXCLUSION", "围栏多边形顶点排除"},
            {"FENCE_POLYGON_VERTEX_INCLUSION", "围栏多边形顶点包含"},
            {"FENCE_RETURN_POINT", "围栏返回点"},
            {"FIXED_MAG_CAL", "固定磁校准"},
            {"FIXED_MAG_CAL_FIELD", "固定磁校准现场"},
            {"FIXED_MAG_CAL_YAW", "固定磁校准偏航"},
            {"FLASH_BOOTLOADER", "刷写引导程序"},
            {"FOLLOW", "跟随"},
            {"GET_HOME_POSITION", "获取家位置"},
            {"GET_MESSAGE_INTERVAL", "获取消息间隔"},
            {"GIMBAL_AXIS_CALIBRATION_STATUS", "云台轴校准状态"},
            {"GIMBAL_FULL_RESET", "云台完全复位"},
            {"GIMBAL_REQUEST_AXIS_CALIBRATION", "云台请求轴校准"},
            {"GIMBAL_RESET", "云台复位"},
            {"GUIDED_CHANGE_ALTITUDE", "引导改变高度"},
            {"GUIDED_CHANGE_HEADING", "引导改变航向"},
            {"GUIDED_CHANGE_SPEED", "引导改变速度"},
            {"GUIDED_ENABLE", "引导使能"},
            {"ILLUMINATOR_ON_OFF", "照明灯打开关闭"},
            {"IMAGE_START_CAPTURE", "开始图像采集"},
            {"IMAGE_STOP_CAPTURE", "停止图像采集"},
            {"INJECT_FAILURE", "注入故障"},
            {"JUMP_TAG", "跳转标签"},
            {"LAND", "降落"},
            {"LAND_LOCAL", "降落本地"},
            {"LAST", "末尾"},
            {"LOGGING_START", "日志开始"},
            {"LOGGING_STOP", "日志停止"},
            {"LOITER_TIME", "定时盘旋"},
            {"LOITER_TO_ALT", "盘旋到高度"},
            {"LOITER_TURN", "盘旋圈数"},
            {"LOITER_TURNS", "盘旋圈数"},
            {"LOITER_UNLIM", "无限盘旋"},
            {"LOWEHEISER_SET_STATE", "发电机设置状态"},
            {"MISSION_START", "任务开始"},
            {"NAV_ALTITUDE_WAIT", "导航高度等待"},
            {"NAV_ARC_WAYPOINT", "导航弧线航点"},
            {"NAV_ATTITUDE_TIME", "导航姿态时间"},
            {"NAV_CONTINUE_AND_CHANGE_ALT", "继续并改高度"},
            {"NAV_DELAY", "导航延时"},
            {"NAV_FENCE_CIRCLE_EXCLUSION", "导航围栏圆形排除"},
            {"NAV_FENCE_CIRCLE_INCLUSION", "导航围栏圆形包含"},
            {"NAV_FENCE_HOME_CIRCLE_INCLUSION", "导航围栏家圆形包含"},
            {"NAV_FENCE_POLYGON_VERTEX_EXCLUSION", "导航围栏多边形顶点排除"},
            {"NAV_FENCE_POLYGON_VERTEX_INCLUSION", "导航围栏多边形顶点包含"},
            {"NAV_FENCE_RETURN_POINT", "导航围栏返回点"},
            {"NAV_GUIDED_ENABLE", "导航引导使能"},
            {"NAV_LAND", "降落"},
            {"NAV_LAND_LOCAL", "导航降落本地"},
            {"NAV_LAST", "导航末尾"},
            {"NAV_LOITER_TIME", "定时盘旋"},
            {"NAV_LOITER_TO_ALT", "定高盘旋"},
            {"NAV_LOITER_TURNS", "盘旋圈数"},
            {"NAV_LOITER_UNLIM", "无限盘旋"},
            {"NAV_PATHPLANNING", "导航航迹规划"},
            {"NAV_PAYLOAD_PLACE", "投放载荷"},
            {"NAV_RALLY_POINT", "导航集结点"},
            {"NAV_RETURN_TO_LAUNCH", "返航"},
            {"NAV_ROI", "导航兴趣点"},
            {"NAV_SCRIPT_TIME", "导航脚本时间"},
            {"NAV_SET_YAW_SPEED", "设置偏航速度"},
            {"NAV_SPLINE_WAYPOINT", "样条航点"},
            {"NAV_TAKEOFF", "起飞"},
            {"NAV_TAKEOFF_LOCAL", "导航起飞本地"},
            {"NAV_VTOL_LAND", "导航多旋翼降落"},
            {"NAV_VTOL_TAKEOFF", "导航多旋翼起飞"},
            {"NAV_WAYPOINT", "航点"},
            {"OBLIQUE_SURVEY", "倾斜测绘"},
            {"OVERRIDE_GOTO", "接管前往"},
            {"PANORAMA_CREATE", "全景创建"},
            {"PATHPLANNING", "航迹规划"},
            {"PAYLOAD_CONTROL", "载荷控制"},
            {"PAYLOAD_CONTROL_DEPLOY", "载荷控制投放"},
            {"PAYLOAD_PLACE", "投放载荷"},
            {"PAYLOAD_PREPARE_DEPLOY", "载荷准备投放"},
            {"POWER_OFF_INITIATED", "电源关闭启动"},
            {"PREFLIGHT_CALIBRATION", "飞行前校准"},
            {"PREFLIGHT_REBOOT_SHUTDOWN", "飞行前重启关机"},
            {"PREFLIGHT_SET_SENSOR_OFFSETS", "飞行前设置传感器偏移"},
            {"PREFLIGHT_STORAGE", "飞行前存储"},
            {"PREFLIGHT_UAVCAN", "飞行前CAN总线"},
            {"PRS_GET_ARM", "载荷释放获取解锁"},
            {"PRS_GET_ARM_ALTI", "载荷释放获取解锁高度"},
            {"PRS_GET_BATTERY", "载荷释放获取电池"},
            {"PRS_GET_ERR", "载荷释放获取错误"},
            {"PRS_SET_ARM", "载荷释放设置解锁"},
            {"PRS_SET_ARM_ALTI", "载荷释放设置解锁高度"},
            {"PRS_SHUTDOWN", "载荷释放关机"},
            {"QSHOT_DO_CONFIGURE", "快门执行配置"},
            {"RALLY_POINT", "集结点"},
            {"REQUEST_AUTOPILOT_CAPABILITIES", "请求自驾仪能力"},
            {"REQUEST_CAMERA_CAPTURE_STATUS", "请求相机采集状态"},
            {"REQUEST_CAMERA_IMAGE_CAPTURE", "请求相机图像采集"},
            {"REQUEST_CAMERA_INFORMATION", "请求相机信息"},
            {"REQUEST_CAMERA_SETTINGS", "请求相机设置"},
            {"REQUEST_FLIGHT_INFORMATION", "请求飞行信息"},
            {"REQUEST_MESSAGE", "请求消息"},
            {"REQUEST_PROTOCOL_VERSION", "请求协议版本"},
            {"REQUEST_STORAGE_INFORMATION", "请求存储信息"},
            {"REQUEST_VIDEO_STREAM_INFORMATION", "请求视频流信息"},
            {"REQUEST_VIDEO_STREAM_STATUS", "请求视频流状态"},
            {"RESET_CAMERA_SETTINGS", "复位相机设置"},
            {"RESET_MPPT", "复位MPPT"},
            {"RETURN_TO_LAUNCH", "返航"},
            {"ROI", "兴趣点"},
            {"RUN_PREARM_CHECKS", "运行预解锁检查"},
            {"SCRIPTING", "脚本"},
            {"SCRIPT_TIME", "脚本定时"},
            {"SET_CAMERA_FOCUS", "设置相机对焦"},
            {"SET_CAMERA_MODE", "设置相机模式"},
            {"SET_CAMERA_SOURCE", "设置相机源"},
            {"SET_CAMERA_ZOOM", "设置相机变焦"},
            {"SET_EKF_SOURCE_SET", "设置导航滤波源"},
            {"SET_FACTORY_TEST_MODE", "设置工厂测试模式"},
            {"SET_GUIDED_SUBMODE_CIRCLE", "设置引导子模式圆形"},
            {"SET_GUIDED_SUBMODE_STANDARD", "设置引导子模式标准"},
            {"SET_HAGL", "设置离地高度"},
            {"SET_MESSAGE_INTERVAL", "设置消息间隔"},
            {"SET_STORAGE_USAGE", "设置存储用量"},
            {"SET_YAW_SPEED", "设置偏航速度"},
            {"SOLO_BTN_FLY_CLICK", "单机按钮飞行点击"},
            {"SOLO_BTN_FLY_HOLD", "单机按钮飞行保持"},
            {"SOLO_BTN_PAUSE_CLICK", "单机按钮暂停点击"},
            {"SPATIAL_USER_1", "空间用户1"},
            {"SPATIAL_USER_2", "空间用户2"},
            {"SPATIAL_USER_3", "空间用户3"},
            {"SPATIAL_USER_4", "空间用户4"},
            {"SPATIAL_USER_5", "空间用户5"},
            {"SPLINE_WAYPOINT", "样条航点"},
            {"START_RX_PAIR", "开始接收配对"},
            {"STORAGE_FORMAT", "存储格式化"},
            {"STORM32_DO_GIMBAL_MANAGER_CONTROL_PITCHYAW", "三轴云台执行云台管理器控制俯仰偏航"},
            {"STORM32_DO_GIMBAL_MANAGER_SETUP", "三轴云台执行云台管理器设置"},
            {"TAKEOFF", "起飞"},
            {"TAKEOFF_LOCAL", "起飞本地"},
            {"UAVCAN_GET_NODE_INFO", "CAN总线获取节点信息"},
            {"UNKNOWN", "未知"},
            {"USER_1", "用户1"},
            {"USER_2", "用户2"},
            {"USER_3", "用户3"},
            {"USER_4", "用户4"},
            {"USER_5", "用户5"},
            {"VIDEO_START_CAPTURE", "开始录像"},
            {"VIDEO_START_STREAMING", "视频开始推流"},
            {"VIDEO_STOP_CAPTURE", "停止录像"},
            {"VIDEO_STOP_STREAMING", "视频停止推流"},
            {"VTOL_LAND", "多旋翼降落"},
            {"VTOL_TAKEOFF", "多旋翼起飞"},
            {"WAYPOINT", "航点"},
            {"WAYPOINT_USER_1", "航点用户1"},
            {"WAYPOINT_USER_2", "航点用户2"},
            {"WAYPOINT_USER_3", "航点用户3"},
            {"WAYPOINT_USER_4", "航点用户4"},
            {"WAYPOINT_USER_5", "航点用户5"},
        };

        // WM_SETREDRAW：批量改几百个控件时禁止重绘，改完一次性 Update，避免打开窗口卡两秒/白条
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        const int WM_SETREDRAW = 0x000B;

        // 下拉列表悬停全文：GetComboBoxInfo 取原生 ListBox 句柄，NativeWindow 只挂 WM_MOUSEMOVE，零轮询
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetComboBoxInfo(IntPtr hwnd, ref COMBOBOXINFO pcbi);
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

        static ToolTip cmdTip;
        static ComboBox cmdCb;
        static DropListHook cmdListHook;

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
                    string n = Cb.Items[idx].ToString();
                    string z;
                    if (!CmdZh.TryGetValue(n, out z)) z = "";
                    string t = z.Length > 0 ? n + "（" + z + "）" : n;
                    Point pt = Cb.PointToClient(Control.MousePosition);
                    Tip.Hide(Cb);
                    Tip.Show(t, Cb, pt.X + 12, pt.Y + 18, 4000);
                }
                catch { }
            }
        }

        public override bool Init() { return true; }

        public override bool Loaded()
        {
            // 事件驱动：不用轮询。Loop 只以 1Hz 检查事件是否挂上（挂上后什么都不做）
            loopratehz = 1;
            try
            {
                Control mf = Host.MainForm;
                if (mf != null && !mf.IsDisposed)
                    mf.BeginInvoke((Action)HookOnce);
            }
            catch { }
            return true;
        }

        static bool HasChinese(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
                if (s[i] > 0x2E80) return true;
            return false;
        }

        // 从 "Altitude (m)" / "Time in Air (min.sec)" 抠出 " (m)" / " (min.sec)" 单位后缀
        static string UnitOf(string desc)
        {
            if (string.IsNullOrEmpty(desc)) return "";
            int p = desc.LastIndexOf('(');
            if (p < 0) return "";
            int q = desc.IndexOf(')', p);
            if (q < 0) return "";
            string u = desc.Substring(p + 1, q - p - 1);
            if (u.Length == 0 || u.Length > 12) return "";
            return " (" + u + ")";
        }

        // 取 QuickView 绑定的字段名：优先 number 绑定，兜底 Tag
        static string FieldOf(QuickView qv)
        {
            try
            {
                foreach (Binding b in qv.DataBindings)
                {
                    if (b.PropertyName != "number") continue;
                    string f = b.BindingMemberInfo.BindingField;
                    if (!string.IsNullOrEmpty(f)) return f;
                }
            }
            catch { }
            try { if (qv.Tag != null) return qv.Tag.ToString(); } catch { }
            return "";
        }

        // 官方 zh-Hans 已译的项也要按用户指定改名（如「航点编号」→「目标航点」）
        static readonly HashSet<string> ForceZh = new HashSet<string>(new string[]
        {
            "ch3percent", "wpno", "wp_dist"
        });

        // 只递归找一次「快速」页（tabQuick）并缓存；事件触发时只扫这几十个控件，不扫整棵主窗体树
        Control quickRoot;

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

        static void TranslateQuickViews(Control c)
        {
            if (c == null) return;
            foreach (Control ch in c.Controls)
            {
                QuickView qv = ch as QuickView;
                if (qv != null)
                {
                    try
                    {
                        string d = qv.desc;
                        if (!string.IsNullOrEmpty(d))
                        {
                            string f = FieldOf(qv);
                            string zh;
                            if (!string.IsNullOrEmpty(f) && FieldZh.TryGetValue(f, out zh))
                            {
                                // 已有中文的项默认不碰（保护测距仪/官方译名），强制项除外
                                if (!HasChinese(d) || ForceZh.Contains(f))
                                {
                                    string nd = zh + UnitOf(d);
                                    if (qv.desc != nd) qv.desc = nd;
                                }
                            }
                        }
                    }
                    catch { }
                }
                TranslateQuickViews(ch);
            }
        }

        // 文本估宽：中文/全角 1×字高，英数 0.55×字高，+20 给勾选框与边距
        // 不用 TextRenderer.MeasureText 逐控件量（500 次 GDI 调用会让 ShowDialog 卡住）
        static int EstWidth(string t, int h, int asciiW)
        {
            int w = 20;
            for (int i = 0; i < t.Length; i++)
                w += (t[i] > 0x2E80) ? h : asciiW;
            return w;
        }

        // 每列独立列宽（原实现全表统一最宽列，短列留大片空白）：列优先分组，取能放下的最大列数
        static void RelayoutSelectForm(Form f, List<CheckBox> boxes)
        {
            if (f == null || boxes == null || boxes.Count == 0) return;
            int n = boxes.Count;
            int h = (int)(f.Font.Size * 1.5f + 0.5f);
            if (h < 12) h = 12;
            int asciiW = (int)(h * 0.55f);
            int[] ws = new int[n];
            for (int i = 0; i < n; i++) ws[i] = EstWidth(boxes[i].Text, h, asciiW);

            int avail = f.ClientSize.Width - 12;
            int bestCols = 1, bestRows = n;
            int[] bestW = null;
            for (int c = 1; c <= n; c++)
            {
                int r = n / c + ((n % c == 0) ? 0 : 1);
                int[] cw = new int[c];
                int total = 0;
                for (int j = 0; j < c; j++)
                {
                    int mx = 0;
                    for (int k = j * r; k < n && k < (j + 1) * r; k++)
                        if (ws[k] > mx) mx = ws[k];
                    if (mx < 90) mx = 90;
                    cw[j] = mx;
                    total += mx + 4;
                }
                if (total <= avail || c == 1) { bestCols = c; bestRows = r; bestW = cw; }
            }
            if (bestW == null) { bestW = new int[1]; bestW[0] = avail; }

            int[] colX = new int[bestCols];
            int x = 4;
            for (int j = 0; j < bestCols; j++) { colX[j] = x; x += bestW[j] + 4; }
            int rowH = 17;
            for (int i = 0; i < n; i++)
            {
                CheckBox cb = boxes[i];
                int col = i / bestRows;
                int row = i % bestRows;
                if (col >= bestCols) col = bestCols - 1;
                // 一次 Bounds 赋值代替 Size + Location 两次，减少一半布局/重绘触发
                Rectangle rc = new Rectangle(colX[col], 2 + row * rowH, bestW[col], rowH);
                if (cb.Bounds != rc) cb.Bounds = rc;
            }
            f.AutoScrollMinSize = new Size(x + 4, bestRows * rowH + 10);
        }

        // Display This 选择窗：Name="select"，内含若干 CheckBox，Name = 原字段名，Text = 描述/字段名
        static void TranslateSelectForm(Form f)
        {
            if (f == null || f.IsDisposed) return;
            // 一窗只处理一次（Tag 标记）
            if (f.Tag != null && f.Tag.ToString() == "zhdisplay") return;
            try
            {
                List<CheckBox> boxes = new List<CheckBox>();
                foreach (Control c in f.Controls)
                {
                    CheckBox cb = c as CheckBox;
                    if (cb != null) boxes.Add(cb);
                }
                if (boxes.Count == 0) return;
                // 禁止重绘 + 挂起布局：整批改完一次性画，避免几百次重绘把 ShowDialog 卡住
                IntPtr hwnd = f.Handle;
                SendMessage(hwnd, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                try
                {
                    f.SuspendLayout();
                    try
                    {
                        // 先关 AutoSize，改文本时不再逐个撑开重排
                        foreach (CheckBox cb in boxes)
                            if (cb.AutoSize) cb.AutoSize = false;
                        foreach (CheckBox cb in boxes)
                        {
                            string t = cb.Text;
                            if (string.IsNullOrEmpty(t)) continue;
                            // 幂等：已含「（…）」格式则跳过
                            if (t.EndsWith("）") && t.IndexOf('（') >= 0) continue;
                            if (HasChinese(t)) continue;   // 自定义字段名等已有中文的不动
                            string zh;
                            if (!FieldZh.TryGetValue(cb.Name, out zh)) continue;
                            string nt = cb.Name + "（" + zh + "）";
                            if (cb.Text != nt) cb.Text = nt;
                        }
                        RelayoutSelectForm(f, boxes);
                    }
                    finally { f.ResumeLayout(false); }
                }
                finally
                {
                    SendMessage(hwnd, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                    f.Invalidate(true);
                    f.Update();
                }
                f.Tag = "zhdisplay";
            }
            catch { }
        }

        // 挂一次事件：快速栏页显示/加控件/切页签、主窗体失焦（模态选择窗打开）时即时翻译
        bool hooked;

        void HookOnce()
        {
            if (hooked) return;
            try
            {
                Control mf = Host.MainForm;
                if (mf == null || mf.IsDisposed) return;
                quickRoot = FindByName(mf, "tabQuick");
                if (quickRoot == null) return;   // 页面还没建好，下个 Loop 再试
                Control tlp = FindByName(mf, "tableLayoutPanelQuick");
                Control tabs = FindByName(mf, "tabControlactions");
                quickRoot.VisibleChanged += OnQuickChanged;
                if (tlp != null) tlp.ControlAdded += OnControlAdded;
                if (tabs != null)
                {
                    // 反射挂页签切换事件，避免强依赖 TabControl 类型
                    System.Reflection.EventInfo ei = tabs.GetType().GetEvent("SelectedIndexChanged");
                    if (ei != null) ei.AddEventHandler(tabs, new EventHandler(OnQuickChanged));
                }
                Form fm = mf as Form;
                if (fm != null) fm.Deactivate += OnMainDeactivate;
                mf.ControlAdded += OnMainControlAdded;
                hooked = true;
                OnQuickChanged(null, EventArgs.Empty);   // 启动时立即译一次
                HookPlanner();                          // 飞行计划页可能已加载
            }
            catch { }
        }

        void OnQuickChanged(object sender, EventArgs e)
        {
            try { if (quickRoot != null && !quickRoot.IsDisposed) TranslateQuickViews(quickRoot); }
            catch { }
        }

        void OnControlAdded(object sender, ControlEventArgs e)
        {
            OnQuickChanged(sender, EventArgs.Empty);
        }

        void OnMainDeactivate(object sender, EventArgs e)
        {
            // ShowDialog 打开 Display This 时主窗体失焦，此时处理选择窗（无需轮询）
            try
            {
                FormCollection forms = Application.OpenForms;
                for (int i = 0; i < forms.Count; i++)
                {
                    Form f = forms[i];
                    if (f != null && f.Name == "select") TranslateSelectForm(f);
                }
            }
            catch { }
        }

        // ───────── 飞行计划页：航点命令下拉加「原名（中文）」注释（只改绘制，不改值）─────────
        bool plannerHooked;

        void HookPlanner()
        {
            if (plannerHooked) return;
            try
            {
                Control mf = Host.MainForm;
                if (mf == null || mf.IsDisposed) return;
                DataGridView dgv = FindByName(mf, "Commands") as DataGridView;
                if (dgv == null) return;
                // 列级 DropDownWidth 才是源头：编辑控件的 DropDownWidth 会被 DataGridView 重设，
                // 只在 EditingControlShowing 里设会被覆盖（实测下拉仍只有约 200px，中文被裁）
                foreach (DataGridViewColumn col in dgv.Columns)
                {
                    DataGridViewComboBoxColumn cc = col as DataGridViewComboBoxColumn;
                    if (cc != null && cc.Items.Contains("WAYPOINT")) cc.DropDownWidth = 620;
                }
                dgv.EditingControlShowing += OnEditingControlShowing;
                dgv.CellMouseEnter += OnCmdCellEnter;
                dgv.CellMouseLeave += OnCmdCellLeave;
                plannerHooked = true;
            }
            catch { }
        }

        void OnMainControlAdded(object sender, ControlEventArgs e)
        {
            if (!plannerHooked) HookPlanner();
        }

        void OnEditingControlShowing(object sender, DataGridViewEditingControlShowingEventArgs e)
        {
            try
            {
                ComboBox cb = e.Control as ComboBox;
                if (cb == null) return;
                // 只认命令列（Items 里含 WAYPOINT），不碰 Frame 等其他下拉列
                bool isCmd = false;
                foreach (object it in cb.Items)
                {
                    if (it != null && it.ToString() == "WAYPOINT") { isCmd = true; break; }
                }
                if (!isCmd) return;
                cmdCb = cb;
                if (cmdTip == null) { cmdTip = new ToolTip(); cmdTip.ShowAlways = true; }
                cb.DrawMode = DrawMode.OwnerDrawFixed;
                cb.DrawItem -= OnDrawCmd;
                cb.DrawItem += OnDrawCmd;
                cb.DropDown -= OnCmdDropDown;
                cb.DropDown += OnCmdDropDown;
                cb.DropDownClosed -= OnCmdDropDownClosed;
                cb.DropDownClosed += OnCmdDropDownClosed;
                // 自适应下拉宽度：字符估宽让「原名（中文）」全文显示，不用 GDI 逐项测量
                int ch = (int)(cb.Font.Size * 1.5f + 0.5f);
                if (ch < 12) ch = 12;
                int ca = (int)(ch * 0.55f);
                int mw = 0;
                foreach (object it in cb.Items)
                {
                    string n = it == null ? "" : it.ToString();
                    string z;
                    if (!CmdZh.TryGetValue(n, out z)) z = "";
                    string t = z.Length > 0 ? n + "（" + z + "）" : n;
                    int w = 26;
                    for (int i = 0; i < t.Length; i++) w += (t[i] > 0x2E80) ? ch : ca;
                    if (w > mw) mw = w;
                }
                if (mw < 280) mw = 280;
                if (mw > 620) mw = 620;
                cb.DropDownWidth = mw;
            }
            catch { }
        }

        bool IsCmdColumn(DataGridView dgv, int ci)
        {
            if (ci < 0 || ci >= dgv.Columns.Count) return false;
            DataGridViewColumn col = dgv.Columns[ci];
            if (col.Name == "Command") return true;
            DataGridViewComboBoxColumn cc = col as DataGridViewComboBoxColumn;
            return cc != null && cc.Items.Contains("WAYPOINT");
        }

        // 鼠标放到 Cmd 单元格上显示全文；CellToolTipTextNeeded 在 MP 里不触发，改用 CellMouseEnter + ToolTip
        void OnCmdCellEnter(object sender, DataGridViewCellMouseEventArgs e)
        {
            try
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                DataGridView dgv = sender as DataGridView;
                if (dgv == null || !IsCmdColumn(dgv, e.ColumnIndex)) return;
                object v = dgv.Rows[e.RowIndex].Cells[e.ColumnIndex].Value;
                if (v == null) return;
                string n = v.ToString();
                string z;
                if (!CmdZh.TryGetValue(n, out z)) z = "";
                if (z.Length == 0) return;
                if (cmdTip == null) { cmdTip = new ToolTip(); cmdTip.ShowAlways = true; }
                Point pt = dgv.PointToClient(Control.MousePosition);
                cmdTip.Show(n + "（" + z + "）", dgv, pt.X + 12, pt.Y + 18, 4000);
            }
            catch { }
        }

        void OnCmdCellLeave(object sender, DataGridViewCellEventArgs e)
        {
            try { if (cmdTip != null && cmdCb != null && cmdCb.IsDisposed == false) cmdTip.Hide(cmdCb); }
            catch { }
        }

        // 下拉展开时把原生 ListBox 子类化，鼠标移到哪一项就显示那一项的「原名（中文）」全文
        void OnCmdDropDown(object sender, EventArgs e)
        {
            try
            {
                ComboBox cb = sender as ComboBox;
                if (cb == null) return;
                COMBOBOXINFO ci = new COMBOBOXINFO();
                ci.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(COMBOBOXINFO));
                if (!GetComboBoxInfo(cb.Handle, ref ci) || ci.hwndList == IntPtr.Zero) return;
                if (cmdListHook == null) cmdListHook = new DropListHook();
                cmdListHook.Cb = cb;
                cmdListHook.Tip = cmdTip;
                cmdListHook.LastIdx = -1;
                if (cmdListHook.Handle != ci.hwndList)
                {
                    if (cmdListHook.Handle != IntPtr.Zero) cmdListHook.ReleaseHandle();
                    cmdListHook.AssignHandle(ci.hwndList);
                }
            }
            catch { }
        }

        void OnCmdDropDownClosed(object sender, EventArgs e)
        {
            try
            {
                if (cmdTip != null && cmdCb != null) cmdTip.Hide(cmdCb);
                if (cmdListHook != null && cmdListHook.Handle != IntPtr.Zero) cmdListHook.ReleaseHandle();
            }
            catch { }
        }

        void OnDrawCmd(object sender, DrawItemEventArgs e)
        {
            try
            {
                if (e.Index < 0) return;
                ComboBox cb = sender as ComboBox;
                if (cb == null) return;
                string name = cb.Items[e.Index].ToString();
                string zh;
                if (!CmdZh.TryGetValue(name, out zh)) zh = "";
                string text = zh.Length > 0 ? name + "（" + zh + "）" : name;
                e.DrawBackground();
                using (SolidBrush br = new SolidBrush(e.ForeColor))
                    e.Graphics.DrawString(text, e.Font, br, e.Bounds.X + 2, e.Bounds.Y + 1);
                e.DrawFocusRectangle();
            }
            catch { }
        }

        public override bool Loop()
        {
            // 仅在事件尚未挂上时（页面晚加载）做极轻重试；挂上后完全空转
            try
            {
                if (!hooked)
                {
                    Control mf = Host.MainForm;
                    if (mf != null && !mf.IsDisposed)
                        mf.BeginInvoke((Action)HookOnce);
                }
                else if (!plannerHooked)
                {
                    HookPlanner();   // 飞行计划页懒加载，1Hz 只试到挂上为止
                }
            }
            catch { }
            return true;
        }

        public override bool Exit() { return true; }
    }
}
