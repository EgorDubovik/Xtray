$ErrorActionPreference = "Stop"

$Root = $PSScriptRoot
Push-Location $Root

try {
    # Locate dotnet.exe
    $dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnetCmd) {
        $dotnetExe = $dotnetCmd.Source
    } elseif (Test-Path "C:\Program Files\dotnet\dotnet.exe") {
        $dotnetExe = "C:\Program Files\dotnet\dotnet.exe"
    } else {
        throw "Не найден .NET 8 SDK (dotnet.exe). Установите .NET 8 SDK и повторите."
    }

    # Locate ISCC.exe (Inno Setup 6)
    $isccCmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($isccCmd) {
        $isccExe = $isccCmd.Source
    } else {
        $isccCandidates = @(
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
            "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
            "C:\Program Files\Inno Setup 6\ISCC.exe"
        )
        $isccExe = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    }

    if (-not $isccExe) {
        throw "Не найден компилятор Inno Setup 6 (ISCC.exe). Установите JRSoftware.InnoSetup."
    }

    $publishDir = Join-Path $Root "publish"
    $distDir = Join-Path $Root "dist"

    if (Test-Path $publishDir) {
        Get-ChildItem -Path $publishDir -Force | Remove-Item -Recurse -Force
    }
    if (Test-Path $distDir) {
        Get-ChildItem -Path $distDir -Force | Remove-Item -Recurse -Force
    }

    Write-Host "==> 1/2 Публикация автономного single-file Xtray.exe (win-x64)..." -ForegroundColor Cyan
    & $dotnetExe publish (Join-Path $Root "Xtray.csproj") `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $publishDir

    if ($LASTEXITCODE -ne 0) {
        throw "Ошибка сборки dotnet publish (код $LASTEXITCODE)."
    }

    Write-Host "==> 2/2 Сборка установщика Inno Setup..." -ForegroundColor Cyan
    & $isccExe (Join-Path $Root "installer\Xtray.iss")

    if ($LASTEXITCODE -ne 0) {
        throw "Ошибка сборки установщика ISCC (код $LASTEXITCODE)."
    }

    $exeInfo = Get-Item (Join-Path $publishDir "Xtray.exe")
    $setupInfo = Get-Item (Join-Path $distDir "XtraySetup-1.0.0.exe")

    Write-Host ""
    Write-Host "Готово!" -ForegroundColor Green
    Write-Host ("  Portable EXE : {0} ({1:N2} MB)" -f $exeInfo.FullName, ($exeInfo.Length / 1MB))
    Write-Host ("  Установщик   : {0} ({1:N2} MB)" -f $setupInfo.FullName, ($setupInfo.Length / 1MB))
}
finally {
    Pop-Location
}
