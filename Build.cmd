@echo off
cd /d "%~dp0"
dotnet publish Host -c Release -o dist
if errorlevel 1 exit /b 1
echo dist\Polka.exe
