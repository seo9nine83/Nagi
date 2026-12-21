# Builds ThemeSmoke.cs into Playnite's folder and runs it on a theme. Windows PowerShell only.
param([Parameter(Mandatory)][string]$Theme, [Parameter(Mandatory)][string]$Playnite)
$ErrorActionPreference = 'Stop'
$Theme = (Resolve-Path $Theme).Path
$Playnite = (Resolve-Path $Playnite).Path
$exe = Join-Path $Playnite 'ThemeSmoke.exe'
if (Test-Path $exe) { Remove-Item $exe }
Add-Type -Path (Join-Path $PSScriptRoot 'ThemeSmoke.cs') -OutputAssembly $exe -OutputType ConsoleApplication `
    -ReferencedAssemblies PresentationFramework, PresentationCore, WindowsBase, System.Xaml, System.Xml, System.Core
Copy-Item (Join-Path $Playnite 'Playnite.FullscreenApp.exe.config') "$exe.config" -Force -ErrorAction SilentlyContinue
& $exe $Theme | Out-Host
exit $LASTEXITCODE
