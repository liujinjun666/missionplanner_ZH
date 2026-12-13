# -*- coding: utf-8 -*-
"""
生成 mp-cn/zh-display-cn.cs（快速栏 / Display This 中文化插件）。

数据来源：交接包缓存的官方 CurrentState.cs（v1.3.9679 对应版本）
  - [DisplayText("...")] 与 public 数值属性名 -> 字段名集合
  - 字段名 -> 中文名：显式表 + 规则化生成，覆盖约 500 个字段
产出：一个自带字典的运行时插件 .cs（UTF-8 + LF）

用法：python gen_display_dict.py
"""
import re
import os

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, '..', '.workbuddy', 'MP中文化_交接包_1.3.9679.3015',
                   '06_关键源码缓存', 'CurrentState.cs')
OUT = os.path.join(HERE, 'zh-display-cn.cs')

# ── 字段名 -> 中文名（不带单位；Display This 用「中文名（原名）」，快速栏用「中文名 (单位)」）──
EXPLICIT = {
    'roll': '横滚', 'pitch': '俯仰', 'yaw': '航向', 'SSA': '侧滑角', 'AOA': '迎角',
    'groundcourse': '地面航向', 'groundcourse2': '地面航向2', 'lat': '纬度', 'lng': '经度',
    'lat2': '纬度2', 'lng2': '经度2', 'alt': '高度', 'altasl': '海拔高度', 'altasl2': '海拔高度2',
    'vx': 'X轴速度', 'vy': 'Y轴速度', 'vz': 'Z轴速度', 'altoffsethome': '家高度偏移',
    'gpsstatus': 'GPS状态', 'gpsstatus2': 'GPS状态2', 'gpshdop': 'GPS水平精度因子',
    'gpshdop2': 'GPS水平精度因子2', 'satcount': '卫星数', 'satcount2': '卫星数2',
    'satcountB': '卫星数B', 'gpsh_acc': 'GPS水平精度', 'gpsh_acc2': 'GPS水平精度2',
    'gpsv_acc': 'GPS垂直精度', 'gpsv_acc2': 'GPS垂直精度2', 'gpsvel_acc': 'GPS速度精度',
    'gpsvel_acc2': 'GPS速度精度2', 'gpshdg_acc': 'GPS航向精度', 'gpshdg_acc2': 'GPS航向精度2',
    'gpsyaw': 'GPS航向', 'gpsyaw2': 'GPS航向2',
    'airspeed': '空速', 'groundspeed': '地速', 'groundspeed2': '地速2',
    'targetairspeed': '目标空速', 'asratio': '空速比', 'airspeed1_temp': '空速计1温度',
    'airspeed2_temp': '空速计2温度', 'lowairspeed': '低空速', 'lowgroundspeed': '低地速',
    'ax': '加速度X', 'ay': '加速度Y', 'az': '加速度Z', 'gx': '陀螺X', 'gy': '陀螺Y', 'gz': '陀螺Z',
    'mx': '磁力计X', 'my': '磁力计Y', 'mz': '磁力计Z',
    'ax2': '加速度2 X', 'ay2': '加速度2 Y', 'az2': '加速度2 Z',
    'gx2': '陀螺2 X', 'gy2': '陀螺2 Y', 'gz2': '陀螺2 Z',
    'mx2': '磁力计2 X', 'my2': '磁力计2 Y', 'mz2': '磁力计2 Z',
    'ax3': '加速度3 X', 'ay3': '加速度3 Y', 'az3': '加速度3 Z',
    'gx3': '陀螺3 X', 'gy3': '陀螺3 Y', 'gz3': '陀螺3 Z',
    'mx3': '磁力计3 X', 'my3': '磁力计3 Y', 'mz3': '磁力计3 Z',
    'imu1_temp': 'IMU1温度', 'imu2_temp': 'IMU2温度', 'imu3_temp': 'IMU3温度',
    'hygrotemp1': '温湿度1温度', 'hygrotemp2': '温湿度2温度',
    'hygrohumi1': '温湿度1湿度', 'hygrohumi2': '温湿度2湿度',
    'failsafe': '失控保护', 'rxrssi': '接收机信号强度', 'crit_AOA': '临界迎角',
    'verticalspeed': '升降速度', 'glide_ratio': '滑翔比', 'nav_roll': '目标横滚',
    'nav_pitch': '目标俯仰', 'nav_bearing': '目标方位', 'target_bearing': '目标方位',
    'wp_dist': '目标距离', 'alt_error': '高度误差', 'ber_error': '方位误差',
    'aspd_error': '空速误差', 'xtrack_error': '偏航距误差',
    'wpno': '目标航点', 'ch3percent': '油门', 'mode': '飞行模式', 'climbrate': '爬升率',
    'tot': '到目标剩余时间', 'toh': '到家剩余时间', 'distTraveled': '行驶距离',
    'timeSinceArmInAir': '解锁后飞行时间', 'timeInAir': '飞行时间', 'timeInAirMinSec': '飞行时间',
    'turnrate': '转弯率', 'radius': '转弯半径', 'wind_dir': '风向', 'wind_vel': '风速',
    'battery_voltage': '电池电压', 'battery_remaining': '电池剩余', 'current': '电池电流',
    'battery_usedmah': '电池已用容量', 'battery_temp': '电池温度',
    'battery_remainmin': '电池剩余时间', 'battery_kmleft': '电池剩余里程',
    'battery_mahperkm': '电池每公里耗电', 'battery_voltage2': '电池2电压',
    'DistToHome': '回家距离', 'DistFromMovingBase': '到移动基站距离',
    'ELToMAV': '到飞行器仰角', 'AZToMAV': '到飞行器方位', 'sonarrange': '声呐测距',
    'sonarvoltage': '声呐电压', 'rssi': '数传信号强度', 'remrssi': '远端数传信号强度',
    'noise': '数传噪声', 'remnoise': '远端数传噪声', 'localsnrdb': '数传本地信噪比',
    'remotesnrdb': '数传远端信噪比', 'DistRSSIRemain': '数传估算剩余距离',
    'errors_count1': '错误类型1', 'errors_count2': '错误类型2', 'errors_count3': '错误类型3',
    'errors_count4': '错误计数4', 'hwvoltage': '硬件电压', 'boardvoltage': '主板电压',
    'servovoltage': '舵机轨电压', 'voltageflag': '电压标志', 'ter_curalt': '地形当前高度',
    'ter_alt': '地形高度', 'opt_m_x': '光流补偿X', 'opt_m_y': '光流补偿Y',
    'opt_x': '光流X', 'opt_y': '光流Y', 'opt_qua': '光流质量',
    'efi_baro': 'EFI 大气压', 'efi_headtemp': 'EFI 缸头温度', 'efi_load': 'EFI 负载',
    'efi_health': 'EFI 健康状态', 'efi_exhasttemp': 'EFI 排气温度',
    'efi_intaketemp': 'EFI 进气温度', 'efi_rpm': 'EFI 转速', 'efi_fuelflow': 'EFI 燃油流量',
    'efi_fuelconsumed': 'EFI 已耗燃油', 'efi_fuelpressure': 'EFI 燃油压力',
    'mcumaxvolt': 'MCU最大电压', 'mcuminvolt': 'MCU最小电压', 'mcuvoltage': 'MCU电压',
    'mcutemp': 'MCU温度', 'fenceb_count': '围栏越界次数', 'fenceb_status': '围栏越界状态',
    'fenceb_type': '围栏越界类型', 'posn': '北向位置', 'pose': '东向位置', 'posd': '下向位置',
    'armed': '已解锁', 'landed': '已着陆', 'landed_state': '着陆状态',
    'connected': '已连接', 'prearm': '预解锁', 'prearmstatus': '预解锁状态',
    'safetyactive': '安全开关生效', 'terrainactive': '地形数据生效', 'vtol_state': 'VTOL状态',
    'geofence': '地理围栏', 'GeoFenceDist': '地理围栏距离', 'terrain': '地形',
    'gps': 'GPS', 'ahrs': '姿态解算', 'barometer': '气压计', 'compass': '罗盘',
    'gyro': '陀螺', 'gyro2': '陀螺2', 'accel2': '加速度2', 'accelerometer': '加速度计',
    'optical_flow': '光流', 'proximity': ' proximity', 'mag2': '磁力计2',
    'rc_receiver': 'RC接收机', 'logging': '日志记录', 'battery': '电池',
    'motor_control': '电机控制', 'rate_control': '速率控制', 'attitude_stabilization': '姿态稳定',
    'altitude_control': '高度控制', 'xy_position_control': '水平位置控制',
    'yaw_position': '航向位置', 'prearm': '预解锁', 'satcom': '卫星通信',
    'KIndex': 'K指数', 'accelsq': '加速度平方', 'accelsq2': '加速度2平方',
    'accelsq3': '加速度3平方', 'gyrosq': '陀螺平方', 'gyrosq2': '陀螺2平方',
    'gyrosq3': '陀螺3平方', 'altd100': '高度除100', 'altd1000': '高度除1000',
    'targetaltd100': '目标高度除100', 'horizondist': '地平线距离', 'vlen': '速度矢量长度',
    'watts': '功率', 'turng': '转弯过载', 'verticalspeed_fpm': '升降速度英尺每分',
    'magfield': '磁场强度', 'magfield2': '磁场强度2', 'magfield3': '磁场强度3',
    'linkqualitygcs': '地面站链路质量', 'packetdropremote': '远端丢包数',
    'rxerrors': '接收错误数', 'i2cerrors': 'I2C错误数', 'freemem': '空闲内存',
    'load': '负载', 'txbuffer': '发送缓冲', 'speedup': '加速倍率',
    'brklevel': '刹车量', 'revthrottle': '反推油门', 'fixedp': '定点',
    'campointa': '相机点A', 'campointb': '相机点B', 'campointc': '相机点C',
    'capabilities': '能力标志', 'gimballat': '云台纬度', 'gimballng': '云台经度',
    'timesincelastshot': '上次拍照至今', 'targetalt': '目标高度',
    'ter_load': '地形加载', 'ter_pend': '地形待处理', 'ter_space': '地形空间',
    'ekfstatus': 'EKF状态', 'ekfflags': 'EKF标志', 'ekfposhor': 'EKF水平位置',
    'ekfposvert': 'EKF垂直位置', 'ekfvelv': 'EKF垂直速度', 'ekfcompv': 'EKF罗盘方差',
    'ekfteralt': 'EKF地形高度', 'press_abs': '绝对气压', 'press_abs2': '绝对气压2',
    'press_temp': '气压计温度', 'press_temp2': '气压计温度2',
    'differential_pressure': '差压', 'QNH': '修正海压', 'HomeAlt': '家高度',
    'GROUND_TRUTH': '真值', 'LASER_POSITION': '激光定位', 'VISION_POSITION': '视觉定位',
    'Value': '数值', 'geofence': '地理围栏', 'rpm1': '转速1', 'rpm2': '转速2',
    'vibex': '振动X', 'vibey': '振动Y', 'vibez': '振动Z',
    'vibeclip0': '振动削波0', 'vibeclip1': '振动削波1', 'vibeclip2': '振动削波2',
    'rateattitude': '姿态速率', 'rateposition': '位置速率', 'raterc': 'RC速率',
    'ratesensors': '传感器速率', 'ratestatus': '状态速率',
    'pidP': 'PID 比例', 'pidI': 'PID 积分', 'pidi': 'PID 积分', 'pidD': 'PID 微分',
    'pidff': 'PID 前馈', 'pidachieved': 'PID 实际值', 'piddesired': 'PID 期望值',
    'pidaxis': 'PID 轴', 'pidPDmod': 'PID PD修正', 'pidSRate': 'PID 目标角速率',
    'pidSRateAccZ': 'PID Z轴加速度目标', 'pidSRateLanding': 'PID 着陆目标速率',
    'pidSRatePitch': 'PID 俯仰目标速率', 'pidSRateRoll': 'PID 横滚目标速率',
    'pidSRateSteer': 'PID 转向目标速率', 'pidSRateYaw': 'PID 航向目标速率',
    'gen_current': '发电机电流', 'gen_maint_time': '发电机维护时间',
    'gen_runtime': '发电机运行时间', 'gen_speed': '发电机转速',
    'gen_status': '发电机状态', 'gen_voltage': '发电机电压',
    'xpdr_es1090_tx_enabled': '应答机1090ES发射启用',
    'xpdr_mode_S_enabled': '应答机S模式应答启用',
    'xpdr_mode_C_enabled': '应答机C模式应答启用',
    'xpdr_mode_A_enabled': '应答机A模式应答启用',
    'xpdr_ident_active': '应答机识别激活', 'xpdr_x_bit_status': '应答机X位状态',
    'xpdr_interrogated_since_last': '应答机上次以来被询问',
    'xpdr_airborne_status': '应答机空中状态',
    'xpdr_mode_A_squawk_code': '应答机A模式应答码', 'xpdr_nic': '应答机NIC',
    'xpdr_nacp': '应答机NACp', 'xpdr_board_temperature': '应答机板温度',
    'xpdr_maint_req': '应答机需要维护', 'xpdr_adsb_tx_sys_fail': '应答机ADSB发射故障',
    'xpdr_gps_unavail': '应答机GPS不可用', 'xpdr_gps_no_fix': '应答机GPS无定位',
    'xpdr_status_unavail': '应答机无状态消息', 'xpdr_status_pending': '应答机状态待更新',
    'xpdr_flight_id': '应答机航班号',
    'xpdr_status_unavail': '应答机状态不可用',
}
# 修正误写
EXPLICIT['proximity'] = '接近传感器'


def num(n):
    return n if n else ''


# ── 规则化（顺序敏感）──
def rule_zh(name):
    m = re.match(r'^battery_voltage(\d*)$', name)
    if m: return '电池' + num(m.group(1)) + '电压'
    m = re.match(r'^battery_remaining(\d*)$', name)
    if m: return '电池' + num(m.group(1)) + '剩余'
    m = re.match(r'^battery_remainmin(\d*)$', name)
    if m: return '电池' + num(m.group(1)) + '剩余时间'
    m = re.match(r'^battery_usedmah(\d*)$', name)
    if m: return '电池' + num(m.group(1)) + '已用容量'
    m = re.match(r'^battery_temp(\d*)$', name)
    if m: return '电池' + num(m.group(1)) + '温度'
    m = re.match(r'^battery_cell(\d+)$', name)
    if m: return '电池电芯' + m.group(1)
    m = re.match(r'^current(\d*)$', name)
    if m: return '电池' + num(m.group(1)) + '电流'
    m = re.match(r'^esc(\d+)_(rpm|volt|curr|temp)$', name)
    if m:
        return '电调' + m.group(1) + {'rpm': '转速', 'volt': '电压', 'curr': '电流', 'temp': '温度'}[m.group(2)]
    m = re.match(r'^ch(\d+)(in|out|percent)$', name)
    if m:
        return '通道' + m.group(1) + {'in': '输入', 'out': '输出', 'percent': '百分比'}[m.group(2)]
    m = re.match(r'^customfield(\d+)$', name)
    if m: return '自定义字段' + m.group(1)
    m = re.match(r'^rangefinder(\d+)$', name)
    if m: return '测距仪' + m.group(1)
    m = re.match(r'^ahrs2_(alt|lat|lng|pitch|roll|yaw)$', name)
    if m:
        return '姿态2 ' + {'alt': '高度', 'lat': '纬度', 'lng': '经度',
                          'pitch': '俯仰', 'roll': '横滚', 'yaw': '航向'}[m.group(1)]
    return None


# 通用词表兜底
WORDS = [
    ('battery', '电池'), ('voltage', '电压'), ('remaining', '剩余'), ('current', '电流'),
    ('temp', '温度'), ('rpm', '转速'), ('esc', '电调'), ('gps', 'GPS'), ('wp', '航点'),
    ('alt', '高度'), ('airspeed', '空速'), ('groundspeed', '地速'), ('speed', '速度'),
    ('vel', '速度'), ('acc', '精度'), ('accel', '加速度'), ('gyro', '陀螺'), ('mag', '磁力计'),
    ('imu', 'IMU'), ('ekf', 'EKF'), ('ter', '地形'), ('gen', '发电机'), ('mcu', 'MCU'),
    ('pid', 'PID'), ('vibe', '振动'), ('clip', '削波'), ('rate', '速率'), ('status', '状态'),
    ('flags', '标志'), ('count', '计数'), ('errors', '错误'), ('error', '误差'),
    ('dist', '距离'), ('home', '家'), ('target', '目标'), ('nav', '导航'), ('bearing', '方位'),
    ('wind', '风'), ('turn', '转弯'), ('radius', '半径'), ('time', '时间'), ('inair', '空中'),
    ('sonar', '声呐'), ('rssi', '信号强度'), ('noise', '噪声'), ('snr', '信噪比'),
    ('remote', '远端'), ('local', '本地'), ('rem', '远端'), ('rx', '接收'), ('tx', '发送'),
    ('link', '链路'), ('packet', '包'), ('buffer', '缓冲'), ('load', '负载'), ('mem', '内存'),
    ('servo', '舵机'), ('board', '主板'), ('hw', '硬件'), ('volt', '电压'), ('press', '气压'),
    ('flow', '光流'), ('opt', '光流'), ('xy', '水平'), ('pos', '位置'), ('fence', '围栏'),
    ('health', '健康'), ('mode', '模式'), ('state', '状态'), ('active', '生效'),
    ('enabled', '启用'), ('fail', '故障'), ('used', '已用'), ('mah', '毫安时'),
    ('min', '最小'), ('max', '最大'), ('sq', '平方'), ('fpm', '英尺每分'), ('dd', '度'),
    ('deg', '度'), ('sec', '秒'), ('pct', '百分比'), ('percent', '百分比'),
    ('in', '输入'), ('out', '输出'), ('x', 'X'), ('y', 'Y'), ('z', 'Z'),
    ('2', '2'), ('3', '3'), ('1', '1'), ('4', '4'), ('5', '5'), ('6', '6'),
    ('7', '7'), ('8', '8'), ('9', '9'), ('0', '0'),
]


def words_zh(name):
    s = name.lower()
    out = []
    i = 0
    while i < len(s):
        hit = None
        for en, zh in WORDS:
            if s.startswith(en, i):
                hit = (en, zh)
                break
        if hit:
            out.append(hit[1])
            i += len(hit[0])
        else:
            if s[i] not in '_-':
                out.append(s[i])
            i += 1
    return ''.join(out)


def zh_of(name):
    if name in EXPLICIT:
        return EXPLICIT[name]
    r = rule_zh(name)
    if r:
        return r
    return words_zh(name)



# ── 航点命令（MAV_CMD）中文名生成：数据来自 mavlink common.xml + ardupilotmega.xml 的 MAV_CMD 枚举 ──
# 命令名并集：本机 MAVLink.dll 的 MAV_CMD 枚举字段 + mavlink common/ardupilotmega.xml + 旧版字典键
CMD_NAMES = """ACCELCAL_VEHICLE_POS
ACTUATOR_TEST
AIRFRAME_CONFIGURATION
ALTITUDE_WAIT
ARC_WAYPOINT
ARM_AUTHORIZATION_REQUEST
ATTITUDE_TIME
BATTERY_RESET
CAMERA_STOP_TRACKING
CAMERA_TRACK_POINT
CAMERA_TRACK_RECTANGLE
CAN_FORWARD
COMPONENT_ARM_DISARM
CONDITION_CHANGE_ALT
CONDITION_DELAY
CONDITION_DISTANCE
CONDITION_GATE
CONDITION_LAST
CONDITION_YAW
CONFIGURE_ACTUATOR
CONTINUE_AND_CHANGE_ALT
CONTROL_HIGH_LATENCY
DEBUG_TRAP
DELAY
DO_ACCEPT_MAG_CAL
DO_ADSB_OUT_IDENT
DO_AUTOTUNE_ENABLE
DO_AUX_FUNCTION
DO_CAM_TRIGG_DIST
DO_CANCEL_MAG_CAL
DO_CHANGE_ALTITUDE
DO_CHANGE_SPEED
DO_CONTROL_VIDEO
DO_DIGICAM_CONFIGURE
DO_DIGICAM_CONTROL
DO_ENGINE_CONTROL
DO_FENCE_ENABLE
DO_FIGURE_EIGHT
DO_FLIGHTTERMINATION
DO_FOLLOW
DO_FOLLOW_REPOSITION
DO_GIMBAL_MANAGER_CONFIGURE
DO_GIMBAL_MANAGER_PITCHYAW
DO_GO_AROUND
DO_GRIPPER
DO_GUIDED_LIMITS
DO_GUIDED_MASTER
DO_ILLUMINATOR_CONFIGURE
DO_INVERTED_FLIGHT
DO_JUMP
DO_JUMP_TAG
DO_LAND_START
DO_LAST
DO_MOTOR_TEST
DO_MOUNT_CONFIGURE
DO_MOUNT_CONTROL
DO_MOUNT_CONTROL_QUAT
DO_ORBIT
DO_PARACHUTE
DO_PAUSE_CONTINUE
DO_RALLY_LAND
DO_REPEAT_RELAY
DO_REPEAT_SERVO
DO_REPOSITION
DO_RETURN_PATH_START
DO_SEND_BANNER
DO_SEND_SCRIPT_MESSAGE
DO_SET_ACTUATOR
DO_SET_CAM_TRIGG_DIST
DO_SET_CAM_TRIGG_INTERVAL
DO_SET_GLOBAL_ORIGIN
DO_SET_HOME
DO_SET_MISSION_CURRENT
DO_SET_MODE
DO_SET_PARAMETER
DO_SET_RELAY
DO_SET_RESUME_REPEAT_DIST
DO_SET_REVERSE
DO_SET_ROI
DO_SET_ROI_LOCATION
DO_SET_ROI_NONE
DO_SET_ROI_SYSID
DO_SET_ROI_WPNEXT_OFFSET
DO_SET_SAFETY_SWITCH_STATE
DO_SET_SERVO
DO_SET_STANDARD_MODE
DO_SET_SYS_CMP_ID
DO_SPRAYER
DO_START_MAG_CAL
DO_TRIGGER_CONTROL
DO_VTOL_TRANSITION
DO_WINCH
EXTERNAL_POSITION_ESTIMATE
EXTERNAL_WIND_ESTIMATE
FENCE_CIRCLE_EXCLUSION
FENCE_CIRCLE_INCLUSION
FENCE_HOME_CIRCLE_INCLUSION
FENCE_POLYGON_VERTEX_EXCLUSION
FENCE_POLYGON_VERTEX_INCLUSION
FENCE_RETURN_POINT
FIXED_MAG_CAL
FIXED_MAG_CAL_FIELD
FIXED_MAG_CAL_YAW
FLASH_BOOTLOADER
FOLLOW
GET_HOME_POSITION
GET_MESSAGE_INTERVAL
GIMBAL_AXIS_CALIBRATION_STATUS
GIMBAL_FULL_RESET
GIMBAL_REQUEST_AXIS_CALIBRATION
GIMBAL_RESET
GUIDED_CHANGE_ALTITUDE
GUIDED_CHANGE_HEADING
GUIDED_CHANGE_SPEED
GUIDED_ENABLE
ILLUMINATOR_ON_OFF
IMAGE_START_CAPTURE
IMAGE_STOP_CAPTURE
INJECT_FAILURE
JUMP_TAG
LAND
LAND_LOCAL
LAST
LOGGING_START
LOGGING_STOP
LOITER_TIME
LOITER_TO_ALT
LOITER_TURN
LOITER_TURNS
LOITER_UNLIM
LOWEHEISER_SET_STATE
MISSION_START
NAV_ALTITUDE_WAIT
NAV_ARC_WAYPOINT
NAV_ATTITUDE_TIME
NAV_CONTINUE_AND_CHANGE_ALT
NAV_DELAY
NAV_FENCE_CIRCLE_EXCLUSION
NAV_FENCE_CIRCLE_INCLUSION
NAV_FENCE_HOME_CIRCLE_INCLUSION
NAV_FENCE_POLYGON_VERTEX_EXCLUSION
NAV_FENCE_POLYGON_VERTEX_INCLUSION
NAV_FENCE_RETURN_POINT
NAV_GUIDED_ENABLE
NAV_LAND
NAV_LAND_LOCAL
NAV_LAST
NAV_LOITER_TIME
NAV_LOITER_TO_ALT
NAV_LOITER_TURNS
NAV_LOITER_UNLIM
NAV_PATHPLANNING
NAV_PAYLOAD_PLACE
NAV_RALLY_POINT
NAV_RETURN_TO_LAUNCH
NAV_ROI
NAV_SCRIPT_TIME
NAV_SET_YAW_SPEED
NAV_SPLINE_WAYPOINT
NAV_TAKEOFF
NAV_TAKEOFF_LOCAL
NAV_VTOL_LAND
NAV_VTOL_TAKEOFF
NAV_WAYPOINT
OBLIQUE_SURVEY
OVERRIDE_GOTO
PANORAMA_CREATE
PATHPLANNING
PAYLOAD_CONTROL
PAYLOAD_CONTROL_DEPLOY
PAYLOAD_PLACE
PAYLOAD_PREPARE_DEPLOY
POWER_OFF_INITIATED
PREFLIGHT_CALIBRATION
PREFLIGHT_REBOOT_SHUTDOWN
PREFLIGHT_SET_SENSOR_OFFSETS
PREFLIGHT_STORAGE
PREFLIGHT_UAVCAN
PRS_GET_ARM
PRS_GET_ARM_ALTI
PRS_GET_BATTERY
PRS_GET_ERR
PRS_SET_ARM
PRS_SET_ARM_ALTI
PRS_SHUTDOWN
QSHOT_DO_CONFIGURE
RALLY_POINT
REQUEST_AUTOPILOT_CAPABILITIES
REQUEST_CAMERA_CAPTURE_STATUS
REQUEST_CAMERA_IMAGE_CAPTURE
REQUEST_CAMERA_INFORMATION
REQUEST_CAMERA_SETTINGS
REQUEST_FLIGHT_INFORMATION
REQUEST_MESSAGE
REQUEST_PROTOCOL_VERSION
REQUEST_STORAGE_INFORMATION
REQUEST_VIDEO_STREAM_INFORMATION
REQUEST_VIDEO_STREAM_STATUS
RESET_CAMERA_SETTINGS
RESET_MPPT
RETURN_TO_LAUNCH
ROI
RUN_PREARM_CHECKS
SCRIPTING
SCRIPT_TIME
SET_CAMERA_FOCUS
SET_CAMERA_MODE
SET_CAMERA_SOURCE
SET_CAMERA_ZOOM
SET_EKF_SOURCE_SET
SET_FACTORY_TEST_MODE
SET_GUIDED_SUBMODE_CIRCLE
SET_GUIDED_SUBMODE_STANDARD
SET_HAGL
SET_MESSAGE_INTERVAL
SET_STORAGE_USAGE
SET_YAW_SPEED
SOLO_BTN_FLY_CLICK
SOLO_BTN_FLY_HOLD
SOLO_BTN_PAUSE_CLICK
SPATIAL_USER_1
SPATIAL_USER_2
SPATIAL_USER_3
SPATIAL_USER_4
SPATIAL_USER_5
SPLINE_WAYPOINT
START_RX_PAIR
STORAGE_FORMAT
STORM32_DO_GIMBAL_MANAGER_CONTROL_PITCHYAW
STORM32_DO_GIMBAL_MANAGER_SETUP
TAKEOFF
TAKEOFF_LOCAL
UAVCAN_GET_NODE_INFO
UNKNOWN
USER_1
USER_2
USER_3
USER_4
USER_5
VIDEO_START_CAPTURE
VIDEO_START_STREAMING
VIDEO_STOP_CAPTURE
VIDEO_STOP_STREAMING
VTOL_LAND
VTOL_TAKEOFF
WAYPOINT
WAYPOINT_USER_1
WAYPOINT_USER_2
WAYPOINT_USER_3
WAYPOINT_USER_4
WAYPOINT_USER_5""".split()

CMD_EXPLICIT = {
    'WAYPOINT': '航点',
    'SPLINE_WAYPOINT': '样条航点',
    'LOITER_UNLIM': '无限盘旋',
    'LOITER_TURN': '盘旋圈数',
    'LOITER_TURNS': '盘旋圈数',
    'LOITER_TIME': '定时盘旋',
    'RETURN_TO_LAUNCH': '返航',
    'LAND': '降落',
    'TAKEOFF': '起飞',
    'CONTINUE_AND_CHANGE_ALT': '继续并改高度',
    'MISSION_START': '任务开始',
    'NAV_DELAY': '导航延时',
    'DELAY': '延时',
    'DO_JUMP': '跳转航点',
    'DO_SET_ROI': '设置兴趣点',
    'DO_CHANGE_SPEED': '改变速度',
    'DO_SET_HOME': '设置家位置',
    'DO_SET_SERVO': '设置舵机',
    'DO_SET_RELAY': '设置继电器',
    'DO_REPEAT_SERVO': '重复舵机',
    'DO_REPEAT_RELAY': '重复继电器',
    'DO_DIGICAM_CONTROL': '相机控制',
    'DO_CAM_TRIGG_DIST': '定距拍照',
    'DO_SET_CAM_TRIGG_DIST': '设置定距拍照',
    'DO_SET_CAM_TRIGG_INTERVAL': '设置定时拍照',
    'DO_GRIPPER': '夹爪',
    'DO_GUIDED_LIMITS': '引导限制',
    'DO_AUTOTUNE_ENABLE': '自动调参使能',
    'DO_SET_RESUME_REPEAT_DIST': '设置恢复重复距离',
    'DO_MOUNT_CONTROL': '云台控制',
    'DO_SET_MODE': '设置模式',
    'CONDITION_DELAY': '条件延时',
    'CONDITION_DISTANCE': '条件距离',
    'CONDITION_CHANGE_ALT': '条件改高度',
    'CONDITION_YAW': '条件偏航',
    'DO_LAND_START': '降落起始',
    'DO_GO_AROUND': '复飞',
    'DO_AUX_FUNCTION': '辅助功能',
    'DO_ENGINE_CONTROL': '发动机控制',
    'DO_PARACHUTE': '开伞',
    'DO_SPRAYER': '喷洒',
    'DO_SET_ACTUATOR': '设置作动器',
    'DO_FENCE_ENABLE': '围栏使能',
    'DO_RALLY_LAND': '集结点降落',
    'DO_INVERTED_FLIGHT': '倒飞',
    'DO_VTOL_TRANSITION': '多旋翼过渡',
    'VTOL_TAKEOFF': '多旋翼起飞',
    'VTOL_LAND': '多旋翼降落',
    'PAYLOAD_PLACE': '投放载荷',
    'SCRIPT_TIME': '脚本定时',
    'DO_SEND_SCRIPT_MESSAGE': '发送脚本消息',
    'IMAGE_START_CAPTURE': '开始图像采集',
    'IMAGE_STOP_CAPTURE': '停止图像采集',
    'SET_CAMERA_ZOOM': '设置相机变焦',
    'SET_CAMERA_FOCUS': '设置相机对焦',
    'SET_CAMERA_SOURCE': '设置相机源',
    'VIDEO_START_CAPTURE': '开始录像',
    'VIDEO_STOP_CAPTURE': '停止录像',
    'ALTITUDE_WAIT': '等待高度',
    'DO_RETURN_PATH_START': '开始返航路径',
    'DO_SET_ROI_LOCATION': '设置兴趣点位置',
    'DO_SET_ROI_NONE': '清除兴趣点',
    'DO_SET_ROI_WPNEXT_OFFSET': '设置下一点兴趣点偏移',
    'DO_SET_ROI_SYSID': '设置兴趣点系统',
    'DO_SET_MISSION_CURRENT': '设置当前任务项',
    'DO_SET_REVERSE': '设置倒退',
    'NAV_WAYPOINT': '航点',
    'NAV_TAKEOFF': '起飞',
    'NAV_LAND': '降落',
    'NAV_LOITER_UNLIM': '无限盘旋',
    'NAV_LOITER_TURNS': '盘旋圈数',
    'NAV_LOITER_TIME': '定时盘旋',
    'NAV_RETURN_TO_LAUNCH': '返航',
    'NAV_CONTINUE_AND_CHANGE_ALT': '继续并改高度',
    'NAV_SPLINE_WAYPOINT': '样条航点',
    'NAV_PAYLOAD_PLACE': '投放载荷',
    'NAV_SET_YAW_SPEED': '设置偏航速度',
    'UNKNOWN': '未知',
    'DO_SET_PARAMETER': '设置参数',
    'DO_FLIGHTTERMINATION': '飞行终止',
    'COMPONENT_ARM_DISARM': '解锁/加锁',
    'CONFIGURE_ACTUATOR': '配置作动器',
    'ACTUATOR_TEST': '作动器测试',
    'DO_SET_STANDARD_MODE': '设置标准模式',
    'DO_ORBIT': '绕圈飞行',
    'DO_FOLLOW': '跟随',
    'DO_FOLLOW_REPOSITION': '跟随重定位',
    'DO_FIGURE_EIGHT': '八字飞行',
    'NAV_LOITER_TO_ALT': '定高盘旋',
    'SET_EKF_SOURCE_SET': '设置导航滤波源',
    'DO_INVERTED_FLIGHT_DIST': '设置倒飞距离',
}

CMD_WORDS = [
    ('WAYPOINT', '航点'),
    ('SPLINE', '样条'),
    ('LOITER', '盘旋'),
    ('UNLIM', '无限'),
    ('TURNS', '圈数'),
    ('TURN', '圈数'),
    ('TIME', '时间'),
    ('RETURN', '返回'),
    ('LAUNCH', '返航'),
    ('LAND', '降落'),
    ('TAKEOFF', '起飞'),
    ('CONTINUE', '继续'),
    ('AND', '并'),
    ('CHANGE', '改变'),
    ('ALT', '高度'),
    ('ALTITUDE', '高度'),
    ('DELAY', '延时'),
    ('MISSION', '任务'),
    ('START', '开始'),
    ('STOP', '停止'),
    ('NAV', '导航'),
    ('DO', '执行'),
    ('SET', '设置'),
    ('CONDITION', '条件'),
    ('DISTANCE', '距离'),
    ('DIST', '距离'),
    ('YAW', '偏航'),
    ('JUMP', '跳转'),
    ('SPEED', '速度'),
    ('HOME', '家'),
    ('PARAMETER', '参数'),
    ('RELAY', '继电器'),
    ('REPEAT', '重复'),
    ('SERVO', '舵机'),
    ('ROI', '兴趣点'),
    ('LOCATION', '位置'),
    ('WPNEXT', '下一航点'),
    ('OFFSET', '偏移'),
    ('SYSID', '系统'),
    ('CAM', '相机'),
    ('TRIGG', '触发'),
    ('INTERVAL', '间隔'),
    ('DIGICAM', '相机'),
    ('CONTROL', '控制'),
    ('GRIPPER', '夹爪'),
    ('GUIDED', '引导'),
    ('LIMITS', '限制'),
    ('AUTOTUNE', '自动调参'),
    ('ENABLE', '使能'),
    ('DISABLE', '禁用'),
    ('MOUNT', '云台'),
    ('ACTUATOR', '作动器'),
    ('FENCE', '围栏'),
    ('RALLY', '集结'),
    ('INVERTED', '倒飞'),
    ('FLIGHT', '飞行'),
    ('VTOL', '多旋翼'),
    ('TRANSITION', '过渡'),
    ('AUX', '辅助'),
    ('FUNCTION', '功能'),
    ('ENGINE', '发动机'),
    ('PARACHUTE', '降落伞'),
    ('SPRAYER', '喷洒'),
    ('RESUME', '恢复'),
    ('GO', '执行'),
    ('AROUND', '绕飞'),
    ('PATH', '路径'),
    ('SEND', '发送'),
    ('SCRIPT', '脚本'),
    ('MESSAGE', '消息'),
    ('IMAGE', '图像'),
    ('CAPTURE', '采集'),
    ('VIDEO', '视频'),
    ('CAMERA', '相机'),
    ('ZOOM', '变焦'),
    ('FOCUS', '对焦'),
    ('SOURCE', '源'),
    ('WAIT', '等待'),
    ('PAYLOAD', '载荷'),
    ('PLACE', '放置'),
    ('MODE', '模式'),
    ('ARM', '解锁'),
    ('DISARM', '加锁'),
    ('COMPONENT', '组件'),
    ('BATTERY', '电池'),
    ('RESET', '复位'),
    ('TEST', '测试'),
    ('CONFIGURE', '配置'),
    ('STORAGE', '存储'),
    ('DEBUG', '调试'),
    ('TRACK', '跟踪'),
    ('POINT', '点'),
    ('RECTANGLE', '矩形'),
    ('STREAMING', '推流'),
    ('STREAM', '流'),
    ('CURRENT', '当前'),
    ('REVERSE', '倒退'),
    ('NONE', '无'),
    ('LAST', '末尾'),
    ('GATE', '门'),
    ('USER', '用户'),
    ('GET', '获取'),
    ('NODE', '节点'),
    ('INFO', '信息'),
    ('ORBIT', '绕圈'),
    ('FOLLOW', '跟随'),
    ('REPOSITION', '重定位'),
    ('FIGURE', '八字'),
    ('EIGHT', '飞行'),
    ('STANDARD', '标准'),
    ('FLIGHTTERMINATION', '飞行终止'),
    ('AUTHORIZATION', '授权'),
    ('REQUEST', '请求'),
    ('ACCELCAL', '加速度校准'),
    ('VEHICLE', '飞行器'),
    ('POS', '位置'),
    ('FORWARD', '转发'),
    ('CAN', 'CAN'),
    ('HIGH', '高'),
    ('LATENCY', '延迟'),
    ('PREFLIGHT', '飞行前'),
    ('REBOOT', '重启'),
    ('SHUTDOWN', '关机'),
    ('HOLD', '保持'),
    ('LOCAL', '本地'),
    ('GLOBAL', '全局'),
    ('NEXT', '下一'),
    ('CALIBRATION', '校准'),
    ('FACTORY', '工厂'),
    ('MAG', '磁'),
    ('CAL', '校准'),
    ('GIMBAL', '云台'),
    ('SPATIAL', '空间'),
    ('CIRCLE', '圆形'),
    ('INFORMATION', '信息'),
    ('FIXED', '固定'),
    ('STATUS', '状态'),
    ('INCLUSION', '包含'),
    ('EXCLUSION', '排除'),
    ('TO', '到'),
    ('BTN', '按钮'),
    ('MANAGER', '管理器'),
    ('ILLUMINATOR', '照明灯'),
    ('TAG', '标签'),
    ('PAUSE', '暂停'),
    ('EXTERNAL', '外部'),
    ('POSITION', '位置'),
    ('ESTIMATE', '估计'),
    ('AXIS', '轴'),
    ('OFF', '关闭'),
    ('LOGGING', '日志'),
    ('POLYGON', '多边形'),
    ('VERTEX', '顶点'),
    ('DEPLOY', '投放'),
    ('UAVCAN', 'CAN总线'),
    ('SETTINGS', '设置'),
    ('SUBMODE', '子模式'),
    ('FLY', '飞行'),
    ('CLICK', '点击'),
    ('AIRFRAME', '机架'),
    ('CONFIGURATION', '配置'),
    ('TRACKING', '跟踪'),
    ('TRAP', '陷阱'),
    ('ACCEPT', '接受'),
    ('ADSB', '广播监视'),
    ('OUT', '输出'),
    ('IDENT', '识别'),
    ('CANCEL', '取消'),
    ('PITCHYAW', '俯仰偏航'),
    ('MASTER', '主控'),
    ('MOTOR', '电机'),
    ('QUAT', '四元数'),
    ('BANNER', '横幅'),
    ('ORIGIN', '原点'),
    ('SAFETY', '安全'),
    ('SWITCH', '开关'),
    ('STATE', '状态'),
    ('TRIGGER', '触发'),
    ('WINCH', '绞车'),
    ('WIND', '风'),
    ('FIELD', '现场'),
    ('FLASH', '刷写'),
    ('BOOTLOADER', '引导程序'),
    ('FULL', '完全'),
    ('HEADING', '航向'),
    ('ON', '打开'),
    ('INJECT', '注入'),
    ('FAILURE', '故障'),
    ('ARC', '弧线'),
    ('ATTITUDE', '姿态'),
    ('PATHPLANNING', '航迹规划'),
    ('OBLIQUE', '倾斜'),
    ('SURVEY', '测绘'),
    ('PANORAMA', '全景'),
    ('CREATE', '创建'),
    ('PREPARE', '准备'),
    ('POWER', '电源'),
    ('INITIATED', '启动'),
    ('SENSOR', '传感器'),
    ('OFFSETS', '偏移'),
    ('AUTOPILOT', '自驾仪'),
    ('CAPABILITIES', '能力'),
    ('PROTOCOL', '协议'),
    ('VERSION', '版本'),
    ('RUN', '运行'),
    ('PREARM', '预解锁'),
    ('CHECKS', '检查'),
    ('SCRIPTING', '脚本'),
    ('EKF', '导航滤波'),
    ('HAGL', '离地高度'),
    ('USAGE', '用量'),
    ('RX', '接收'),
    ('PAIR', '配对'),
    ('FORMAT', '格式化'),
    ('UNKNOWN', '未知'),
    ('SOLO', '单机'),
    ('SYS', '系统'),
    ('CMP', '组件'),
    ('ID', '标识'),
    ('LOWEHEISER', '发电机'),
    ('PRS', '载荷释放'),
    ('ERR', '错误'),
    ('ALTI', '高度'),
    ('QSHOT', '快门'),
    ('STORM32', '三轴云台'),
    ('SETUP', '设置'),
    ('OVERRIDE', '接管'),
    ('GOTO', '前往'),
]

def cmd_zh(name):
    if name in CMD_EXPLICIT:
        return CMD_EXPLICIT[name]
    parts = name.split('_')
    out = []
    for t in parts:
        hit = None
        for en, zh in CMD_WORDS:
            if en == t:
                hit = zh
                break
        out.append(hit if hit else t)
    return ''.join(out)

def collect_fields():
    s = open(SRC, encoding='utf-8-sig').read()
    pat = re.compile(r'public\s+(?:new\s+)?'
                     r'(?:float|double|int|short|byte|long|uint|ushort|bool|decimal|sbyte)\??\s+'
                     r'(\w+)\s*(?:\{|=>)', re.S)
    return sorted(set(pat.findall(s)))


def emit():
    fields = collect_fields()
    pairs = []
    for f in fields:
        zh = zh_of(f)
        if not zh or zh == f:
            zh = words_zh(f) or f
        pairs.append((f, zh))
    # 大小写/版本差异兜底别名
    have = set(f for f, _ in pairs)
    for f, zh in [('pidi', 'PID 积分'), ('ch1percent', '通道1百分比'),
                  ('ch3percent', '通道3百分比')]:
        if f not in have:
            pairs.append((f, zh))
    lines = []
    for f, zh in pairs:
        lines.append('            {"%s", "%s"},' % (f, zh.replace('"', '\\"')))
    dict_body = '\n'.join(lines)
    cmd_lines = '\n'.join('            {"%s", "%s"},' % (n, cmd_zh(n)) for n in CMD_NAMES)
    cs = CS_HEAD.replace('@@DICT@@', dict_body).replace('@@CMD@@', cmd_lines) + CS_TAIL
    with open(OUT, 'w', encoding='utf-8', newline='') as fp:
        fp.write(cs.replace('\r\n', '\n'))
    print('字段数', len(pairs), '命令数', len(CMD_NAMES), '输出', OUT, os.path.getsize(OUT), '字节')
    print('抽样:')
    for f in ['alt', 'gpsyaw', 'ch3percent', 'esc5_volt', 'efi_rpm', 'timeInAirMinSec',
              'wpno', 'pidi', 'satcount2', 'customfield7', 'xpdr_nic', 'battery_voltage9']:
        print(' ', f, '->', dict(pairs).get(f, '(不在集合)'))
    still = [f for f, z in pairs if re.match(r'^[a-zA-Z0-9_]+$', z)]
    print('仍是纯英文的中文名', len(still), still[:30])


CS_HEAD = r'''using System;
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
@@DICT@@
        };

        // 航点命令（MAV_CMD 名）→ 中文。只用于「绘制时」追加括号注释，
        // 绝不改下拉项的值：MP 用命令名文本反查 ID（getCmdID / ChangeColumnHeader /
        // == "TAKEOFF" 等），改值会让任务写入与列头全部失效（见项目翻译铁律）。
        static readonly Dictionary<string, string> CmdZh = new Dictionary<string, string>
        {
@@CMD@@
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
'''
CS_TAIL = ''

if __name__ == '__main__':
    emit()
