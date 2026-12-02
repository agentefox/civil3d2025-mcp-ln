@echo off
chcp 65001 >nul
title Desinstalar GRILLA SINCO
tasklist /fi "imagename eq acad.exe" | find /i "acad.exe" >nul && (echo Cierra Civil 3D y vuelve a ejecutar. & pause & exit /b)
rd /s /q "%APPDATA%\Autodesk\ApplicationPlugins\GrillaSinco.bundle" 2>nul
echo GRILLA SINCO desinstalada. Tus ajustes quedan en %APPDATA%\SincoGrilla.cfg (puedes borrarlo).
pause
