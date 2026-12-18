# Encodes the badge artwork (launcher/assets/DiRT1VR.png, 1254 px, transparent) as the launcher's
# multi-resolution Windows icon (PNG-backed ICO, 16-256 px, as DiRT2VR, DiRT3VR and GRID2VR) and the
# 512 px logo the launcher windows show.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assets = Join-Path (Split-Path $PSScriptRoot -Parent) 'launcher\assets'
$source = [Drawing.Image]::FromFile((Join-Path $assets 'DiRT1VR.png'))
function Resize-Badge([int]$size) {
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.DrawImage($source, 0, 0, $size, $size)
    } finally { $graphics.Dispose() }
    $bitmap
}
try {
    $logo = Resize-Badge 512
    try { $logo.Save((Join-Path $assets 'DiRT1VR-logo.png'), [Drawing.Imaging.ImageFormat]::Png) } finally { $logo.Dispose() }

    $images = foreach ($size in @(16, 24, 32, 48, 64, 128, 256)) {
        $bitmap = Resize-Badge $size
        $stream = [IO.MemoryStream]::new()
        try {
            $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
            [pscustomobject]@{ Size = $size; Bytes = $stream.ToArray() }
        } finally { $stream.Dispose(); $bitmap.Dispose() }
    }
    $file = [IO.File]::Create((Join-Path $assets 'DiRT1VR.ico'))
    $writer = [IO.BinaryWriter]::new($file)
    try {
        $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$images.Count)
        $offset = 6 + 16 * $images.Count
        foreach ($entry in $images) {
            $dimension = [byte]($entry.Size % 256)
            $writer.Write($dimension); $writer.Write($dimension)
            $writer.Write([byte]0); $writer.Write([byte]0)
            $writer.Write([uint16]1); $writer.Write([uint16]32)
            $writer.Write([uint32]$entry.Bytes.Length); $writer.Write([uint32]$offset)
            $offset += $entry.Bytes.Length
        }
        foreach ($entry in $images) { $writer.Write([byte[]]$entry.Bytes) }
    } finally { $writer.Dispose(); $file.Dispose() }
} finally { $source.Dispose() }
