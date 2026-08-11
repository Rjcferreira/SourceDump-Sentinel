param([string]$OutputDirectory = [Environment]::GetFolderPath('Desktop'))

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$tempRoot = Join-Path $env:TEMP ("SourceDumpSentinel-Diagnostic-$stamp-$([Guid]::NewGuid().ToString('N'))")
$reportRoot = Join-Path $tempRoot "SourceDump-Sentinel-Diagnostico-$stamp"
$installRoot = Join-Path $env:ProgramFiles 'SourceDump Sentinel'
$dataRoot = Join-Path $env:ProgramData 'SourceDumpSentinel'
$logRoot = Join-Path $dataRoot 'logs'
$configPath = Join-Path $dataRoot 'config.json'
$ipcPath = Join-Path $dataRoot 'ipc.json'
$errors = New-Object System.Collections.Generic.List[string]

function Step([int]$Percent, [string]$Text) {
    $filled = [Math]::Floor($Percent / 5)
    $bar = ('#' * $filled) + ('-' * (20 - $filled))
    Write-Host ('[{0}] {1,3}%  {2}' -f $bar, $Percent, $Text) -ForegroundColor Cyan
}

function Hash-Label([string]$Value) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($Value)
        return ([BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').Substring(0, 10))
    }
    finally { $sha.Dispose() }
}

function Redact([string]$Text) {
    if ([string]::IsNullOrEmpty($Text)) { return $Text }
    $safe = $Text
    foreach ($value in @($env:USERPROFILE, $env:USERNAME, $env:COMPUTERNAME)) {
        if (-not [string]::IsNullOrWhiteSpace($value)) {
            $label = if ($value -eq $env:COMPUTERNAME) { '[COMPUTER]' } elseif ($value -eq $env:USERNAME) { '[USER]' } else { '[USERPROFILE]' }
            $safe = $safe.Replace($value, $label)
        }
    }
    $safe = [Regex]::Replace($safe, '(?i)(sensorToken|controlToken|password|secret|apiKey|token)\s*[=:]\s*["'']?[^\s,"''}]+', '$1=[REDACTED]')
    $safe = [Regex]::Replace($safe, '(?<![A-Fa-f0-9])[A-Fa-f0-9]{48,}(?![A-Fa-f0-9])', '[REDACTED_TOKEN]')
    $ipEvaluator = [Text.RegularExpressions.MatchEvaluator]{
        param($match)
        if ($match.Value -in @('127.0.0.1', '0.0.0.0')) { return $match.Value }
        return 'IP-' + (Hash-Label $match.Value)
    }
    return [Regex]::Replace($safe, '(?<!\d)(?:\d{1,3}\.){3}\d{1,3}(?!\d)', $ipEvaluator)
}

function Write-Safe([string]$RelativePath, [object]$Value) {
    $path = Join-Path $reportRoot $RelativePath
    $parent = Split-Path $path -Parent
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
    $text = if ($Value -is [string]) { $Value } else { $Value | Out-String -Width 240 }
    [IO.File]::WriteAllText($path, (Redact $text), [Text.UTF8Encoding]::new($false))
}

function Capture([string]$Name, [scriptblock]$Action) {
    try { Write-Safe $Name (& $Action) }
    catch {
        $message = "$Name`: $($_.Exception.Message)"
        $errors.Add($message)
        Write-Safe $Name ("ERRO AO RECOLHER: " + $_.Exception.ToString())
    }
}

try {
    if ([string]::IsNullOrWhiteSpace($OutputDirectory)) { $OutputDirectory = (Get-Location).Path }
    New-Item -ItemType Directory -Path $reportRoot, $OutputDirectory -Force | Out-Null

    Step 5 'A recolher informações básicas do Windows...'
    Capture '01-sistema.txt' {
        $os = Get-CimInstance Win32_OperatingSystem
        $computer = Get-CimInstance Win32_ComputerSystem
        [ordered]@{
            CollectedAt = (Get-Date).ToString('o')
            Computer = $env:COMPUTERNAME
            User = $env:USERNAME
            IsAdministrator = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
            OperatingSystem = $os.Caption
            Version = $os.Version
            Build = $os.BuildNumber
            Architecture = $os.OSArchitecture
            LastBoot = $os.LastBootUpTime
            PowerShell = $PSVersionTable.PSVersion.ToString()
            MemoryGB = [Math]::Round($computer.TotalPhysicalMemory / 1GB, 2)
            TimeZone = (Get-TimeZone).Id
        } | Format-List
    }

    Step 15 'A verificar ficheiros e versões instaladas...'
    Capture '02-instalacao.txt' {
        $items = New-Object System.Collections.Generic.List[object]
        foreach ($relative in @(
            'engine\SourceDump.Sentinel.Engine.exe',
            'sensor\SourceDump.Sentinel.Sensor.exe',
            'control\SourceDump.Sentinel.Control.exe',
            'control\wwwroot\build-info.json',
            'control\wwwroot\index.html'
        )) {
            $path = Join-Path $installRoot $relative
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path
                $hash = if ($item.Extension -eq '.exe') { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash } else { $null }
                $items.Add([pscustomobject]@{ File = $relative; Exists = $true; Size = $item.Length; Modified = $item.LastWriteTimeUtc; Version = $item.VersionInfo.FileVersion; SHA256 = $hash })
            }
            else { $items.Add([pscustomobject]@{ File = $relative; Exists = $false; Size = 0; Modified = $null; Version = $null; SHA256 = $null }) }
        }
        "InstallRoot=$installRoot`r`nDataRoot=$dataRoot`r`n`r`n" + ($items | Format-Table -AutoSize | Out-String -Width 240)
    }

    Step 25 'A verificar tarefas e processos dos três agentes...'
    Capture '03-tarefas.txt' {
        $names = @('SourceDump Sentinel', 'SourceDump Sentinel Engine', 'SourceDump Sentinel Sensor', 'SourceDump Sentinel Control')
        $taskResults = foreach ($name in $names) {
            $task = Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue
            if ($task) {
                $info = Get-ScheduledTaskInfo -TaskName $name -ErrorAction SilentlyContinue
                [pscustomobject]@{ Name = $name; State = $task.State; LastRun = $info.LastRunTime; LastResult = ('0x{0:X8}' -f ($info.LastTaskResult -band 0xffffffffL)); NextRun = $info.NextRunTime; Execute = $task.Actions.Execute; WorkingDirectory = $task.Actions.WorkingDirectory; User = $task.Principal.UserId }
            }
            else { [pscustomobject]@{ Name = $name; State = 'AUSENTE'; LastRun = $null; LastResult = $null; NextRun = $null; Execute = $null; WorkingDirectory = $null; User = $null } }
        }
        $taskResults | Format-List
    }
    Capture '04-processos.txt' {
        Get-CimInstance Win32_Process | Where-Object { $_.Name -like 'SourceDump.Sentinel*' } |
            Select-Object ProcessId, ParentProcessId, Name, ExecutablePath, CreationDate | Format-Table -AutoSize
    }

    Step 35 'A confirmar BFE, firewall e regras Sentinel...'
    Capture '05-servicos-defensivos.txt' {
        Get-CimInstance Win32_Service -Filter "Name='BFE' OR Name='MpsSvc'" |
            Select-Object Name, DisplayName, State, StartMode, Status, ExitCode, ProcessId | Format-List
    }
    Capture '06-firewall.txt' {
        $profiles = Get-NetFirewallProfile -ErrorAction SilentlyContinue | Select-Object Name, Enabled, DefaultInboundAction, DefaultOutboundAction
        $rules = Get-NetFirewallRule -DisplayName 'SourceDump Sentinel -*' -ErrorAction SilentlyContinue |
            Select-Object DisplayName, Enabled, Profile, Direction, Action, PrimaryStatus, Status
        "PERFIS`r`n" + ($profiles | Format-Table -AutoSize | Out-String) + "`r`nREGRAS SENTINEL`r`n" + ($rules | Format-Table -AutoSize | Out-String -Width 240)
    }

    Step 45 'A ler configuração sem copiar credenciais...'
    $panelPort = 8090
    $internalPort = 18091
    if (Test-Path -LiteralPath $configPath) {
        try {
            $config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
            if ($config.PanelPort -ge 1025 -and $config.PanelPort -le 65535) { $panelPort = [int]$config.PanelPort }
            Write-Safe '07-configuracao-sanitizada.json' ($config | ConvertTo-Json -Depth 10)
        }
        catch { $errors.Add("config.json: $($_.Exception.Message)"); Write-Safe '07-configuracao-sanitizada.json' 'config.json inválido ou ilegível.' }
    }
    else { Write-Safe '07-configuracao-sanitizada.json' 'config.json AUSENTE.' }
    if (Test-Path -LiteralPath $ipcPath) {
        try {
            $ipc = Get-Content -LiteralPath $ipcPath -Raw | ConvertFrom-Json
            if ($ipc.InternalPort -ge 1025 -and $ipc.InternalPort -le 65535) { $internalPort = [int]$ipc.InternalPort }
            Write-Safe '08-ipc-resumo.txt' ([ordered]@{ InternalPort = $internalPort; SensorTokenPresent = -not [string]::IsNullOrWhiteSpace($ipc.SensorToken); SensorTokenLength = ([string]$ipc.SensorToken).Length; ControlTokenPresent = -not [string]::IsNullOrWhiteSpace($ipc.ControlToken); ControlTokenLength = ([string]$ipc.ControlToken).Length } | Format-List)
        }
        catch { $errors.Add("ipc.json: $($_.Exception.Message)"); Write-Safe '08-ipc-resumo.txt' 'ipc.json inválido ou ilegível; nenhum token foi copiado.' }
    }
    else { Write-Safe '08-ipc-resumo.txt' 'ipc.json AUSENTE.' }

    Step 55 'A testar portas e comunicação interna...'
    Capture '09-portas.txt' {
        $ports = @($panelPort, $internalPort) | Select-Object -Unique
        Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in $ports } |
            Select-Object LocalAddress, LocalPort, State, OwningProcess, @{n='Process';e={(Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue).ProcessName}} | Format-Table -AutoSize
    }

    $panelBase = "http://localhost:$panelPort"
    $apiSummary = [ordered]@{ PanelUrl = $panelBase; PanelReachable = $false; Version = $null; EngineReachable = $false; SensorHealthy = $false; HistorySamples = 0; TelemetrySamples = 0; FirstSampleAt = $null; LastSampleAt = $null; LastReceivedMbps = $null; LastSentMbps = $null; StaticAssets = @() }
    try {
        $version = Invoke-RestMethod -Uri "$panelBase/api/control-version" -TimeoutSec 5
        $apiSummary.PanelReachable = $true
        $apiSummary.Version = $version.version
        $status = Invoke-RestMethod -Uri "$panelBase/api/status" -TimeoutSec 5
        $apiSummary.EngineReachable = [bool]$status.agents.engine
        $apiSummary.SensorHealthy = [bool]$status.agents.sensor
        $apiSummary.HistorySamples = @($status.history).Count
        $telemetry = @(Invoke-RestMethod -Uri "$panelBase/api/telemetry" -TimeoutSec 5)
        $apiSummary.TelemetrySamples = $telemetry.Count
        if ($telemetry.Count -gt 0) {
            $apiSummary.FirstSampleAt = $telemetry[0].at
            $apiSummary.LastSampleAt = $telemetry[-1].at
            $apiSummary.LastReceivedMbps = $telemetry[-1].receivedMbps
            $apiSummary.LastSentMbps = $telemetry[-1].sentMbps
        }
        $index = Invoke-WebRequest -UseBasicParsing -Uri "$panelBase/" -TimeoutSec 5
        $assets = [Regex]::Matches($index.Content, '(?:src|href)="([^"]+\.(?:js|css)[^"]*)"') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
        foreach ($asset in $assets) {
            $uri = if ($asset.StartsWith('http')) { $asset } else { $panelBase.TrimEnd('/') + '/' + $asset.TrimStart('/') }
            try { $response = Invoke-WebRequest -UseBasicParsing -Uri $uri -Method Head -TimeoutSec 5; $apiSummary.StaticAssets += "$asset => HTTP $($response.StatusCode)" }
            catch { $apiSummary.StaticAssets += "$asset => ERRO $($_.Exception.Message)" }
        }
        Capture '10-api-health.json' { Invoke-RestMethod -Uri "$panelBase/api/health" -TimeoutSec 5 | ConvertTo-Json -Depth 8 }
        Capture '11-engine.json' { Invoke-RestMethod -Uri "$panelBase/api/engine" -TimeoutSec 5 | ConvertTo-Json -Depth 8 }
    }
    catch { $errors.Add("Painel/API: $($_.Exception.Message)") }
    Write-Safe '12-telemetria-resumo.json' ($apiSummary | ConvertTo-Json -Depth 6)

    Step 70 'A recolher eventos recentes do Windows...'
    Capture '13-eventos-aplicacao.txt' {
        Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = (Get-Date).AddDays(-3); Level = 1, 2, 3 } -ErrorAction SilentlyContinue |
            Where-Object { $_.ProviderName -match 'Application Error|\.NET Runtime|SourceDump' -and $_.Message -match 'SourceDump\.Sentinel|SourceDump Sentinel' } |
            Select-Object -First 120 TimeCreated, Id, LevelDisplayName, ProviderName, Message | Format-List
    }
    Capture '14-eventos-tarefas.txt' {
        Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-TaskScheduler/Operational'; StartTime = (Get-Date).AddDays(-3) } -ErrorAction SilentlyContinue |
            Where-Object { $_.Message -match 'SourceDump Sentinel' } |
            Select-Object -First 150 TimeCreated, Id, LevelDisplayName, Message | Format-List
    }

    Step 82 'A copiar apenas excertos sanitizados dos logs...'
    $safeLogRoot = Join-Path $reportRoot 'logs-sanitizados'
    New-Item -ItemType Directory -Path $safeLogRoot -Force | Out-Null
    if (Test-Path -LiteralPath $logRoot) {
        Get-ChildItem -LiteralPath $logRoot -File -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 20 | ForEach-Object {
            try {
                $lines = Get-Content -LiteralPath $_.FullName -Tail 1500 -ErrorAction Stop
                Write-Safe (Join-Path 'logs-sanitizados' ($_.Name + '.txt')) (($lines -join [Environment]::NewLine))
            }
            catch { $errors.Add("Log $($_.Name): $($_.Exception.Message)") }
        }
    }
    else { Write-Safe 'logs-sanitizados/SEM-LOGS.txt' "A pasta $logRoot não existe." }

    Step 90 'A gerar resumo e compactar o diagnóstico...'
    $diagnosis = New-Object System.Collections.Generic.List[string]
    if (-not $apiSummary.PanelReachable) { $diagnosis.Add('FALHA: o painel não respondeu na porta configurada.') }
    if ($apiSummary.PanelReachable -and -not $apiSummary.EngineReachable) { $diagnosis.Add('FALHA: o painel respondeu, mas o Defense Engine está indisponível.') }
    if ($apiSummary.PanelReachable -and -not $apiSummary.SensorHealthy) { $diagnosis.Add('FALHA PROVÁVEL DOS GRÁFICOS: o Sensor não está a entregar telemetria ao Engine.') }
    if ($apiSummary.PanelReachable -and $apiSummary.SensorHealthy -and $apiSummary.TelemetrySamples -lt 2) { $diagnosis.Add('FALHA PROVÁVEL DOS GRÁFICOS: existem menos de duas amostras de telemetria.') }
    if ($apiSummary.PanelReachable -and $apiSummary.SensorHealthy -and $apiSummary.TelemetrySamples -ge 2) { $diagnosis.Add('Telemetria disponível; se o gráfico continuar parado, verificar assets/cache do browser.') }
    if ($errors.Count -gt 0) { $diagnosis.Add("Foram registados $($errors.Count) erros durante a recolha; consulta 00-erros-recolha.txt.") }
    Write-Safe '00-RESUMO.txt' (($diagnosis -join [Environment]::NewLine) + "`r`n`r`nEste pacote oculta tokens, utilizador, nome da máquina e IPv4. Não publiques o ZIP sem o rever.")
    Write-Safe '00-erros-recolha.txt' ($(if ($errors.Count) { $errors -join [Environment]::NewLine } else { 'Nenhum erro durante a recolha.' }))

    $zipPath = Join-Path $OutputDirectory "SourceDump-Sentinel-Diagnostico-$stamp.zip"
    Compress-Archive -Path (Join-Path $reportRoot '*') -DestinationPath $zipPath -CompressionLevel Optimal -Force
    Step 100 'Diagnóstico concluído.'
    Write-Host "ZIP: $zipPath" -ForegroundColor Green
    Write-Host 'Revê o conteúdo antes de o partilhares. Os dados sensíveis conhecidos foram ocultados.' -ForegroundColor Yellow
}
catch {
    Write-Host ("ERRO: " + $_.Exception.Message) -ForegroundColor Red
    exit 1
}
finally {
    if (Test-Path -LiteralPath $tempRoot) {
        $resolvedTemp = [IO.Path]::GetFullPath($tempRoot)
        $systemTemp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
        if ($resolvedTemp.StartsWith($systemTemp, [StringComparison]::OrdinalIgnoreCase)) {
            Remove-Item -LiteralPath $resolvedTemp -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}
