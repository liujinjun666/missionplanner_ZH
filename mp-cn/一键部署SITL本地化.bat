@echo off
setlocal
title SITL 仿真离线本地化 - 部署并重启 Mission Planner

:: 自动提权：不是管理员就用 RunAs 重新拉起自己
net session >nul 2>&1
if not errorlevel 1 goto :ADMIN
powershell -NoProfile -EncodedCommand UwB0AGEAcgB0AC0AUAByAG8AYwBlAHMAcwAgAC0ARgBpAGwAZQBQAGEAdABoACAAJwBDADoAXABVAHMAZQByAHMAXAAyADQANQA0ADIAMAAxADIAMgBcAEQAZQBzAGsAdABvAHAAXAChbbdVXABtAHAALQBjAG4AXAAATi6V6JByf1MASQBUAEwALGcwVxZTLgBiAGEAdAAnACAALQBWAGUAcgBiACAAUgB1AG4AQQBzAA==
exit /b

:ADMIN
set "SRC=%~dp0"
set "PLG=C:\Program Files (x86)\Mission Planner\plugins"
set "DST=%ProgramData%\Mission Planner\sitl"
set "COPTER=https://firmware.ardupilot.org/Tools/MissionPlanner/sitl/CopterStable/"
set "PLANE=https://firmware.ardupilot.org/Tools/MissionPlanner/sitl/PlaneStable/"
set "ROVER=https://firmware.ardupilot.org/Tools/MissionPlanner/sitl/RoverStable/"

echo.
echo [1/3] 复制插件 zh-sitl-local.cs 到 plugins ...
copy /Y "%SRC%zh-sitl-local.cs" "%PLG%\zh-sitl-local.cs" >nul
if errorlevel 1 (
    echo [失败] 复制失败，请确认 UAC 弹窗已点「是」。
    pause
    exit /b 1
)
for %%F in ("%PLG%\zh-sitl-local.cs") do echo        目标 %%~zF 字节  %%~tF
for %%F in ("%SRC%zh-sitl-local.cs") do echo        源码 %%~zF 字节

echo.
echo [2/3] 预置 SITL 离线文件到 %DST% ...
if not exist "%DST%" mkdir "%DST%"
if exist "%SRC%sitl-local\" copy /Y "%SRC%sitl-local\*.*" "%DST%\" >nul 2>&1
echo         已有文件直接复用；缺失或不完整的用 curl 断点续传（可反复运行本脚本续传）
echo.

call :GET "%COPTER%ArduCopter.elf" "ArduCopter.exe"
call :GET "%COPTER%ArduHeli.elf" "ArduHeli.exe"
call :GET "%PLANE%ArduPlane.elf" "ArduPlane.exe"
call :GET "%ROVER%ArduRover.elf" "ArduRover.exe"
call :GET "%COPTER%cygatomic-1.dll" "cygatomic-1.dll"
call :GET "%COPTER%cyggcc_s-1.dll" "cyggcc_s-1.dll"
call :GET "%COPTER%cyggcc_s-seh-1.dll" "cyggcc_s-seh-1.dll"
call :GET "%COPTER%cyggomp-1.dll" "cyggomp-1.dll"
call :GET "%COPTER%cygiconv-2.dll" "cygiconv-2.dll"
call :GET "%COPTER%cygintl-8.dll" "cygintl-8.dll"
call :GET "%COPTER%cygquadmath-0.dll" "cygquadmath-0.dll"
call :GET "%COPTER%cygssp-0.dll" "cygssp-0.dll"
call :GET "%COPTER%cygstdc++-6.dll" "cygstdc++-6.dll"
call :GET "%COPTER%cygwin1.dll" "cygwin1.dll"
call :GET "https://firmware.ardupilot.org/Tools/MissionPlanner/vehicleinfo.py" "vehicleinfo.py"
call :GET "https://raw.githubusercontent.com/ArduPilot/ardupilot/master/Tools/autotest/sim_vehicle.py" "sim_vehicle.py"

echo.
echo [3/3] 关键文件核对（完整大小参考：Copter/Heli/Plane 约 1100 万字节，Rover 约 1027 万）...
for %%A in ("%DST%\ArduCopter.exe") do echo        ArduCopter.exe  %%~zA 字节
for %%A in ("%DST%\ArduHeli.exe") do echo        ArduHeli.exe    %%~zA 字节
for %%A in ("%DST%\ArduPlane.exe") do echo        ArduPlane.exe   %%~zA 字节
for %%A in ("%DST%\ArduRover.exe") do echo        ArduRover.exe   %%~zA 字节
echo.
echo 提示：若上面有文件大小明显偏小或为空，直接再点一次本脚本即可断点续传。
echo       插件只在 MP 启动时编译，必须完全退出 MP 再启动（热替换不生效）。
echo       这是本地离线插件，不改官方 exe、不改数据源、不写任何飞控参数。
echo.
choice /c YN /n /t 10 /d Y /m "10 秒后自动重启 Mission Planner (Y=是  N=否，我手动重启) "
if errorlevel 2 goto :end
echo 正在关闭 Mission Planner...
taskkill /IM MissionPlanner.exe >nul 2>&1
timeout /t 3 /nobreak >nul
taskkill /F /IM MissionPlanner.exe >nul 2>&1
timeout /t 2 /nobreak >nul
echo 正在启动 Mission Planner...
start "" "C:\Program Files (x86)\Mission Planner\MissionPlanner.exe"
:end
echo.
echo 完成。启动后点「模拟」页，选机型图标即可用本地 SITL 启动（不再联网下载）。
echo       版本下拉选 Skip Download 也能跳过下载；插件已把 BundledPath 指向本地目录。
echo.
pause
exit /b

:GET
set "U=%~1"
set "F=%~2"
set "REMOTE=0"
for /f "tokens=2" %%S in ('curl -sSI --ssl-no-revoke --connect-timeout 20 "%U%" ^| findstr /i /c:"Content-Length"') do set "REMOTE=%%S"
set "LOCAL=0"
if exist "%DST%\%F%" for %%A in ("%DST%\%F%") do set "LOCAL=%%~zA"
if not defined LOCAL set "LOCAL=0"
if "%LOCAL%"=="%REMOTE%" (
    echo   跳过  %F%  ^(%LOCAL% 字节，已完整^)
    exit /b
)
if exist "%DST%\%F%" (
    curl -sS -L --ssl-no-revoke --retry 3 --retry-delay 2 --connect-timeout 20 -C - -o "%DST%\%F%" "%U%"
    if errorlevel 1 del /f /q "%DST%\%F%" >nul 2>&1
)
if not exist "%DST%\%F%" curl -sS -L --ssl-no-revoke --retry 3 --retry-delay 2 --connect-timeout 20 -o "%DST%\%F%" "%U%"
for %%A in ("%DST%\%F%") do echo   下载  %F%  %%~zA / %REMOTE% 字节
exit /b
