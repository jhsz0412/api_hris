@echo off
setlocal
cd /d "%~dp0"
title HrisSys Administrator Setup
set "HRIS_ADMIN_PASSWORD="
dotnet run --project src\HrisSys.DatabaseSetup
if errorlevel 1 echo Setup did not complete. Review the message above.
pause
