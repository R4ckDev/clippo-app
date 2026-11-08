param(
    [switch]$Show,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$appDirectory = Join-Path $repositoryRoot 'build\windows\app'
$executablePath = Join-Path $appDirectory 'Clippo.exe'

if (-not $NoBuild -or -not (Test-Path -LiteralPath $executablePath -PathType Leaf)) {
    & (Join-Path $PSScriptRoot 'build.ps1')
}

if ($Show) {
    # La ventana interactiva necesita SW_SHOWNORMAL; SW_HIDE puede ocultar el primer Show de WPF.
    Start-Process -FilePath $executablePath -ArgumentList '--show' -WorkingDirectory $appDirectory -WindowStyle Normal
} else {
    Start-Process -FilePath $executablePath -WorkingDirectory $appDirectory -WindowStyle Hidden
}
