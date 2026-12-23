# THROWAWAY TEST. Attaches or removes the effect on the cable's microphone side.
param([ValidateSet('on', 'off')][string]$Mode, [ValidateSet(1, 2, 5, 6, 7)][int]$Number = 7)
$ErrorActionPreference = 'Stop'
$id = '{5B0E6B0B-6F0B-4C52-9E61-7F6C1D2A9A11}'
$dir = 'C:\ProgramData\MemeBoardSpike'
$slot = '{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},' + $Number
$modes = '{d3993a3f-99c2-4402-b5ec-a92a0367664b},' + $Number
$classes = "HKLM:\SOFTWARE\Classes\CLSID\$id", "HKLM:\SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\$id"
$mic = Get-PnpDevice -Class AudioEndpoint | Where-Object { $_.FriendlyName -like 'CABLE Output*' -and $_.Status -eq 'OK' } | Select-Object -First 1
$guid = $mic.InstanceId -replace '.*\}\.', ''
$fx = "SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Capture\$guid\FxProperties"
# Administrators may set values here but not create keys, so ask for exactly that.
function Open-Fx {
  $rights = [Security.AccessControl.RegistryRights]'QueryValues, SetValue'
  $k = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey($fx, [Microsoft.Win32.RegistryKeyPermissionCheck]::ReadWriteSubTree, $rights)
  if (-not $k) { throw 'This microphone has no effects key.' }
  $k
}
"Microphone $($mic.FriendlyName) $guid"
Stop-Service audiosrv, AudioEndpointBuilder -Force
if ($Mode -eq 'on') {
  New-Item $dir -ItemType Directory -Force | Out-Null
  [IO.File]::WriteAllBytes("$dir\shared.bin", (New-Object byte[] (8 + 4 * 96000)))
  icacls $dir /grant '*S-1-5-19:(OI)(CI)M' /T | Out-Null   # Windows' sound engine runs as Local Service
  if (-not (Test-Path 'C:\Program Files\MemeBoardSpike.dll')) { Copy-Item effect.dll 'C:\Program Files\MemeBoardSpike.dll' }
  New-Item "$($classes[0])\InprocServer32" -Force -Value 'C:\Program Files\MemeBoardSpike.dll' | Out-Null
  Set-ItemProperty "$($classes[0])\InprocServer32" ThreadingModel Both
  New-Item $classes[1] -Force | Out-Null
  Set-ItemProperty $classes[1] FriendlyName 'MemeBoard test effect'
  Set-ItemProperty $classes[1] Copyright 'MemeBoard'
  $numbers = @{ MajorVersion = 1; MinorVersion = 0; Flags = 15; MinInputConnections = 1; MaxInputConnections = 1; MinOutputConnections = 1; MaxOutputConnections = 1; MaxInstances = -1; NumAPOInterfaces = 1 }
  foreach ($n in $numbers.Keys) { New-ItemProperty $classes[1] $n -PropertyType DWord -Value $numbers[$n] -Force | Out-Null }
  Set-ItemProperty $classes[1] APOInterface0 '{FD7F2B29-24D0-4b5c-B177-592C39F9CA10}'
  $k = Open-Fx
  "Existing effects: $($k.GetValueNames() -join ', ')"
  $k.SetValue($slot, $id, 'String')
  if ($Number -ge 5) { $k.SetValue($modes, [string[]]@('{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}'), 'MultiString') }
  $k.Close()
} else {
  $k = Open-Fx; $k.DeleteValue($slot); if ($Number -ge 5) { $k.DeleteValue($modes) }; $k.Close()
  Remove-Item $classes -Recurse
}
Start-Service AudioEndpointBuilder, audiosrv
Start-Sleep 2
"Effect is $Mode. Windows' sound-protection setting: " + ((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Audio').DisableProtectedAudioDG ?? 'unchanged (default)')
