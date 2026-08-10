$ErrorActionPreference='Stop';$root=Join-Path $env:ProgramFiles 'SourceDump Sentinel'
foreach($task in 'SourceDump Sentinel','SourceDump Sentinel Engine','SourceDump Sentinel Sensor','SourceDump Sentinel Control'){Stop-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue;Unregister-ScheduledTask -TaskName $task -Confirm:$false -ErrorAction SilentlyContinue}
Get-Process -Name 'SourceDump.Sentinel','SourceDump.Sentinel.Engine','SourceDump.Sentinel.Sensor','SourceDump.Sentinel.Control' -ErrorAction SilentlyContinue|Stop-Process -Force
Get-NetFirewallRule -DisplayName 'SourceDump Sentinel -*' -ErrorAction SilentlyContinue|Remove-NetFirewallRule -ErrorAction SilentlyContinue
if(Test-Path $root){Remove-Item -LiteralPath $root -Recurse -Force}
Write-Host 'Aplicacao removida. A configuracao e os logs permanecem em ProgramData\SourceDumpSentinel.' -ForegroundColor Green
