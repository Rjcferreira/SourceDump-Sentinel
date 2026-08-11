param([string]$Output = (Join-Path $PSScriptRoot 'release'))

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$staging = Join-Path $env:TEMP ('SourceDumpSentinel-Build-' + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $staging 'source'
$ui = Join-Path $staging 'ui'
$app = Join-Path $Output 'app'
$dependencyRoot = Join-Path $env:LOCALAPPDATA 'SDDeps'

function Write-Step([int]$Percent, [string]$Message) {
    $filled = [Math]::Min(20, [Math]::Max(0, [int]($Percent / 5)))
    $bar = ('#' * $filled) + ('-' * (20 - $filled))
    Write-Host ('[{0}] {1,3}%  {2}' -f $bar, $Percent, $Message) -ForegroundColor Cyan
}
function Invoke-Checked([string]$FilePath, [string[]]$Arguments) {
    & $FilePath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "O comando falhou com o código $LASTEXITCODE`: $FilePath $($Arguments -join ' ')"
    }
}

function Get-DotNetSdk {
    $systemDotNet = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if ($systemDotNet) {
        $sdks = & $systemDotNet.Source --list-sdks 2>$null
        if ($LASTEXITCODE -eq 0 -and ($sdks -match '^8\.')) {
            Write-Host "      SDK .NET 8 encontrado: $($systemDotNet.Source)"
            return $systemDotNet.Source
        }
    }

    $dotnetRoot = Join-Path $dependencyRoot 'dotnet'
    $localDotNet = Join-Path $dotnetRoot 'dotnet.exe'
    if (Test-Path -LiteralPath $localDotNet) {
        $sdks = & $localDotNet --list-sdks 2>$null
        if ($LASTEXITCODE -eq 0 -and ($sdks -match '^8\.')) {
            Write-Host "      SDK .NET 8 local encontrado: $localDotNet"
            return $localDotNet
        }
    }

    Write-Host '      SDK .NET 8 não encontrado. A instalar uma cópia local...'
    New-Item -ItemType Directory -Path $dotnetRoot -Force | Out-Null
    $installer = Join-Path $staging 'dotnet-install.ps1'
    Invoke-WebRequest -UseBasicParsing -Uri 'https://dot.net/v1/dotnet-install.ps1' -OutFile $installer
    Invoke-Checked 'powershell.exe' @(
        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $installer,
        '-Channel', '8.0', '-Quality', 'GA', '-InstallDir', $dotnetRoot, '-NoPath'
    )

    if (-not (Test-Path -LiteralPath $localDotNet)) {
        throw 'A instalação local do SDK .NET 8 terminou sem criar dotnet.exe.'
    }
    return $localDotNet
}

function Get-Npm {
    $systemNpm = Get-Command npm.cmd -ErrorAction SilentlyContinue
    if ($systemNpm) {
        Write-Host "      Node.js/npm encontrado: $($systemNpm.Source)"
        return $systemNpm.Source
    }

    $nodeCache = Join-Path $dependencyRoot 'node'
    $cachedNpm = Get-ChildItem -LiteralPath $nodeCache -Filter npm.cmd -Recurse -File -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($cachedNpm) {
        $env:PATH = $cachedNpm.DirectoryName + ';' + $env:PATH
        Write-Host "      Node.js/npm local encontrado: $($cachedNpm.FullName)"
        return $cachedNpm.FullName
    }

    Write-Host '      Node.js/npm não encontrado. A instalar a versão LTS local...'
    New-Item -ItemType Directory -Path $nodeCache -Force | Out-Null
    $releases = Invoke-RestMethod -UseBasicParsing -Uri 'https://nodejs.org/dist/index.json'
    $release = $releases | Where-Object {
        $_.lts -and $_.files -contains 'win-x64-zip'
    } | Select-Object -First 1
    if (-not $release) {
        throw 'Não foi possível determinar uma versão LTS do Node.js para Windows x64.'
    }

    $archiveName = 'node-' + $release.version + '-win-x64.zip'
    $baseUri = 'https://nodejs.org/dist/' + $release.version + '/'
    $archive = Join-Path $staging $archiveName
    $checksums = Join-Path $staging 'SHASUMS256.txt'
    Invoke-WebRequest -UseBasicParsing -Uri ($baseUri + $archiveName) -OutFile $archive
    Invoke-WebRequest -UseBasicParsing -Uri ($baseUri + 'SHASUMS256.txt') -OutFile $checksums

    $expectedLine = Get-Content -LiteralPath $checksums | Where-Object { $_ -match ('\s' + [Regex]::Escape($archiveName) + '$') } | Select-Object -First 1
    if (-not $expectedLine) {
        throw 'O checksum oficial do pacote Node.js não foi encontrado.'
    }
    $expectedHash = ($expectedLine -split '\s+')[0].ToUpperInvariant()
    $actualHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToUpperInvariant()
    if ($actualHash -ne $expectedHash) {
        throw 'A validação SHA-256 do pacote Node.js falhou.'
    }

    Expand-Archive -LiteralPath $archive -DestinationPath $nodeCache -Force
    $localNpm = Get-ChildItem -LiteralPath $nodeCache -Filter npm.cmd -Recurse -File | Select-Object -First 1
    if (-not $localNpm) {
        throw 'A instalação local do Node.js terminou sem criar npm.cmd.'
    }
    $env:PATH = $localNpm.DirectoryName + ';' + $env:PATH
    return $localNpm.FullName
}

try {
    Write-Step 5 'A preparar o ambiente de compilação...'
    New-Item -ItemType Directory -Path $source, $ui -Force | Out-Null

    Write-Step 10 'A verificar dependências de desenvolvimento...'
    $dotnet = Get-DotNetSdk
    $npm = Get-Npm

    Write-Step 20 'A copiar o código para uma área temporária isolada...'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'agent'), (Join-Path $PSScriptRoot 'sensor'), (Join-Path $PSScriptRoot 'control'), (Join-Path $PSScriptRoot 'shared') -Destination $source -Recurse
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'package.json'), (Join-Path $PSScriptRoot '.npmrc'), (Join-Path $PSScriptRoot 'index.html'), (Join-Path $PSScriptRoot 'vite.config.mjs') -Destination $ui
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src'), (Join-Path $PSScriptRoot 'scripts'), (Join-Path $PSScriptRoot 'worker'), (Join-Path $PSScriptRoot 'tests'), (Join-Path $PSScriptRoot '.openai') -Destination $ui -Recurse

    Write-Step 30 'A instalar dependências e compilar o painel web...'
    Push-Location $ui
    try {
        Invoke-Checked $npm @('install', '--prefer-offline', '--no-audit', '--no-fund')
        Invoke-Checked $npm @('run', 'build')
    }
    finally {
        Pop-Location
    }

    Write-Step 45 'A preparar a distribuição limpa...'
    if (Test-Path -LiteralPath $Output) {
        $resolved = [IO.Path]::GetFullPath($Output).TrimEnd('\')
        $workspace = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
        if ($resolved -ne $workspace -and -not $resolved.StartsWith($workspace + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw 'O destino de limpeza tem de permanecer dentro do projeto.'
        }
        if ($resolved -eq $workspace) {
            throw 'A raiz do projeto não pode ser usada como destino da distribuição.'
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
    New-Item -ItemType Directory -Path (Join-Path $app 'engine'), (Join-Path $app 'sensor'), (Join-Path $app 'control') -Force | Out-Null

    Write-Step 55 'A compilar o Defense Engine autónomo...'
    Invoke-Checked $dotnet @('publish', (Join-Path $source 'agent\SourceDump.Sentinel.Agent.csproj'), '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-o', (Join-Path $app 'engine'))

    Write-Step 65 'A compilar o Sensor autónomo...'
    Invoke-Checked $dotnet @('publish', (Join-Path $source 'sensor\SourceDump.Sentinel.Sensor.csproj'), '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-o', (Join-Path $app 'sensor'))

    Write-Step 75 'A compilar o Control e painel autónomos...'
    Invoke-Checked $dotnet @('publish', (Join-Path $source 'control\SourceDump.Sentinel.Control.csproj'), '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-o', (Join-Path $app 'control'))

    $web = Join-Path $app 'control\wwwroot'
    New-Item -ItemType Directory -Path $web -Force | Out-Null
    Copy-Item -Path (Join-Path $ui 'dist\client\*') -Destination $web -Recurse -Force

    $manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'package.json') -Raw | ConvertFrom-Json
    $version = [string]$manifest.version
    @{ version = $version; builtAt = (Get-Date).ToUniversalTime().ToString('o') } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $web 'build-info.json') -Encoding UTF8

    Write-Step 85 'A adicionar instalador e ferramentas de manutenção...'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Instalar.bat'), (Join-Path $PSScriptRoot 'Atualizar.bat'), (Join-Path $PSScriptRoot 'Desinstalar.bat'), (Join-Path $PSScriptRoot 'Recolher-Diagnostico.bat') -Destination $Output
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'installer') -Destination $Output -Recurse

    Write-Step 95 'A compactar a distribuição win-x64...'
    $archivePath = Join-Path (Split-Path $Output -Parent) ("SourceDump-Sentinel-v$version-win-x64.zip")
    Compress-Archive -Path (Join-Path $Output '*') -DestinationPath $archivePath -Force

    Write-Step 100 'Distribuição de três agentes criada com sucesso.'
    Write-Host "      Pasta: $Output" -ForegroundColor Green
    Write-Host "      ZIP:   $archivePath" -ForegroundColor Green
}
finally {
    if (Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
    }
}
