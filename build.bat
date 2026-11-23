@echo off
REM Build and deploy FreeFill to the game Mods folder.
REM NOTE: keep this file ASCII only - cmd.exe parses it as ANSI/GBK.
setlocal
set ROOT=%~dp0
set DOTNET=%ROOT%tools\dotnet\dotnet.exe

echo [1/3] Building...
"%DOTNET%" build "%ROOT%src\FreeFill\FreeFill.csproj" -c Debug -v q || goto :err

echo [2/3] Deploying...
REM CitiesHarmony.API.dll must ship with the mod: the CitiesHarmony mod only
REM injects 0Harmony.dll, each mod bundles the API dll itself (same as Find It).
powershell -NoProfile -Command "$d = Join-Path $env:LOCALAPPDATA 'Colossal Order\Cities_Skylines\Addons\Mods\FreeFill'; New-Item -ItemType Directory -Force -Path $d | Out-Null; Copy-Item '%ROOT%src\FreeFill\bin\Debug\net35\FreeFill.dll' (Join-Path $d 'FreeFill.dll') -Force; Copy-Item '%ROOT%src\FreeFill\bin\Debug\net35\CitiesHarmony.API.dll' (Join-Path $d 'CitiesHarmony.API.dll') -Force; Remove-Item (Join-Path $d 'System.Xml.Linq.dll') -ErrorAction SilentlyContinue"

echo [3/3] Done.
exit /b 0

:err
echo BUILD FAILED
exit /b 1
