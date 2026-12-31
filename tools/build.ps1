param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Release')

. "$PSScriptRoot\common.ps1"

Invoke-Checked { dotnet build $CoreProject -c $Configuration -nologo -v q }
Write-Host "Artemis Core built to $CoreBin"
