# Compila EspacioDisco.exe con el compilador de C# incluido en Windows (.NET Framework 4.x)
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
Set-Location $PSScriptRoot
$iconArg = @()
if (Test-Path "$PSScriptRoot\disco.ico") { $iconArg = @("/win32icon:$PSScriptRoot\disco.ico") }
& $csc /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll `
    @iconArg /out:EspacioDisco.exe Program.cs
if ($LASTEXITCODE -eq 0) { Write-Host "OK: EspacioDisco.exe creado" } else { Write-Host "Error de compilación" }
