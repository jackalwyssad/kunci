param(
    [string]$Zig = 'zig.exe',
    [string]$MakeAppx = 'makeappx.exe'
)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    if (!(Test-Path -LiteralPath 'Kunci.exe')) { throw 'Build Kunci.exe first with .\build.ps1' }
    $stage = Join-Path $PWD ('.build\msix-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $stage | Out-Null
    $dll = Join-Path $stage 'KunciMenu.dll'
    & $Zig cc -target x86_64-windows-gnu -shared -O2 -s -fno-exceptions -fno-rtti -o $dll menu\KunciMenu.cpp -lole32 -lshlwapi -lshell32 -ladvapi32 -luuid
    if ($LASTEXITCODE) { throw 'Could not compile the Explorer command.' }
    Copy-Item -LiteralPath 'menu\AppxManifest.xml','menu\Logo.png','Kunci.exe' -Destination $stage
    $importLib = Join-Path $stage 'KunciMenu.lib'
    if (Test-Path -LiteralPath $importLib) { Remove-Item -LiteralPath $importLib }
    & $MakeAppx pack /d $stage /p KunciMenu.msix /o
    if ($LASTEXITCODE) { throw 'Could not build KunciMenu.msix.' }
    Get-FileHash -LiteralPath 'Kunci.exe','KunciMenu.msix' -Algorithm SHA256
} finally {
    Pop-Location
}
