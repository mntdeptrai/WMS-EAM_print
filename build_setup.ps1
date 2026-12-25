$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    $csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
}

Stop-Process -Name "WmsDesktop_new" -Force -ErrorAction SilentlyContinue
Stop-Process -Name "WmsDesktop" -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

$publishDir = Join-Path $root "publish"
$srcDir = Join-Path $root "src_csharp"
$setupDir = Join-Path $root "src_setup"
$appOut = Join-Path $publishDir "WmsDesktop_new.exe"
$setupOut = Join-Path $publishDir "WMS&EAM.exe"

$fwDir = Split-Path -Parent $csc
$wpfDir = Join-Path $fwDir "WPF"
$rustCoreDir = Join-Path $root "src_rust_core"
$rustDllOut = Join-Path $publishDir "print_core.dll"
if ((Test-Path (Join-Path $rustCoreDir "Cargo.toml")) -and (-not (Test-Path $rustDllOut))) {
    $cargoExe = Join-Path $env:USERPROFILE ".cargo\bin\cargo.exe"
    if (Test-Path $cargoExe) {
        Push-Location $rustCoreDir
        try {
            & $cargoExe build --release --target i686-pc-windows-msvc
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        } finally {
            Pop-Location
        }
        Copy-Item (Join-Path $rustCoreDir "target\i686-pc-windows-msvc\release\print_core.dll") $rustDllOut -Force
    }
}

$verStr = "1.0.13"
if ($env:GITHUB_REF_NAME -and $env:GITHUB_REF_NAME -match '^v?(\d+\.\d+\.\d+)') {
    $verStr = $Matches[1]
} elseif (Test-Path (Join-Path $root "macos_desktop\package.json")) {
    $pkgJson = Get-Content (Join-Path $root "macos_desktop\package.json") -Raw
    if ($pkgJson -match '"version"\s*:\s*"(\d+\.\d+\.\d+)"') {
        $verStr = $Matches[1]
    }
}
$asmInfoPath = Join-Path $srcDir "AssemblyInfo.cs"
if (Test-Path $asmInfoPath) {
    $asmContent = Get-Content $asmInfoPath -Raw -Encoding UTF8
    $asmContent = [regex]::Replace($asmContent, 'AssemblyVersion\("[^"]+"\)', ('AssemblyVersion("' + $verStr + '.0")'))
    $asmContent = [regex]::Replace($asmContent, 'AssemblyFileVersion\("[^"]+"\)', ('AssemblyFileVersion("' + $verStr + '.0")'))
    Set-Content -Path $asmInfoPath -Value $asmContent -Encoding UTF8 -NoNewline
}

& $csc /nologo /target:winexe /platform:x86 /optimize+ `
    "/win32icon:$srcDir\app.ico" `
    "/out:$appOut" `
    /r:System.dll /r:System.Core.dll /r:System.Data.dll /r:System.Drawing.dll `
    /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Security.dll `
    /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
    /r:System.Xml.dll /r:System.Net.Http.dll `
    "$srcDir\*.cs"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$stageDir = Join-Path $env:TEMP ("wms_stage_" + [guid]::NewGuid().ToString("N"))
$zipPath = Join-Path $env:TEMP ("app_payload_" + [guid]::NewGuid().ToString("N") + ".zip")
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

try {
    Copy-Item $appOut (Join-Path $stageDir "WmsDesktop.exe") -Force
    Copy-Item (Join-Path $publishDir "WmsDesktop.exe.config") (Join-Path $stageDir "WmsDesktop.exe.config") -Force
    foreach ($f in @("UHFAPI.dll", "usb.dll", "print_core.dll", "app.ico", "logo.png")) {
        $p = Join-Path $publishDir $f
        if (Test-Path $p) {
            Copy-Item $p (Join-Path $stageDir $f) -Force
        }
    }
    $fontsSrc = Join-Path $publishDir "fonts"
    if (Test-Path $fontsSrc) {
        Copy-Item $fontsSrc (Join-Path $stageDir "fonts") -Recurse -Force
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)

    & $csc /nologo /target:winexe /platform:x86 /optimize+ `
        "/win32icon:$srcDir\app.ico" `
        "/win32manifest:$setupDir\setup.manifest" `
        "/resource:$zipPath,app_payload.zip" `
        "/out:$setupOut" `
        /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
        /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll `
        "$setupDir\WmsSetup.cs"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item $zipPath -Force -ErrorAction SilentlyContinue
}

Get-Item $appOut, $setupOut | Select-Object FullName, Length, LastWriteTime
