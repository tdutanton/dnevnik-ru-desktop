param(
    [string]$Runtime = "win-x64",
    [string]$RuntimePackSource = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\DnevnikDesktop\DnevnikDesktop.csproj"
$out = Join-Path $root "dist\DnevnikDesktop-$Runtime"
$zip = Join-Path $root "dist\DnevnikDesktop-$Runtime.zip"
$localPacks = Join-Path $PSScriptRoot "runtime-packs"

$restored = $false
if ($RuntimePackSource) {
    Write-Host "Восстановление runtime-пакетов из $RuntimePackSource"
    & dotnet restore $project -r $Runtime --source $RuntimePackSource --ignore-failed-sources
    $restored = $LASTEXITCODE -eq 0
}
else {
    Write-Host "Восстановление runtime-пакетов из NuGet..."
    & dotnet restore $project -r $Runtime
    $restored = $LASTEXITCODE -eq 0

    if (-not $restored -and (Test-Path $localPacks)) {
        Write-Host "NuGet недоступен; использую локальный каталог $localPacks"
        & dotnet restore $project -r $Runtime --source $localPacks --ignore-failed-sources
        $restored = $LASTEXITCODE -eq 0
    }
}

if (-not $restored) {
    throw "Не удалось восстановить runtime-пакеты. Запустите tools/get-runtime-packs.ps1 и повторите публикацию."
}

if (Test-Path $out) {
    Remove-Item $out -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $out | Out-Null

$publishArgs = @(
    "publish", $project,
    "-c", "Release",
    "-r", $Runtime,
    "-o", $out,
    "--nologo",
    "--self-contained", "true",
    "--no-restore",
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:EnableCompressionInSingleFile=true",
    "-p:PublishReadyToRun=false",
    "-p:DebugType=None",
    "-p:DebugSymbols=false",
    "-p:Version=1.0.0"
)

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish завершился с кодом $LASTEXITCODE"
}

Get-ChildItem $out -Filter "*.pdb" -ErrorAction SilentlyContinue | Remove-Item -Force
Copy-Item (Join-Path $root "README.md") $out -Force
Copy-Item (Join-Path $root "LICENSE") $out -Force

if (Test-Path $zip) {
    Remove-Item $zip -Force
}
Compress-Archive -Path (Join-Path $out "*") -DestinationPath $zip -CompressionLevel Optimal

$exe = Join-Path $out "DnevnikDesktop.exe"
Write-Host ""
Write-Host "Готово:"
Write-Host "  exe: $exe"
Write-Host "  zip: $zip"
if (Test-Path $exe) {
    $size = [math]::Round((Get-Item $exe).Length / 1MB, 1)
    Write-Host "  размер exe: $size МБ"
}
