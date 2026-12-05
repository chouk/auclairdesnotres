# Builds the solution (Debug, and Release with -Release) and runs the Expecto tests.
param([switch]$Release)
$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    dotnet build ChoukStudio.sln -c Debug
    if ($LASTEXITCODE -ne 0) { throw 'Debug build failed' }
    if ($Release) {
        dotnet build ChoukStudio.sln -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Release build failed' }
    }
    dotnet test ChoukStudio.sln --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
}
finally { Pop-Location }
