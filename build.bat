@echo off
setlocal
cd /d "%~dp0"

echo Building XboxHeadsetTray for Windows x64...
dotnet publish .\XboxHeadsetTray.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o .\publish
if errorlevel 1 (
    echo.
    echo Build failed. Check that the .NET 10 SDK is installed and Windows Desktop targeting packs are available.
    pause
    exit /b 1
)
echo.
if not exist ".\publish\settings.json" (
    echo ERROR: Published settings.json missing.
    pause
    exit /b 1
)
echo Config included: %CD%\publish\settings.json
echo Build complete: %CD%\publish\XboxHeadsetTray.exe
pause
