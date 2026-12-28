# Draw the OpenDub speech mark at multiple Windows icon sizes.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$frames = @()
foreach ($size in 16,20,24,32,40,48,64,96,128,256) {
    $bmp = [Drawing.Bitmap]::new(1024,1024)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform(4,4)
    $ink = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#241F1B'))
    $gold = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,256,256),[Drawing.ColorTranslator]::FromHtml('#FFDA8C'),[Drawing.ColorTranslator]::FromHtml('#F09147'),65)
    $box = [Drawing.Drawing2D.GraphicsPath]::new()
    $box.AddArc(4,4,108,108,180,90)
    $box.AddArc(144,4,108,108,270,90)
    $box.AddArc(144,144,108,108,0,90)
    $box.AddArc(4,144,108,108,90,90)
    $box.CloseFigure()
    $g.FillPath($ink,$box)
    $mark=[Drawing.Drawing2D.GraphicsPath]::new()
    $mark.AddLine(48,43,135,43)
    $mark.AddBezier(135,43,244,43,244,193,135,193)
    $mark.AddLine(135,193,110,193)
    $mark.AddLine(110,193,62,222)
    $mark.AddLine(62,222,68,193)
    $mark.AddLine(68,193,48,193)
    $mark.CloseFigure()
    $g.FillPath($gold,$mark)
    $pen=[Drawing.Pen]::new($ink,15)
    $pen.StartCap='Round'
    $pen.EndCap='Round'
    $x=78
    foreach($h in 11,32,45,24,8){$g.DrawLine($pen,$x,(118-$h),$x,(118+$h));$x+=24}
    $small=[Drawing.Bitmap]::new($size,$size)
    $s=[Drawing.Graphics]::FromImage($small)
    $s.InterpolationMode='HighQualityBicubic'
    $s.DrawImage($bmp,0,0,$size,$size)
    $stream=[IO.MemoryStream]::new()
    $small.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    $frames+=@([pscustomobject]@{Size=$size;Bytes=$stream.ToArray()})
    foreach($item in $s,$small,$g,$bmp,$stream,$pen,$ink,$gold,$box,$mark){$item.Dispose()}
}
$out=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\..\src\OpenDub.ico"))
try {
    $out.Write([int16]0);$out.Write([int16]1);$out.Write([int16]$frames.Count)
    $offset=6+16*$frames.Count
    foreach($frame in $frames){
        $n=[byte]($frame.Size % 256)
        $out.Write($n);$out.Write($n);$out.Write([int16]0)
        $out.Write([int16]1);$out.Write([int16]32)
        $out.Write([int]$frame.Bytes.Length);$out.Write([int]$offset)
        $offset+=$frame.Bytes.Length
    }
    foreach($frame in $frames){$out.Write([byte[]]$frame.Bytes)}
} finally {$out.Dispose()}
