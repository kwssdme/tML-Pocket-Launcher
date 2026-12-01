#Requires -Version 5.1
<#
.SYNOPSIS
    One-click development environment setup for tML-Pocket-Launcher (Windows).

.DESCRIPTION
    Checks and prepares everything needed to build the debug APK:
      1. Git, .NET SDK 10, JDK 21, Node.js 22+   (auto-installs via winget when missing)
      2. Android SDK: platform 37, platform-tools, CMake 3.22.1, NDK 30.0.14904198 rc1
      3. android/local.properties (sdk.dir) and a valid org.gradle.java.home
      4. Native submodules under external/
      5. Launcher UI npm dependencies (ui/launcher)
      6. tModLoader compile-only references (build/game-references)
      7. Managed solution build sanity check

.PARAMETER TmlRoot
    Path to an installed, PRECOMPILED tModLoader release (contains tMLMod.targets).
    Reuses build/game-references/source.txt or %TML_REFERENCE_ROOT% when omitted.

.PARAMETER AndroidSdk
    Override the Android SDK location. Otherwise resolved from local.properties,
    ANDROID_HOME / ANDROID_SDK_ROOT, or %LOCALAPPDATA%\Android\Sdk.

.PARAMETER SkipWinget
    Do not auto-install missing tools; only report what is missing.

.PARAMETER Build
    Also run the full Android debug build (gradlew :app:assembleDebug) at the end.

.EXAMPLE
    .\scripts\setup-environment.ps1 -TmlRoot 'D:\tModLoader' -Build
#>
[CmdletBinding()]
param(
    [string]$TmlRoot = $env:TML_REFERENCE_ROOT,
    [string]$AndroidSdk,
    [switch]$SkipWinget,
    [switch]$Build
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$script:problems = @()

function Write-Step([string]$text) { Write-Host "`n=== $text ===" -ForegroundColor Cyan }
function Write-Ok([string]$text)   { Write-Host "  [OK] $text" -ForegroundColor Green }
function Write-Warn2([string]$text){ Write-Host "  [!!] $text" -ForegroundColor Yellow; $script:problems += $text }
function Write-Fail([string]$text) { Write-Host "  [XX] $text" -ForegroundColor Red; $script:problems += $text }

function Refresh-Path {
    $machine = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $user = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = "$machine;$user"
}

function Install-Winget([string]$id, [string]$name) {
    if ($SkipWinget) { Write-Fail "$name missing (winget id: $id). Install it manually or rerun without -SkipWinget."; return $false }
    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if (-not $winget) { Write-Fail "$name missing and winget is unavailable. Install $name manually (winget id: $id)."; return $false }
    Write-Host "  Installing $name via winget ($id)..." -ForegroundColor Yellow
    & winget install --id $id --exact --silent --accept-package-agreements --accept-source-agreements
    Refresh-Path
    return ($LASTEXITCODE -eq 0 -or $LASTEXITCODE -eq -1978335189) # already installed
}

# ---------------------------------------------------------------- 1. tools
Write-Step '1/7  Core tools (Git, .NET 10, JDK 21, Node 22+)'

if (Get-Command git -ErrorAction SilentlyContinue) { Write-Ok "git $((& git --version) -replace 'git version ','')" }
elseif (-not (Install-Winget 'Git.Git' 'Git')) { }
if (-not (Get-Command git -ErrorAction SilentlyContinue)) { throw 'Git is required. Install it and rerun.' }

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
$dotnetOk = $dotnet -and ((& dotnet --version) -match '^10\.')
if (-not $dotnetOk) {
    Install-Winget 'Microsoft.DotNet.SDK.10' '.NET SDK 10' | Out-Null
    $dotnetOk = (Get-Command dotnet -ErrorAction SilentlyContinue) -and ((& dotnet --version) -match '^10\.')
}
if ($dotnetOk) { Write-Ok ".NET SDK $(& dotnet --version)" } else { Write-Fail '.NET SDK 10 not available (global.json pins 10.0.1xx).' }

$node = Get-Command node -ErrorAction SilentlyContinue
$nodeOk = $node -and ([int]((& node --version) -replace '^v(\d+)\..*$', '$1') -ge 22)
if (-not $nodeOk) {
    Install-Winget 'OpenJS.NodeJS.LTS' 'Node.js LTS' | Out-Null
    $node = Get-Command node -ErrorAction SilentlyContinue
    $nodeOk = $node -and ([int]((& node --version) -replace '^v(\d+)\..*$', '$1') -ge 22)
}
if ($nodeOk) { Write-Ok "Node.js $(& node --version)" } else { Write-Fail 'Node.js 22+ not found on PATH.' }

# JDK 21: previously configured Gradle JVM, Microsoft/Adoptium installs, Android Studio JBR, JAVA_HOME.
function Find-Jdk21 {
    $candidates = @()
    $gradleProps = Join-Path $repoRoot 'android/gradle.properties'
    if (Test-Path $gradleProps) {
        foreach ($line in Get-Content $gradleProps) {
            if ($line -match '^org\.gradle\.java\.home=(.+)$') {
                $candidates += ($Matches[1] -replace '\\\\', '\' -replace '\\:', ':')
            }
        }
    }
    foreach ($pattern in @(
        "$env:ProgramFiles\Microsoft\jdk-21*",
        "$env:ProgramFiles\Eclipse Adoptium\jdk-21*",
        "$env:ProgramFiles\Java\jdk-21*",
        "$env:ProgramFiles\Android\Android Studio\jbr"
    )) { $candidates += (Get-Item $pattern -ErrorAction SilentlyContinue | ForEach-Object FullName) }
    if ($env:JAVA_HOME) { $candidates += $env:JAVA_HOME }
    # java -version writes to stderr; do not let Stop turn that into a failure.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        foreach ($candidate in $candidates) {
            $java = Join-Path $candidate 'bin/java.exe'
            if (-not (Test-Path $java)) { continue }
            $version = (& $java -version 2>&1 | Select-Object -First 1) -join ''
            if ($version -match '"21\.') { return (Resolve-Path $candidate).Path }
        }
    } finally { $ErrorActionPreference = $previous }
    return $null
}

$jdk = Find-Jdk21
if (-not $jdk) {
    Install-Winget 'Microsoft.OpenJDK.21' 'Microsoft OpenJDK 21' | Out-Null
    $jdk = Find-Jdk21
}
if ($jdk) { Write-Ok "JDK 21+: $jdk" } else { Write-Fail 'JDK 21 not found. Install Microsoft OpenJDK 21 or set JAVA_HOME.' }

# ---------------------------------------------------------------- 2. Android SDK
Write-Step '2/7  Android SDK (platform 37, NDK 30.0.14904198 rc1, CMake 3.22.1)'

$localProps = Join-Path $repoRoot 'android/local.properties'
function Read-SdkDir {
    if (Test-Path $localProps) {
        foreach ($line in Get-Content $localProps) {
            if ($line -match '^sdk\.dir=(.+)$') {
                return ($Matches[1] -replace '\\\\', '\' -replace '\\:', ':')
            }
        }
    }
    return $null
}

$sdk = $AndroidSdk
if (-not $sdk) { $sdk = Read-SdkDir }
if (-not $sdk) { $sdk = $env:ANDROID_HOME }
if (-not $sdk) { $sdk = $env:ANDROID_SDK_ROOT }
if (-not $sdk -or -not (Test-Path $sdk)) { $sdk = Join-Path $env:LOCALAPPDATA 'Android/Sdk' }

if (-not (Test-Path $sdk)) {
    Write-Fail "Android SDK not found at $sdk. Install Android Studio once (or pass -AndroidSdk <path>), then rerun."
} else {
    Write-Ok "SDK: $sdk"
    # Persist sdk.dir for Gradle (file is git-ignored).
    $escaped = $sdk -replace '\\', '\\' -replace ':', '\:'
    Set-Content -Path $localProps -Value "sdk.dir=$escaped" -Encoding ASCII
    Write-Ok 'android/local.properties written'

    $sdkmanager = Get-ChildItem (Join-Path $sdk 'cmdline-tools') -Recurse -Filter 'sdkmanager.bat' -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $sdkmanager) {
        Write-Warn2 'sdkmanager not found under cmdline-tools. Install "Android SDK Command-line Tools" in Android Studio > SDK Manager if packages are missing.'
    } else {
        function Ensure-Package([string]$package, [string]$checkPath, [int]$channel = 0) {
            if (Test-Path (Join-Path $sdk $checkPath)) { Write-Ok $package; return }
            Write-Host "  Installing $package ..." -ForegroundColor Yellow
            $sdkArgs = @($package, "--sdk_root=$sdk")
            if ($channel -gt 0) { $sdkArgs += "--channel=$channel" }
            (1..30 | ForEach-Object { 'y' }) | & $sdkmanager.FullName @sdkArgs | Out-Null
            if (Test-Path (Join-Path $sdk $checkPath)) { Write-Ok $package }
            else { Write-Fail "Failed to install $package" }
        }
        (1..30 | ForEach-Object { 'y' }) | & $sdkmanager.FullName --licenses "--sdk_root=$sdk" | Out-Null
        Ensure-Package 'platform-tools' 'platform-tools'
        # Newer platforms use minor-version folders (android-37.0).
        if (-not (Test-Path (Join-Path $sdk 'platforms/android-37')) -and -not (Test-Path (Join-Path $sdk 'platforms/android-37.0'))) {
            Ensure-Package 'platforms;android-37.0' 'platforms/android-37.0'
        } else { Write-Ok 'platforms;android-37' }
        Ensure-Package 'cmake;3.22.1' 'cmake/3.22.1'
        # The pinned NDK is a release candidate: try the canary channel first.
        if (-not (Test-Path (Join-Path $sdk 'ndk/30.0.14904198'))) {
            Ensure-Package 'ndk;30.0.14904198 (canary)' 'ndk/30.0.14904198' 3
        }
        Ensure-Package 'ndk;30.0.14904198' 'ndk/30.0.14904198'
    }
}

# Point Gradle at a valid JDK 21 through the user-level Gradle settings, so the
# tracked android/gradle.properties stays machine-neutral across Windows/Linux.
if ($jdk) {
    $userGradle = Join-Path $HOME '.gradle'
    New-Item -ItemType Directory -Path $userGradle -Force | Out-Null
    $userProps = Join-Path $userGradle 'gradle.properties'
    $existing = if (Test-Path $userProps) { @(Get-Content $userProps) } else { @() }
    $normalized = @($existing | Where-Object { $_ -notmatch '^org\.gradle\.java\.home=' })
    $normalized += "org.gradle.java.home=$($jdk -replace '\\', '/')"
    Set-Content -Path $userProps -Value $normalized -Encoding ASCII
    Write-Ok "org.gradle.java.home -> $jdk"
    $env:JAVA_HOME = $jdk
}

# Remove a stale machine-specific pin from the repository file if one is left over.
$gradleProps = Join-Path $repoRoot 'android/gradle.properties'
if (Test-Path $gradleProps) {
    $lines = @(Get-Content $gradleProps)
    $kept = @($lines | Where-Object { $_ -notmatch '^org\.gradle\.java\.home=' })
    if ($kept.Count -ne $lines.Count) {
        Set-Content -Path $gradleProps -Value $kept -Encoding ASCII
        Write-Ok 'android/gradle.properties: removed machine-specific org.gradle.java.home'
    }
}

# ---------------------------------------------------------------- 3. submodules
Write-Step '3/7  Native submodules (external/)'
Push-Location $repoRoot
try {
    & git submodule update --init --recursive external/SDL external/FNA3D external/FAudio external/tML-Pocket-Patches
    if ($LASTEXITCODE -ne 0) { throw 'git submodule update failed' }
    Write-Ok 'external/SDL, FNA3D, FAudio, tML-Pocket-Patches ready'
} finally { Pop-Location }

# ---------------------------------------------------------------- 4. launcher UI
Write-Step '4/7  Launcher UI dependencies (ui/launcher)'
if ($nodeOk) {
    Push-Location (Join-Path $repoRoot 'ui/launcher')
    try {
        if (-not (Test-Path 'node_modules/vite/bin/vite.js')) {
            $npm = (Get-Command npm.cmd -ErrorAction SilentlyContinue).Source
            if (-not $npm) { $npm = Join-Path (Split-Path -Parent (Get-Command node).Source) 'npm.cmd' }
            & $npm ci
            if ($LASTEXITCODE -ne 0) { throw 'npm ci failed' }
        }
        Write-Ok 'ui/launcher node_modules ready'
    } finally { Pop-Location }
} else { Write-Warn2 'Skipped UI dependencies (Node.js missing).' }

# ---------------------------------------------------------------- 5. game references
Write-Step '5/7  tModLoader compile-only references'
$refConfig = Join-Path $repoRoot 'build/game-references/source.txt'
if (-not $TmlRoot -and (Test-Path $refConfig)) { $TmlRoot = (Get-Content $refConfig -Raw).Trim() }
if (-not $TmlRoot -or -not (Test-Path (Join-Path $TmlRoot 'tMLMod.targets'))) {
    Write-Host '  A precompiled tModLoader release is required (folder with tMLMod.targets + tModLoader.dll).' -ForegroundColor Yellow
    Write-Host '  Example: a Steam tModLoader install, or an extracted official release ZIP.' -ForegroundColor Yellow
    $answer = Read-Host '  Enter the tModLoader release path (empty to skip)'
    if ($answer) { $TmlRoot = $answer.Trim('"') }
}
if ($TmlRoot -and (Test-Path (Join-Path $TmlRoot 'tMLMod.targets'))) {
    & (Join-Path $repoRoot 'scripts/build/prepare-game-references.ps1') -TmlRoot $TmlRoot
    Write-Ok "References staged from $TmlRoot"
} else {
    Write-Warn2 'Game references not prepared. The build will fail until you rerun with -TmlRoot <precompiled tML release>.'
}

# ---------------------------------------------------------------- 6. managed build
Write-Step '6/7  Managed solution sanity build'
if ($dotnetOk -and (Test-Path (Join-Path $repoRoot 'build/game-references/tModLoader.dll'))) {
    Push-Location $repoRoot
    try {
        & dotnet build MobileLauncher.slnx -c Release --nologo -v quiet -tl:false
        if ($LASTEXITCODE -ne 0) { throw 'dotnet build failed' }
        Write-Ok 'MobileLauncher.slnx builds'
    } finally { Pop-Location }
} else { Write-Warn2 'Skipped managed build (.NET or game references missing).' }

# ---------------------------------------------------------------- 7. optional APK
Write-Step '7/7  Android debug APK'
if ($Build) {
    Push-Location (Join-Path $repoRoot 'android')
    try {
        & .\gradlew.bat :app:assembleDebug --console=plain
        if ($LASTEXITCODE -ne 0) { throw 'Gradle build failed' }
        Write-Ok 'APK: android/app/build/outputs/apk/debug/app-arm64-v8a-debug.apk'
    } finally { Pop-Location }
} else {
    Write-Host '  Skipped (pass -Build to also produce the debug APK).' -ForegroundColor DarkGray
}

# ---------------------------------------------------------------- summary
Write-Host ''
if ($script:problems.Count -eq 0) {
    Write-Host 'Environment ready. Build with:' -ForegroundColor Green
    Write-Host '  cd android; .\gradlew.bat :app:assembleDebug --console=plain' -ForegroundColor Green
} else {
    Write-Host 'Setup finished with issues:' -ForegroundColor Yellow
    $script:problems | ForEach-Object { Write-Host "  - $_" -ForegroundColor Yellow }
    exit 1
}
