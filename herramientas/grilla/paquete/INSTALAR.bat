@echo off
chcp 65001 >nul
title Instalar GRILLA SINCO v1.1.0
rem Ing. Leonard Natividad - SINCO Geotechnical S.A.C.
set "PKG=%~dp0"
set "DEST=%APPDATA%\Autodesk\ApplicationPlugins\GrillaSinco.bundle"
set "CFG=%APPDATA%\SincoGrilla.cfg"

echo ===== Instalar GRILLA SINCO v1.1.0 =====
if not exist "C:\Program Files\Autodesk\AutoCAD 2025\acad.exe" echo AVISO: no se encontro Civil 3D 2025 en la ruta normal. Se instala igual.
tasklist /fi "imagename eq acad.exe" | find /i "acad.exe" >nul && (
  echo Civil 3D esta abierto. Cierralo y vuelve a ejecutar INSTALAR.bat.
  pause & exit /b
)

echo 1. Copiando la herramienta a %DEST%
if exist "%DEST%" rd /s /q "%DEST%"
xcopy /e /i /q /y "%PKG%GrillaSinco.bundle" "%DEST%" >nul || (echo ERROR al copiar. & pause & exit /b)

echo 2. Desbloqueando los archivos (Windows bloquea lo que llega por correo, USB o Drive)
powershell -NoProfile -Command "Get-ChildItem -LiteralPath '%DEST%' -Recurse | Unblock-File" >nul 2>&1

echo 3. Plantilla SINCO
if exist "D:\STANDAR SINCO\SINCO SAC.dwt" (
  echo    Se usa la plantilla que ya existe en D:\STANDAR SINCO\SINCO SAC.dwt
  set "PLT=D:\STANDAR SINCO\SINCO SAC.dwt"
) else (
  copy /y "%PKG%plantilla\SINCO SAC.dwt" "%DEST%\Contents\SINCO SAC.dwt" >nul
  echo    Plantilla copiada a %DEST%\Contents
  set "PLT=%DEST%\Contents\SINCO SAC.dwt"
)
powershell -NoProfile -Command "$c='%CFG%'; $p='Plantilla=' + $env:PLT; if(Test-Path $c){ $l=@(Get-Content $c | Where-Object { $_ -notlike 'Plantilla=*' }) } else { $l=@() }; ($l + $p) | Set-Content $c -Encoding UTF8"

echo.
echo LISTO. Abre Civil 3D 2025 (acceso Civil 3D 2025 Metric) y escribe GRILLA.
echo Si aparece un aviso de seguridad por el DLL, elige "Cargar siempre".
pause
