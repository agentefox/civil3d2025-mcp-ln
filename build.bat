@echo off
rem ======================================================================
rem  Civil3D MCP v2 - compilacion e instalacion
rem  Desarrollado por Ing. Leonard Natividad (basado en civil3d-mcp, MIT)
rem
rem  1. Compila el servidor MCP (TypeScript)        -> build\
rem  2. Compila el plugin de Civil 3D (C#, Release) -> plugin\...\bin\Release
rem  3. Instala el bundle de carga automatica en
rem     %APPDATA%\Autodesk\ApplicationPlugins\Civil3dMcp.bundle
rem  4. Firma el DLL con el certificado del autor (firmar.ps1)
rem
rem  IMPORTANTE: cerrar Civil 3D antes de ejecutar (el DLL queda bloqueado).
rem ======================================================================
setlocal
cd /d "%~dp0"

tasklist /FI "IMAGENAME eq acad.exe" 2>nul | find /I "acad.exe" >nul
if not errorlevel 1 (
  echo [ERROR] Civil 3D esta abierto. Cierrelo y vuelva a ejecutar build.bat.
  goto :fail
)

echo.
echo === 1/4 Servidor MCP (TypeScript)
if not exist node_modules call npm install || goto :fail
call npm run build || goto :fail

echo.
echo === 2/4 Plugin de Civil 3D (C#, Release)
dotnet build plugin\Civil3dMcpPlugin\Civil3dMcpPlugin.csproj -c Release || goto :fail

set "OUT=plugin\Civil3dMcpPlugin\bin\Release\net10.0-windows"
set "BUNDLE=%APPDATA%\Autodesk\ApplicationPlugins\Civil3dMcp.bundle"

echo.
echo === 3/4 Instalando bundle en %BUNDLE%
if not exist "%BUNDLE%\Contents" mkdir "%BUNDLE%\Contents"
copy /Y "plugin\bundle\PackageContents.xml" "%BUNDLE%\PackageContents.xml" >nul || goto :fail
robocopy "%OUT%" "%BUNDLE%\Contents" /E /NFL /NDL /NJH /NJS /NP >nul
if errorlevel 8 goto :fail

echo.
echo === 4/4 Firma digital
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0firmar.ps1" "%BUNDLE%\Contents\Civil3dMcpPlugin.dll"

echo.
echo Listo. Pasos siguientes:
echo   - Ya NO cargue el plugin con NETLOAD: Civil 3D lo carga solo al iniciar.
echo   - Reinicie Claude Desktop para registrar las herramientas nuevas.
echo   - Abra Civil 3D y verifique con el comando C3DMCPSTATUS.
pause
exit /b 0

:fail
echo.
echo [ERROR] La compilacion o instalacion no termino. Revise los mensajes anteriores.
pause
exit /b 1
