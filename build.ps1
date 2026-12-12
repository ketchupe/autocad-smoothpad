param([string]$AutoCADPath="C:\Program Files\Autodesk\AutoCAD 2027",[switch]$PackageOnly)
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$dll="SmoothPan.PanZoomAdaptive08.dll"
$bundle="dist\SmoothPan2027.bundle"
$bin="$bundle\Contents\Windows"
$exe="dist\SmoothPan-2027-0.8.1-Setup.exe"
if(!$PackageOnly){
    dotnet run --project Tests -c Release
    if($LASTEXITCODE){throw "Tests failed"}
    dotnet build SmoothPan -c Release "-p:AutoCADPath=$AutoCADPath"
    if($LASTEXITCODE){throw "Build failed"}
    New-Item $bin -ItemType Directory -Force | Out-Null
    Copy-Item "SmoothPan\bin\Release\net10.0-windows\$dll" $bin
}
Copy-Item PackageContents.xml $bundle
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ "/out:$exe" "/resource:$bin\$dll,$dll" /resource:PackageContents.xml,PackageContents.xml Installer\Setup.cs
if($LASTEXITCODE){throw "Installer compilation failed"}
$p=Start-Process $exe -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
if($p.ExitCode -ne 0){throw "Installer self-test failed: $($p.ExitCode)"}
Write-Host "Installer checks passed"
Compress-Archive $bundle dist\SmoothPan-2027-0.8.1-Manual.zip -Force
Get-FileHash $exe,dist\SmoothPan-2027-0.8.1-Manual.zip | ForEach-Object { $_.Hash+"  "+(Split-Path $_.Path -Leaf) } | Set-Content dist\SHA256SUMS.txt -Encoding ascii
