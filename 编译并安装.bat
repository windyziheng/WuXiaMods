@echo off
chcp 65001 >nul
title WuXiaMods - 源码编译并安装
echo 正在启动编译与安装脚本，请稍候...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build-And-Install.ps1" -Interactive
if errorlevel 1 (
    echo.
    echo [错误] 编译或安装未完成，请查看上方提示信息。
)
echo.
pause
