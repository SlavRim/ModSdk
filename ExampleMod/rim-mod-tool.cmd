@echo off
pushd "%~dp0"
dotnet tool restore >nul
dotnet tool run rim-mod-tool -- %*
set "CODE=%ERRORLEVEL%"
popd
exit /b %CODE%
