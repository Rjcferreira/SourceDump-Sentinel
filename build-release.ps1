param([string]$Output=(Join-Path $PSScriptRoot 'release'))
$ErrorActionPreference='Stop'
$staging=Join-Path $env:TEMP ('SourceDumpSentinel-Build-'+[Guid]::NewGuid().ToString('N'))
$source=Join-Path $staging 'source';$ui=Join-Path $staging 'ui';$app=Join-Path $Output 'app'
New-Item -ItemType Directory -Path $source,$ui -Force|Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'agent'),(Join-Path $PSScriptRoot 'sensor'),(Join-Path $PSScriptRoot 'control'),(Join-Path $PSScriptRoot 'shared') -Destination $source -Recurse
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'package.json'),(Join-Path $PSScriptRoot '.npmrc'),(Join-Path $PSScriptRoot 'index.html'),(Join-Path $PSScriptRoot 'vite.config.mjs') -Destination $ui
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src'),(Join-Path $PSScriptRoot 'scripts'),(Join-Path $PSScriptRoot 'worker'),(Join-Path $PSScriptRoot 'tests'),(Join-Path $PSScriptRoot '.openai') -Destination $ui -Recurse
Push-Location $ui;try{npm.cmd install --prefer-offline --no-audit --no-fund;npm.cmd run build}finally{Pop-Location}
if(Test-Path $Output){$resolved=[IO.Path]::GetFullPath($Output);$workspace=[IO.Path]::GetFullPath($PSScriptRoot);if(-not $resolved.StartsWith($workspace,[StringComparison]::OrdinalIgnoreCase)){throw 'O destino de limpeza tem de permanecer dentro do projeto.'};Remove-Item -LiteralPath $resolved -Recurse -Force}
New-Item -ItemType Directory -Path (Join-Path $app 'engine'),(Join-Path $app 'sensor'),(Join-Path $app 'control') -Force|Out-Null
dotnet publish (Join-Path $source 'agent\SourceDump.Sentinel.Agent.csproj') -c Release -r win-x64 --self-contained true -o (Join-Path $app 'engine')
dotnet publish (Join-Path $source 'sensor\SourceDump.Sentinel.Sensor.csproj') -c Release -r win-x64 --self-contained true -o (Join-Path $app 'sensor')
dotnet publish (Join-Path $source 'control\SourceDump.Sentinel.Control.csproj') -c Release -r win-x64 --self-contained true -o (Join-Path $app 'control')
$web=Join-Path $app 'control\wwwroot';New-Item -ItemType Directory -Path $web -Force|Out-Null;Copy-Item -Path (Join-Path $ui 'dist\client\*') -Destination $web -Recurse -Force
@{version='0.4.2';builtAt=(Get-Date).ToUniversalTime().ToString('o')}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $web 'build-info.json') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Instalar.bat'),(Join-Path $PSScriptRoot 'Atualizar.bat'),(Join-Path $PSScriptRoot 'Desinstalar.bat') -Destination $Output
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'installer') -Destination $Output -Recurse
Compress-Archive -Path (Join-Path $Output '*') -DestinationPath (Join-Path (Split-Path $Output -Parent) 'SourceDump-Sentinel-v0.4.2-win-x64.zip') -Force
Write-Host 'Distribuicao de tres agentes criada.' -ForegroundColor Green
