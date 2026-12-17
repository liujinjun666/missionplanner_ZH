@echo off
title 清理 SITL 残留进程并重启 Mission Planner
echo.
echo [1/3] 结束残留的 SITL 仿真进程（解决 5760 端口被占用 / already started）...
taskkill /F /IM ArduCopter.exe >nul 2>&1
taskkill /F /IM ArduPlane.exe >nul 2>&1
taskkill /F /IM ArduRover.exe >nul 2>&1
taskkill /F /IM ArduHeli.exe >nul 2>&1
echo.
echo [2/3] 关闭 Mission Planner...
taskkill /IM MissionPlanner.exe >nul 2>&1
timeout /t 3 /nobreak >nul
taskkill /F /IM MissionPlanner.exe >nul 2>&1
timeout /t 2 /nobreak >nul
echo.
echo [3/3] 重新启动 Mission Planner...
start "" "C:\Program Files (x86)\Mission Planner\MissionPlanner.exe"
echo.
echo 完成后进「模拟」页，只点一次机型图标，等约 3-5 秒让它启动。
echo 若仍报 already started，说明 SITL 进程被安全软件拦住未退出，重启电脑后再试。
echo.
pause
