@echo off
setlocal
cd /d "%~dp0"
dotnet "%~dp0..\Tools\Luban\Luban.dll" ^
    -t client ^
    -c cs-simple-json ^
    -d json ^
    --conf "%~dp0luban.conf" ^
    -x outputCodeDir="%~dp0..\Assets\Scripts\Core\Config\Generated\Luban" ^
    -x outputDataDir="%~dp0..\Assets\Resources\ConfigData"
exit /b %ERRORLEVEL%
