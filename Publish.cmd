@echo off
setlocal
cd /d "%~dp0"
call Build.cmd
if errorlevel 1 exit /b 1
if not exist publish mkdir publish
xcopy "src\bin\Release\*" "publish\" /E /I /Y
if errorlevel 1 exit /b 1
echo Done. Run publish\Materials.exe
