param(
    [string]$Version = "8.0.3",
    [string]$Destination = (Join-Path $PSScriptRoot "runtime-packs")
)

$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $Destination | Out-Null

$packages = @(
    "microsoft.windowsdesktop.app.runtime.win-x64.$Version.nupkg",
    "microsoft.netcore.app.runtime.win-x64.$Version.nupkg",
    "microsoft.aspnetcore.app.runtime.win-x64.$Version.nupkg",
    "microsoft.netcore.app.host.win-x64.$Version.nupkg"
)

foreach ($package in $packages) {
    $target = Join-Path $Destination $package
    if (Test-Path $target) {
        Write-Host "Уже есть: $package"
        continue
    }

    $url = "https://globalcdn.nuget.org/packages/$package"
    Write-Host "Скачивание: $url"
    try {
        Invoke-WebRequest -Uri $url -OutFile $target -UseBasicParsing -TimeoutSec 180
    }
    catch {
        if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
            & curl.exe -L --fail --max-time 180 -o $target $url
            if ($LASTEXITCODE -ne 0) {
                throw "Не удалось скачать $package"
            }
        }
        else {
            throw
        }
    }
}

Write-Host "Готово. Локальный источник runtime-пакетов: $Destination"
Write-Host "Запустите: powershell -ExecutionPolicy Bypass -File tools/publish.ps1"
