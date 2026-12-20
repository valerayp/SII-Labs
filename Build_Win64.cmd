@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>&1
if errorlevel 1 goto fail
for %%n in (1 2 3) do (
    dotnet publish "src\Lab%%n\Lab%%n.csproj" -c Release -r win-x64 --self-contained true -o "dist\bin"
    if errorlevel 1 goto fail
    if not exist "dist\bin\Lab%%n.exe" goto fail
    > "dist\Start_Lab%%n.cmd" echo @echo off
    >>"dist\Start_Lab%%n.cmd" echo cd /d "%%~dp0"
    >>"dist\Start_Lab%%n.cmd" echo "bin\Lab%%n.exe"
    >>"dist\Start_Lab%%n.cmd" echo if errorlevel 1 pause
)
if not exist "dist\bin\cvextern.dll" goto fail
for %%d in (www models licenses) do (
    xcopy "%%d\*" "dist\%%d\" /I /E /Q /Y >nul
    if errorlevel 1 goto fail
)
copy /Y LICENSE dist\LICENSE >nul
echo Build ready. Keep the dist folder together.
pause
exit /b 0
:fail
echo Build failed. Check .NET 8 SDK and your NuGet connection.
pause
exit /b 1
