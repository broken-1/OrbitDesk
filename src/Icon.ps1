using namespace System.Windows.Media
using namespace System.Windows.Media.Imaging
using namespace System.Windows
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('PresentationCore','PresentationFramework','WindowsBase') | ForEach-Object { '/reference:'+(Join-Path $framework "WPF\$_.dll") }
$files=@('App.cs','Display.cs','Monitor.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
$library=Join-Path $env:TEMP ([IO.Path]::GetRandomFileName()+'.dll')
try {
    & "$framework\csc.exe" /nologo /target:library /define:ICON /codepage:65001 /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll @refs "/out:$library" @files
    if($LASTEXITCODE -ne 0) { throw 'Icon renderer compilation failed' }
    $assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($library))
    $renderer=$assembly.GetType('Orbit.Display').GetMethod('IconVisual')
} finally {
    if(Test-Path -LiteralPath $library) { Remove-Item -LiteralPath $library }
}
function Render([int]$size) {
    $visual=$renderer.Invoke($null,@($size))
    $scale=$size/164
    $visual.Transform=[ScaleTransform]::new($scale,$scale)
    $bitmap=[RenderTargetBitmap]::new($size,$size,96,96,[PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder=[PngBitmapEncoder]::new()
    $encoder.Frames.Add([BitmapFrame]::Create($bitmap))
    $stream=[IO.MemoryStream]::new()
    $encoder.Save($stream)
    return ,$stream.ToArray()
}
$sizes=16,20,24,32,40,48,64,96,128,256
$writer=[IO.BinaryWriter]::new([IO.MemoryStream]::new())
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
$frames=foreach($size in $sizes) {
    $frame=Render $size
    $writer.Write([byte]($size%256))
    $writer.Write([byte]($size%256))
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write($frame.Length)
    $writer.Write($offset)
    $offset+=$frame.Length
    ,$frame
}
foreach($frame in $frames) { $writer.Write($frame) }
[IO.File]::WriteAllBytes("$PSScriptRoot\Orbit.ico",$writer.BaseStream.ToArray())
$writer.Dispose()
