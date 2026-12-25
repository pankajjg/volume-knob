# Builds the checks and runs them. Usage: powershell -ExecutionPolicy Bypass -File check.ps1 quick|live|sound
param([string]$what = 'quick')
$ErrorActionPreference = 'Stop'
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out = "$PSScriptRoot\out"
New-Item -ItemType Directory -Force $out | Out-Null
$code = Split-Path $PSScriptRoot
$parts = 'PresentationFramework', 'PresentationCore', 'WindowsBase', 'UIAutomationProvider', 'UIAutomationTypes' | ForEach-Object { "/reference:$net\WPF\$_.dll" }
$sounds = 1..5 | ForEach-Object { "/resource:$code\..\Sounds\tick-$_.wav,tick-$_.wav" }
& "$net\csc.exe" /nologo /optimize /main:Checks "/win32manifest:$code\app.manifest" "/out:$out\Checks-$what.exe" "/reference:$net\System.Xaml.dll" $parts $sounds "$code\*.cs" "$PSScriptRoot\*.cs"
if ($LASTEXITCODE) { throw 'The build did not work.' }
Push-Location $out
& ".\Checks-$what.exe" $what
$wrong = $LASTEXITCODE
Pop-Location
exit $wrong
