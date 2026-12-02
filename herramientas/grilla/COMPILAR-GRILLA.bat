@echo off
chcp 65001 >nul
title Compilar GRILLA - Ing. Leonard Natividad
rem Compila el codigo de este repo (src\) y deja el DLL en la carpeta donde se carga GRILLA
rem (D:\CHUSPIC-SANTA-LUISA\INFORMACION_CLAUDE\GRILLA\GrillaSinco_v1.dll). Para otra carpeta: COMPILAR-GRILLA.bat "D:\otra\carpeta"
rem El DLL anterior queda como GrillaSinco_v1_anterior.dll. Si falla, no toca el DLL en uso.
rem Para una version nueva, cambiar solo <Version> en src\GrillaSinco.csproj (la ventana la muestra sola).
setlocal
set "G=%~1"
if "%G%"=="" set "G=D:\CHUSPIC-SANTA-LUISA\INFORMACION_CLAUDE\GRILLA"
if not exist "%G%" mkdir "%G%"
set "SRC=%~dp0src"
set "OUT=%TEMP%\grilla_build"
set "LOG=%G%\compilar-log.txt"
cd /d "%SRC%" || (echo No existe %SRC% & pause & exit /b)

where dotnet >nul 2>&1 || (echo ERROR: no esta instalado el SDK de .NET. & pause & exit /b)
if not exist "D:\MCP\civil3d2025-mcp-ln\C_References\AeccDbMgd.dll" (echo ERROR: faltan las DLL de Civil 3D en D:\MCP\civil3d2025-mcp-ln\C_References & pause & exit /b)

echo Compilando...
dotnet build GrillaSinco.csproj -c Release -o "%OUT%" -nologo > "%LOG%" 2>&1
findstr /c:"CS1705" "%LOG%" >nul && (
  echo Las DLL de Civil 3D 2025 piden .NET 10: se cambia el proyecto a net10.0-windows y se reintenta...
  powershell -NoProfile -Command "(Get-Content GrillaSinco.csproj) -replace 'net8.0-windows','net10.0-windows' | Set-Content GrillaSinco.csproj -Encoding UTF8"
  dotnet build GrillaSinco.csproj -c Release -o "%OUT%" -nologo > "%LOG%" 2>&1
)
if not exist "%OUT%\GrillaSinco.dll" (
  echo.
  echo ERROR: no compilo. Errores:
  findstr /c:"error" "%LOG%"
  echo Registro completo: %LOG%
  pause & exit /b
)
findstr /r /c:" error " "%LOG%" >nul && (echo ERROR: hubo errores. Ver %LOG% & pause & exit /b)

if exist "%G%\GrillaSinco_v1.dll" copy /y "%G%\GrillaSinco_v1.dll" "%G%\GrillaSinco_v1_anterior.dll" >nul
copy /y "%OUT%\GrillaSinco.dll" "%G%\GrillaSinco_v1.dll" >nul || (
  echo.
  echo ERROR: GrillaSinco_v1.dll esta en uso. Cierra Civil 3D y vuelve a ejecutar.
  pause & exit /b
)

rem paquete para compartir: GRILLA\Grilla-SINCO (scripts del repo + DLL nuevo + plantilla)
set "PKG=%G%\Grilla-SINCO"
xcopy /e /i /q /y "%~dp0paquete" "%PKG%" >nul
if not exist "%PKG%\GrillaSinco.bundle\Contents" mkdir "%PKG%\GrillaSinco.bundle\Contents"
copy /y "%OUT%\GrillaSinco.dll" "%PKG%\GrillaSinco.bundle\Contents\GrillaSinco_v1.dll" >nul
if exist "D:\STANDAR SINCO\SINCO SAC.dwt" xcopy /d /y /i "D:\STANDAR SINCO\SINCO SAC.dwt" "%PKG%\plantilla\" >nul
rem la version del DLL compilado se escribe sola en el manifiesto, el instalador y el LEEME
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0estampar-version.ps1" -Dll "%OUT%\GrillaSinco.dll" -Paquete "%PKG%" >nul
echo Paquete para compartir actualizado: %PKG%

rem limpieza de lo que genera la compilacion
rd /s /q "%OUT%" 2>nul
rd /s /q "%SRC%\obj" 2>nul
rd /s /q "%SRC%\bin" 2>nul

for /f %%V in ('powershell -NoProfile -Command "[Reflection.AssemblyName]::GetAssemblyName('%G%\GrillaSinco_v1.dll').Version.ToString(3)"') do set "VER=%%V"
echo.
echo LISTO: GRILLA v%VER% compilada en %G%\GrillaSinco_v1.dll (el anterior quedo como GrillaSinco_v1_anterior.dll).
echo Abre Civil 3D y cargalo como siempre (NETLOAD o tu carga automatica).
pause
