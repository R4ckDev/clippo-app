param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$projectPath = Join-Path $repositoryRoot 'src\Clippo.Windows\Clippo.Windows.csproj'
$publishDirectory = Join-Path $repositoryRoot 'build\windows\app'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Se necesita el SDK de .NET 10 para compilar Clippo.'
}
if ([string]::IsNullOrWhiteSpace($env:DOTNET_CLI_HOME)) {
    $env:DOTNET_CLI_HOME = Join-Path $repositoryRoot 'build\tool-cache\dotnet'
}

& dotnet publish $projectPath --configuration $Configuration --runtime win-x64 --self-contained true --output $publishDirectory --nologo -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) {
    throw "La compilacion de Clippo fallo (codigo $LASTEXITCODE)."
}

# Conservar los avisos de los runtimes exactos que el SDK ha restaurado.
$assetsPath = Join-Path $repositoryRoot 'build\obj\Clippo.Windows\project.assets.json'
$assets = Get-Content -LiteralPath $assetsPath -Raw | ConvertFrom-Json
$runtimePackages = @{}
foreach ($framework in $assets.project.frameworks.PSObject.Properties) {
    foreach ($dependency in $framework.Value.downloadDependencies) {
        if ($dependency.name -match '^Microsoft\.(NETCore|WindowsDesktop)\.App\.Runtime\.win-x64$') {
            $runtimePackages[$dependency.name] = ($dependency.version.Trim('[', ']') -split ',')[0].Trim()
        }
    }
}
if ($runtimePackages.Count -lt 2) {
    throw 'No se localizaron ambos paquetes oficiales del runtime en project.assets.json.'
}
foreach ($packageName in $runtimePackages.Keys) {
    $packageDirectory = $null
    foreach ($packageFolder in $assets.packageFolders.PSObject.Properties.Name) {
        $candidateDirectory = Join-Path (Join-Path $packageFolder $packageName.ToLowerInvariant()) $runtimePackages[$packageName]
        if (Test-Path -LiteralPath $candidateDirectory -PathType Container) {
            $packageDirectory = $candidateDirectory
            break
        }
    }
    if (-not $packageDirectory) { throw "No se encontro el paquete del runtime: $packageName." }
    $notices = @(Get-ChildItem -LiteralPath $packageDirectory -File | Where-Object { $_.Name -match '^(LICENSE(?:\.TXT)?|THIRD-PARTY-NOTICES\.TXT)$' })
    if ($notices.Count -eq 0) { throw "El paquete $packageName no contiene sus avisos de licencia." }
    $licenseDirectory = Join-Path (Join-Path $publishDirectory 'licenses') $packageName.ToLowerInvariant()
    [IO.Directory]::CreateDirectory($licenseDirectory) | Out-Null
    foreach ($notice in $notices) {
        Copy-Item -LiteralPath $notice.FullName -Destination (Join-Path $licenseDirectory $notice.Name) -Force
    }
}

$unicodeLicenseDirectory = Join-Path $publishDirectory 'licenses\unicode'
[IO.Directory]::CreateDirectory($unicodeLicenseDirectory) | Out-Null
Copy-Item -LiteralPath (Join-Path $repositoryRoot 'docs\UNICODE-LICENSE.txt') -Destination (Join-Path $unicodeLicenseDirectory 'LICENSE.txt') -Force

$notoLicenseDirectory = Join-Path $publishDirectory 'licenses\noto-emoji'
[IO.Directory]::CreateDirectory($notoLicenseDirectory) | Out-Null
Copy-Item -LiteralPath (Join-Path $repositoryRoot 'docs\NOTO-EMOJI-LICENSE.txt') -Destination (Join-Path $notoLicenseDirectory 'LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $repositoryRoot 'docs\EMOJI-CREDITS.md') -Destination (Join-Path $publishDirectory 'licenses\EMOJI-CREDITS.md') -Force

Write-Host "Clippo listo: $(Join-Path $publishDirectory 'Clippo.exe')"
