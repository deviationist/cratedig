<#
The Windows app's smoke run: the checks docs/plans/windows-app.md lists for W4 that need no eyes, plus what W5 to W7
added (the setup, Settings, the desktop integration, the router port and the firewall). One script for a GitHub runner
(.github/workflows/windows.yml) and a Windows machine reached over SSH (bin/try-windows), so both check the same things.

  smoke.ps1 -App <folder with cratedig.exe> -Work <empty folder> [-Launch Process|Task] [-Node node]
            [-UpdateFeed <folder>]

The app runs with folders of its own under -Work (APPDATA, LOCALAPPDATA, downloads) and its debug bridge on
-DebugPort, WebView2's DevTools Protocol on -DevToolsPort. smoke.mjs, beside this script, reads the page over that
protocol and drives the bridge; it needs Node.js 22 or later (-Node).

-Launch says how the app is started. Process: Start-Process, from this script's own session, which on a runner has a
desktop. Task: a scheduled task that runs in the signed-in user's desktop session, for a script run over SSH, whose
session has no desktop to draw on. The task is registered for the user running this script, started once per launch
and removed at the end.

In order: the WebView2 runtime is there; the app starts; the page is loaded, logged in and told it is in the Windows
app (smoke.mjs check); where the app carries the tempo helper, the server found it and a download's BPM is measured
with it (smoke.mjs tempo); the UI listens on 127.0.0.1 only; the server is started again when killed; closing the window
ends WebView2's processes, not the server; a second launch shows the first window and exits; Quit stops the server
within ten seconds through its own Shut Down, and the app goes too; killing the app ends its server. Whatever happens,
nothing it started is left running, and the task is removed. On a failure the app's logs are printed (never
desktop.json, which holds the login).

-UpdateFeed, for an app installed by Setup.exe (bin/try-windows --setup --silent --update): a folder holding a newer
version's releases.win.json and packages, packed by bin/publish-windows. Last, the app is started with
CRATEDIG_UPDATE_FEED naming it, finds the newer version, downloads and installs it as Install and Restart does
(through the debug bridge, without the dialogs), and is started again by Velopack; then the new version runs, with the
settings, the server's database and the firewall's rules for the app kept, and Velopack's log names the delta package.

Runs on Windows PowerShell 5.1 and PowerShell 7. Exits 0 when every check passed.
#>
param(
  [Parameter(Mandatory = $true)] [string] $App,
  [Parameter(Mandatory = $true)] [string] $Work,
  [ValidateSet('Process', 'Task')] [string] $Launch = 'Process',
  [int] $DebugPort = 5099,
  [int] $DevToolsPort = 5100,
  [string] $Node = 'node',
  [string] $UpdateFeed = ''
)

$ErrorActionPreference = 'Stop'

$App = (Resolve-Path -LiteralPath $App).Path.TrimEnd('\')
$exe = Join-Path $App 'cratedig.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "no cratedig.exe in $App" }
New-Item -ItemType Directory -Force -Path $Work | Out-Null
$Work = (Resolve-Path -LiteralPath $Work).Path.TrimEnd('\')
$mjs = Join-Path $PSScriptRoot 'smoke.mjs'
if (-not (Get-Command $Node -ErrorAction SilentlyContinue)) { throw "no Node.js to run smoke.mjs with ($Node): it needs 22 or later" }

# the app's own folders, in this process too: smoke.mjs and a Start-Process launch take them from here
$appData = Join-Path $Work 'appdata'
$localAppData = Join-Path $Work 'localappdata'
$downloads = Join-Path $Work 'downloads'
New-Item -ItemType Directory -Force -Path $appData, $localAppData, $downloads | Out-Null
$env:APPDATA = $appData
$env:LOCALAPPDATA = $localAppData
$env:SLSKD_DOWNLOADS_DIR = $downloads
$env:CRATEDIG_DEBUG_PORT = [string]$DebugPort
$env:CRATEDIG_DEVTOOLS_PORT = [string]$DevToolsPort
# no updates for a copy started from here: see $feedNow below
$env:CRATEDIG_UPDATE_FEED = 'none'
$appHome = Join-Path $appData 'cratedig'
$webView = Join-Path $localAppData 'cratedig\WebView2'
$env:CRATEDIG_SMOKE_HOME = $appHome
$bridgeUri = "http://127.0.0.1:$DebugPort"

$task = 'cratedig smoke ' + [guid]::NewGuid().ToString('N').Substring(0, 8)
$launched = Join-Path $Work 'launched.pid'

# the update feed, for the launches of the update's step only. Every other launch has none: an installed copy would
# otherwise look at the repo's GitHub releases a minute after its start, and a test reaches no real service; and the
# feed's newer version would be offered in the middle of the other checks
$feedNow = 'none'

function Step([string] $name) { Write-Host ''; Write-Host "== $name" }

function Bridge([string] $method, [string] $path, [string] $body) {
  $token = (Get-Content -LiteralPath (Join-Path $appHome 'debug-token') -Raw).Trim()
  $request = @{ Method = $method; Uri = "$bridgeUri$path"; Headers = @{ Authorization = "Bearer $token" }; UseBasicParsing = $true }
  if ($body) { $request.Body = $body }
  Invoke-RestMethod @request
}

function Mjs([string] $mode) {
  # node:sqlite (tempo) is still marked experimental in Node 22, and says so on every run
  & $Node --disable-warning=ExperimentalWarning $mjs $mode
  if ($LASTEXITCODE -ne 0) { throw "smoke.mjs $mode failed" }
}

# the processes of this app copy: the app, its server and ffmpeg by their path, WebView2 by its data folder
function Ours {
  @(Get-CimInstance Win32_Process | Where-Object {
      ($_.ExecutablePath -and $_.ExecutablePath.StartsWith("$App\", [StringComparison]::OrdinalIgnoreCase)) -or
      ($_.Name -eq 'msedgewebview2.exe' -and $_.CommandLine -and $_.CommandLine.IndexOf($webView, [StringComparison]::OrdinalIgnoreCase) -ge 0)
    })
}

function WebView2 { @(Ours | Where-Object { $_.Name -eq 'msedgewebview2.exe' }) }

function Running([string[]] $names) {
  @(Get-Process -Name $names -ErrorAction SilentlyContinue | Where-Object { -not $_.HasExited })
}

# starts a copy of the app and gives its process id
function Start-App {
  if ($Launch -eq 'Process') {
    return (Start-Process -FilePath $exe -PassThru).Id
  }

  Remove-Item -LiteralPath $launched -ErrorAction SilentlyContinue

  # the launcher, written for each launch: the same environment as this script's, then the app, its id written down
  $quote = { param($text) "'" + $text.Replace("'", "''") + "'" }
  $launcher = Join-Path $Work 'launch.ps1'
  @(
    '$ErrorActionPreference = ''Stop'''
    "`$env:APPDATA = $(& $quote $appData)"
    "`$env:LOCALAPPDATA = $(& $quote $localAppData)"
    "`$env:SLSKD_DOWNLOADS_DIR = $(& $quote $downloads)"
    "`$env:CRATEDIG_DEBUG_PORT = '$DebugPort'"
    "`$env:CRATEDIG_DEVTOOLS_PORT = '$DevToolsPort'"
    "`$env:CRATEDIG_UPDATE_FEED = $(& $quote $feedNow)"
    "`$app = Start-Process -FilePath $(& $quote $exe) -PassThru"
    "Set-Content -LiteralPath $(& $quote $launched) -Value `$app.Id"
  ) | Set-Content -LiteralPath $launcher -Encoding UTF8

  if (-not (Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue)) {
    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $action = New-ScheduledTaskAction -Execute $powershell `
      -Argument "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$launcher`""
    # the user by their own identity: over SSH, USERDOMAIN reads WORKGROUP, which Windows would go looking for as a
    # domain, and hang
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $desktop = (Get-CimInstance Win32_ComputerSystem).UserName
    if ($desktop -ne $user) { throw "the app is started in $user's desktop session, but the desktop's user is '$desktop'" }
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    # no time limit: the task's own limit would end what it started
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
      -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances Parallel
    Register-ScheduledTask -TaskName $task -Action $action -Principal $principal -Settings $settings | Out-Null
  }

  Start-ScheduledTask -TaskName $task
  $deadline = (Get-Date).AddSeconds(30)
  while (-not (Test-Path -LiteralPath $launched) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
  if (-not (Test-Path -LiteralPath $launched)) {
    throw "the task did not start the app (is someone signed in to the desktop? Task Scheduler's last result: $((Get-ScheduledTaskInfo -TaskName $task).LastTaskResult))"
  }
  [int](Get-Content -LiteralPath $launched -Raw).Trim()
}

function Show-Logs {
  $logs = Join-Path $appHome 'logs'
  Write-Host ''
  Write-Host '== Logs'
  Get-ChildItem -Recurse -LiteralPath $logs -ErrorAction SilentlyContinue | Format-Table FullName, Length | Out-Host
  Get-Content -LiteralPath (Join-Path $logs 'cratedig-shell.log') -ErrorAction SilentlyContinue | Out-Host
  Get-ChildItem -LiteralPath $logs -Filter 'slskd*' -ErrorAction SilentlyContinue | ForEach-Object { Get-Content -LiteralPath $_.FullName -Tail 80 } | Out-Host
  Ours | Format-Table ProcessId, Name, ExecutablePath | Out-Host
}

$failed = $false
try {
  Step 'Nothing of the app runs already'
  # a copy in the same session would take the launches (one app per session), and a server would hold the names
  $others = Running @('cratedig', 'slskd')
  if ($others.Count -gt 0) { $others | Format-Table Id, Name, Path | Out-Host; throw 'cratedig or slskd is already running here; quit it first' }
  Write-Host 'ok'

  Step 'The WebView2 runtime'
  # Windows 10 and 11 have it, and so does the runner's image; said here, since the page runs in it
  $version = $null
  foreach ($key in @(
      'HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
      'HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}')) {
    if (-not $version) { $version = (Get-ItemProperty -Path $key -ErrorAction SilentlyContinue).pv }
  }
  if (-not $version) { throw 'no WebView2 runtime' }
  Write-Host "WebView2 runtime $version"

  Step "Start the app ($Launch)"
  $shellPid = Start-App
  Write-Host "the app's process: $shellPid"

  Step 'The page, logged in, in the Windows app'
  Mjs 'check'

  $helper = Join-Path $App 'rbx\rbx-analyze.exe'
  if (Test-Path -LiteralPath $helper) {
    Step "The tempo helper: its version line at the server's start, and a download's BPM"
    $env:CRATEDIG_SMOKE_HELPER_VERSION = (Get-Content -LiteralPath (Join-Path $App 'rbx\VERSION') -Raw).Trim()
    Mjs 'tempo'
  } else {
    Step 'The tempo helper'
    Write-Host 'skipped: the app carries none (bin/build-windows --rbx-analyze or --rbx)'
  }

  Step 'The UI listens on 127.0.0.1 only'
  $port = (Get-Content -LiteralPath (Join-Path $appHome 'desktop.json') -Raw | ConvertFrom-Json).port
  $listening = @(Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue)
  $listening | Format-Table LocalAddress, LocalPort, OwningProcess | Out-Host
  if ($listening.Count -eq 0) { throw "nothing listens on $port" }
  $elsewhere = @($listening | Where-Object { $_.LocalAddress -ne '127.0.0.1' })
  if ($elsewhere.Count -gt 0) { throw 'the UI listens on more than 127.0.0.1' }
  Write-Host "ok: the UI listens on 127.0.0.1:$port only"

  Step 'The server is started again when it is killed'
  Mjs 'restart'

  Step "Closing the window ends WebView2's processes, not the server"
  $open = WebView2
  Write-Host "WebView2 processes with the window open: $($open.Count)"
  if ($open.Count -eq 0) { throw "no WebView2 process uses $webView" }
  Bridge 'POST' '/window' 'close' | ConvertTo-Json -Compress | Out-Host
  $closed = Get-Date
  while ((WebView2).Count -gt 0 -and ((Get-Date) - $closed).TotalSeconds -lt 60) { Start-Sleep -Milliseconds 500 }
  $left = WebView2
  if ($left.Count -gt 0) { throw "$($left.Count) WebView2 processes still run a minute after the window closed" }
  Write-Host "ok: WebView2's processes ended $([int]((Get-Date) - $closed).TotalSeconds) s after the window closed"
  $server = Bridge 'GET' '/server'
  if ($server.state -ne 'running') { throw "the server is $($server.state) with the window closed" }
  Write-Host 'ok: the server runs on with the window closed'

  Step 'A second launch shows the first window, and exits'
  $second = Get-Process -Id (Start-App) -ErrorAction SilentlyContinue
  if ($second -and -not $second.WaitForExit(15000)) { throw 'the second copy did not exit' }
  $deadline = (Get-Date).AddSeconds(60)
  do {
    Start-Sleep -Seconds 1
    $window = Bridge 'GET' '/window'
  } while (-not ($window.open -and $window.page) -and (Get-Date) -lt $deadline)
  $window | ConvertTo-Json -Compress | Out-Host
  if (-not $window.open) { throw 'the first window did not open' }
  if (-not $window.page) { throw 'the first window opened without its page' }
  $copies = Running @('cratedig')
  if ($copies.Count -ne 1) { throw "$($copies.Count) copies of cratedig run" }
  Write-Host 'ok: a second launch showed the first window, with its page, and exited'

  Step 'Quit, and the server is gone'
  Mjs 'quit'

  Step "The app has gone too, and the server went by its own Shut Down"
  Wait-Process -Id $shellPid -Timeout 20 -ErrorAction SilentlyContinue
  if (Get-Process -Id $shellPid -ErrorAction SilentlyContinue | Where-Object { -not $_.HasExited }) { throw 'the app is still running after Quit' }
  # an ended process stays listed, with no path, while something still holds a handle to it: only the running count
  $left = Running @('slskd', 'ffmpeg')
  if ($left.Count -gt 0) { $left | Format-Table Id, Name, Path | Out-Host; throw 'a server or ffmpeg is still running' }
  Write-Host 'ok: the app, the server and ffmpeg have all gone'
  $log = Get-Content -LiteralPath (Join-Path $appHome 'logs\cratedig-shell.log')
  if (-not ($log | Select-String -SimpleMatch 'server asked to shut down')) { throw "Quit did not go through the server's Shut Down" }
  if ($log | Select-String -SimpleMatch 'ending its job') { throw "Quit had to end the server's job" }
  Write-Host "ok: Quit went through the server's own Shut Down"

  Step 'Killing the app ends its server'
  Remove-Item -LiteralPath (Join-Path $appHome 'debug-token') -ErrorAction SilentlyContinue
  $shellPid = Start-App
  Mjs 'running'
  $server = [int](Get-Content -LiteralPath (Join-Path $appHome 'smoke-server.pid') -Raw).Trim()
  # as Task Manager's End task does
  Stop-Process -Id $shellPid -Force
  $killed = Get-Date
  while ((Get-Process -Id $server -ErrorAction SilentlyContinue | Where-Object { -not $_.HasExited }) -and ((Get-Date) - $killed).TotalSeconds -lt 10) { Start-Sleep -Milliseconds 250 }
  if (Get-Process -Id $server -ErrorAction SilentlyContinue | Where-Object { -not $_.HasExited }) { throw 'the server outlived the app' }
  $left = Running @('slskd', 'ffmpeg')
  if ($left.Count -gt 0) { $left | Format-Table Id, Name, Path | Out-Host; throw 'a server or ffmpeg outlived the app' }
  Write-Host "ok: killing the app ended its server ($([int]((Get-Date) - $killed).TotalMilliseconds) ms)"

  Step 'The password goes only to the server the app started'
  # the app sends the web password only to a server that proves it holds the key of this start (HealthProof): with a
  # stand-in on the UI's port while the server restarts, it asks /health and sends nothing more
  Remove-Item -LiteralPath (Join-Path $appHome 'debug-token') -ErrorAction SilentlyContinue
  $shellPid = Start-App
  Mjs 'running'
  $port = (Get-Content -LiteralPath (Join-Path $appHome 'desktop.json') -Raw | ConvertFrom-Json).port
  $server = [int](Get-Content -LiteralPath (Join-Path $appHome 'smoke-server.pid') -Raw).Trim()
  Stop-Process -Id $server -Force
  $standIn = $null
  $deadline = (Get-Date).AddSeconds(5)
  while (-not $standIn -and (Get-Date) -lt $deadline) {
    try {
      $standIn = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $port)
      $standIn.Start()
    } catch {
      $standIn = $null
      Start-Sleep -Milliseconds 20
    }
  }
  if (-not $standIn) { throw "could not take port $port after the server was killed" }
  Write-Host "a stand-in on port $port, answering /health without the proof"
  $asked = [Collections.Generic.List[string]]::new()
  try {
    $deadline = (Get-Date).AddSeconds(60)
    do {
      while ($standIn.Pending()) {
        $client = $standIn.AcceptTcpClient()
        try {
          $client.ReceiveTimeout = 2000
          $reader = [IO.StreamReader]::new($client.GetStream(), [Text.Encoding]::ASCII)
          $request = @()
          while (($line = $reader.ReadLine()) -and $line.Length -gt 0) { $request += $line }
          $asked.Add($request -join ' | ')
          $answer = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 200 OK`r`nContent-Type: text/plain`r`nContent-Length: 7`r`nConnection: close`r`n`r`nHealthy")
          $client.GetStream().Write($answer, 0, $answer.Length)
        } catch {
        } finally {
          $client.Close()
        }
      }
      Start-Sleep -Milliseconds 50
      $state = try { (Bridge 'GET' '/server').state } catch { $null }
    } while ($state -ne 'failed' -and (Get-Date) -lt $deadline)
  } finally {
    $standIn.Stop()
  }
  $asked | ForEach-Object { Write-Host "  asked: $_" }
  if ($state -ne 'failed') { throw "the app is $state with the stand-in on its port, not failed" }
  if ($asked.Count -eq 0) { throw 'the app never asked the stand-in' }
  $sent = @($asked | Where-Object { $_ -notmatch '^GET /health HTTP/1\.1' -or $_ -match 'Authorization' })
  if ($sent.Count -gt 0) { throw "the app sent the stand-in more than health checks: $($sent -join '; ')" }
  if (@($asked | Where-Object { $_ -notmatch 'X-Cratedig-Challenge: [0-9a-f]{32}' }).Count -gt 0) { throw 'a health check went without a challenge' }
  $log = Get-Content -LiteralPath (Join-Path $appHome 'logs\cratedig-shell.log')
  if (-not ($log | Select-String -SimpleMatch "something other than cratedig's server answers on port $port")) { throw 'the app did not say something other than its server answers on its port' }
  Write-Host "ok: $($asked.Count) health checks with a challenge, no login, and the app stopped with the stand-in on its port"
  Stop-Process -Id $shellPid -Force
  Wait-Process -Id $shellPid -Timeout 20 -ErrorAction SilentlyContinue
  $left = Running @('slskd', 'ffmpeg')
  if ($left.Count -gt 0) { $left | Format-Table Id, Name, Path | Out-Host; throw 'a server or ffmpeg outlived the app' }

  if ($UpdateFeed) {
    Step 'An update from the feed: found, downloaded, installed, and the app started again with it'
    if ($Launch -ne 'Task') { throw '-UpdateFeed needs -Launch Task: Velopack starts the app again in the desktop session' }
    if (-not (Test-Path -LiteralPath (Join-Path $App '..\Update.exe'))) { throw "-UpdateFeed needs an app installed by Setup.exe; $App is not one" }
    $UpdateFeed = (Resolve-Path -LiteralPath $UpdateFeed).Path
    $feed = Get-Content -LiteralPath (Join-Path $UpdateFeed 'releases.win.json') -Raw | ConvertFrom-Json
    $newest = @($feed.Assets | Where-Object { $_.Type -eq 'Full' } | Sort-Object { [version]$_.Version } -Descending)[0].Version
    $before = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
    Write-Host "installed $before, the feed's newest $newest"

    # what an update must keep: the settings (the UI's port and login), the server's database, the firewall's rules
    $settingsBefore = Get-Content -LiteralPath (Join-Path $appHome 'desktop.json') -Raw | ConvertFrom-Json
    $databases = @(Get-ChildItem -LiteralPath $appHome -Recurse -Filter '*.db' -File | ForEach-Object { $_.FullName })
    if ($databases.Count -eq 0) { throw "no database under $appHome to see kept" }
    $rules = {
      @((New-Object -ComObject HNetCfg.FwPolicy2).Rules | Where-Object {
          $_.ApplicationName -and $_.ApplicationName.StartsWith("$App\", [StringComparison]::OrdinalIgnoreCase) }).Count
    }
    $rulesBefore = & $rules
    $velopackLogs = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'velopack'
    $logsBefore = @{}
    Get-ChildItem -LiteralPath $velopackLogs -Filter '*.log' -File -ErrorAction SilentlyContinue | ForEach-Object { $logsBefore[$_.FullName] = $_.Length }

    $feedNow = $UpdateFeed
    Remove-Item -LiteralPath (Join-Path $appHome 'debug-token') -ErrorAction SilentlyContinue
    $shellPid = Start-App
    Mjs 'running'
    $update = Bridge 'GET' '/update'
    $update | ConvertTo-Json -Compress | Out-Host
    if ($update.kind -ne 'folder') { throw "the app reads updates from $($update.kind), not the feed" }
    $installing = Bridge 'POST' '/update' 'install'
    $installing | ConvertTo-Json -Compress | Out-Host
    if ($installing.found -ne $newest) { throw "the app found $($installing.found), not $newest" }
    if (-not $installing.installing) { throw "the app is not installing $newest`: $($installing.failure)" }
    Remove-Item -LiteralPath (Join-Path $appHome 'debug-token') -ErrorAction SilentlyContinue
    Wait-Process -Id $shellPid -Timeout 60 -ErrorAction SilentlyContinue
    if (Get-Process -Id $shellPid -ErrorAction SilentlyContinue | Where-Object { -not $_.HasExited }) { throw 'the app did not quit to install the update' }
    $quitAt = Get-Date

    # Velopack installs it and starts the app again, with this environment: its Update.exe was started by the app
    $updated = $null
    $deadline = (Get-Date).AddSeconds(180)
    while (-not $updated -and (Get-Date) -lt $deadline) {
      Start-Sleep -Seconds 2
      try { $answer = Bridge 'GET' '/update'; if ($answer.installed -eq $newest) { $updated = $answer } } catch { }
    }
    if (-not $updated) { throw "the app did not come back as $newest within three minutes" }
    Write-Host "ok: $newest runs, $([int]((Get-Date) - $quitAt).TotalSeconds) s after the app quit to install it"
    $after = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
    if ($after -notlike "$newest*") { throw "cratedig.exe says $after, not $newest" }
    $shellPid = @(Running @('cratedig') | Where-Object { $_.Path -and $_.Path.StartsWith("$App\", [StringComparison]::OrdinalIgnoreCase) })[0].Id
    Mjs 'running'
    Write-Host "ok: cratedig.exe is $after, and its server runs"

    $settingsAfter = Get-Content -LiteralPath (Join-Path $appHome 'desktop.json') -Raw | ConvertFrom-Json
    if ($settingsAfter.port -ne $settingsBefore.port -or $settingsAfter.webPassword -ne $settingsBefore.webPassword -or $settingsAfter.jwtKey -ne $settingsBefore.jwtKey) {
      throw 'the settings changed with the update'
    }
    if (-not $settingsAfter.lastUpdateCheck) { throw 'the look was not kept in the settings' }
    $gone = @($databases | Where-Object { -not (Test-Path -LiteralPath $_) })
    if ($gone.Count -gt 0) { throw "the update lost $($gone -join ', ')" }
    $rulesAfter = & $rules
    if ($rulesAfter -ne $rulesBefore) { throw "the firewall had $rulesBefore rules for the app, and has $rulesAfter after the update" }
    Write-Host "ok: the settings, $($databases.Count) databases and $rulesAfter firewall rules for the app are kept"

    # Velopack's log, the lines this update wrote: the delta package, not the full one
    $lines = @(Get-ChildItem -LiteralPath $velopackLogs -Filter '*.log' -File -ErrorAction SilentlyContinue | ForEach-Object {
        $text = Get-Content -LiteralPath $_.FullName -Raw
        $from = if ($logsBefore.ContainsKey($_.FullName)) { [Math]::Min($logsBefore[$_.FullName], $text.Length) } else { 0 }
        $text.Substring($from) -split "`r?`n"
      })
    $deltaLines = @($lines | Where-Object { $_ -match 'delta' })
    $deltaLines | Select-Object -Last 12 | Out-Host
    if (@($deltaLines | Where-Object { $_ -match 'disabled|fall(ing)? back' }).Count -gt 0) { throw 'the update did not use the delta package' }
    if ($deltaLines.Count -eq 0) { throw "Velopack's log does not name a delta package" }
    Write-Host 'ok: the delta package was used'

    Step 'Quit the updated app'
    Mjs 'quit'
    Wait-Process -Id $shellPid -Timeout 20 -ErrorAction SilentlyContinue
    $left = Running @('cratedig', 'slskd', 'ffmpeg')
    if ($left.Count -gt 0) { $left | Format-Table Id, Name, Path | Out-Host; throw 'something still runs after Quit' }
    Write-Host 'ok: the updated app quit, with its server'
  }

  Write-Host ''
  Write-Host 'smoke run passed'
} catch {
  $failed = $true
  Write-Host ''
  Write-Host "FAILED: $($_.Exception.Message)"
  Show-Logs
} finally {
  # nothing left running, whatever happened: the app first, which takes its server with it, then any rest
  $rest = Ours
  foreach ($process in @($rest | Where-Object { $_.Name -eq 'cratedig.exe' }) + @($rest | Where-Object { $_.Name -ne 'cratedig.exe' })) {
    Stop-Process -Id $process.ProcessId -Force -ErrorAction SilentlyContinue
  }
  if ($rest.Count -gt 0) { Write-Host "ended $($rest.Count) processes the run left" }
  if (Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue) {
    Unregister-ScheduledTask -TaskName $task -Confirm:$false
  }
}

if ($failed) { exit 1 }
exit 0
