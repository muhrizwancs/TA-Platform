#!/usr/bin/env bash
# Starts the Talent Acquisition platform (SQL Server database is created automatically on first run).
cd "$(dirname "$0")"
dotnet run --project src/TalentAcquisition.Web --launch-profile http
