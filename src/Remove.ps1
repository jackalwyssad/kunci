$ErrorActionPreference = 'Stop'
try {
    $parent = Get-Process -Id ([int]$env:KunciPid) -ErrorAction SilentlyContinue
    if ($parent -and !$parent.WaitForExit(15000)) { throw 'Kunci masih berjalan.' }
    $catalog = 'HKCU:\Software\Kunci.Desktop\Locked'
    $uninstall = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Kunci.Desktop'
    $menu = 'HKCU:\Software\Classes\Directory\shell\Kunci.Folder'
    if ((Test-Path -LiteralPath $catalog) -and (Get-Item -LiteralPath $catalog).ValueCount -gt 0) {
        throw 'Masih ada folder yang terkunci.'
    }
    if ((Get-FileHash -LiteralPath $env:KunciFile -Algorithm SHA256).Hash -ne $env:KunciHash) {
        throw 'Berkas aplikasi berubah.'
    }
    $entry = Get-ItemProperty -LiteralPath $uninstall -ErrorAction SilentlyContinue
    if ($entry -and ($entry.Owner -ne 'Kunci.Desktop' -or $entry.UninstallString -ne $env:KunciCommand)) {
        throw 'Lokasi aplikasi berubah.'
    }
    if ($env:KunciMenu -eq 'yes' -and (Test-Path -LiteralPath $menu)) {
        $item = Get-ItemProperty -LiteralPath $menu
        $command = (Get-Item -LiteralPath ($menu + '\command')).GetValue('')
        if ($item.KunciOwner -ne 'Kunci.Desktop.1' -or $command -ne ('"' + $env:KunciFile + '" --folder "%1"')) {
            throw 'Lokasi menu berubah.'
        }
        Remove-Item -LiteralPath ($menu + '\command')
        Remove-Item -LiteralPath $menu
    }
    Remove-Item -LiteralPath $env:KunciFile
    if ($entry) { Remove-Item -LiteralPath $uninstall }
    if (Test-Path -LiteralPath $catalog) { Remove-Item -LiteralPath $catalog }
} catch {
    Add-Type -AssemblyName PresentationFramework
    [System.Windows.MessageBox]::Show(('Penghapusan belum selesai. ' + $_.Exception.Message), 'Kunci')
}
