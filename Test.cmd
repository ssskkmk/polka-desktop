@echo off
setlocal
cd /d "%~dp0"
call Build.cmd
if errorlevel 1 exit /b 1
dotnet run --project ProtocolTestHost -- --test-paste
if errorlevel 1 exit /b 1
pushd dist
start "" /wait Polka.exe --test
set "result=%errorlevel%"
if exist test-result.txt type test-result.txt
popd
exit /b %result%
