@echo off
title zh-display-cn 部署并重启 Mission Planner

:: 自动提权：不是管理员就用 RunAs 重新拉起自己，对话里直接点开也能用
net session >nul 2>&1
if not errorlevel 1 goto :ADMIN
powershell -NoProfile -EncodedCommand UwB0AGEAcgB0AC0AUAByAG8AYwBlAHMAcwAgAC0ARgBpAGwAZQBQAGEAdABoACAAJwBDADoAXABVAHMAZQByAHMAXAAyADQANQA0ADIAMAAxADIAMgBcAEQAZQBzAGsAdABvAHAAXAChbbdVXABtAHAALQBjAG4AXAAATi6V6JByf3oAaAAtAGQAaQBzAHAAbABhAHkA0mP2Ti4AYgBhAHQAJwAgAC0AVgBlAHIAYgAgAFIAdQBuAEEAcwA=
exit /b

:ADMIN
echo 正在复制中文化插件到 Mission Planner plugins 目录...
copy /Y "%~dp0zh-display-cn.cs" "C:\Program Files (x86)\Mission Planner\plugins\zh-display-cn.cs" >nul
if errorlevel 1 (
    echo.
    echo [失败] 复制失败，请确认 UAC 弹窗已点「是」。
    echo.
    pause
    exit /b 1
)
echo.
echo [成功] 已复制：
for %%F in ("C:\Program Files (x86)\Mission Planner\plugins\zh-display-cn.cs") do echo        目标 %%~zF 字节  %%~tF
for %%F in ("%~dp0zh-display-cn.cs") do echo        源码 %%~zF 字节
echo.
echo 提示：插件只在 MP 启动时编译，必须完全退出 MP 再启动（热替换不生效）。
echo        这是运行时文本替换插件，不改数据源、不写任何飞控参数。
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
echo 完成。启动后到「飞行数据」页看快速栏；双击任一快速栏项打开 Display This 检查。
echo.
pause

