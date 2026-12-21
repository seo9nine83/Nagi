# Loads a fullscreen theme the way Playnite does, so a XAML error fails the build instead of Playnite's startup.
param([Parameter(Mandatory)][string]$Theme, [Parameter(Mandatory)][string]$Playnite)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Xaml
$Theme = (Resolve-Path $Theme).Path
$Playnite = (Resolve-Path $Playnite).Path
foreach ($dll in Get-ChildItem $Playnite -File | Where-Object { $_.Extension -in '.dll', '.exe' }) {
    try { [void][Reflection.Assembly]::LoadFrom($dll.FullName) } catch { }
}
$default = Join-Path $Playnite 'Themes\Fullscreen\Default'
$app = New-Object System.Windows.Application

function Read-Xaml([string]$path) {
    $context = New-Object System.Windows.Markup.ParserContext
    $context.BaseUri = New-Object Uri($path)
    $stream = [IO.File]::OpenRead($path)
    try { return [System.Windows.Markup.XamlReader]::Load($stream, $context) } finally { $stream.Dispose() }
}
function Why($e) { $x = $e.Exception; $m = @(); while ($x) { $m += $x.Message; $x = $x.InnerException }; return ($m | Select-Object -Unique) -join ' <- ' }

[xml]$list = Get-Content (Join-Path $Theme 'App.xaml') -Raw
$sources = @($list.Application.'Application.Resources'.ResourceDictionary.'ResourceDictionary.MergedDictionaries'.ResourceDictionary | ForEach-Object { $_.Source.Replace('/', '\') })

foreach ($s in $sources) {
    $p = Join-Path $default $s
    if (Test-Path $p) { try { $app.Resources.MergedDictionaries.Add((Read-Xaml $p)) } catch { Write-Host "note: default $s : $(Why $_)" } }
}

$failed = 0
$mine = @($sources | Where-Object { Test-Path (Join-Path $Theme $_) })
# Pass 1: each file on its own, with only the default theme behind it (Playnite's check before applying a theme).
foreach ($s in $mine) {
    try { [void](Read-Xaml (Join-Path $Theme $s)) } catch { $failed++; Write-Host "FAIL load alone $s : $(Why $_)" }
}
# Pass 2: the files applied in order.
$loaded = @{}
foreach ($s in $mine) {
    try { $d = Read-Xaml (Join-Path $Theme $s); $app.Resources.MergedDictionaries.Add($d); $loaded[$s] = $d } catch { $failed++; Write-Host "FAIL apply $s : $(Why $_)" }
}

# Pass 3: seal every style and build every template once, which is when references and trigger targets are resolved.
$script:warned = 0
function Test-Template($template, [string]$where) {
    try { $template.Seal(); [void]$template.LoadContent() } catch { $script:warned++; Write-Host "TEMPLATE $where : $(Why $_)" }
}
foreach ($s in $loaded.Keys) {
    foreach ($key in @($loaded[$s].Keys)) {
        try { $value = $loaded[$s][$key] } catch { $script:warned++; Write-Host "RESOURCE $s [$key] : $(Why $_)"; continue }
        if ($value -is [System.Windows.FrameworkTemplate]) { Test-Template $value "$s [$key]" }
        elseif ($value -is [System.Windows.Style]) {
            try { $value.Seal() } catch { $script:warned++; Write-Host "STYLE $s [$key] : $(Why $_)" }
            foreach ($setter in $value.Setters) { if ($setter.Value -is [System.Windows.FrameworkTemplate]) { Test-Template $setter.Value "$s [$key] template" } }
        }
    }
}
Write-Host "load failures: $failed, template problems: $script:warned"
exit ([int]($failed -gt 0))
