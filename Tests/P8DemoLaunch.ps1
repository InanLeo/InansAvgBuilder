param([Parameter(Mandatory)][string]$Root,
      [Parameter(Mandatory)][ValidateSet('zh-Hans','en')][string]$Locale,
      [Parameter(Mandatory)][ValidateSet('legacy','runner')][string]$Owner, [switch]$AfterSlotGuard)

# Only the private diagnostic is eligible. Resolve all paths before starting a hidden process.
$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath $Root).FullName
if ($root -match '\s' -or (Test-Path "$root/.git") -or (Test-Path "$root/Source/.git")) { throw 'Use the verified private build.' }
$evidence = & "$PSScriptRoot/P8DemoPlayerEvidence.ps1" -Root $root -AfterSlotGuard:$AfterSlotGuard | ConvertFrom-Json
$pinned = Get-Content -Raw -LiteralPath "$root/verified.json" | ConvertFrom-Json
foreach ($name in $pinned.outputs.psobject.Properties.Name) {
    if ($pinned.outputs.$name -cne $evidence.outputs.$name) { throw "Output drift $name" }
}
if (!$pinned.outputs.'Route.exe' -or !$pinned.outputs.'Assembly-CSharp.dll' -or
    $pinned.buildLog -cne $evidence.buildLog) { throw "Missing or stale verified build" }
$player = Join-Path $root 'Player'
$exe = Join-Path $player 'Route.exe'
if ($evidence.identity[0] -cne 'P0Isolation' -or $evidence.identity[1] -cnotmatch '^GoldfishP8Route[A-Za-z0-9]+$' -or
    (Get-FileHash -LiteralPath $exe).Hash -cne $evidence.outputs.'Route.exe') { throw 'Player identity mismatch.' }
$private = Join-Path $env:USERPROFILE "AppData/LocalLow/P0Isolation/$($evidence.identity[1])"
if ((Test-Path $private) -and (Get-ChildItem -LiteralPath $private -File -Recurse -Filter '*.vns')) { throw 'Unexpected existing slot.' }
if (Get-Process -Name Route -ErrorAction SilentlyContinue) { throw 'Another Route process is running.' }
$key = "$Locale-$Owner"
$log = "$root/$key.log"
$manifest = "$root/launches.json"
$history = @()
if (Test-Path -LiteralPath $manifest) {
    $history = @(Get-Content -Raw -LiteralPath $manifest | ConvertFrom-Json)
}
if ($history.mode -contains $key -or (Test-Path -LiteralPath $log)) { throw "Existing result $key" }
$identity = [guid]::NewGuid().ToString('N')
if (Test-Path -LiteralPath "$player/Journey-$identity") { throw 'Fresh profile required.' }
$options = @('-batchmode','-force-d3d11','-noaudio','-screen-fullscreen','0','-screen-width','960','-screen-height','540',
             '-p8Profile',$identity,'-p8FullDemo','-p8ReviewGaps','-p8Restart','-logFile',$log)
if ($Locale -ceq 'en') { $options += '-p8English' }
if ($Owner -ceq 'runner') { $options += '-goldfishYuriRoute' }
$watch = [Diagnostics.Stopwatch]::StartNew()
$process = Start-Process -FilePath $exe -WorkingDirectory $player -ArgumentList $options -WindowStyle Hidden -PassThru
"Started $key PID $($process.Id)"
$windowSeen = $false
while (!$process.WaitForExit(100)) {
    $process.Refresh()
    if ($process.MainWindowHandle -ne [IntPtr]::Zero) { $windowSeen = $true }
}
$watch.Stop()
$history += [ordered]@{ mode=$key; profile=$identity; args=$options; pid=$process.Id; exitCode=$process.ExitCode
    mainWindowSeen=$windowSeen; seconds=$watch.Elapsed.TotalSeconds; hash=(Get-FileHash -LiteralPath $log).Hash }
ConvertTo-Json -InputObject $history -Depth 5 | Set-Content -LiteralPath $manifest -Encoding utf8NoBOM
Select-String -LiteralPath $log -Pattern '^P8 (player |exit|restart|entered |review |video |surface |end )|^.*Exception:' |
    Select-Object -Last 15 | ForEach-Object { $_.Line.Substring(0, [Math]::Min($_.Line.Length, 172)) }
"Exited $($process.ExitCode) in $([int]$watch.Elapsed.TotalSeconds)s"
if ($process.ExitCode -or ($AfterSlotGuard -and $windowSeen)) { throw "$key did not complete." }
