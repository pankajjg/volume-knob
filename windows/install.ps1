# Builds Volume Knob on this PC and opens it. It uses only what Windows 11 already has.
# Usage: powershell -ExecutionPolicy Bypass -File install.ps1
$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Version.Build -lt 22621) { throw 'Volume Knob needs Windows 11, version 22H2 or newer.' }

$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$folder = "$env:LOCALAPPDATA\Programs\Volume Knob"
$exe = "$folder\Volume Knob.exe"
$new = "$folder\new.exe"
New-Item -ItemType Directory -Force $folder | Out-Null

'Building...'
$parts = 'PresentationFramework', 'PresentationCore', 'WindowsBase', 'UIAutomationProvider', 'UIAutomationTypes' | ForEach-Object { "/reference:$net\WPF\$_.dll" }
$sounds = 1..5 | ForEach-Object { "/resource:$PSScriptRoot\..\Sounds\tick-$_.wav,tick-$_.wav" }
& "$net\csc.exe" /nologo /optimize /target:winexe "/win32manifest:$PSScriptRoot\app.manifest" "/out:$new" "/reference:$net\System.Xaml.dll" $parts $sounds "$PSScriptRoot\*.cs"
if ($LASTEXITCODE) { throw 'The build did not work.' }

Get-Process 'Volume Knob' -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | ForEach-Object { $_ | Stop-Process -Force; $_.WaitForExit() }
Move-Item -Force $new $exe

$link = (New-Object -ComObject WScript.Shell).CreateShortcut("$([Environment]::GetFolderPath('Programs'))\Volume Knob.lnk")
$link.TargetPath = $exe
$link.Save()

try { $app = Start-Process $exe -PassThru; Start-Sleep 2 } catch { $app = $null }
if (-not $app -or $app.HasExited) { throw "Windows did not let the app open. If Smart App Control is on, it blocks apps that are not signed. The app is here: $exe" }
"Done. The knob is on your desktop, at the top right. You can also find it in the Start menu: Volume Knob"
