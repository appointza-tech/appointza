# Appointza production build (UI + server).
# One URL/port file in the build: <OutDir>\appointza-urls.json (next to appointza.exe)
#   backendListen       port the server runs on
#   frontendApiBaseUrl  URL the frontend calls ("" = same host as the page)
# First build seeds it from appointza-ui-canvas/public/appointza-urls.json; rebuilds keep your edits.
#
# Output (UI + server):
#   D:\aravindan\build\appointza
#
# Usage:
#   .\build-appointza.ps1
#   .\build-appointza.ps1 -OutDir D:\aravindan\build\appointza
#   .\build-appointza.ps1 -BackendListen "http://0.0.0.0:5050" -FrontendApiBaseUrl "https://appointza.com"
#   .\build-appointza.ps1 -BackendListen "http://0.0.0.0:5050" -FrontendApiBaseUrl ""

#Requires -Version 5.1

param(
    [string]$BackendListen = "",
    [string]$FrontendApiBaseUrl = "",
    [string]$OutDir = "D:\aravindan\build\appointza",
    # Legacy aliases (map into FrontendApiBaseUrl / ignored for UiUrl - UI uses page origin)
    [string]$ApiUrl = "",
    [string]$UiUrl = ""
)

$ErrorActionPreference = "Stop"

$root = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$uiDir = Join-Path $root "appointza-ui-canvas"
$prodOut = $OutDir
$wwwroot = Join-Path $prodOut "wwwroot"
$urlsPublic = Join-Path $uiDir "public\appointza-urls.json"
$urlsBuild = Join-Path $prodOut "appointza-urls.json"
$env:APPOINTZA_BUILD_OUT = $prodOut

if (-not $BackendListen -and $ApiUrl) {
    # Derive listen port from API URL if only legacy -ApiUrl was passed
    try {
        $u = [Uri]$ApiUrl
        $BackendListen = "http://0.0.0.0:$($u.Port)"
    } catch {
        $BackendListen = "http://0.0.0.0:5050"
    }
}
if (-not $FrontendApiBaseUrl -and $ApiUrl) {
    $FrontendApiBaseUrl = $ApiUrl.Trim().TrimEnd('/')
}

function Write-Step([string]$Message) {
    Write-Host ""
    Write-Host "========================================" -ForegroundColor Cyan
    Write-Host "  $Message" -ForegroundColor Cyan
    Write-Host "========================================" -ForegroundColor Cyan
}

function Resolve-ServerProjectPath {
    $candidates = @(
        (Join-Path $root "appointza\appointza\appointza\appointza.csproj"),
        (Join-Path $root "appointza\appointza\appointza.csproj")
    )
    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) {
            return (Resolve-Path $candidate).Path
        }
    }
    throw "Server project not found."
}

function Install-NpmIfNeeded([string]$ProjectPath) {
    if (Test-Path (Join-Path $ProjectPath "node_modules")) { return }
    Write-Host "Installing npm packages..." -ForegroundColor Yellow
    Push-Location $ProjectPath
    try {
        if (Test-Path "package-lock.json") { npm ci } else { npm install }
        if (-not $?) { throw "npm install failed" }
    } finally {
        Pop-Location
    }
}

function Stop-RunningServer {
    $proc = Get-Process -Name "appointza" -ErrorAction SilentlyContinue
    if ($proc) {
        Write-Host "Stopping running appointza.exe ..." -ForegroundColor Yellow
        Stop-Process -Name "appointza" -Force -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 2
    }
}

function Write-UrlsJson([string]$Path, [string]$Listen, [string]$ApiBase) {
    $obj = [ordered]@{
        backendListen      = $Listen
        frontendApiBaseUrl = $ApiBase
    }
    ($obj | ConvertTo-Json -Depth 3) + "`n" | Set-Content -Path $Path -Encoding UTF8
}

try {
    Set-Location $root
    if (-not (Test-Path $urlsPublic)) {
        Write-UrlsJson -Path $urlsPublic -Listen "http://0.0.0.0:5050" -ApiBase ""
        Write-Host "Created $urlsPublic" -ForegroundColor Yellow
    }

    # Keep the Firebase service account key across the full rebuild (push notifications need it).
    # Only the existing build output and the Appointza server project folder are used.
    $firebaseKeyPattern = "appointza-a0d00-firebase-adminsdk-*.json"
    $preservedFirebaseKeys = @{}
    if (Test-Path $prodOut) {
        foreach ($dir in @($prodOut, (Join-Path $prodOut "firebase"))) {
            if (-not (Test-Path $dir)) { continue }
            foreach ($f in @(Get-ChildItem -Path $dir -Filter $firebaseKeyPattern -File -ErrorAction SilentlyContinue)) {
                $rel = if ($dir -eq $prodOut) { $f.Name } else { Join-Path "firebase" $f.Name }
                $preservedFirebaseKeys[$rel] = [IO.File]::ReadAllBytes($f.FullName)
            }
        }
    }

    # Keep the deployed URL file across the full rebuild (older builds kept it in wwwroot)
    $preservedUrls = $null
    foreach ($candidate in @($urlsBuild, (Join-Path $wwwroot "appointza-urls.json"))) {
        if (Test-Path $candidate) {
            $preservedUrls = Get-Content -Raw -Path $candidate
            break
        }
    }

    Write-Step "Appointza build"

    Write-Step "Publish .NET server"
    Stop-RunningServer
    $serverProj = Resolve-ServerProjectPath
    $serverDir = Split-Path -Parent $serverProj
    $appSettings = Join-Path $serverDir "appsettings.json"
    $appSettingsExample = Join-Path $serverDir "appsettings.example.json"
    if (-not (Test-Path $appSettings)) {
        if (-not (Test-Path $appSettingsExample)) {
            throw "Missing appsettings.json - copy appsettings.example.json to appsettings.json and configure it."
        }
        Copy-Item -Path $appSettingsExample -Destination $appSettings -Force
        Write-Host "Created appsettings.json from example - edit secrets before production deploy." -ForegroundColor Yellow
    }

    # Persist the key and URL settings outside the output folder BEFORE deleting it.
    # If the laptop goes offline mid-build, the next build recovers them from here.
    $preservedDir = Join-Path (Split-Path -Parent ([IO.Path]::GetFullPath($prodOut).TrimEnd('\', '/'))) ((Split-Path -Leaf ([IO.Path]::GetFullPath($prodOut).TrimEnd('\', '/'))) + "-preserved")
    New-Item -ItemType Directory -Path $preservedDir -Force | Out-Null

    $isProductionOut = [string]::Equals(
        [IO.Path]::GetFullPath($prodOut).TrimEnd('\', '/'),
        [IO.Path]::GetFullPath("D:\aravindan\build\appointza").TrimEnd('\', '/'),
        [StringComparison]::OrdinalIgnoreCase)

    if ($preservedFirebaseKeys.Count -eq 0) {
        foreach ($dir in @($preservedDir, (Join-Path $preservedDir "firebase"))) {
            if (-not (Test-Path $dir)) { continue }
            foreach ($f in @(Get-ChildItem -Path $dir -Filter $firebaseKeyPattern -File -ErrorAction SilentlyContinue)) {
                $rel = if ($dir -eq $preservedDir) { $f.Name } else { Join-Path "firebase" $f.Name }
                $preservedFirebaseKeys[$rel] = [IO.File]::ReadAllBytes($f.FullName)
            }
        }
    }

    # Last resort for the production build: the copy of the Appointza key kept on this laptop.
    $knownFirebaseKey = "D:\aravindan\build\campusza\appointza-a0d00-firebase-adminsdk-fbsvc-a47b9588ba.json"
    if ($preservedFirebaseKeys.Count -eq 0 -and $isProductionOut -and (Test-Path $knownFirebaseKey)) {
        $serverHasKey = $false
        foreach ($dir in @($serverDir, (Join-Path $serverDir "firebase"))) {
            if (@(Get-ChildItem -Path $dir -Filter $firebaseKeyPattern -File -ErrorAction SilentlyContinue).Count -gt 0) { $serverHasKey = $true }
        }
        if (-not $serverHasKey) {
            $preservedFirebaseKeys[(Split-Path -Leaf $knownFirebaseKey)] = [IO.File]::ReadAllBytes($knownFirebaseKey)
        }
    }

    foreach ($rel in @($preservedFirebaseKeys.Keys)) {
        $dest = Join-Path $preservedDir $rel
        $destDir = Split-Path -Parent $dest
        if (-not (Test-Path $destDir)) { New-Item -ItemType Directory -Path $destDir -Force | Out-Null }
        [IO.File]::WriteAllBytes($dest, $preservedFirebaseKeys[$rel])
    }

    $preservedUrlsBackup = Join-Path $preservedDir "appointza-urls.json"
    if ($preservedUrls) {
        [IO.File]::WriteAllText($preservedUrlsBackup, [string]$preservedUrls)
    } elseif (Test-Path $preservedUrlsBackup) {
        $preservedUrls = [IO.File]::ReadAllText($preservedUrlsBackup)
    }

    if (Test-Path $prodOut) {
        Remove-Item -Path $prodOut -Recurse -Force
    }
    Push-Location $serverDir
    $prevPref = $ErrorActionPreference
    try {
        $ErrorActionPreference = "Continue"
        & dotnet publish $serverProj -c Release -o $prodOut
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)" }
    } finally {
        $ErrorActionPreference = $prevPref
        Pop-Location
    }
    foreach ($extra in @("appsettings.Development.json", "appsettings.Production.json", "appsettings.example.json")) {
        $extraPath = Join-Path $prodOut $extra
        if (Test-Path $extraPath) {
            Remove-Item -Path $extraPath -Force
        }
    }
    if (Test-Path $wwwroot) {
        Remove-Item -Path $wwwroot -Recurse -Force
    }
    New-Item -ItemType Directory -Path $wwwroot -Force | Out-Null

    if ($preservedUrls) {
        Set-Content -Path $urlsBuild -Value $preservedUrls -Encoding UTF8
    }

    # Restore the Firebase key(s) kept from the previous build.
    foreach ($rel in @($preservedFirebaseKeys.Keys)) {
        $dest = Join-Path $prodOut $rel
        $destDir = Split-Path -Parent $dest
        if (-not (Test-Path $destDir)) { New-Item -ItemType Directory -Path $destDir -Force | Out-Null }
        [IO.File]::WriteAllBytes($dest, $preservedFirebaseKeys[$rel])
    }
    # If the build still has no key, take one from the Appointza server project folder (never from other projects).
    $hasFirebaseKey = @(Get-ChildItem -Path $prodOut -Filter $firebaseKeyPattern -File -ErrorAction SilentlyContinue).Count -gt 0
    if (-not $hasFirebaseKey) {
        $serverProjForKey = Resolve-ServerProjectPath
        $serverDirForKey = Split-Path -Parent $serverProjForKey
        foreach ($dir in @($serverDirForKey, (Join-Path $serverDirForKey "firebase"))) {
            if (-not (Test-Path $dir)) { continue }
            foreach ($f in @(Get-ChildItem -Path $dir -Filter $firebaseKeyPattern -File -ErrorAction SilentlyContinue)) {
                $destDir = if ($dir -eq $serverDirForKey) { $prodOut } else { Join-Path $prodOut "firebase" }
                if (-not (Test-Path $destDir)) { New-Item -ItemType Directory -Path $destDir -Force | Out-Null }
                Copy-Item -Path $f.FullName -Destination (Join-Path $destDir $f.Name) -Force
                $hasFirebaseKey = $true
            }
        }
    }
    $firebaseKeyCount = @(Get-ChildItem -Path $prodOut -Recurse -Filter $firebaseKeyPattern -File -ErrorAction SilentlyContinue).Count
    if ($firebaseKeyCount -gt 0) {
        Write-Host "Firebase service account key present in build output." -ForegroundColor DarkGray
    } else {
        Write-Host "WARNING: Firebase service account key (appointza-a0d00-firebase-adminsdk-*.json) not found in build output. Push notifications will fail until it is placed next to appointza.exe or FIREBASE_SERVICE_ACCOUNT_JSON is set." -ForegroundColor Yellow
    }

    Write-Step "Build UI (Vite)"
    Install-NpmIfNeeded -ProjectPath $uiDir
    Push-Location $uiDir
    $prevPref = $ErrorActionPreference
    try {
        # npm writes warnings to stderr; PowerShell 5.1 would treat them as fatal under "Stop".
        $ErrorActionPreference = "Continue"
        & npm run build
        if ($LASTEXITCODE -ne 0) { throw "UI build failed (exit $LASTEXITCODE)" }
    } finally {
        $ErrorActionPreference = $prevPref
        Pop-Location
    }

    if (-not (Test-Path (Join-Path $wwwroot "index.html"))) {
        throw "Missing wwwroot/index.html after UI build."
    }

    if (-not (Test-Path $urlsBuild)) {
        Copy-Item -Path $urlsPublic -Destination $urlsBuild -Force
    }
    Remove-Item -Path (Join-Path $wwwroot "appointza-urls.json") -Force -ErrorAction SilentlyContinue

    if ($BackendListen -or $PSBoundParameters.ContainsKey("FrontendApiBaseUrl") -or $ApiUrl) {
        $existing = Get-Content -Raw -Path $urlsBuild | ConvertFrom-Json
        $listen = if ($BackendListen) { $BackendListen.Trim().TrimEnd('/') } else { [string]$existing.backendListen }
        $apiBase = if ($PSBoundParameters.ContainsKey("FrontendApiBaseUrl") -or $ApiUrl) {
            if ($null -eq $FrontendApiBaseUrl) { "" } else { $FrontendApiBaseUrl.Trim().TrimEnd('/') }
        } else {
            [string]$existing.frontendApiBaseUrl
        }
        if (-not $listen) { $listen = "http://0.0.0.0:5050" }
        Write-UrlsJson -Path $urlsBuild -Listen $listen -ApiBase $apiBase
    }

    # The production build always targets the live site. The repo's own appointza-urls.json is for local development.
    if ($isProductionOut -or -not ($PSBoundParameters.ContainsKey("FrontendApiBaseUrl") -or $ApiUrl)) {
        $existing = Get-Content -Raw -Path $urlsBuild | ConvertFrom-Json
        $listen = [string]$existing.backendListen
        if (-not $listen) { $listen = "http://0.0.0.0:5050" }
        Write-UrlsJson -Path $urlsBuild -Listen $listen -ApiBase "https://appointza.com"
    }
    Copy-Item -Path $urlsBuild -Destination (Join-Path $preservedDir "appointza-urls.json") -Force

    # Also keep a key that was taken from the server project folder.
    foreach ($dir in @($prodOut, (Join-Path $prodOut "firebase"))) {
        if (-not (Test-Path $dir)) { continue }
        foreach ($f in @(Get-ChildItem -Path $dir -Filter $firebaseKeyPattern -File -ErrorAction SilentlyContinue)) {
            $rel = if ($dir -eq $prodOut) { $f.Name } else { Join-Path "firebase" $f.Name }
            $dest = Join-Path $preservedDir $rel
            New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
            Copy-Item -Path $f.FullName -Destination $dest -Force
        }
    }

    $finalUrls = Get-Content -Raw -Path $urlsBuild | ConvertFrom-Json

    @"
@echo off
cd /d "%~dp0"
appointza.exe
"@ | Set-Content -Path (Join-Path $prodOut "run.cmd") -Encoding ASCII

    Get-ChildItem -Path $prodOut -Recurse -File -ErrorAction SilentlyContinue |
        Unblock-File -ErrorAction SilentlyContinue

    Write-Step "Build completed"
    Write-Host "Output: $prodOut" -ForegroundColor Green
    Write-Host "Run:    $prodOut\run.cmd" -ForegroundColor Cyan
    Write-Host "Config: $urlsBuild" -ForegroundColor Cyan
    Write-Host "  backendListen:      $($finalUrls.backendListen)" -ForegroundColor DarkGray
    Write-Host "  frontendApiBaseUrl: $(if ($finalUrls.frontendApiBaseUrl) { $finalUrls.frontendApiBaseUrl } else { '(same host as the page)' })" -ForegroundColor DarkGray
    Write-Host "Edit that file and restart to change the port or the API URL." -ForegroundColor DarkGray
    exit 0
}
catch {
    Write-Host ""
    Write-Host "BUILD FAILED:" -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    # Put the Firebase key and URL settings back if the output folder was already cleared.
    try {
        if ($preservedFirebaseKeys -and $preservedFirebaseKeys.Count -gt 0) {
            foreach ($rel in @($preservedFirebaseKeys.Keys)) {
                $dest = Join-Path $prodOut $rel
                if (-not (Test-Path $dest)) {
                    New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
                    [IO.File]::WriteAllBytes($dest, $preservedFirebaseKeys[$rel])
                }
            }
        }
        if ($preservedUrls -and -not (Test-Path $urlsBuild)) {
            New-Item -ItemType Directory -Path $prodOut -Force | Out-Null
            [IO.File]::WriteAllText($urlsBuild, [string]$preservedUrls)
        }
    } catch {
        Write-Host "Could not restore build settings: $($_.Exception.Message)" -ForegroundColor Yellow
    }
    exit 1
}
finally {
    Set-Location $root
}
