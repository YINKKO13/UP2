@echo off
setlocal
cd /d "%~dp0"
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" goto missing
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\Current\Bin\MSBuild.exe`) do set "MSBUILD=%%i"
if not defined MSBUILD goto missing
"%MSBUILD%" "Materials.sln" /restore /p:Configuration=Release /p:Platform="Any CPU"
if errorlevel 1 exit /b 1
exit /b 0
:missing
echo Install Visual Studio 2022 and .NET Framework 4.8 Developer Pack.
exit /b 1
