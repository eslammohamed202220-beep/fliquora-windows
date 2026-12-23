@echo off
title Fliquora
cd /d "%~dp0"
if exist "%~dp0dist\Fliquora\Fliquora.exe" (
    start "" "%~dp0dist\Fliquora\Fliquora.exe" %*
    exit /b 0
)
dotnet build "%~dp0Fliquora.Desktop.csproj" -c Release --nologo
if errorlevel 1 (
    echo Build failed. See the error above. The .NET 10 SDK is required to build from source.
    pause
    exit /b 1
)
start "" "%~dp0bin\Release\net10.0-windows\Fliquora.exe" %*
exit /b 0
