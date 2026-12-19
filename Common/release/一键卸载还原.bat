@echo off
chcp 65001 >nul
title WuXiaMods - 一键卸载与还原原版游戏
echo 正在还原游戏原版 Mod.dll 并卸载注入入口...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\Install-Release.ps1" -Action Uninstall
if errorlevel 1 (
    echo.
    echo [错误] 卸载过程遇到问题，请查看上方提示。
)
echo.
pause
