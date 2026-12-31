param([switch]$Preview)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $csc = Join-Path $fx 'csc.exe'
    $out = Join-Path $PSScriptRoot 'dist\RealmDial-Windows-x64.exe'
    $null = New-Item -ItemType Directory -Force -Path dist

    # Use the final cell of the built-in atlas for the exe and notification area.
    Add-Type -AssemblyName System.Drawing
    $atlas = [Drawing.Bitmap]::new((Resolve-Path 'assets\cultivation.png').Path)
    $icon = [Drawing.Bitmap]::new(128,128)
    $g = [Drawing.Graphics]::FromImage($icon)
    $data = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'dist\RealmDial.ico')))
    try {
        $g.InterpolationMode = 'HighQualityBicubic'
        $cell = $atlas.Width / 4
        $rect = [Drawing.RectangleF]::new(3*$cell,2*$cell,$cell,$cell)
        $g.DrawImage($atlas,[Drawing.RectangleF]::new(0,0,128,128),$rect,[Drawing.GraphicsUnit]::Pixel)
        $icon.Save($data, [Drawing.Imaging.ImageFormat]::Png)
        $writer.Write([byte[]]@(0,0,1,0,1,0,128,128,0,0,1,0,32,0))
        $writer.Write([int]$data.Length)
        $writer.Write([int]22)
        $writer.Write($data.ToArray())
    } finally {
        $writer.Dispose()
        $data.Dispose()
        $g.Dispose()
        $icon.Dispose()
        $atlas.Dispose()
    }
    $references = @('Accessibility','System.Drawing','System.Windows.Forms','System.Web.Extensions') |
        ForEach-Object { "/reference:$_.dll" }
    $references += @('WindowsBase','UIAutomationClient','UIAutomationTypes') |
        ForEach-Object { "/reference:$fx\WPF\$_.dll" }
    $sources = (Get-ChildItem -Path src -Filter *.cs -File).FullName
    & $csc /nologo /codepage:65001 /platform:x64 /target:winexe /optimize+ /win32icon:dist\RealmDial.ico /resource:assets\cultivation.png,cultivation.png "/out:$out" @references @sources
    if ($LASTEXITCODE -ne 0) { throw 'C# compilation failed' }

    $test = if ($Preview) { '--preview' } else { '--self-test' }
    $check = Start-Process -FilePath $out -WorkingDirectory $PSScriptRoot -ArgumentList $test -PassThru -Wait -WindowStyle Hidden
    if ($check.ExitCode -ne 0) { throw "Self-test failed at check $($check.ExitCode)" }
    Write-Host "Scale and rendering checks passed. Built $out"
} finally {
    Pop-Location
}
