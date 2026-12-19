@echo off
setlocal DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
echo Grimbel - automatische Pruefung. Bitte das Spielfenster nicht bedienen.
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -NonInteractive -Command ^
  "$ErrorActionPreference = 'Stop';" ^
  "try {" ^
  "  $manifest = Get-Content -LiteralPath 'manifest.json' -Raw | ConvertFrom-Json;" ^
  "  if ($manifest.platform -ne 'Windows-x64' -or !$manifest.buildId -or !$manifest.gameVersion) { throw 'Falsches oder unvollstaendiges Paket' };" ^
  "  $folder = 'Pruefung-' + [guid]::NewGuid().ToString('N').Substring(0,8);" ^
  "  $dir = (New-Item -ItemType Directory -Path $folder).FullName;" ^
  "  $log = Join-Path $dir 'Player.log';" ^
  "  Write-Host 'Build:' $manifest.buildId;" ^
  "  Write-Host 'Log:' $log;" ^
  "  $arguments = '-checkLastGap -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -logFile ' + [char]34 + $log + [char]34;" ^
  "  $player = Start-Process -FilePath (Join-Path $PWD 'Grimbel.exe') -ArgumentList $arguments -PassThru;" ^
  "  $null = $player.Handle;" ^
  "  if (!$player.WaitForExit(300000)) { throw 'Nach 5 Minuten ohne Ergebnis. Spielfenster schliessen und Log pruefen.' };" ^
  "  $code = $player.ExitCode;" ^
  "  if (!(Test-Path -LiteralPath $log -PathType Leaf)) { throw ('Kein Player.log. Exitcode ' + $code) };" ^
  "  $lines = @(Get-Content -LiteralPath $log -Encoding UTF8);" ^
  "  $api = $lines -match '^\s*(Version:\s*(Direct3D|Vulkan|OpenGL)|Direct3D\s*\d+|Vulkan\s+API|OpenGL:)' | Select-Object -First 1;" ^
  "  if (!$api) { $api = 'nicht erkannt, siehe Player.log' };" ^
  "  $size = $lines -match '^Workshop resolution \d+x\d+$' | Select-Object -First 1;" ^
  "  $marker = '^PlaytestCheck passed v' + [regex]::Escape($manifest.gameVersion) + ' [a-fA-F0-9]{32}$';" ^
  "  $errors = $lines -match '^\s*([\w.]*Exception:|Error:|Fatal error|Crash!!!|Assertion failed)';" ^
  "  $details = @('Build: ' + $manifest.buildId; 'Grafik-API: ' + $api; 'Aufloesung: ' + $size; 'Exitcode: ' + $code);" ^
  "  $details += $lines -match '^Playtest .+ approach=|^PlaytestCheck passed';" ^
  "  $details | Out-Host;" ^
  "  $details + @('','Beobachtung (freiwillig)','Schritt: ','Erwartet: ','Tatsaechlich: ','Screenshot (optional): ') | Set-Content -LiteralPath (Join-Path $dir 'Feedback.txt') -Encoding UTF8;" ^
  "  if ($errors) { throw ($errors | Select-Object -First 1) };" ^
  "  if ($code -ne 0) { throw ('Spiel beendet mit Exitcode ' + $code) };" ^
  "  if (!$size -or !($lines -match $marker)) { throw 'Aufloesung oder passender PlaytestCheck-Abschluss fehlt' };" ^
  "  Write-Host 'BESTANDEN - PlaytestCheck'; exit 0;" ^
  "} catch { Write-Host 'FEHLGESCHLAGEN -' $_.Exception.Message; exit 1 }"
set "result=%errorlevel%"
popd
if not "%result%"=="0" echo Pruefung fehlgeschlagen. Siehe Alex.txt und ggf. Player.log.
pause
exit /b %result%
