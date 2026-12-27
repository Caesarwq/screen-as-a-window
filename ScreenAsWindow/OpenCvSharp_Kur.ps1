# OpenCvSharp 4.11 paketlerini resmi nuget.org adresinden indirir ve Assets/Plugins icine koyar.
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.IO.Compression.FileSystem

$plug = Join-Path $PSScriptRoot "Assets\Plugins"
$tmp  = Join-Path $env:TEMP ("ocs_" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmp, "$plug\OpenCvSharp", "$plug\x86_64" | Out-Null

function Get-Package($id, $ver) {
    $l = $id.ToLower()
    Write-Host "Indiriliyor: $id $ver"
    $zip = Join-Path $tmp "$l.zip"
    Invoke-WebRequest -UseBasicParsing -Uri "https://api.nuget.org/v3-flatcontainer/$l/$ver/$l.$ver.nupkg" -OutFile $zip
    $dir = Join-Path $tmp $l
    [System.IO.Compression.ZipFile]::ExtractToDirectory($zip, $dir)
    return $dir
}

$a = Get-Package "OpenCvSharp4" "4.11.0.20250507"
$b = Get-Package "OpenCvSharp4.runtime.win" "4.11.0.20250507"
$c = Get-Package "System.Runtime.CompilerServices.Unsafe" "6.1.2"

Copy-Item "$a\lib\netstandard2.1\OpenCvSharp.dll" "$plug\OpenCvSharp" -Force
Copy-Item "$c\lib\netstandard2.0\System.Runtime.CompilerServices.Unsafe.dll" "$plug\OpenCvSharp" -Force
Copy-Item "$b\runtimes\win-x64\native\*.dll" "$plug\x86_64" -Force

Write-Host ""
Write-Host "TAMAM. Kopyalanan dosyalar:" -ForegroundColor Green
Get-ChildItem $plug -Recurse -Filter *.dll | ForEach-Object { Write-Host "  $($_.Name)  $([math]::Round($_.Length/1MB,1)) MB" }
