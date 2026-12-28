@echo off
setlocal
pushd "%~dp0" || exit /b 1
dotnet build "TrailCamSuite.slnx" -c Debug
if errorlevel 1 goto failed
dotnet run --project "TrailCam.Tests/TrailCam.Tests.csproj" -c Debug --no-build
if errorlevel 1 goto failed
echo Build and checks succeeded.
popd
exit /b 0
:failed
echo Build or checks failed. Review the output above.
popd
exit /b 1
