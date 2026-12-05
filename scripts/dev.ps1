# Starts the site locally: http://localhost:5016 (SQLite, migrations at startup, e-mails written
# as .eml files in ChoukStudio.Web\App_Data\mail). Windows PowerShell 5.1+ or pwsh.
# Dev admin account: see create-admin.ps1, or user-secrets DevAdmin:Email / DevAdmin:Password.
$ErrorActionPreference = 'Stop'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Push-Location (Join-Path $PSScriptRoot '..\ChoukStudio.Web')
try { dotnet run --launch-profile http }
finally { Pop-Location }
