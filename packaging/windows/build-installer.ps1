param(
    [string]$BinaryDirectory = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'build\windows\app'),
    [string]$CompilerPath = $env:INNO_SETUP_COMPILER,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '0.1.5',
    [switch]$QaBuild
)

$ErrorActionPreference = 'Stop'
$projectDirectory = [IO.Path]::GetFullPath((Split-Path -Parent (Split-Path -Parent $PSScriptRoot)))
$binaryDirectoryPath = [IO.Path]::GetFullPath($BinaryDirectory)
$outputDirectory = Join-Path $projectDirectory 'dist\windows'

if ([string]::IsNullOrWhiteSpace($CompilerPath)) {
    $compilerCandidates = @()
    foreach ($candidateRoot in @($env:ProgramFiles, [Environment]::GetEnvironmentVariable('ProgramFiles(x86)'), (Join-Path $env:LOCALAPPDATA 'Programs'))) {
        if ($candidateRoot) {
            $compilerCandidates += Join-Path $candidateRoot 'Inno Setup 7\ISCC.exe'
            $compilerCandidates += Join-Path $candidateRoot 'Inno Setup 6\ISCC.exe'
        }
    }
    $compilerCommand = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($compilerCommand) {
        $compilerCandidates = @($compilerCommand.Source) + $compilerCandidates
    }
    $CompilerPath = $compilerCandidates |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
        Select-Object -First 1
}

if ([string]::IsNullOrWhiteSpace($CompilerPath) -or -not (Test-Path -LiteralPath $CompilerPath -PathType Leaf)) {
    throw 'No se encontró Inno Setup 6.7.4 o posterior. Instálalo desde https://jrsoftware.org/isdl.php o usa -CompilerPath para indicar ISCC.exe.'
}
$CompilerPath = [IO.Path]::GetFullPath($CompilerPath)
$executablePath = Join-Path $binaryDirectoryPath 'Clippo.exe'
foreach ($requiredFile in @('Clippo.exe', 'Clippo.dll', 'Clippo.deps.json', 'Clippo.runtimeconfig.json', 'coreclr.dll', 'PresentationFramework.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $binaryDirectoryPath $requiredFile) -PathType Leaf)) {
        throw "Falta $requiredFile en $binaryDirectoryPath. Genera primero la publicación autocontenida de Windows con scripts\build.ps1."
    }
}
foreach ($projectFile in @('LICENSE', 'README.md', 'CONTRIBUTING.md')) {
    if (-not (Test-Path -LiteralPath (Join-Path $projectDirectory $projectFile) -PathType Leaf)) {
        throw "Falta $projectFile en la raíz del proyecto."
    }
}
$actualVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($executablePath).ProductVersion
$publishedVersion = if ($actualVersion) { $actualVersion.Split('+')[0] } else { '' }
if ($publishedVersion -ne $Version -and $publishedVersion -ne ($Version + '.0')) {
    throw "El ejecutable tiene la versión '$actualVersion'; se esperaba $Version. Vuelve a compilar antes de crear el instalador."
}

$null = New-Item -ItemType Directory -Path $outputDirectory -Force
$outputBaseName = 'Clippo-v' + $Version + '-setup'
$compilerArguments = @(
    '/Qp',
    ('/DAppVersion=' + $Version),
    ('/DBinaryDirectory=' + $binaryDirectoryPath),
    ('/O' + $outputDirectory)
)
if ($QaBuild) {
    $qaIdentity = [Guid]::NewGuid().ToString('N')
    $qaInstallName = 'Clippo QA ' + $qaIdentity.Substring(0, 8)
    $qaStartupValue = 'Clippo.QA.' + $qaIdentity
    $outputBaseName += '-qa'
    $compilerArguments += @(
        '/DQA_BUILD=1',
        ('/DAppIdOverride=' + $qaStartupValue),
        ('/DInstallNameOverride=' + $qaInstallName),
        ('/DStartupValueNameOverride=' + $qaStartupValue),
        '/DStartupArgumentsOverride=--demo --startup',
        '/DShortcutArgumentsOverride=--demo'
    )
}
$compilerArguments += '/DOutputBaseName=' + $outputBaseName
$compilerArguments += Join-Path $PSScriptRoot 'Clippo.iss'
& $CompilerPath @compilerArguments
if ($LASTEXITCODE -ne 0) {
    throw "No se pudo crear el instalador de Clippo (código $LASTEXITCODE)."
}

$installerPath = Join-Path $outputDirectory ($outputBaseName + '.exe')
if (-not (Test-Path -LiteralPath $installerPath -PathType Leaf)) {
    throw 'Inno Setup no generó el instalador esperado.'
}
Write-Output ('Instalador: ' + $installerPath)
Write-Output ('SHA256: ' + (Get-FileHash -LiteralPath $installerPath -Algorithm SHA256).Hash)
if ($QaBuild) {
    Write-Output ('QA AppId y valor Run: ' + $qaStartupValue)
    Write-Output ('QA carpeta y grupo: ' + $qaInstallName)
    Write-Output 'QA inicia la aplicación aislada en modo demostración al terminar. Usa /TASKS="!startup,!desktopicon" para evitar inicio con Windows y el acceso directo de escritorio.'
}
