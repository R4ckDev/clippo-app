param(
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$appDirectory = Join-Path $repositoryRoot 'build\windows\app'
$buildDirectory = Join-Path $repositoryRoot 'build\windows'
$distDirectory = Join-Path $repositoryRoot 'dist\windows'
$projectPath = Join-Path $repositoryRoot 'src\Clippo.Windows\Clippo.Windows.csproj'

if (-not $NoBuild) { & (Join-Path $PSScriptRoot 'build.ps1') }
foreach ($requiredFile in @('Clippo.exe', 'Clippo.runtimeconfig.json', 'coreclr.dll', 'hostfxr.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $appDirectory $requiredFile) -PathType Leaf)) {
        throw "Falta $requiredFile en la publicacion. Ejecuta scripts/build.ps1."
    }
}
if (-not (Test-Path -LiteralPath (Join-Path $appDirectory 'licenses') -PathType Container)) {
    throw 'Faltan las licencias del runtime. Ejecuta scripts/build.ps1.'
}
[xml]$projectXml = Get-Content -LiteralPath $projectPath -Raw
$version = [string]($projectXml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
if ($version -notmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$') {
    throw 'El proyecto debe declarar una version de distribucion valida.'
}

[IO.Directory]::CreateDirectory($buildDirectory) | Out-Null
[IO.Directory]::CreateDirectory($distDirectory) | Out-Null
$stagingDirectory = Join-Path $buildDirectory ('package-' + [Guid]::NewGuid().ToString('N'))
$archivePath = Join-Path $distDirectory ("Clippo-v$version-windows.zip")
$temporaryArchive = Join-Path $distDirectory ("Clippo-v$version-" + [Guid]::NewGuid().ToString('N') + '.tmp.zip')
[IO.Directory]::CreateDirectory($stagingDirectory) | Out-Null
try {
    $appPrefix = [IO.Path]::GetFullPath($appDirectory).TrimEnd('\') + '\'
    foreach ($file in Get-ChildItem -LiteralPath $appDirectory -Recurse -File) {
        $relativePath = $file.FullName.Substring($appPrefix.Length)
        if ($file.Extension -in @('.pdb', '.clippo', '.log') -or $relativePath.StartsWith('demo-data\', [StringComparison]::OrdinalIgnoreCase)) { continue }
        $destinationPath = Join-Path $stagingDirectory $relativePath
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destinationPath)) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $destinationPath
    }
    foreach ($document in @('LICENSE', 'README.md', 'CONTRIBUTING.md')) {
        Copy-Item -LiteralPath (Join-Path $repositoryRoot $document) -Destination (Join-Path $stagingDirectory $document) -Force
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($stagingDirectory, $temporaryArchive, [IO.Compression.CompressionLevel]::Optimal, $false)
    Move-Item -LiteralPath $temporaryArchive -Destination $archivePath -Force
}
finally {
    # Validar el destino absoluto antes de eliminar una carpeta calculada.
    $resolvedStaging = [IO.Path]::GetFullPath($stagingDirectory)
    $allowedPrefix = [IO.Path]::GetFullPath($buildDirectory).TrimEnd('\') + '\'
    if (-not $resolvedStaging.StartsWith($allowedPrefix, [StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetFileName($resolvedStaging) -notmatch '^package-[a-f0-9]{32}$') {
        throw 'Se rechazo limpiar una carpeta fuera del area de empaquetado.'
    }
    if (Test-Path -LiteralPath $resolvedStaging) {
        Remove-Item -LiteralPath $resolvedStaging -Recurse -Force
    }
    if (Test-Path -LiteralPath $temporaryArchive) { Remove-Item -LiteralPath $temporaryArchive -Force }
}
Write-Host "Paquete listo: $archivePath"
