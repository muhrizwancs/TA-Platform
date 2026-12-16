@echo off
REM Starts the Talent Acquisition platform (SQL Server database is created automatically on first run).
cd /d "%~dp0"
dotnet run --project src\TalentAcquisition.Web --launch-profile http
