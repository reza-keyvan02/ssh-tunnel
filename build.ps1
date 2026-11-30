param([switch]$Harness)
$ErrorActionPreference = "Stop"
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs = "/r:System.Security.dll", "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll", "/r:System.Core.dll"
Set-Location $PSScriptRoot

& $csc /nologo /nowarn:649 /target:winexe /optimize+ /out:SshTunnel.exe /win32manifest:src\app.manifest @refs src\SshTunnel.cs
if ($LASTEXITCODE) { exit $LASTEXITCODE }

if ($Harness) {
    New-Item -ItemType Directory -Force test\out | Out-Null
    & $csc /nologo /nowarn:649 /target:winexe /main:Harness /out:test\out\Harness.exe @refs src\SshTunnel.cs test\Harness.cs
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}

if (-not (Test-Path sing-box.exe)) {
    $version = "1.14.6"
    $zip = Join-Path $env:TEMP "sing-box-$version.zip"
    Invoke-WebRequest "https://github.com/SagerNet/sing-box/releases/download/v$version/sing-box-$version-windows-amd64.zip" -OutFile $zip
    $dir = Join-Path $env:TEMP "sing-box-$version"
    Expand-Archive $zip $dir -Force
    Copy-Item "$dir\sing-box-$version-windows-amd64\sing-box.exe" .
}
