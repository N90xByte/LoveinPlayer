@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
REM ============================================================================================
REM  1) fill darkkeyauth.config.txt   2) put the player DLLs in libs\ (see libs\README.txt)   3) run this file
REM  Builds: LavinEncrypter.exe, LavinDecrypter.exe (need .NET 8 SDK) and Lavin24Player.exe (needs Visual Studio 2022 / Build Tools)
REM ============================================================================================
where powershell >nul 2>nul || (echo PowerShell not found. & pause & exit /b 1)
powershell -NoProfile -ExecutionPolicy Bypass -File "tools\make-config.ps1"
if errorlevel 1 (echo. & echo [!] Fix darkkeyauth.config.txt and run again. & pause & exit /b 1)

set OUT=%~dp0build
if exist "%OUT%" rmdir /s /q "%OUT%"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo [!] .NET 8 SDK not installed - skipping Encrypter/Decrypter: https://dotnet.microsoft.com/download/dotnet/8.0
) else (
  for %%P in (LavinEncrypter LavinDecrypter) do (
    echo ===== %%P =====
    dotnet publish "LavinTools\%%P\%%P.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%OUT%\%%P"
    if errorlevel 1 (echo [!] BUILD FAILED for %%P - send me the error text & pause & exit /b 1)
  )
  echo.
  echo Self-test:
  "%OUT%\LavinEncrypter\LavinEncrypter.exe" --selftest "tests\vectors"
)

REM ---- player (.NET Framework 4.8 project) ----
set MSB=
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe 2^>nul`) do set MSB=%%i
if "%MSB%"=="" (
  echo [!] Visual Studio / Build Tools 2022 not found - skipping the player.
) else (
  set MISSING=
  for %%D in (BoxedAppSDK.Managed.dll DevComponents.DotNetBar2.dll LibVLCSharp.dll LibVLCSharp.WinForms.dll Newtonsoft.Json.dll NodaTime.dll) do if not exist "libs\%%D" set MISSING=1 & echo [!] missing libs\%%D
  if defined MISSING (echo [!] Put the DLLs above in libs\ and run again - player skipped.) else (
    echo ===== Lavin24Player =====
    "%MSB%" "Lavin24Player\Lavin24Player.csproj" /restore /t:Rebuild /p:Configuration=Release /p:OutputPath="%OUT%\Lavin24Player\\" /v:minimal
    if errorlevel 1 (echo [!] PLAYER BUILD FAILED - send me the error text & pause & exit /b 1)
    if exist "libs\libvlc" xcopy /e /i /y "libs\libvlc" "%OUT%\Lavin24Player\libvlc" >nul
  )
)
echo.
echo DONE. Output folder: %OUT%
pause
