@echo off
cd /d "%~dp0"
where dotnet >nul 2>&1 || (echo Bitte .NET 10 SDK installieren: https://dotnet.microsoft.com/download/dotnet/10.0 & pause & exit /b 1)
dotnet publish BlackmagicLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false -o publish
if errorlevel 1 (pause & exit /b 1)
echo Ausgabe: publish\BlackmagicLauncher.exe
pause
