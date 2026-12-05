# Deploys Chouk Studio to Azure (Canada Central):
#   Azure Container Registry (image built in the cloud, no local Docker needed)
#   Azure Database for PostgreSQL Flexible Server (Burstable B1ms, PostgreSQL 16)
#   Azure Files: two shares mounted on /app/wwwroot/uploads and /app/App_Data
#   Azure Container Apps: one replica (1 vCPU, 2 GiB), HTTPS on the *.azurecontainerapps.io address
#
# Prerequisites: Azure CLI ("az"), then "az login" once.
# Usage (from src\):
#   .\scripts\azure-deploy.ps1              first deployment, or update (rebuilds and redeploys the image)
#   .\scripts\azure-deploy.ps1 -SkipBuild   redeploy the configuration with the last image
#
# Generated names and the database password are kept in scripts\.azure-state.json (git-ignored).
# Keep a copy of that file in your password manager.
param(
    [string]$Location = 'canadacentral',
    [string]$ResourceGroup = 'rg-chouk-studio',
    [string]$PgSku = 'Standard_B1ms',
    [string]$Cpu = '1.0',
    [string]$Memory = '2Gi',
    [switch]$SkipBuild
)
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$stateFile = Join-Path $PSScriptRoot '.azure-state.json'

function Invoke-Az {
    # Runs az and stops on failure (az does not throw in PowerShell by itself).
    $out = & az @args
    if ($LASTEXITCODE -ne 0) { throw "az $($args -join ' ') failed (exit $LASTEXITCODE)" }
    return $out
}
function Write-Step($text) { Write-Host "`n==> $text" -ForegroundColor Cyan }
function New-Secret([int]$bytes) {
    $b = New-Object byte[] $bytes
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
    return (($b | ForEach-Object { $_.ToString('x2') }) -join '')
}

# ---------------------------------------------------------------- state (names + secrets)
if (Test-Path $stateFile) {
    $state = Get-Content $stateFile -Raw | ConvertFrom-Json
} else {
    $suffix = (New-Secret 3)   # 6 hex characters: globally unique names
    $state = [pscustomobject]@{
        Suffix        = $suffix
        Registry      = "acrchouk$suffix"
        Storage       = "stchouk$suffix"
        Postgres      = "pg-chouk-$suffix"
        PgUser        = 'chouk'
        PgPassword    = (New-Secret 24)   # letters and digits only (goes into a connection string)
        Environment   = 'cae-chouk-studio'
        App           = 'chouk-studio'
        Identity      = 'id-chouk-studio'
    }
    $state | ConvertTo-Json | Set-Content -Encoding utf8 $stateFile
    Write-Host "Names and database password saved to $stateFile" -ForegroundColor Yellow
}

Write-Step 'Azure account'
$account = Invoke-Az account show --query '{name:name, id:id, user:user.name}' -o json | ConvertFrom-Json
Write-Host "Subscription: $($account.name) ($($account.id)), signed in as $($account.user)"

Write-Step 'Resource providers and Container Apps extension'
Invoke-Az extension add --name containerapp --upgrade --only-show-errors | Out-Null
foreach ($ns in 'Microsoft.App', 'Microsoft.OperationalInsights', 'Microsoft.ContainerRegistry', 'Microsoft.DBforPostgreSQL', 'Microsoft.Storage', 'Microsoft.ManagedIdentity') {
    Invoke-Az provider register --namespace $ns --wait | Out-Null
}

Write-Step "Resource group $ResourceGroup ($Location)"
Invoke-Az group create -n $ResourceGroup -l $Location -o none

# ---------------------------------------------------------------- registry + image
Write-Step "Container registry $($state.Registry)"
$acrExists = (& az acr show -n $state.Registry -g $ResourceGroup --query id -o tsv 2>$null)
if (-not $acrExists) { Invoke-Az acr create -n $state.Registry -g $ResourceGroup -l $Location --sku Basic -o none }
$acrServer = Invoke-Az acr show -n $state.Registry --query loginServer -o tsv
$acrId = Invoke-Az acr show -n $state.Registry --query id -o tsv

$tag = (& git -C $src rev-parse --short HEAD 2>$null)
if (-not $tag) { $tag = Get-Date -Format 'yyyyMMddHHmm' }
if (& git -C $src status --porcelain 2>$null) { $tag = "$tag-dirty-$(Get-Date -Format 'HHmmss')" }
$image = "$acrServer/chouk-studio:$tag"

if ($SkipBuild) {
    $image = Invoke-Az containerapp show -n $state.App -g $ResourceGroup --query 'properties.template.containers[0].image' -o tsv
    Write-Host "Keeping image $image"
} else {
    Write-Step "Building image $image in Azure (3 to 6 minutes)"
    Push-Location $src
    try { Invoke-Az acr build -r $state.Registry -t "chouk-studio:$tag" -f Dockerfile . | Out-Host }
    finally { Pop-Location }
}

# ---------------------------------------------------------------- identity (pulls from the registry)
Write-Step "Managed identity $($state.Identity)"
$idExists = (& az identity show -n $state.Identity -g $ResourceGroup --query id -o tsv 2>$null)
if (-not $idExists) { Invoke-Az identity create -n $state.Identity -g $ResourceGroup -l $Location -o none }
$identityId = Invoke-Az identity show -n $state.Identity -g $ResourceGroup --query id -o tsv
$principalId = Invoke-Az identity show -n $state.Identity -g $ResourceGroup --query principalId -o tsv
$hasPull = (& az role assignment list --assignee $principalId --scope $acrId --role AcrPull --query '[0].id' -o tsv 2>$null)
if (-not $hasPull) {
    Invoke-Az role assignment create --assignee-object-id $principalId --assignee-principal-type ServicePrincipal --role AcrPull --scope $acrId -o none
    Start-Sleep -Seconds 20   # role propagation
}

# ---------------------------------------------------------------- PostgreSQL
Write-Step "PostgreSQL $($state.Postgres) ($PgSku) - the first creation takes 5 to 10 minutes"
$pgExists = (& az postgres flexible-server show -n $state.Postgres -g $ResourceGroup --query id -o tsv 2>$null)
if (-not $pgExists) {
    Invoke-Az postgres flexible-server create -n $state.Postgres -g $ResourceGroup -l $Location `
        --tier Burstable --sku-name $PgSku --storage-size 32 --version 16 `
        --admin-user $state.PgUser --admin-password $state.PgPassword `
        --public-access 0.0.0.0 --backup-retention 7 --yes -o none
}
$dbExists = (& az postgres flexible-server db show -s $state.Postgres -g $ResourceGroup -d chouk --query id -o tsv 2>$null)
if (-not $dbExists) { Invoke-Az postgres flexible-server db create -s $state.Postgres -g $ResourceGroup -d chouk -o none }
$pgHost = Invoke-Az postgres flexible-server show -n $state.Postgres -g $ResourceGroup --query fullyQualifiedDomainName -o tsv
$connection = "Host=$pgHost;Port=5432;Database=chouk;Username=$($state.PgUser);Password=$($state.PgPassword);SSL Mode=Require;GSS Encryption Mode=Disable"

# ---------------------------------------------------------------- Azure Files
Write-Step "Storage account $($state.Storage) (photos, private originals, keys)"
$stExists = (& az storage account show -n $state.Storage -g $ResourceGroup --query id -o tsv 2>$null)
if (-not $stExists) {
    Invoke-Az storage account create -n $state.Storage -g $ResourceGroup -l $Location --sku Standard_LRS --kind StorageV2 --min-tls-version TLS1_2 --allow-blob-public-access false -o none
}
$stKey = Invoke-Az storage account keys list -n $state.Storage -g $ResourceGroup --query '[0].value' -o tsv
foreach ($share in @(@{ n = 'uploads'; q = 100 }, @{ n = 'appdata'; q = 100 })) {
    $shareExists = (& az storage share-rm show --storage-account $state.Storage -g $ResourceGroup -n $share.n --query id -o tsv 2>$null)
    if (-not $shareExists) { Invoke-Az storage share-rm create --storage-account $state.Storage -g $ResourceGroup -n $share.n --quota $share.q -o none }
}

# ---------------------------------------------------------------- Container Apps environment
Write-Step "Container Apps environment $($state.Environment)"
$envExists = (& az containerapp env show -n $state.Environment -g $ResourceGroup --query id -o tsv 2>$null)
if (-not $envExists) { Invoke-Az containerapp env create -n $state.Environment -g $ResourceGroup -l $Location -o none }
$envId = Invoke-Az containerapp env show -n $state.Environment -g $ResourceGroup --query id -o tsv
$envDomain = Invoke-Az containerapp env show -n $state.Environment -g $ResourceGroup --query properties.defaultDomain -o tsv
foreach ($share in 'uploads', 'appdata') {
    Invoke-Az containerapp env storage set -n $state.Environment -g $ResourceGroup --storage-name $share `
        --azure-file-account-name $state.Storage --azure-file-account-key $stKey --azure-file-share-name $share `
        --access-mode ReadWrite -o none
}

# ---------------------------------------------------------------- the app
$fqdn = "$($state.App).$envDomain"
$baseUrl = if ($state.PSObject.Properties['CustomDomain'] -and $state.CustomDomain) { "https://$($state.CustomDomain)" } else { "https://$fqdn" }
Write-Step "Container app $($state.App) -> $baseUrl"

# Files on the shares belong to the image's non-root user (UID 1654).
$mount = 'uid=1654,gid=1654,dir_mode=0750,file_mode=0640,nobrl,mfsymlinks,cache=strict'
# Named in the privacy policy (Loi 25). Accents written as code points: this file stays ASCII for PowerShell 5.1.
$hosting = "Microsoft Azure, r$([char]0xE9)gion Canada Centre (Toronto)"
$yaml = @"
location: $Location
identity:
  type: UserAssigned
  userAssignedIdentities:
    ${identityId}: {}
properties:
  managedEnvironmentId: $envId
  configuration:
    activeRevisionsMode: Single
    ingress:
      external: true
      targetPort: 8080
      transport: auto
      allowInsecure: false
    registries:
      - server: $acrServer
        identity: $identityId
    secrets:
      - name: db-connection
        value: "$connection"
  template:
    containers:
      - name: app
        image: $image
        resources:
          cpu: $Cpu
          memory: $Memory
        env:
          - name: ASPNETCORE_ENVIRONMENT
            value: Production
          - name: Database__Provider
            value: postgres
          - name: Database__MigrateOnStartup
            value: "true"
          - name: ConnectionStrings__Main
            secretRef: db-connection
          - name: Site__BaseUrl
            value: $baseUrl
          - name: ReverseProxy__KnownNetworks
            value: "10.0.0.0/8,100.64.0.0/10,172.16.0.0/12"
          - name: Email__Mode
            value: File
          - name: Business__HostingProvider
            value: "$hosting"
        volumeMounts:
          - volumeName: uploads
            mountPath: /app/wwwroot/uploads
          - volumeName: appdata
            mountPath: /app/App_Data
        probes:
          - type: Startup
            httpGet: { path: /healthz, port: 8080 }
            initialDelaySeconds: 5
            periodSeconds: 5
            failureThreshold: 30
          - type: Liveness
            httpGet: { path: /healthz, port: 8080 }
            periodSeconds: 30
            failureThreshold: 3
    scale:
      minReplicas: 1
      maxReplicas: 1
    volumes:
      - name: uploads
        storageType: AzureFile
        storageName: uploads
        mountOptions: "$mount"
      - name: appdata
        storageType: AzureFile
        storageName: appdata
        mountOptions: "$mount"
"@
$yamlFile = Join-Path $env:TEMP 'chouk-containerapp.yaml'
[IO.File]::WriteAllText($yamlFile, $yaml, (New-Object Text.UTF8Encoding $false))
try {
    $appExists = (& az containerapp show -n $state.App -g $ResourceGroup --query id -o tsv 2>$null)
    if ($appExists) { Invoke-Az containerapp update -n $state.App -g $ResourceGroup --yaml $yamlFile -o none }
    else { Invoke-Az containerapp create -n $state.App -g $ResourceGroup --yaml $yamlFile -o none }
} finally {
    Remove-Item $yamlFile -ErrorAction SilentlyContinue   # it contains the database password
}

Write-Step 'Waiting for the site to answer'
$ok = $false
for ($i = 0; $i -lt 40 -and -not $ok; $i++) {
    try { $r = Invoke-WebRequest -Uri "https://$fqdn/healthz" -UseBasicParsing -TimeoutSec 10; $ok = ($r.StatusCode -eq 200) } catch { Start-Sleep -Seconds 6 }
}
if ($ok) { Write-Host "`nSite online: https://$fqdn" -ForegroundColor Green }
else { Write-Host "`nThe site does not answer yet. Logs: az containerapp logs show -n $($state.App) -g $ResourceGroup --tail 100" -ForegroundColor Yellow }
