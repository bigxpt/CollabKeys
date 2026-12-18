# CollabKeys 0.7.12 - build on Windows PowerShell 5.1; no downloads or elevation.
[CmdletBinding()]
param([switch]$Installer, [switch]$Run, [string]$InnoCompiler)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$compiler = @("$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe", "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe") | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $compiler) { throw 'Windows .NET Framework 4.x C# compiler not found.' }
$exe = Join-Path $dist 'CollabKeys.exe'
if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -ErrorAction Stop }
$wpf = Join-Path (Split-Path -Parent $compiler) 'WPF'
$uia = Join-Path $wpf 'UIAutomationClient.dll'
$uiatypes = Join-Path $wpf 'UIAutomationTypes.dll'
$winbase = Join-Path $wpf 'WindowsBase.dll'
foreach ($ref in @($uia,$uiatypes,$winbase)) { if (-not (Test-Path -LiteralPath $ref)) { throw "Missing .NET Framework assembly: $ref" } }
$cs = Join-Path $root 'CollabKeys.cs'
$ico = Join-Path $root 'CollabKeys.ico'
& $compiler /nologo /target:winexe /optimize+ /platform:anycpu /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "/reference:$uia" "/reference:$uiatypes" "/reference:$winbase" "/win32icon:$ico" "/out:$exe" $cs
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'C# compilation failed. See compiler output.' }
Write-Host "Built application: $exe"
if ($Installer) {
    if (-not $InnoCompiler) {
        $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
        if ($cmd) { $InnoCompiler = $cmd.Source }
    }
    if (-not $InnoCompiler) {
        $roots = @(${env:ProgramFiles(x86)}, $env:ProgramFiles, "$env:LOCALAPPDATA\Programs") | Where-Object { $_ }
        $InnoCompiler = @(foreach ($r in $roots) { foreach ($v in @('Inno Setup 7','Inno Setup 6')) { Join-Path (Join-Path $r $v) 'ISCC.exe' } }) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    }
    if (-not $InnoCompiler -or -not (Test-Path -LiteralPath $InnoCompiler -PathType Leaf)) { throw 'App built, but Inno Setup 6 or 7 was not found. Install it from https://jrsoftware.org/isdl.php or supply -InnoCompiler with the path to ISCC.exe.' }
    & $InnoCompiler (Join-Path $root 'CollabKeys.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
    $setup = Join-Path $dist 'CollabKeys-Setup-0.7.12.exe'
    if (-not (Test-Path -LiteralPath $setup -PathType Leaf)) { throw 'Expected setup executable not found.' }
    Write-Host "Built installer: $setup"
    Get-FileHash -Algorithm SHA256 $setup | Format-List
}
if ($Run) { Start-Process -FilePath $exe }
