[CmdletBinding()]
param(
    [string]$PackageName = 'app.com.tmlpocket',
    [string]$DeviceSerial = '',
    [ValidateRange(5, 600)]
    [int]$DurationSeconds = 30,
    [ValidateRange(1024, 65535)]
    [int]$DevicePort = 9000,
    [ValidateRange(1024, 65535)]
    [int]$HostPort = 9001,
    [string]$DiagnosticPortSpec = '',
    [string]$OutputRoot = '',
    [switch]$EnableDiagnostics,
    [switch]$DisableDiagnostics,
    [string]$PerfEnvSpec = '',
    [switch]$ClearPerfEnv,
    [switch]$SkipTrace,
    [switch]$SkipGcDump,
    [switch]$IncludePerfetto,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'

if ($PackageName -notmatch '^[a-zA-Z0-9._]+$') {
    throw "Invalid Android package name: $PackageName"
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$captureDir = if ($OutputRoot) { $OutputRoot } else { Join-Path $repoRoot "build/perf-captures/$timestamp" }
$portSpec = if ($DiagnosticPortSpec) { $DiagnosticPortSpec.Trim() } else { "127.0.0.1:$DevicePort,nosuspend,connect" }
if ($portSpec -match '[\r\n]' -or $portSpec.Length -gt 256) {
    throw "Invalid DiagnosticPortSpec: must be a single line <= 256 characters."
}

$perfEnvLines = @()
if ($PerfEnvSpec) {
    foreach ($rawEntry in ($PerfEnvSpec -split '[;,]')) {
        $entry = $rawEntry.Trim()
        if (-not $entry) { continue }
        if ($entry -notmatch '^(DOTNET_[A-Za-z0-9_]+|TML_PERF_[A-Za-z0-9_]+)=([A-Za-z0-9_.,:-]{1,128})$') {
            throw "Invalid PerfEnvSpec entry '$entry'. Expected KEY=VALUE with DOTNET_* or TML_PERF_* key."
        }
        $perfEnvLines += $entry
    }
}

function Resolve-ToolPath {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [string[]]$ExtraCandidates = @()
    )
    $cmd = Get-Command $Name -ErrorAction SilentlyContinue
    if ($null -ne $cmd) { return $cmd.Source }
    foreach ($candidate in $ExtraCandidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }
    return $null
}

$dotnetToolsDir = Join-Path $env:USERPROFILE '.dotnet\tools'
$adbCandidates = @()
if ($env:ANDROID_HOME) { $adbCandidates += (Join-Path $env:ANDROID_HOME 'platform-tools\adb.exe') }
if ($env:ANDROID_SDK_ROOT) { $adbCandidates += (Join-Path $env:ANDROID_SDK_ROOT 'platform-tools\adb.exe') }
$adbCandidates += 'C:\Android\Sdk\platform-tools\adb.exe'

$tools = [ordered]@{
    'adb'             = Resolve-ToolPath -Name 'adb' -ExtraCandidates $adbCandidates
    'dotnet-dsrouter' = Resolve-ToolPath -Name 'dotnet-dsrouter' -ExtraCandidates @((Join-Path $dotnetToolsDir 'dotnet-dsrouter.exe'))
    'dotnet-trace'    = Resolve-ToolPath -Name 'dotnet-trace' -ExtraCandidates @((Join-Path $dotnetToolsDir 'dotnet-trace.exe'))
    'dotnet-gcdump'   = Resolve-ToolPath -Name 'dotnet-gcdump' -ExtraCandidates @((Join-Path $dotnetToolsDir 'dotnet-gcdump.exe'))
}

$adbPrefix = @()
if ($DeviceSerial) { $adbPrefix = @('-s', $DeviceSerial) }

function Invoke-Adb {
    param([Parameter(Mandatory = $true)][string[]]$AdbArgs)
    $fullArgs = $adbPrefix + $AdbArgs
    $output = & $tools['adb'] @fullArgs 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "adb $($fullArgs -join ' ') failed (exit $LASTEXITCODE): $($output -join "`n")"
    }
    return $output
}

function Save-AdbText {
    param(
        [Parameter(Mandatory = $true)][string[]]$AdbArgs,
        [Parameter(Mandatory = $true)][string]$DestPath
    )
    $fullArgs = $adbPrefix + $AdbArgs
    $output = & $tools['adb'] @fullArgs 2>&1
    if ($LASTEXITCODE -eq 0) {
        [IO.File]::WriteAllText($DestPath, ($output -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
        return $true
    }
    Write-Warning "Skipping $(Split-Path -Leaf $DestPath): adb $($fullArgs -join ' ') exited with $LASTEXITCODE"
    return $false
}

$durationSpan = [TimeSpan]::FromSeconds($DurationSeconds).ToString('dd\:hh\:mm\:ss')

Write-Output '=== tML-Pocket Profiling Capture Tool Discovery ==='
$installHints = @{
    'dotnet-dsrouter' = 'dotnet tool install -g dotnet-dsrouter'
    'dotnet-trace'    = 'dotnet tool install -g dotnet-trace'
    'dotnet-gcdump'   = 'dotnet tool install -g dotnet-gcdump'
}
foreach ($entry in $tools.GetEnumerator()) {
    if ($entry.Value) {
        Write-Output ("  [OK]      {0,-16} {1}" -f $entry.Key, $entry.Value)
    } else {
        $hint = if ($installHints.ContainsKey($entry.Key)) { " (install: $($installHints[$entry.Key]))" } else { '' }
        Write-Output ("  [MISSING] {0,-16} not found on PATH$hint" -f $entry.Key)
    }
}

if ($DryRun) {
    if (-not $tools['adb']) {
        throw 'adb was not found on PATH or under ANDROID_HOME/C:\Android\Sdk\platform-tools.'
    }
    Write-Output ''
    Write-Output '=== Dry-Run Plan ==='
    Write-Output "  Package:             $PackageName"
    Write-Output "  Output directory:    $captureDir"
    Write-Output "  DiagnosticPortSpec:  $portSpec"
    if ($DisableDiagnostics) {
        Write-Output "  Action:              Disable diagnostics flag (rm cache/dotnet-diag.port) and exit"
        return
    }
    $adbDisplay = if ($DeviceSerial) { "adb -s $DeviceSerial" } else { 'adb' }
    if ($EnableDiagnostics) {
        Write-Output "  Step 0 (opt-in):     $adbDisplay shell run-as $PackageName sh -c `"printf '%s' '$portSpec' > cache/dotnet-diag.port`""
    }
    if ($ClearPerfEnv) {
        Write-Output "  Step 0 (perf-env):   $adbDisplay shell run-as $PackageName rm -f cache/dotnet-perf.env"
    } elseif ($perfEnvLines.Count -gt 0) {
        Write-Output "  Step 0 (perf-env):   $adbDisplay shell run-as $PackageName ... > cache/dotnet-perf.env ($($perfEnvLines -join '; '))"
    }
    Write-Output "  Step 1 (transport):  $adbDisplay reverse tcp:$DevicePort tcp:$HostPort"
    if (-not $SkipTrace -or -not $SkipGcDump) {
        Write-Output "  Step 1 (router):     dotnet-dsrouter server-server --tcp-server 127.0.0.1:$HostPort"
    }
    if (-not $SkipTrace) {
        Write-Output "  Step 2 (trace):      dotnet-trace collect -p <dsrouter-pid> --format speedscope --duration $durationSpan -o `"$captureDir\trace.nettrace`""
    }
    if (-not $SkipGcDump) {
        Write-Output "  Step 3 (gcdump):     dotnet-gcdump collect -p <dsrouter-pid> -o `"$captureDir\heap.gcdump`""
    }
    if ($IncludePerfetto) {
        Write-Output "  Step 4 (perfetto):   adb shell perfetto --txt -c - -o /data/misc/perfetto-traces/tml-perf.pftrace (${DurationSeconds}s) -> `"$captureDir\perfetto.pftrace`""
    }
    Write-Output "  Step 5 (logs/stats): pull dotnet-runtime.log, latest game-process.log, gfxinfo framestats, and meminfo into `"$captureDir`""
    Write-Output 'PASS: DryRun validation complete.'
    return
}

if (-not $tools['adb']) {
    throw 'adb not found. Set ANDROID_HOME or add platform-tools to PATH.'
}

$state = (Invoke-Adb -AdbArgs @('get-state') | Out-String).Trim()
if ($state -ne 'device') {
    throw "Expected adb device state 'device', got '$state'."
}

if ($DisableDiagnostics) {
    Invoke-Adb -AdbArgs @('shell', 'run-as', $PackageName, 'rm', '-f', 'cache/dotnet-diag.port') | Out-Null
    & $tools['adb'] @($adbPrefix + @('reverse', '--remove', "tcp:$DevicePort")) 2>$null | Out-Null
    Write-Output "Disabled CoreCLR diagnostics flag on $PackageName and cleared tcp:$DevicePort reverse forward."
    return
}

$needDsRouter = (-not $SkipTrace) -or (-not $SkipGcDump)
if ($needDsRouter -and -not $tools['dotnet-dsrouter']) {
    throw "dotnet-dsrouter not found. Install with: dotnet tool install -g dotnet-dsrouter"
}
if (-not $SkipTrace -and -not $tools['dotnet-trace']) {
    throw "dotnet-trace not found. Install with: dotnet tool install -g dotnet-trace"
}
if (-not $SkipGcDump -and -not $tools['dotnet-gcdump']) {
    throw "dotnet-gcdump not found. Install with: dotnet tool install -g dotnet-gcdump"
}

New-Item -ItemType Directory -Force -Path $captureDir | Out-Null
Write-Output "Capture output: $captureDir"

if ($EnableDiagnostics) {
    $escapedSpec = $portSpec.Replace("'", "'""'""'")
    Invoke-Adb -AdbArgs @('shell', 'run-as', $PackageName, 'sh', '-c', "printf '%s' '$escapedSpec' > cache/dotnet-diag.port") | Out-Null
    Write-Output "Enabled CoreCLR diagnostics flag ($portSpec). Launch/restart :game now if not already running with diagnostics."
}

if ($ClearPerfEnv) {
    Invoke-Adb -AdbArgs @('shell', 'run-as', $PackageName, 'rm', '-f', 'cache/dotnet-perf.env') | Out-Null
    Write-Output "Cleared CoreCLR perf env overrides (cache/dotnet-perf.env) on $PackageName."
} elseif ($perfEnvLines.Count -gt 0) {
    $joinedPerfEnv = ($perfEnvLines -join '\n') + '\n'
    $escapedPerfEnv = $joinedPerfEnv.Replace("'", "'""'""'")
    Invoke-Adb -AdbArgs @('shell', 'run-as', $PackageName, 'sh', '-c', "printf '%b' '$escapedPerfEnv' > cache/dotnet-perf.env") | Out-Null
    Write-Output "Wrote CoreCLR perf env overrides to cache/dotnet-perf.env: $($perfEnvLines -join ', ')"
}

$dsRouterProcess = $null
$reverseActive = $false
try {
    if ($needDsRouter) {
        Invoke-Adb -AdbArgs @('reverse', "tcp:$DevicePort", "tcp:$HostPort") | Out-Null
        $reverseActive = $true
        Write-Output "Configured adb reverse tcp:$DevicePort -> tcp:$HostPort"

        $dsRouterOut = Join-Path $captureDir 'dsrouter.stdout.log'
        $dsRouterErr = Join-Path $captureDir 'dsrouter.stderr.log'
        $dsRouterProcess = Start-Process -FilePath $tools['dotnet-dsrouter'] `
            -ArgumentList @('server-server', '--tcp-server', "127.0.0.1:$HostPort") `
            -NoNewWindow -PassThru `
            -RedirectStandardOutput $dsRouterOut `
            -RedirectStandardError $dsRouterErr
        Start-Sleep -Seconds 2
        if ($dsRouterProcess.HasExited) {
            throw "dotnet-dsrouter exited prematurely with code $($dsRouterProcess.ExitCode). Inspect $dsRouterErr"
        }
        $routerPid = $dsRouterProcess.Id
        Write-Output "Started dotnet-dsrouter (PID $routerPid) on 127.0.0.1:$HostPort"

        if (-not $SkipTrace) {
            $tracePath = Join-Path $captureDir 'trace.nettrace'
            Write-Output "Collecting dotnet-trace (speedscope) for ${DurationSeconds}s..."
            & $tools['dotnet-trace'] collect --process-id $routerPid --format speedscope --duration $durationSpan -o $tracePath
            if ($LASTEXITCODE -ne 0) {
                throw "dotnet-trace collect failed with exit code $LASTEXITCODE"
            }
        }

        if (-not $SkipGcDump) {
            $gcDumpPath = Join-Path $captureDir 'heap.gcdump'
            Write-Output 'Collecting dotnet-gcdump...'
            & $tools['dotnet-gcdump'] collect -p $routerPid -o $gcDumpPath
            if ($LASTEXITCODE -ne 0) {
                throw "dotnet-gcdump collect failed with exit code $LASTEXITCODE"
            }
        }
    }

    if ($IncludePerfetto) {
        $deviceTrace = '/data/misc/perfetto-traces/tml-perf.pftrace'
        $localTrace = Join-Path $captureDir 'perfetto.pftrace'
        $durationMs = $DurationSeconds * 1000
        $perfettoConfig = @"
buffers: { size_kb: 32768 fill_policy: RING_BUFFER }
duration_ms: $durationMs
data_sources: { config { name: "linux.process_stats" process_stats_config { scan_all_processes_on_start: true proc_stats_poll_ms: 1000 } } }
data_sources: { config { name: "android.surfaceflinger.frametimeline" } }
data_sources: { config { name: "linux.ftrace" ftrace_config { ftrace_events: "sched/sched_switch" ftrace_events: "sched/sched_waking" ftrace_events: "power/cpu_frequency" ftrace_events: "power/cpu_idle" atrace_categories: "gfx" atrace_categories: "view" atrace_apps: "$PackageName" } } }
"@
        Write-Output "Capturing Perfetto trace for ${DurationSeconds}s..."
        $perfettoConfig | & $tools['adb'] @($adbPrefix + @('shell', 'perfetto', '--txt', '-c', '-', '-o', $deviceTrace))
        if ($LASTEXITCODE -ne 0) {
            Write-Warning "Perfetto capture exited with code $LASTEXITCODE"
        } else {
            Invoke-Adb -AdbArgs @('pull', $deviceTrace, $localTrace) | Out-Null
            & $tools['adb'] @($adbPrefix + @('shell', 'rm', '-f', $deviceTrace)) 2>$null | Out-Null
        }
    }

    Write-Output 'Collecting frame-time stats, meminfo, and runtime logs...'
    Save-AdbText -AdbArgs @('shell', 'dumpsys', 'gfxinfo', $PackageName, 'framestats') -DestPath (Join-Path $captureDir 'gfxinfo-framestats.txt') | Out-Null
    Save-AdbText -AdbArgs @('shell', 'dumpsys', 'meminfo', "${PackageName}:game") -DestPath (Join-Path $captureDir 'meminfo-game.txt') | Out-Null
    Save-AdbText -AdbArgs @('shell', 'dumpsys', 'meminfo', $PackageName) -DestPath (Join-Path $captureDir 'meminfo-launcher.txt') | Out-Null

    $runtimeLogCandidates = & $tools['adb'] @($adbPrefix + @('shell', 'run-as', $PackageName, 'sh', '-c', 'ls -t files/games/tmodloader*/dotnet-runtime.log 2>/dev/null | head -n 1')) 2>$null
    $runtimeLogRel = ($runtimeLogCandidates | Out-String).Trim()
    if ($runtimeLogRel) {
        Save-AdbText -AdbArgs @('exec-out', 'run-as', $PackageName, 'cat', $runtimeLogRel) -DestPath (Join-Path $captureDir 'dotnet-runtime.log') | Out-Null
    } else {
        Write-Warning 'No dotnet-runtime.log found under app files/games/tmodloader*/.'
    }

    $currentSession = (& $tools['adb'] @($adbPrefix + @('exec-out', 'run-as', $PackageName, 'cat', 'files/userdata/Logs/game-crashes/current')) 2>$null | Out-String).Trim()
    if ($currentSession -match '^[a-f0-9-]{36}$') {
        Save-AdbText -AdbArgs @('exec-out', 'run-as', $PackageName, 'cat', "files/userdata/Logs/game-crashes/$currentSession/game-process.log") `
            -DestPath (Join-Path $captureDir 'game-process.log') | Out-Null
    }

    $capturedFiles = Get-ChildItem -LiteralPath $captureDir -File | Sort-Object Name | ForEach-Object {
        "{0,-28} {1,10} bytes" -f $_.Name, $_.Length
    }
    $summary = @(
        "Timestamp: $timestamp"
        "Package:   $PackageName"
        "Duration:  ${DurationSeconds}s"
        "DiagPort:  $portSpec"
        ''
        'Captured files:'
    ) + $capturedFiles
    [IO.File]::WriteAllText((Join-Path $captureDir 'summary.txt'), ($summary -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
    Write-Output ''
    Write-Output ($summary -join "`n")
} finally {
    if ($null -ne $dsRouterProcess -and -not $dsRouterProcess.HasExited) {
        Stop-Process -Id $dsRouterProcess.Id -Force -ErrorAction SilentlyContinue
    }
    if ($reverseActive) {
        & $tools['adb'] @($adbPrefix + @('reverse', '--remove', "tcp:$DevicePort")) 2>$null | Out-Null
    }
}
