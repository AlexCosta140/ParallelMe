#requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet('ParallelMe_Dev', 'ParallelMe_Test')]
    [string]$Banco = 'ParallelMe_Dev',
    [ValidateNotNullOrEmpty()]
    [string]$InstanciaSql = 'VAIO\SQLEXPRESS',
    [ValidateRange(1024, 65535)]
    [int]$Porta = 5110
)

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$pastaApi = Join-Path $raiz 'backend/apiParallelMe'
$pastaFlutter = Join-Path $raiz 'frontend/parallelme'
$origem = "http://127.0.0.1:$Porta"
$dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
$flutter = (Get-Command flutter -CommandType Application | Select-Object -First 1).Source

$sonda = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, $Porta)
try {
    $sonda.Start()
} catch {
    throw "Porta $Porta indisponivel. Encerre a instancia anterior ou use -Porta com outro valor."
} finally {
    $sonda.Stop()
}

Push-Location $pastaFlutter
try {
    & $flutter build web --debug
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o Flutter Web.' }
} finally {
    Pop-Location
}

$projeto = Join-Path $pastaApi 'apiParallelMe.csproj'
& $dotnet build $projeto --configuration Debug
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar a API.' }

$conexao = [System.Data.Common.DbConnectionStringBuilder]::new()
$conexao['Server'] = $InstanciaSql
$conexao['Database'] = $Banco
$conexao['Integrated Security'] = $true
$conexao['TrustServerCertificate'] = $true
$configuracao = @{
    ASPNETCORE_ENVIRONMENT = 'Development'
    DOTNET_ENVIRONMENT = 'Development'
    ConnectionStrings__ParallelMe = $conexao.ConnectionString
    FlutterWeb__DiretorioBuild = Join-Path $pastaFlutter 'build/web'
    IA__SimulacaoLocal__Habilitada = 'true'
}
$anterior = @{}
foreach ($nome in $configuracao.Keys) {
    $anterior[$nome] = [Environment]::GetEnvironmentVariable($nome, 'Process')
}

$dll = Join-Path $pastaApi 'bin/Debug/net10.0/apiParallelMe.dll'
$processo = $null
try {
    foreach ($nome in $configuracao.Keys) {
        [Environment]::SetEnvironmentVariable($nome, $configuracao[$nome], 'Process')
    }
    $processo = Start-Process -FilePath $dotnet -WorkingDirectory $pastaApi -NoNewWindow -PassThru `
        -ArgumentList ('"{0}" --urls {1}' -f $dll, $origem)

    $limite = [DateTime]::UtcNow.AddSeconds(45)
    do {
        if ($processo.HasExited) { throw 'A API encerrou. Confira o erro de inicializacao acima.' }
        try {
            Invoke-WebRequest "$origem/health/live" -UseBasicParsing -TimeoutSec 2 | Out-Null
            break
        } catch {
            if ([DateTime]::UtcNow -ge $limite) { throw 'A API nao respondeu em /health/live.' }
            Start-Sleep -Milliseconds 500
        }
    } while ($true)

    try {
        Invoke-WebRequest "$origem/health/ready" -UseBasicParsing -TimeoutSec 20 | Out-Null
    } catch {
        throw "Banco $Banco indisponivel ou esquema incompleto. Confira a instancia, as permissoes e database/homologacao/Verificar_Esquema_Para_Flutter.sql."
    }
    Invoke-WebRequest "$origem/flutter_bootstrap.js" -UseBasicParsing -TimeoutSec 10 | Out-Null
    Write-Host "ParallelMe V1 disponivel em $origem (Ctrl+C para encerrar)."
    while (-not $processo.WaitForExit(500)) {}
    if ($processo.ExitCode -ne 0) { throw "A API encerrou com codigo $($processo.ExitCode)." }
} finally {
    if ($null -ne $processo -and -not $processo.HasExited) {
        Stop-Process -InputObject $processo -ErrorAction SilentlyContinue
    }
    foreach ($nome in $anterior.Keys) {
        [Environment]::SetEnvironmentVariable($nome, $anterior[$nome], 'Process')
    }
}
