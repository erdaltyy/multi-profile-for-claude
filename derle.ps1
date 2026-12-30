# Windows'un kendi C# derleyicisiyle derler, ek kurulum gerekmez.
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$fw  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$src = Join-Path $PSScriptRoot 'src'
$ref = @("$fw\WPF\PresentationFramework.dll", "$fw\WPF\PresentationCore.dll", "$fw\WPF\WindowsBase.dll", "$fw\WPF\UIAutomationClient.dll", "$fw\WPF\UIAutomationTypes.dll",
         'System.Xaml.dll', 'System.Web.Extensions.dll', 'Microsoft.VisualBasic.dll',
         'System.Windows.Forms.dll', 'System.Drawing.dll', 'System.Management.dll',
         # Mağaza sürümünün başlangıç ayarı için, hepsi Windows'la gelir
         "$env:WINDIR\System32\WinMetadata\Windows.ApplicationModel.winmd", "$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd", "$fw\System.Runtime.dll", "$fw\System.Runtime.InteropServices.WindowsRuntime.dll") | ForEach-Object { "/r:$_" }
$common = @('/nologo', '/codepage:65001', '/optimize+', '/platform:x64', "/res:$src\MainWindow.xaml,MainWindow.xaml") + $ref
$kod = 'Lang','Core','Tray','Setup','MenuUsage','Plans','Alerts','Package','Tiles','Hotkeys','App' | ForEach-Object { "$src\$_.cs" }

if ($Test) {
    $tmp = Join-Path ([IO.Path]::GetTempPath()) "claude-profilleri-test-$PID"
    New-Item -ItemType Directory -Force $tmp | Out-Null
    & "$fw\csc.exe" /nologo /codepage:65001 "/out:$tmp\claude.exe" "$src\FakeClaude.cs"
    & "$fw\csc.exe" @common /target:exe /main:ClaudeProfilleri.Tests "/out:$tmp\tests.exe" @kod "$src\Installer.cs" "$src\Tests.cs"
    if ($LASTEXITCODE) { throw 'Test derlenemedi' }
    [Console]::OutputEncoding = [Text.Encoding]::UTF8
    & "$tmp\tests.exe" "$tmp\run" "$tmp\claude.exe" "$tmp\ekran.png"
    "Ekran görüntüsü: $tmp\ekran.png"
} else {
    # Portable: uygulamanın kendisi. Setup: aynı uygulamayı içinde taşıyan kurulum programı.
    $out = Join-Path $PSScriptRoot 'cikti'
    New-Item -ItemType Directory -Force $out | Out-Null
    $app = "$out\MultiProfileForClaude-Portable.exe"
    & "$fw\csc.exe" @common /target:winexe "/win32icon:$src\simge.ico" /main:ClaudeProfilleri.Program "/out:$app" @kod
    if ($LASTEXITCODE) { throw 'Derlenemedi' }
    & "$fw\csc.exe" @common /target:winexe "/win32icon:$src\simge.ico" "/res:$app,app.exe" /main:ClaudeProfilleri.Installer "/out:$out\MultiProfileForClaude-Setup.exe" @kod "$src\Installer.cs"
    if ($LASTEXITCODE) { throw 'Kurulum derlenemedi' }
    Get-ChildItem $out -Filter *.exe | Select-Object Name, Length
}
