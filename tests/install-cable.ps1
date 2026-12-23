# For GitHub's temporary test machines only: installs VB-Cable without questions.
$ErrorActionPreference = 'Stop'
Invoke-WebRequest https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack43.zip -OutFile cable.zip
Expand-Archive cable.zip cable
$store = New-Object System.Security.Cryptography.X509Certificates.X509Store 'TrustedPublisher', 'LocalMachine'
$store.Open('ReadWrite')
Get-ChildItem cable -Filter *.cat | ForEach-Object { $c = (Get-AuthenticodeSignature $_.FullName).SignerCertificate; if ($c) { $store.Add($c) } }
$store.Close()
Start-Service audiosrv
$p = Start-Process cable/VBCABLE_Setup_x64.exe -ArgumentList '-i','-h' -PassThru
if (-not $p.WaitForExit(90000)) { $p.Kill(); throw 'VB-Cable setup did not finish.' }
foreach ($root in 'HKLM:', 'HKCU:') {
  foreach ($key in 'microphone', 'microphone\NonPackaged') {
    $path = "$root\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\$key"
    New-Item $path -Force -ErrorAction SilentlyContinue | Out-Null
    Set-ItemProperty $path Value Allow
  }
}
Restart-Service camsvc -Force -ErrorAction SilentlyContinue
Start-Sleep 5
Get-PnpDevice -Class MEDIA, AudioEndpoint | Format-Table Status, FriendlyName
