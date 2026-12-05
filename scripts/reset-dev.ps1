# Deletes the local development data (SQLite database, .eml e-mails, originals, generated images).
# Data Protection keys are kept. Asks for confirmation.
$ErrorActionPreference = 'Stop'
$web = Join-Path $PSScriptRoot '..\ChoukStudio.Web'
$answer = Read-Host 'Supprimer la base de dev, les courriels .eml et les images téléversées ? (o/N)'
if ($answer -ne 'o') { return }
foreach ($p in @('App_Data\chouk-dev.db', 'App_Data\mail', 'App_Data\originals', 'wwwroot\uploads')) {
    $full = Join-Path $web $p
    if (Test-Path $full) { Remove-Item $full -Recurse -Force }
}
Write-Host 'Données de développement supprimées.'
