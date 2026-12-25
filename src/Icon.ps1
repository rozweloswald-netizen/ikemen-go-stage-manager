$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$stream=[IO.File]::Create((Join-Path $PSScriptRoot 'StageManager.ico'))
$writer=[IO.BinaryWriter]::new($stream)
$sizes=@(16,24,32,48,64,128,256)
$images=@()
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
foreach($size in $sizes){
    $bmp=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform($size/64,$size/64)
    $shape=[Drawing.Drawing2D.GraphicsPath]::new()
    $shape.AddArc(1,1,24,24,180,90)
    $shape.AddArc(39,1,24,24,270,90)
    $shape.AddArc(39,39,24,24,0,90)
    $shape.AddArc(1,39,24,24,90,90)
    $shape.CloseFigure()
    $base=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#182534'))
    $g.FillPath($base,$shape)
    $shape.Dispose()
    foreach($poly in @(@('#40978C',6,41,32,53,58,41,58,46,32,58,6,46),@('#50C3A5',6,31,32,43,58,31,58,36,32,48,6,36),@('#61E4BC',5,22,32,8,59,22,32,36),@('#182534',18,23,27,16,32,21,37,17,46,23))){
        $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($poly[0]))
        $points=for($i=1;$i -lt $poly.Count;$i+=2){[Drawing.Point]::new($poly[$i],$poly[$i+1])}
        $g.FillPolygon($brush,[Drawing.Point[]]$points)
        $brush.Dispose()
    }
    $base.Dispose()
    $g.Dispose()
    $png=[IO.MemoryStream]::new()
    $bmp.Save($png,[Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $images+=,($png.ToArray())
    $writer.Write([byte]($size%256))
    $writer.Write([byte]($size%256))
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]$png.Length)
    $writer.Write([uint32]$offset)
    $offset+=$png.Length
    $png.Dispose()
}
foreach($image in $images){$writer.Write([byte[]]$image)}
$writer.Dispose()
