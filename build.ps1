param([switch]$Harness, [string]$Out = "SshTunnel.exe")
$ErrorActionPreference = "Stop"
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs = "/r:System.Security.dll", "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll", "/r:System.Core.dll"
Set-Location $PSScriptRoot
$src = Get-ChildItem src\*.cs | ForEach-Object { $_.FullName }

New-Item -ItemType Directory -Force obj | Out-Null
& $csc /nologo /out:obj\MakeIcon.exe /r:System.Drawing.dll tools\MakeIcon.cs src\Logo.cs
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& obj\MakeIcon.exe obj\app.ico

& $csc /nologo /nowarn:649 /target:winexe /optimize+ /out:$Out /win32manifest:src\app.manifest /win32icon:obj\app.ico /resource:obj\app.ico,app.ico @refs $src
if ($LASTEXITCODE) { exit $LASTEXITCODE }

if ($Harness) {
    New-Item -ItemType Directory -Force test\out | Out-Null
    & $csc /nologo /nowarn:649 /target:winexe /main:Harness /out:test\out\Harness.exe /resource:obj\app.ico,app.ico @refs $src test\Harness.cs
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
