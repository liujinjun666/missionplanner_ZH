@echo off
title 修复仿真卡死 + 起始经纬度框 - 部署并重启 Mission Planner

:: 自动提权：不是管理员就用 RunAs 重新拉起自己
net session >nul 2>&1
if not errorlevel 1 goto :ADMIN
powershell -NoProfile -EncodedCommand UwB0AGEAcgB0AC0AUAByAG8AYwBlAHMAcwAgAC0ARgBpAGwAZQBQAGEAdABoACAAJwBDADoAXABVAHMAZQByAHMAXAAyADQANQA0ADIAMAAxADIAMgBcAEQAZQBzAGsAdABvAHAAXAChbbdVXABtAHAALQBjAG4AXAAATi6V7k8NWf9OH3cOTs9+rH6mXkZoLgBiAGEAdAAnACAALQBWAGUAcgBiACAAUgB1AG4AQQBzAA==
exit /b

:ADMIN
set "PLG=C:\Program Files (x86)\Mission Planner\plugins"
echo [1/3] 复制两个修复插件到 plugins 目录...
copy /Y "%~dp0zh-sitl-cn.cs" "%PLG%\zh-sitl-cn.cs" >nul
if errorlevel 1 goto :FAIL
copy /Y "%~dp0zh-sitl-local.cs" "%PLG%\zh-sitl-local.cs" >nul
if errorlevel 1 goto :FAIL
echo.
echo        已复制（目标字节数 / 修改时间）：
for %%F in ("%PLG%\zh-sitl-cn.cs") do echo          zh-sitl-cn.cs    %%~zF 字节  %%~tF   (应为 31869)
for %%F in ("%PLG%\zh-sitl-local.cs") do echo          zh-sitl-local.cs %%~zF 字节  %%~tF   (应为 6895)
echo.
echo [2/3] 本机仿真目录 文档\Mission Planner\sitl 已有 SITL 文件时，
echo        新插件会把版本下拉切到「跳过下载」，直接本地启动仿真（不再混用其它目录）。
echo.
echo [3/3] 必须完全重启 Mission Planner 才生效（插件只在启动时编译，热替换无效）。
echo.
choice /c YN /n /t 10 /d Y /m "10 秒后自动重启 Mission Planner (Y=是  N=否，我手动重启) "
if errorlevel 2 goto :end
echo 正在关闭 Mission Planner 与残留仿真进程...
taskkill /IM MissionPlanner.exe >nul 2>&1
timeout /t 3 /nobreak >nul
taskkill /F /IM MissionPlanner.exe >nul 2>&1
taskkill /F /IM ArduCopter.exe >nul 2>&1
taskkill /F /IM ArduPlane.exe >nul 2>&1
taskkill /F /IM ArduRover.exe >nul 2>&1
taskkill /F /IM ArduHeli.exe >nul 2>&1
timeout /t 2 /nobreak >nul
echo 正在启动 Mission Planner...
start "" "C:\Program Files (x86)\Mission Planner\MissionPlanner.exe"
:end
echo.
echo 完成。启动后点「模拟」页验证：
echo   1. 「清除参数」右边应出现「起始经纬度（仿真起点）」设置框（纬度/经度/应用）
echo   2. 固件版本下拉应显示「跳过下载」；只点一个机型图标，插件会先清残留进程再启动
echo      （v1.4 已防连点/残留导致的 "already started"，弹「仿真启动中」进度窗提醒勿重复点击；进度窗只查进程不连 5760，避免抢占 MP 连接）
echo      点一次后请等进度窗自动关闭再点其它机型
echo   4. 起始经纬度点「应用」后会存到「文档\Mission Planner\zh_sitl_home.txt」，重启MP自动读回
echo   3. 若仍有问题看 C:\ProgramData\Mission Planner\zh_plugin_errors.txt
echo.
pause
exit /b 0

:FAIL
echo.
echo [失败] 复制失败，请确认 UAC 弹窗已点「是」。
echo.
pause
exit /b 1
