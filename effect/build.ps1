# Builds effect.dll with the C++ tools that come with Visual Studio.
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -property installationPath
    cmd /c "`"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul && cl /nologo /std:c++17 /EHsc /O2 /MT /W3 /WX /Brepro /LD effect.cpp effect.def ole32.lib /link /Brepro"
    if ($LASTEXITCODE) { throw 'The effect did not compile.' }
    # /Brepro: the same source gives the same file, so users are asked to repair only when the effect really changed.
    "effect.dll $((Get-FileHash effect.dll).Hash)"
} finally { Pop-Location }
