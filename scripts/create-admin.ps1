# Creates (or resets the password of) the single admin account. The password is typed
# without echo (14 characters minimum) and stored only as a PBKDF2 hash in the database.
#   .\scripts\create-admin.ps1 -Email moi@exemple.com
#   .\scripts\create-admin.ps1 -Email moi@exemple.com -Environment Production   (with ConnectionStrings__Main set)
param([Parameter(Mandatory = $true)][string]$Email, [string]$Environment = 'Development')
$ErrorActionPreference = 'Stop'
$env:ASPNETCORE_ENVIRONMENT = $Environment
Push-Location (Join-Path $PSScriptRoot '..\ChoukStudio.Web')
try { dotnet run --no-launch-profile -- create-admin $Email }
finally { Pop-Location }
