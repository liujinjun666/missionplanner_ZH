@echo off
title zh-sitl-cn 部署并重启 Mission Planner

:: 自动提权：不是管理员就用 RunAs 重新拉起自己
net session >nul 2>&1
if not errorlevel 1 goto :ADMIN
powershell -NoProfile -EncodedCommand UwB0AGEAcgB0AC0AUAByAG8AYwBlAHMAcwAgAC0ARgBpAGwAZQBQAGEAdABoACAAJwBDADoAXABVAHMAZQByAHMAXAAyADQANQA0ADIAMAAxADIAMgBcAEQAZQBzAGsAdABvAHAAXAChbbdVXABtAHAALQBjAG4AXAAATi6V6JByf1MASQBUAEwASWwWU9Jj9k4uAGIAYQB0ACcAIAAtAFYAZQByAGIAIABSAHUAbgBBAHMA
exit /b

:ADMIN
echo 正在复制仿真页汉化 + 起始经纬度插件到 Mission Planner plugins 目录...
copy /Y "%~dp0zh-sitl-cn.cs" "C:\Program Files (x86)\Mission Planner\plugins\zh-sitl-cn.cs" >nul
if errorlevel 1 (
    echo.
    echo [失败] 复制失败，请确认 UAC 弹窗已点「是」。
    echo.
    pause
    exit /b 1
)
echo.
echo [成功] 已复制：
for %%F in ("C:\Program Files (x86)\Mission Planner\plugins\zh-sitl-cn.cs") do echo        目标 %%~zF 字节  %%~tF
for %%F in ("%~dp0zh-sitl-cn.cs") do echo        源码 %%~zF 字节
echo.
echo 提示：插件只在 MP 启动时编译，必须完全退出 MP 再启动（热替换不生效）。
echo        这是运行时显示层插件，不改官方 exe、不写任何飞控参数。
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
echo 完成。启动后点「模拟」页：控件应为中文、版本下拉显示中文，地图右下角有「起始经纬度」设置框。
echo       填好纬度/经度点「应用」，地图标记与仿真起点同步；切回该页会自动恢复设定值。
echo.
pause
