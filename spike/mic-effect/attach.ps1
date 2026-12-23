# THROWAWAY TEST. Attaches or removes the effect on the cable's microphone side.
param([ValidateSet('on', 'off')][string]$Mode)
$ErrorActionPreference = 'Stop'
$id = '{5B0E6B0B-6F0B-4C52-9E61-7F6C1D2A9A11}'
$dir = 'C:\ProgramData\MemeBoardSpike'
$slot = '{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},7'
$modes = '{d3993a3f-99c2-4402-b5ec-a92a0367664b},7'
$classes = "HKLM:\SOFTWARE\Classes\CLSID\$id", "HKLM:\SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\$id"
$mic = Get-PnpDevice -Class AudioEndpoint | Where-Object { $_.FriendlyName -like 'CABLE Output*' -and $_.Status -eq 'OK' } | Select-Object -First 1
$guid = $mic.InstanceId -replace '.*\}\.', ''
$fx = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\$guid\FxProperties"
"Microphone $($mic.FriendlyName) $guid"
Stop-Service audiosrv, AudioEndpointBuilder -Force
if ($Mode -eq 'on') {
  New-Item $dir -ItemType Directory -Force | Out-Null
  [IO.File]::WriteAllBytes("$dir\shared.bin", (New-Object byte[] (8 + 4 * 96000)))
  icacls $dir /grant '*S-1-5-19:(OI)(CI)M' /T | Out-Null   # Windows' sound engine runs as Local Service
  Copy-Item effect.dll 'C:\Program Files\MemeBoardSpike.dll' -Force
  New-Item "$($classes[0])\InprocServer32" -Force -Value 'C:\Program Files\MemeBoardSpike.dll' | Out-Null
  Set-ItemProperty "$($classes[0])\InprocServer32" ThreadingModel Both
  New-Item $classes[1] -Force | Out-Null
  Set-ItemProperty $classes[1] FriendlyName 'MemeBoard test effect'
  Set-ItemProperty $classes[1] Copyright 'MemeBoard'
  $numbers = @{ MajorVersion = 1; MinorVersion = 0; Flags = 15; MinInputConnections = 1; MaxInputConnections = 1; MinOutputConnections = 1; MaxOutputConnections = 1; MaxInstances = -1; NumAPOInterfaces = 1 }
  foreach ($n in $numbers.Keys) { New-ItemProperty $classes[1] $n -PropertyType DWord -Value $numbers[$n] -Force | Out-Null }
  Set-ItemProperty $classes[1] APOInterface0 '{FD7F2B29-24D0-4b5c-B177-592C39F9CA10}'
  if (-not (Test-Path $fx)) { New-Item $fx | Out-Null }
  New-ItemProperty $fx $slot -PropertyType String -Value $id -Force | Out-Null
  New-ItemProperty $fx $modes -PropertyType MultiString -Value '{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}' -Force | Out-Null
} else {
  Remove-ItemProperty $fx $slot, $modes
  Remove-Item $classes -Recurse
}
Start-Service AudioEndpointBuilder, audiosrv
Start-Sleep 2
"Effect is $Mode. Windows' sound-protection setting: " + ((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Audio').DisableProtectedAudioDG ?? 'unchanged (default)')
