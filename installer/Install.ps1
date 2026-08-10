param([Parameter(Mandatory=$true)][string]$PackageRoot,[switch]$Update)
$ErrorActionPreference='Stop'
$PackageRoot=[IO.Path]::GetFullPath($PackageRoot.Trim().Trim('"'))
$installRoot=Join-Path $env:ProgramFiles 'SourceDump Sentinel'
$dataRoot=Join-Path $env:ProgramData 'SourceDumpSentinel'
$logRoot=Join-Path $dataRoot 'logs'
$logFile=Join-Path $logRoot ("install-{0:yyyyMMdd-HHmmss}.log" -f (Get-Date))
$legacyTask='SourceDump Sentinel';$engineTask='SourceDump Sentinel Engine';$sensorTask='SourceDump Sentinel Sensor';$controlTask='SourceDump Sentinel Control'
$expectedVersion='0.4.2'
$configPath=Join-Path $dataRoot 'config.json';$panelPort=8090
if(Test-Path $configPath){try{$saved=Get-Content -LiteralPath $configPath -Raw|ConvertFrom-Json;if($saved.PanelPort -ge 1025 -and $saved.PanelPort -le 65535){$panelPort=[int]$saved.PanelPort}}catch{}}
function Step([int]$Percent,[string]$Text){$filled=[math]::Floor($Percent/5);$bar=('#'*$filled)+('-'*(20-$filled));Write-Host ("[{0}] {1,3}%  {2}" -f $bar,$Percent,$Text) -ForegroundColor Cyan;Add-Content -LiteralPath $logFile -Value ("{0:u} [{1}%] {2}" -f (Get-Date),$Percent,$Text)}
$identity=[Security.Principal.WindowsIdentity]::GetCurrent();$principal=New-Object Security.Principal.WindowsPrincipal($identity)
if(-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){Write-Host 'ERRO: Executa o instalador como Administrador.' -ForegroundColor Red;exit 1}
try{
New-Item -ItemType Directory -Path $dataRoot -Force|Out-Null
$currentSid=$identity.User.Value
& icacls.exe $dataRoot /inheritance:e /grant:r "*$($currentSid):(OI)(CI)(F)" '*S-1-5-18:(OI)(CI)(F)' '*S-1-5-32-544:(OI)(CI)(F)' '*S-1-5-19:(OI)(CI)(RX)' /T /C|Out-Null
New-Item -ItemType Directory -Path $logRoot -Force|Out-Null
 Step 5 'A confirmar Windows e privilegios de Administrador...'
 $os=(Get-CimInstance Win32_OperatingSystem).Caption;if($os -notmatch 'Windows (10|11|Server)'){throw "Sistema nao suportado: $os"}
 foreach($serviceName in 'BFE','MpsSvc'){
   $service=Get-Service -Name $serviceName -ErrorAction Stop
   if($service.Status -ne 'Running'){
     try{Start-Service -Name $serviceName -ErrorAction Stop;$service=Get-Service -Name $serviceName -ErrorAction Stop}catch{$service=Get-Service -Name $serviceName -ErrorAction SilentlyContinue}
   }
   if($null -eq $service -or $service.Status -ne 'Running'){throw "O servico defensivo $serviceName esta parado e nao pode ser iniciado. Confirma as politicas de servicos do Windows/hosting."}
   Add-Content -LiteralPath $logFile -Value ("Servico operacional: {0} ({1})" -f $serviceName,$service.Status)
 }
 Step 15 'A parar instancias anteriores dos tres agentes...'
 foreach($name in $legacyTask,$engineTask,$sensorTask,$controlTask){Stop-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue}
 for($attempt=0;$attempt -lt 12;$attempt++){
   Get-Process -Name 'SourceDump.Sentinel','SourceDump.Sentinel.Engine','SourceDump.Sentinel.Sensor','SourceDump.Sentinel.Control' -ErrorAction SilentlyContinue|Stop-Process -Force -ErrorAction SilentlyContinue
   $remaining=Get-Process -Name 'SourceDump.Sentinel','SourceDump.Sentinel.Engine','SourceDump.Sentinel.Sensor','SourceDump.Sentinel.Control' -ErrorAction SilentlyContinue
   if(-not $remaining){break};Start-Sleep -Milliseconds 500
 }
 if(Get-Process -Name 'SourceDump.Sentinel','SourceDump.Sentinel.Engine','SourceDump.Sentinel.Sensor','SourceDump.Sentinel.Control' -ErrorAction SilentlyContinue){throw 'Nao foi possivel encerrar uma instancia antiga do Sentinel.'}
 Get-NetTCPConnection -LocalPort $panelPort -State Listen -ErrorAction SilentlyContinue|ForEach-Object{
   $owner=Get-CimInstance Win32_Process -Filter ("ProcessId="+$_.OwningProcess) -ErrorAction SilentlyContinue
   if($owner -and ($owner.Name -like 'SourceDump.Sentinel*' -or ($owner.ExecutablePath -and $owner.ExecutablePath.StartsWith($installRoot,[StringComparison]::OrdinalIgnoreCase)))){Stop-Process -Id $_.OwningProcess -Force -ErrorAction SilentlyContinue}
 }
 Start-Sleep -Milliseconds 800
 Step 25 'A preservar a configuracao local...'
 $backup=$null;if(Test-Path (Join-Path $dataRoot 'config.json')){$backup=Get-Content -LiteralPath (Join-Path $dataRoot 'config.json') -Raw}
 Step 30 'A localizar o executavel autonomo...'
 $appSource=Join-Path $PackageRoot 'app'
 foreach($required in 'engine\SourceDump.Sentinel.Engine.exe','sensor\SourceDump.Sentinel.Sensor.exe','control\SourceDump.Sentinel.Control.exe'){if(-not(Test-Path (Join-Path $appSource $required))){throw "Pacote incompleto: falta app\$required."}}
 $manifestPath=Join-Path $appSource 'control\wwwroot\build-info.json'
 if(-not(Test-Path $manifestPath)){throw 'Pacote recusado: falta a identificacao build-info.json. Nao sera reutilizada uma versao antiga.'}
 $packageVersion=(Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json).version
 if($packageVersion -ne $expectedVersion){throw "Pacote incorreto: esperado $expectedVersion, encontrado $packageVersion."}
 $panelScripts=Get-ChildItem -LiteralPath (Join-Path $appSource 'control\wwwroot') -Filter '*.js' -File -Recurse -ErrorAction SilentlyContinue
 $paypalOk=$false;$discordOk=$false
 foreach($script in $panelScripts){$content=Get-Content -LiteralPath $script.FullName -Raw;$paypalOk=$paypalOk -or $content.Contains('https://www.paypal.com/paypalme/rjota');$discordOk=$discordOk -or $content.Contains('https://discord.gg/STtX2ygD8C')}
 if(-not $paypalOk -or -not $discordOk){throw 'Pacote adulterado: os links oficiais de PayPal ou Discord foram removidos ou alterados.'}
 Step 35 'A instalar os tres executaveis autonomos...'
 if(Test-Path $installRoot){$resolvedInstall=[IO.Path]::GetFullPath($installRoot);$programFilesRoot=[IO.Path]::GetFullPath($env:ProgramFiles);if(-not $resolvedInstall.StartsWith($programFilesRoot,[StringComparison]::OrdinalIgnoreCase)){throw 'Destino de instalacao invalido.'};for($attempt=0;$attempt -lt 6;$attempt++){try{Remove-Item -LiteralPath $resolvedInstall -Recurse -Force -ErrorAction Stop;break}catch{if($attempt -eq 5){throw};Start-Sleep -Milliseconds 700}}}
 New-Item -ItemType Directory -Path $installRoot -Force|Out-Null;Copy-Item -Path (Join-Path $appSource '*') -Destination $installRoot -Recurse -Force
 if($backup){Set-Content -LiteralPath (Join-Path $dataRoot 'config.json') -Value $backup -Encoding UTF8}
 $ipcPath=Join-Path $dataRoot 'ipc.json';if(-not(Test-Path $ipcPath)){$random=[Security.Cryptography.RandomNumberGenerator]::Create();try{$sensorBytes=New-Object byte[] 32;$controlBytes=New-Object byte[] 32;$random.GetBytes($sensorBytes);$random.GetBytes($controlBytes)}finally{$random.Dispose()};$ipc=[ordered]@{internalPort=18091;sensorToken=([BitConverter]::ToString($sensorBytes).Replace('-',''));controlToken=([BitConverter]::ToString($controlBytes).Replace('-',''))};$ipc|ConvertTo-Json|Set-Content -LiteralPath $ipcPath -Encoding UTF8}
 & icacls.exe $dataRoot /inheritance:e /grant:r "*$($currentSid):(OI)(CI)(F)" '*S-1-5-18:(OI)(CI)(F)' '*S-1-5-32-544:(OI)(CI)(F)' '*S-1-5-19:(OI)(CI)(RX)' /T /C|Add-Content -LiteralPath $logFile
 Step 50 'A remover regras antigas criadas pelo Sentinel...'
 Get-NetFirewallRule -DisplayName 'SourceDump Sentinel -*' -ErrorAction SilentlyContinue|Remove-NetFirewallRule -ErrorAction SilentlyContinue
 Step 65 'A criar persistencia isolada para Engine, Sensor e Control...'
 foreach($name in $legacyTask,$engineTask,$sensorTask,$controlTask){Unregister-ScheduledTask -TaskName $name -Confirm:$false -ErrorAction SilentlyContinue}
 $trigger=New-ScheduledTaskTrigger -AtStartup;$settings=New-ScheduledTaskSettingsSet -StartWhenAvailable -RestartCount 12 -RestartInterval (New-TimeSpan -Minutes 1) -ExecutionTimeLimit (New-TimeSpan -Days 3650)
 $engineAction=New-ScheduledTaskAction -Execute (Join-Path $installRoot 'engine\SourceDump.Sentinel.Engine.exe') -WorkingDirectory (Join-Path $installRoot 'engine')
 Register-ScheduledTask -TaskName $engineTask -Action $engineAction -Trigger $trigger -Settings $settings -User 'SYSTEM' -RunLevel Highest -Force|Out-Null
 $limited=New-ScheduledTaskPrincipal -UserId 'S-1-5-19' -LogonType ServiceAccount -RunLevel Limited
 $sensorAction=New-ScheduledTaskAction -Execute (Join-Path $installRoot 'sensor\SourceDump.Sentinel.Sensor.exe') -WorkingDirectory (Join-Path $installRoot 'sensor')
 $controlAction=New-ScheduledTaskAction -Execute (Join-Path $installRoot 'control\SourceDump.Sentinel.Control.exe') -WorkingDirectory (Join-Path $installRoot 'control')
 Register-ScheduledTask -TaskName $sensorTask -Action $sensorAction -Trigger $trigger -Settings $settings -Principal $limited -Force|Out-Null
 Register-ScheduledTask -TaskName $controlTask -Action $controlAction -Trigger $trigger -Settings $settings -Principal $limited -Force|Out-Null
 Step 80 'A iniciar Engine, Sensor e Control...';Start-ScheduledTask -TaskName $engineTask;Start-Sleep -Seconds 1;Start-ScheduledTask -TaskName $sensorTask;Start-ScheduledTask -TaskName $controlTask
 Step 90 'A verificar o painel local...'
 $panelUrl="http://localhost:$panelPort";$ready=$false;for($i=0;$i -lt 30;$i++){Start-Sleep -Milliseconds 500;try{$r=Invoke-WebRequest -UseBasicParsing -Uri "$panelUrl/api/status" -TimeoutSec 2;if($r.StatusCode -eq 200){$ready=$true;break}}catch{}}
 if(-not $ready){throw "O agente Control arrancou mas o painel nao respondeu em $panelUrl. Consulta $logFile."}
 $runningVersion=Invoke-RestMethod -Uri "$panelUrl/api/control-version" -TimeoutSec 3
 if($runningVersion.version -ne $expectedVersion){throw "Atualizacao rejeitada: respondeu a versao $($runningVersion.version), mas era esperada $expectedVersion. Processo antigo: $($runningVersion.processId)."}
 if(-not $runningVersion.executable.StartsWith($installRoot,[StringComparison]::OrdinalIgnoreCase)){throw "Painel incorreto em execucao: $($runningVersion.executable)"}
 try{$engine=Invoke-RestMethod -Uri "$panelUrl/api/engine" -TimeoutSec 3;Add-Content -LiteralPath $logFile -Value ("Motor: {0} - {1}" -f $engine.backend,$engine.detail)}catch{Add-Content -LiteralPath $logFile -Value 'Aviso: diagnostico do motor indisponivel.'}
 try{$status=Invoke-RestMethod -Uri "$panelUrl/api/status" -TimeoutSec 3;if(-not $status.agents.sensor){throw 'Sensor sem telemetria'};Add-Content -LiteralPath $logFile -Value 'Agentes: Engine=OK Sensor=OK Control=OK'}catch{throw "O painel respondeu, mas os tres agentes nao comunicam corretamente: $($_.Exception.Message)"}
 Step 100 "Instalacao $expectedVersion concluida: tres agentes operacionais.";Start-Process ($panelUrl+'/?v='+$expectedVersion+'&t='+[DateTimeOffset]::UtcNow.ToUnixTimeSeconds())
 exit 0
}catch{$originalError=$_.Exception;try{Add-Content -LiteralPath $logFile -Value ("ERRO: "+$originalError.ToString())}catch{};Write-Host ("ERRO: "+$originalError.Message) -ForegroundColor Red;Write-Host ("Log: "+$logFile);exit 1}
