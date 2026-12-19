@echo off
chcp 65001 >nul
title WuXiaMods - 卸载与还原原版入口
echo 正在恢复原版 Mod.dll 并清理框架注入文件...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Uninstall.ps1" -Interactive
if errorlevel 1 (
    echo.
    echo [错误] 卸载过程遇到问题，请查看上方提示信息。
)
echo.
pause
