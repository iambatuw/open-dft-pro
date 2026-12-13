$ErrorActionPreference = "Stop"

$fx = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fx "csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe bulunamadi: $csc"
}

New-Item -ItemType Directory -Force -Path "release", "tests" | Out-Null

Write-Host "[1/3] OpenDFT.exe derleniyor (Native C# WPF - DFT Pro UI)..." -ForegroundColor Cyan
& $csc -nologo -optimize+ -target:winexe -out:"release\OpenDFT.exe" `
    -r:"$fx\WPF\PresentationFramework.dll" `
    -r:"$fx\WPF\PresentationCore.dll" `
    -r:"$fx\WPF\WindowsBase.dll" `
    -r:"$fx\System.Xaml.dll" `
    -r:"$fx\System.Management.dll" `
    "src\Models.cs" "src\DeviceDatabase.cs" "src\SafetyGuard.cs" "src\OutputParsers.cs" "src\DeviceService.cs" "src\ConfirmDialog.cs" "src\MainWindow.cs" "src\Program.cs"

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "[2/3] Birim testleri derleniyor..." -ForegroundColor Cyan
& $csc -nologo -target:exe -out:"tests\OpenDFT.Tests.exe" `
    "src\Models.cs" "src\DeviceDatabase.cs" "src\SafetyGuard.cs" "src\OutputParsers.cs" "tests\Program.cs"

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "[3/3] Birim testleri calistiriliyor..." -ForegroundColor Cyan
& "tests\OpenDFT.Tests.exe"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$sizeKb = [math]::Round((Get-Item "release\OpenDFT.exe").Length / 1KB, 1)
Write-Host "`nBasarili! release\OpenDFT.exe ($sizeKb KB)" -ForegroundColor Green
