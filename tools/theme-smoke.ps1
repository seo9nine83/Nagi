# Builds ThemeSmoke.cs into Playnite's folder and runs it on a theme. Windows PowerShell only.
param([Parameter(Mandatory)][string]$Theme, [Parameter(Mandatory)][string]$Playnite)
$ErrorActionPreference = 'Stop'
$Theme = (Resolve-Path $Theme).Path
$Playnite = (Resolve-Path $Playnite).Path
$copy = Join-Path ([IO.Path]::GetTempPath()) ('theme-smoke-' + [Guid]::NewGuid())
Copy-Item -Recurse $Theme $copy
# HtmlTextView can't be constructed outside a running Playnite, and it would hide the rest of the details template.
$details = Join-Path $copy 'Views\GameDetails.xaml'
(Get-Content $details -Raw -Encoding UTF8) -replace '<HtmlTextView x:Name="PART_HtmlDescription"[^>]*/>', '<Border x:Name="PART_HtmlDescription" />' |
    Set-Content $details -Encoding UTF8
$Theme = $copy
$exe = Join-Path $Playnite 'ThemeSmoke.exe'
if (Test-Path $exe) { Remove-Item $exe }
# Playnite is a 32-bit program, so its assemblies only load into an x86 one.
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
$refs = @('WPF\PresentationFramework.dll', 'WPF\PresentationCore.dll', 'WPF\WindowsBase.dll', 'System.Xaml.dll', 'System.Xml.dll', 'System.Core.dll') |
    ForEach-Object { "/r:$(Join-Path $framework $_)" }
& (Join-Path $framework 'csc.exe') /nologo /platform:x86 /target:exe "/out:$exe" $refs (Join-Path $PSScriptRoot 'ThemeSmoke.cs') | Out-Host
if ($LASTEXITCODE) { throw 'ThemeSmoke did not compile' }
Copy-Item (Join-Path $Playnite 'Playnite.FullscreenApp.exe.config') "$exe.config" -Force -ErrorAction SilentlyContinue
& $exe $Theme | Out-Host
exit $LASTEXITCODE
