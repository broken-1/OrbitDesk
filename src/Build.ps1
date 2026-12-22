param([string]$OutDir=$PSScriptRoot)
$ErrorActionPreference='Stop'
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler=Join-Path $framework 'csc.exe'
$refs=@('PresentationCore','PresentationFramework','WindowsBase','UIAutomationClient','UIAutomationTypes') | ForEach-Object { '/reference:'+(Join-Path $framework "WPF\$_.dll") }
$files=@('Version.cs','App.cs','Display.cs','Monitor.cs','ConversationNavigation.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
$options=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/r:System.Xaml.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll')
foreach($icon in @('Codex.png','Antigravity.png')) {
    $options+='/resource:'+(Join-Path $PSScriptRoot $icon)+','+$icon
}
    $options+='/target:winexe'
    $options+='/win32icon:'+(Join-Path $PSScriptRoot 'Orbit.ico')
    $exe=Join-Path $OutDir 'OrbitDesk.exe'
& $compiler @options @refs "/out:$exe" @files
if($LASTEXITCODE -ne 0){ throw 'Compilation failed' }
