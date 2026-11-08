param(
    [switch]$Integration,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Se necesita el SDK de .NET 10 para ejecutar las pruebas.'
}
if ([string]::IsNullOrWhiteSpace($env:DOTNET_CLI_HOME)) {
    $env:DOTNET_CLI_HOME = Join-Path $repositoryRoot 'build\tool-cache\dotnet'
}

$projects = @(
    'tests\Clippo.Windows.Tests\Clippo.Windows.Tests.csproj',
    'tests\Clippo.Windows.HotkeyTests\Clippo.Windows.HotkeyTests.csproj'
)
if ($Integration) {
    $projects += 'tests\Clippo.Windows.IntegrationTests\Clippo.Windows.IntegrationTests.csproj'
}

# Las pruebas escriben sus datos sinteticos bajo build/windows/tests, nunca en la carpeta personal.
Push-Location -LiteralPath $repositoryRoot
try {
    foreach ($relativeProject in $projects) {
        $projectPath = Join-Path $repositoryRoot $relativeProject
        if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) { throw "No se encontro $relativeProject." }
        Write-Host "Pruebas: $relativeProject"
        if ($relativeProject -like '*IntegrationTests*') {
            & dotnet run --project $projectPath --configuration $Configuration --no-launch-profile -- --wait-for-activation
        } else {
            & dotnet run --project $projectPath --configuration $Configuration --no-launch-profile
        }
        if ($LASTEXITCODE -ne 0) { throw "Las pruebas fallaron: $relativeProject (codigo $LASTEXITCODE)." }
    }
}
finally {
    Pop-Location
}
Write-Host 'Todas las pruebas seleccionadas terminaron correctamente.'
