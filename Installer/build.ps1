$ErrorActionPreference = 'Stop'
$ProjectRoot = Split-Path -Parent $PSScriptRoot
$PublishDir = Join-Path $ProjectRoot 'dist\VOLT-SingleFile'
$IssFile = Join-Path $PSScriptRoot 'VOLT.iss'
$OutputSetup = Join-Path $ProjectRoot 'dist\VOLT-0.6.7-Setup.exe'

Write-Host 'Publicando VOLT (Release, win-x64, single-file)...'
& dotnet publish (Join-Path $ProjectRoot 'VOLT.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw 'A publicação do VOLT falhou.' }

$Compiler = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (-not $Compiler) {
    $Candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    )
    $Compiler = $Candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}

if (-not $Compiler) {
    Write-Warning "ISCC.exe (Inno Setup 6) não encontrado no PATH. Build gerada em: $PublishDir"
    Write-Host "Abra $IssFile no Inno Setup 6 e clique em Compile (Ctrl+F9)."
    exit 0
}

& $Compiler $IssFile
if ($LASTEXITCODE -ne 0) { throw 'A geração do instalador (.iss) falhou.' }
Write-Host "Instalador gerado com sucesso: $OutputSetup"
