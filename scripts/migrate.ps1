# Applies pending migrations and exits. Uses ConnectionStrings__Main / Database__Provider
# from the environment (production) or appsettings.Development.json (local).
param([string]$Environment = 'Development')
$ErrorActionPreference = 'Stop'
$env:ASPNETCORE_ENVIRONMENT = $Environment
Push-Location (Join-Path $PSScriptRoot '..\ChoukStudio.Web')
try { dotnet run --no-launch-profile -- migrate }
finally { Pop-Location }
