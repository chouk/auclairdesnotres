# Stops every running copy of the site (including one left behind by a closed terminal),
# optionally wipes the build output, then starts the site again with a fresh build.
# Usage:  .\scripts\restart.ps1           (stop + rebuild + start)
#         .\scripts\restart.ps1 -Clean    (also delete bin/obj first: use if a change still doesn't show)
param([switch]$Clean)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '..'

# 1. Stop the site's own process and the "dotnet run" that launched it.
Get-Process ChoukStudio.Web -ErrorAction SilentlyContinue | Stop-Process -Force
Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" |
    Where-Object { $_.CommandLine -match 'dotnet(\.exe)?"?\s+run' -or $_.CommandLine -match 'ChoukStudio\.Web\.dll' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }

# 2. Anything still holding port 5016?
$left = Get-NetTCPConnection -LocalPort 5016 -State Listen -ErrorAction SilentlyContinue
if ($left) { $left | ForEach-Object { Stop-Process -Id $_.OwningProcess -Force -ErrorAction SilentlyContinue } }
Start-Sleep -Milliseconds 500
Write-Host 'Old server stopped.' -ForegroundColor Green

# 3. Optional deep clean of compiled files.
if ($Clean) {
    foreach ($p in 'ChoukStudio.Web', 'ChoukStudio.Domain', 'ChoukStudio.Data') {
        foreach ($d in 'bin', 'obj') {
            $path = Join-Path (Join-Path $src $p) $d
            if (Test-Path $path) { Remove-Item -Recurse -Force $path }
        }
    }
    Write-Host 'Build output deleted (bin/obj).' -ForegroundColor Green
}

# 4. Rebuild and start (same as dev.ps1).
& (Join-Path $PSScriptRoot 'dev.ps1')
