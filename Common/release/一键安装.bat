@echo off
chcp 65001 >nul
title WuXiaMods - 一键安装《侠客风云传》Mod 合集
echo 正在启动一键安装程序，请稍候...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\Install-Release.ps1" -Action Install
if errorlevel 1 (
    echo.
    echo [错误] 安装未完成，请参考上方提示或查看「使用说明.txt」。
)
echo.
pause
