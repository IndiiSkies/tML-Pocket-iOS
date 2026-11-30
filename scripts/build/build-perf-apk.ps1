[CmdletBinding()]
param(
    [switch]$Release,
    [switch]$PerfRelease,
    [switch]$UnsignedRelease,
    [switch]$Install,
    [string]$DeviceSerial = '',
    [switch]$SkipManagedBuild,
    [switch]$SkipApkCheck,
    [string]$JdkHome = '',
    [string]$AndroidSdk = ''
)

$ErrorActionPreference = 'Stop'

if ($PerfRelease -and $UnsignedRelease) {
    throw 'Cannot combine -PerfRelease and -UnsignedRelease.'
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path

function Test-Jdk21Home {
    param([string]$Path)
    if (-not $Path -or -not (Test-Path -LiteralPath (Join-Path $Path 'bin\java.exe'))) {
        return $false
    }
    $releaseFile = Join-Path $Path 'release'
    if (Test-Path -LiteralPath $releaseFile) {
        $content = Get-Content -LiteralPath $releaseFile -Raw -ErrorAction SilentlyContinue
        if ($content -match 'JAVA_VERSION="21(\.|")') {
            return $true
        }
    }
    return $false
}

function Resolve-Jdk21Home {
    param([string]$Requested)
    if ($Requested) {
        if (-not (Test-Path -LiteralPath (Join-Path $Requested 'bin\java.exe'))) {
            throw "Requested -JdkHome does not contain bin\java.exe: $Requested"
        }
        return (Resolve-Path -LiteralPath $Requested).Path
    }

    if (Test-Jdk21Home $env:JAVA_HOME) {
        return (Resolve-Path -LiteralPath $env:JAVA_HOME).Path
    }

    $candidates = [System.Collections.Generic.List[string]]::new()
    $candidates.Add('C:\Tools\jdk-21')
    foreach ($root in @('C:\Tools', 'C:\Program Files\Eclipse Adoptium', 'C:\Program Files\Microsoft', 'C:\Program Files\Java')) {
        if (Test-Path -LiteralPath $root) {
            Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -match 'jdk-?21' } |
                Sort-Object Name -Descending |
                ForEach-Object { $candidates.Add($_.FullName) }
        }
    }

    foreach ($candidate in $candidates) {
        if (Test-Jdk21Home $candidate) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    if ($env:JAVA_HOME -and (Test-Path -LiteralPath (Join-Path $env:JAVA_HOME 'bin\java.exe'))) {
        Write-Warning "JDK 21 not detected explicitly; falling back to JAVA_HOME=$($env:JAVA_HOME)."
        return (Resolve-Path -LiteralPath $env:JAVA_HOME).Path
    }

    throw 'JDK 21 not found. Install JDK 21 (e.g. C:\Tools\jdk-21) or pass -JdkHome.'
}

function Resolve-AndroidSdk {
    param([string]$Requested)
    $candidates = @(
        $Requested,
        $env:ANDROID_HOME,
        $env:ANDROID_SDK_ROOT,
        'C:\Android\Sdk',
        (Join-Path $env:LOCALAPPDATA 'Android\Sdk')
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }
    throw 'Android SDK not found. Set ANDROID_HOME or pass -AndroidSdk.'
}

$resolvedJdk = Resolve-Jdk21Home -Requested $JdkHome
$resolvedSdk = Resolve-AndroidSdk -Requested $AndroidSdk

$releaseSigningProps = Join-Path $env:USERPROFILE '.android\tml-pocket-release\signing.properties'
$hasLocalReleaseSigning = Test-Path -LiteralPath $releaseSigningProps

$variantLabel = 'debug'
$gradleTask = ':app:assembleDebug'
$relativeApkPath = 'android\app\build\outputs\apk\debug\app-arm64-v8a-debug.apk'
$isUnsigned = $false

if ($UnsignedRelease) {
    $variantLabel = 'release'
    $gradleTask = ':app:assembleRelease'
    if ($hasLocalReleaseSigning) {
        $relativeApkPath = 'android\app\build\outputs\apk\release\app-arm64-v8a-release.apk'
    } else {
        $relativeApkPath = 'android\app\build\outputs\apk\release\app-arm64-v8a-release-unsigned.apk'
        $isUnsigned = $true
    }
} elseif ($PerfRelease) {
    $variantLabel = 'perfRelease'
    $gradleTask = ':app:assemblePerfRelease'
    $relativeApkPath = 'android\app\build\outputs\apk\perfRelease\app-arm64-v8a-perfRelease.apk'
} elseif ($Release) {
    if ($hasLocalReleaseSigning) {
        $variantLabel = 'release'
        $gradleTask = ':app:assembleRelease'
        $relativeApkPath = 'android\app\build\outputs\apk\release\app-arm64-v8a-release.apk'
    } else {
        Write-Output 'No local release keystore found at ~/.android/tml-pocket-release/signing.properties; building non-debuggable perfRelease APK (locally debug-signed for immediate adb install).'
        $variantLabel = 'perfRelease'
        $gradleTask = ':app:assemblePerfRelease'
        $relativeApkPath = 'android\app\build\outputs\apk\perfRelease\app-arm64-v8a-perfRelease.apk'
    }
}

if ($Install -and $isUnsigned) {
    throw 'Cannot -Install an unsigned release APK. Use -Release or -PerfRelease for a signed non-debuggable APK.'
}

$apkPath = Join-Path $repoRoot $relativeApkPath

Write-Output '=== tML-Pocket RAM-Safe Perf APK Builder ==='
Write-Output "  Variant:      $variantLabel ($gradleTask)"
Write-Output "  JDK 21:       $resolvedJdk"
Write-Output "  Android SDK:  $resolvedSdk"
Write-Output "  Parallelism:  MSBuild -m:4, Gradle --max-workers=2, CMake/Ninja -j 4"
Write-Output "  Output APK:   $apkPath"

$prevJavaHome = $env:JAVA_HOME
$prevPath = $env:PATH
$prevAndroidHome = $env:ANDROID_HOME
$prevAndroidSdkRoot = $env:ANDROID_SDK_ROOT
$prevCmakeParallel = $env:CMAKE_BUILD_PARALLEL_LEVEL

Push-Location $repoRoot
try {
    $env:JAVA_HOME = $resolvedJdk
    $env:PATH = "$(Join-Path $resolvedJdk 'bin');$prevPath"
    $env:ANDROID_HOME = $resolvedSdk
    $env:ANDROID_SDK_ROOT = $resolvedSdk
    $env:CMAKE_BUILD_PARALLEL_LEVEL = '4'

    if (-not $SkipManagedBuild) {
        Write-Output ''
        Write-Output '[1/3] Building managed solution (Release, -m:4)...'
        $propsPath = Join-Path $repoRoot 'managed\Directory.Build.props'
        & dotnet build (Join-Path $repoRoot 'MobileLauncher.slnx') -c Release -m:4 "-p:DirectoryBuildPropsPath=$propsPath"
        if ($LASTEXITCODE -ne 0) {
            throw "Managed build failed with exit code $LASTEXITCODE"
        }
    }

    Write-Output ''
    Write-Output "[2/3] Building Android APK ($gradleTask, --max-workers=2)..."
    Push-Location (Join-Path $repoRoot 'android')
    try {
        & .\gradlew.bat --console=plain --max-workers=2 "-Porg.gradle.java.installations.paths=$resolvedJdk" $gradleTask
        if ($LASTEXITCODE -ne 0) {
            throw "Gradle task $gradleTask failed with exit code $LASTEXITCODE"
        }
    } finally {
        Pop-Location
    }

    if (-not (Test-Path -LiteralPath $apkPath)) {
        throw "Expected APK was not produced: $apkPath"
    }

    $apkInfo = Get-Item -LiteralPath $apkPath
    $apkSizeMb = [Math]::Round($apkInfo.Length / 1MB, 2)
    Write-Output "Built APK: $($apkInfo.FullName) ($apkSizeMb MB)"

    if (-not $SkipApkCheck) {
        Write-Output ''
        Write-Output '[3/3] Running check-apk.ps1 hygiene & DT_NEEDED verification...'
        & (Join-Path $repoRoot 'scripts\checks\check-apk.ps1') -ApkPath $apkPath
        if ($LASTEXITCODE -ne 0) {
            throw "check-apk.ps1 failed with exit code $LASTEXITCODE"
        }
    }

    if ($Install) {
        Write-Output ''
        Write-Output '[Install] Installing APK via adb install -r...'
        $adbPath = Join-Path $resolvedSdk 'platform-tools\adb.exe'
        if (-not (Test-Path -LiteralPath $adbPath)) {
            $adbCmd = Get-Command adb -ErrorAction SilentlyContinue
            if ($null -eq $adbCmd) {
                throw "adb not found at $adbPath or on PATH."
            }
            $adbPath = $adbCmd.Source
        }
        $adbArgs = @()
        if ($DeviceSerial) {
            $adbArgs += @('-s', $DeviceSerial)
        }
        $adbArgs += @('install', '-r', $apkPath)
        & $adbPath @adbArgs
        if ($LASTEXITCODE -ne 0) {
            throw "adb install failed with exit code $LASTEXITCODE"
        }
    }

    Write-Output ''
    Write-Output "SUCCESS: $variantLabel APK ready at $apkPath"
} finally {
    Pop-Location
    $env:JAVA_HOME = $prevJavaHome
    $env:PATH = $prevPath
    $env:ANDROID_HOME = $prevAndroidHome
    $env:ANDROID_SDK_ROOT = $prevAndroidSdkRoot
    $env:CMAKE_BUILD_PARALLEL_LEVEL = $prevCmakeParallel
}
