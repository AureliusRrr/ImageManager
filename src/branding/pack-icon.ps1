# Optional packaging step for the transparent master. The normal build uses the checked-in ICO.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$src = [Drawing.Bitmap]::FromFile((Join-Path $PSScriptRoot 'FrameShelf-studio.png'))
$sizes = 16,20,24,32,40,48,64,256
$output = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($output)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $output.SetLength(6 + 16 * $sizes.Count)
    foreach ($size in $sizes) {
        $image = [Drawing.Bitmap]::new($size, $size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $draw = [Drawing.Graphics]::FromImage($image)
        try {
            $draw.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $draw.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $draw.DrawImage($src, 0, 0, $size, $size)
            $offset = $output.Length
            $entry = $output.Position
            $output.Position = $offset
            if ($size -eq 256) {
                $png = [IO.MemoryStream]::new()
                try { $image.Save($png, [Drawing.Imaging.ImageFormat]::Png); $writer.Write($png.ToArray()) }
                finally { $png.Dispose() }
            } else {
                # Windows and Inno Setup use 32-bit bottom-up DIBs with a separate AND mask.
                foreach ($value in (40, $size, (2 * $size), 0x00200001, 0, (4 * $size * $size), 0, 0, 0, 0)) {
                    $writer.Write([int]$value)
                }
                $stride = [int]([Math]::Ceiling($size / 32) * 4)
                $mask = [byte[]]::new($size * $stride)
                for ($y = 0; $y -lt $size; $y++) {
                    for ($x = 0; $x -lt $size; $x++) {
                        $pixel = $image.GetPixel($x, $size - 1 - $y)
                        $writer.Write($pixel.ToArgb())
                        if (!$pixel.A) {
                            $i = $y * $stride + ($x -shr 3)
                            $mask[$i] = $mask[$i] -bor (128 -shr ($x % 8))
                        }
                    }
                }
                $writer.Write($mask)
            }
            $output.Position = $entry
            $writer.Write([byte]($size % 256))
            $writer.Write([byte]($size % 256))
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([int]($output.Length - $offset))
            $writer.Write([int]$offset)
        } finally { $draw.Dispose(); $image.Dispose() }
    }
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'FrameShelf-studio.ico'), $output.ToArray())
} finally { $writer.Dispose(); $output.Dispose(); $src.Dispose() }
