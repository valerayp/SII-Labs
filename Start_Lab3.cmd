@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>&1
if errorlevel 1 (
    echo Please install the .NET 8 SDK for Windows x64.
    pause
    exit /b 1
)
dotnet run --project "src\Lab3\Lab3.csproj" --configuration Release --runtime win-x64
if errorlevel 1 (
    echo Check that .NET 8 SDK is installed and NuGet is reachable.
    pause
    exit /b 1
)
