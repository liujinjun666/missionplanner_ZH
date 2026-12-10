@echo off
title zh-notch 部署并重启 Mission Planner
echo 正在复制插件到 Mission Planner plugins 目录...
copy /Y "%~dp0zh-notch.cs" "C:\Program Files (x86)\Mission Planner\plugins\zh-notch.cs" >nul
if not exist "C:\Program Files (x86)\Mission Planner\plugins\zh-notch.cs" (
    echo.
    echo [失败] 权限不足。请右键本文件，选择「以管理员身份运行」。
    echo.
    pause
    exit /b
)
echo [成功] 已复制：
for %%F in ("C:\Program Files (x86)\Mission Planner\plugins\zh-notch.cs") do echo        %%~zF 字节  %%~tF  zh-notch.cs
echo.
echo 提示：插件只在 MP 启动时编译，必须完全退出 MP 再启动（热替换不生效）。
echo        写入滤波器参数会二次确认，但写错仍会影响姿态控制，改前请先备份参数。
echo.
choice /c YN /n /m "现在自动重启 Mission Planner 吗？(Y=是  N=否，我手动重启) "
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
pause
