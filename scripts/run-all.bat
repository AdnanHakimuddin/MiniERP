@echo off
setlocal
cd /d "%~dp0.."
set LOG=%CD%\build-test.log
echo MiniERP build and test run > "%LOG%"
echo === dotnet --info === >> "%LOG%"
dotnet --info >> "%LOG%" 2>&1
echo === restore === >> "%LOG%"
dotnet restore MiniERP.sln >> "%LOG%" 2>&1
echo === build === >> "%LOG%"
dotnet build MiniERP.sln -c Release --no-restore >> "%LOG%" 2>&1
echo === test === >> "%LOG%"
dotnet test MiniERP.sln -c Release --no-build --logger "trx;LogFileName=results.trx" --collect:"XPlat Code Coverage" --results-directory "%CD%\TestResults" >> "%LOG%" 2>&1
echo === DONE === >> "%LOG%"
echo Finished. Results are in build-test.log
timeout /t 5 >nul
