param([switch]$Test)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path '.build' | Out-Null
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    $common = @('/nologo','/codepage:65001','/platform:x64','/optimize+',"/lib:$framework\WPF",
      '/r:PresentationCore.dll','/r:PresentationFramework.dll','/r:WindowsBase.dll','/r:System.Xaml.dll')
    $core = @('src\Crypto.cs','src\Local.cs','src\Index.cs','src\Vault.cs')
    & $compiler @common /out:.build\Icon.exe src\Icon.cs
    if ($LASTEXITCODE) { throw 'Icon compiler failed.' }
    & '.\.build\Icon.exe'
    if ($LASTEXITCODE) { throw 'Could not create icon.' }
    $app = @('src\App.cs','src\Picker.cs','src\ExplorerMenu.cs','src\Installation.cs','/r:System.Security.dll',
       '/resource:src\Remove.ps1,Remove.ps1','/resource:src\App.xaml,App.xaml','/resource:src\Folder.xaml,Folder.xaml',
       '/resource:.build\Kunci.ico,Kunci.ico','/win32icon:.build\Kunci.ico','/win32manifest:src\Kunci.manifest')
    & $compiler @common /target:winexe /out:Kunci.exe @core @app
    if ($LASTEXITCODE) { throw 'Could not compile the app.' }
    if ($Test) {
        & $compiler @common /debug /out:.build\Test.exe @core tests\Test.cs
        if ($LASTEXITCODE) { throw 'Could not compile the tests.' }
        & '.\.build\Test.exe'
        if ($LASTEXITCODE) { throw 'Tests failed.' }
        & $compiler @common /main:Kunci.Preview /out:.build\Preview.exe @core @app tests\Preview.cs
        if ($LASTEXITCODE) { throw 'Could not compile the preview.' }
        & '.\.build\Preview.exe'
        if ($LASTEXITCODE) { throw 'Preview failed.' }
        & $compiler @common /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /out:.build\ShellTest.exe @core tests\ShellTest.cs
        if ($LASTEXITCODE) { throw 'Could not compile the shortcut tests.' }
        & '.\.build\ShellTest.exe'
        if ($LASTEXITCODE) { throw 'Shortcut tests failed.' }
    }
    Get-Item -LiteralPath 'Kunci.exe' | Select-Object FullName,Length
} finally {
    Pop-Location
}
