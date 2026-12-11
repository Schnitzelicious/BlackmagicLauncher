@echo off
cd /d "%~dp0"
where dotnet >nul 2>&1 || (echo Bitte .NET 8 SDK installieren: https://dotnet.microsoft.com/download/dotnet/8.0 & pause & exit /b 1)
dotnet publish BlackmagicLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
if errorlevel 1 (pause & exit /b 1)
echo Ausgabe: publish\BlackmagicLauncher.exe
pause
