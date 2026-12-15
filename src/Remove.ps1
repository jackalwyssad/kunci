$ErrorActionPreference = 'Stop'
try {
    $parent = Get-Process -Id ([int]$env:KunciPid) -ErrorAction SilentlyContinue
    if ($parent -and !$parent.WaitForExit(15000)) { throw 'Kunci is still running.' }
    $catalog = 'HKCU:\Software\Kunci.Desktop\Locked'
    $uninstall = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Kunci.Desktop'
    $menu = 'HKCU:\Software\Classes\Directory\shell\Kunci.Folder'
    if ((Test-Path -LiteralPath $catalog) -and (Get-Item -LiteralPath $catalog).ValueCount -gt 0) {
        throw 'Some folders are still locked.'
    }
    if ((Get-FileHash -LiteralPath $env:KunciFile -Algorithm SHA256).Hash -ne $env:KunciHash) {
        throw 'The application file has changed.'
    }
    $entry = Get-ItemProperty -LiteralPath $uninstall -ErrorAction SilentlyContinue
    if ($entry -and ($entry.Owner -ne 'Kunci.Desktop' -or $entry.UninstallString -ne $env:KunciCommand)) {
        throw 'The application location has changed.'
    }
    if ($env:KunciMenu -eq 'yes' -and (Test-Path -LiteralPath $menu)) {
        $item = Get-ItemProperty -LiteralPath $menu
        $command = (Get-Item -LiteralPath ($menu + '\command')).GetValue('')
        if ($item.KunciOwner -ne 'Kunci.Desktop.1' -or $command -ne ('"' + $env:KunciFile + '" --folder "%1"')) {
            throw 'The menu command has changed.'
        }
        Remove-Item -LiteralPath ($menu + '\command')
        Remove-Item -LiteralPath $menu
    }
    $type = 'HKCU:\Software\Classes\Kunci.Portable.1'
    $extension = 'HKCU:\Software\Classes\.kunci'
    $handler = Get-Item -LiteralPath ($type + '\shell\open\command') -ErrorAction SilentlyContinue
    if ($handler -and $handler.GetValue('') -eq ('"' + $env:KunciFile + '" --open "%1"') -and
        (Get-Item -LiteralPath $type).GetValue('KunciOwner') -eq 'Kunci.Desktop.1') {
        $mapping = Get-Item -LiteralPath $extension -ErrorAction SilentlyContinue
        if ($mapping -and $mapping.GetValue('') -eq 'Kunci.Portable.1') {
            $writable = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Classes\.kunci', $true)
            try { $writable.DeleteValue('', $false) } finally { $writable.Dispose() }
            if ($mapping.ValueCount -eq 0 -and $mapping.SubKeyCount -eq 0) { Remove-Item -LiteralPath $extension }
        }
        foreach ($suffix in '\shell\open\command','\shell\open','\shell','\DefaultIcon','') {
            $owned = Get-Item -LiteralPath ($type + $suffix) -ErrorAction SilentlyContinue
            if ($owned -and $owned.SubKeyCount -eq 0) { Remove-Item -LiteralPath ($type + $suffix) }
        }
    }
    $installDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\Kunci'
    $managed = $entry -and $entry.SetupHash -eq $env:KunciHash -and
        $env:KunciFile -eq (Join-Path $installDir 'Kunci.exe')
    if ($managed) {
        $shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Kunci.lnk'
        if (Test-Path -LiteralPath $shortcut -PathType Leaf) {
            $link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
            if ($link.TargetPath -eq $env:KunciFile -and $link.Description -eq 'Launch Kunci' -and !$link.Arguments) {
                Remove-Item -LiteralPath $shortcut
            }
        }
        if ($entry.SetupPackage) {
            Get-AppxPackage -Name Kunci.ExplorerMenu | Where-Object {
                $_.PackageFamilyName -eq 'Kunci.ExplorerMenu_s5w8659p53q30' -and $_.PackageFullName -eq $entry.SetupPackage
            } | Remove-AppxPackage
        }
    }
    Remove-Item -LiteralPath $env:KunciFile
    if ($managed -and [IO.Directory]::GetFileSystemEntries($installDir).Length -eq 0) {
        [IO.Directory]::Delete($installDir, $false)
    }
    if ($entry) { Remove-Item -LiteralPath $uninstall }
    if (Test-Path -LiteralPath $catalog) { Remove-Item -LiteralPath $catalog }
} catch {
    Add-Type -AssemblyName PresentationFramework
    [System.Windows.MessageBox]::Show(('Kunci could not finish uninstalling. ' + $_.Exception.Message), 'Kunci')
}
