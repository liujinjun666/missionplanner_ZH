@echo off
title 飞控网口插件 v1.3 - 部署并重启 Mission Planner

:: 自动提权：不是管理员就用 RunAs 重新拉起自己
net session >nul 2>&1
if not errorlevel 1 goto :ADMIN
powershell -NoProfile -EncodedCommand UwB0AGEAcgB0AC0AUAByAG8AYwBlAHMAcwAgAC0ARgBpAGwAZQBQAGEAdABoACAAJwBDADoAXABVAHMAZQByAHMAXAAyADQANQA0ADIAMAAxADIAMgBcAEQAZQBzAGsAdABvAHAAXAChbbdVXABuAGUAdAAtAHAAYQBuAGUAbABcAABOLpXokHJ/egBoAC0AbgBlAHQA0mP2Ti4AYgBhAHQAJwAgAC0AVgBlAHIAYgAgAFIAdQBuAEEAcwA=
exit /b

:ADMIN
set "PLG=C:\Program Files (x86)\Mission Planner\plugins"
echo 正在复制插件到 Mission Planner plugins 目录...
copy /Y "%~dp0zh-net.cs" "%PLG%\zh-net.cs" >nul
if errorlevel 1 goto :FAIL
echo.
echo [成功] 已复制（目标 / 源码字节数）：
for %%F in ("%PLG%\zh-net.cs") do echo        目标 %%~zF 字节  %%~tF   (应为 54600)
for %%F in ("%~dp0zh-net.cs") do echo        源码 %%~zF 字节
echo.
echo 提示：v1.3 控件 UI 已统一到 MP 原生深色主题；面板右上角有「关闭」按钮，
echo       关掉后再开请勾工具栏「飞控网口」。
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
goto :end

:FAIL
echo.
echo [失败] 权限不足。请右键本文件，选择「以管理员身份运行」。
echo.
pause
exit /b

:end
echo.
pause
