param([string]$OutputDirectory=(Join-Path $PSScriptRoot '..\source\Assets'))
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
$airmirrorOut=[IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force $airmirrorOut | Out-Null
$airmirrorDrawing=@'
<DrawingGroup xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
 <GeometryDrawing Geometry="M62,8 L194,8 Q248,8 248,62 L248,194 Q248,248 194,248 L62,248 Q8,248 8,194 L8,62 Q8,8 62,8 Z"><GeometryDrawing.Brush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="#417CFF"/><GradientStop Color="#2147B6" Offset="1"/></LinearGradientBrush></GeometryDrawing.Brush></GeometryDrawing>
 <GeometryDrawing Brush="#152A66" Geometry="M56,61 L178,61 Q191,61 191,74 L191,154 Q191,167 178,167 L56,167 Q43,167 43,154 L43,74 Q43,61 56,61 Z"><GeometryDrawing.Pen><Pen Brush="#F3F8FF" Thickness="10"/></GeometryDrawing.Pen></GeometryDrawing>
 <GeometryDrawing Geometry="M112,170 L112,190 M86,190 L138,190"><GeometryDrawing.Pen><Pen Brush="#F3F8FF" Thickness="10" StartLineCap="Round" EndLineCap="Round"/></GeometryDrawing.Pen></GeometryDrawing>
 <GeometryDrawing Brush="#10233F" Geometry="M166,102 L198,102 Q213,102 213,117 L213,195 Q213,210 198,210 L166,210 Q151,210 151,195 L151,117 Q151,102 166,102 Z"><GeometryDrawing.Pen><Pen Brush="#8CE8CD" Thickness="8"/></GeometryDrawing.Pen></GeometryDrawing>
 <GeometryDrawing Geometry="M172,116 L192,116 M176,196 L188,196"><GeometryDrawing.Pen><Pen Brush="#8CE8CD" Thickness="5" StartLineCap="Round" EndLineCap="Round"/></GeometryDrawing.Pen></GeometryDrawing>
 <GeometryDrawing Geometry="M71,118 L88,101 M71,118 L85,118 M71,118 L71,104"><GeometryDrawing.Pen><Pen Brush="#8CE8CD" Thickness="7" StartLineCap="Round" EndLineCap="Round" LineJoin="Round"/></GeometryDrawing.Pen></GeometryDrawing>
</DrawingGroup>
'@
$airmirrorGroup=[Windows.Markup.XamlReader]::Parse($airmirrorDrawing)
$airmirrorFrames=@()
foreach($airmirrorSize in @(16,24,32,48,64,128,256,512)) {
 $airmirrorVisual=[Windows.Media.DrawingVisual]::new()
 $airmirrorContext=$airmirrorVisual.RenderOpen()
 $airmirrorContext.PushTransform([Windows.Media.ScaleTransform]::new($airmirrorSize/256.0,$airmirrorSize/256.0))
 $airmirrorContext.DrawDrawing($airmirrorGroup); $airmirrorContext.Pop(); $airmirrorContext.Close()
 $airmirrorBitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($airmirrorSize,$airmirrorSize,96,96,[Windows.Media.PixelFormats]::Pbgra32)
 $airmirrorBitmap.Render($airmirrorVisual)
 $airmirrorPng=[Windows.Media.Imaging.PngBitmapEncoder]::new(); $airmirrorPng.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($airmirrorBitmap))
 $airmirrorStream=[IO.MemoryStream]::new();$airmirrorPng.Save($airmirrorStream)
 if($airmirrorSize -eq 512){[IO.File]::WriteAllBytes((Join-Path $airmirrorOut 'AirMirror.png'),$airmirrorStream.ToArray())}
 else{$airmirrorFrames+=@{Size=$airmirrorSize;Bytes=$airmirrorStream.ToArray()}}
 $airmirrorStream.Dispose()
}
$airmirrorIco=[IO.File]::Create((Join-Path $airmirrorOut 'AirMirror.ico'))
$airmirrorWriter=[IO.BinaryWriter]::new($airmirrorIco)
try {
 $airmirrorWriter.Write([uint16]0);$airmirrorWriter.Write([uint16]1);$airmirrorWriter.Write([uint16]$airmirrorFrames.Count)
 $airmirrorOffset=6+16*$airmirrorFrames.Count
 foreach($airmirrorFrame in $airmirrorFrames){$airmirrorByteSize=if($airmirrorFrame.Size -eq 256){0}else{$airmirrorFrame.Size};$airmirrorWriter.Write([byte]$airmirrorByteSize);$airmirrorWriter.Write([byte]$airmirrorByteSize);$airmirrorWriter.Write([byte]0);$airmirrorWriter.Write([byte]0);$airmirrorWriter.Write([uint16]1);$airmirrorWriter.Write([uint16]32);$airmirrorWriter.Write([uint32]$airmirrorFrame.Bytes.Length);$airmirrorWriter.Write([uint32]$airmirrorOffset);$airmirrorOffset+=$airmirrorFrame.Bytes.Length}
 foreach($airmirrorFrame in $airmirrorFrames){$airmirrorWriter.Write([byte[]]$airmirrorFrame.Bytes)}
} finally {$airmirrorWriter.Dispose();$airmirrorIco.Dispose()}
