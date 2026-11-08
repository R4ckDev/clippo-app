[CmdletBinding()]
param(
    [string]$OutDir = (Join-Path $PSScriptRoot '..\src\Clippo.Windows\Assets')
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -and $PSVersionTable.PSVersion.Major -ge 6) { throw 'Icon rendering requires Windows and System.Drawing.' }
$OutDir = [System.IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
Add-Type -AssemblyName System.Drawing

if (-not ('ClippoIconRenderer' -as [type])) {
    $drawingDir = Split-Path -Parent ([System.Drawing.Graphics].Assembly.Location)
    $drawingReferences = @([System.Drawing.Graphics].Assembly.Location, [System.Drawing.Color].Assembly.Location) + @(Get-ChildItem -LiteralPath $drawingDir -Filter 'System.Private.Windows*.dll' | Select-Object -ExpandProperty FullName)
    $drawingReferences = @($drawingReferences | Select-Object -Unique)
    Add-Type -ReferencedAssemblies $drawingReferences -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class ClippoIconRenderer
{
    private static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        float diameter = radius * 2;
        path.AddArc(x, y, diameter, diameter, 180, 90);
        path.AddArc(x + width - diameter, y, diameter, diameter, 270, 90);
        path.AddArc(x + width - diameter, y + height - diameter, diameter, diameter, 0, 90);
        path.AddArc(x, y + height - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Bitmap Render(int size)
    {
        const int sampleSize = 1024;
        using (var source = new Bitmap(sampleSize, sampleSize, PixelFormat.Format32bppArgb))
        {
            using (Graphics graphics = Graphics.FromImage(source))
            {
                graphics.Clear(Color.Transparent);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.ScaleTransform(4, 4);
                using (var body = Rounded(41, 35, 148, 194, 20))
                using (var gradient = new LinearGradientBrush(new PointF(0, 35), new PointF(0, 229), Color.FromArgb(0x16, 0x81, 0xD4), Color.FromArgb(0, 0x61, 0xAE)))
                    graphics.FillPath(gradient, body);
                using (var page = Rounded(58, 55, 114, 158, 10))
                using (var paper = new SolidBrush(Color.FromArgb(0xF7, 0xFB, 0xFF)))
                    graphics.FillPath(paper, page);
                using (var clip = Rounded(83, 22, 64, 36, 10))
                using (var knob = Rounded(102, 11, 27, 20, 8))
                using (var cyan = new SolidBrush(Color.FromArgb(0x60, 0xCD, 0xFF)))
                {
                    graphics.FillPath(cyan, clip);
                    graphics.FillPath(cyan, knob);
                }
                using (var lines = new Pen(Color.FromArgb(0x6C, 0xA4, 0xD0), 10))
                {
                    lines.StartCap = LineCap.Round;
                    lines.EndCap = LineCap.Round;
                    graphics.DrawLine(lines, 79, 92, 150, 92);
                    graphics.DrawLine(lines, 79, 121, 139, 121);
                    graphics.DrawLine(lines, 79, 150, 125, 150);
                }
                using (var blue = new SolidBrush(Color.FromArgb(0, 0x67, 0xC0)))
                using (var border = new Pen(Color.FromArgb(0xF7, 0xFB, 0xFF), 6))
                using (var clock = new Pen(Color.White, 7))
                {
                    graphics.FillEllipse(blue, 138, 138, 94, 94);
                    graphics.DrawEllipse(border, 138, 138, 94, 94);
                    graphics.DrawEllipse(clock, 155, 155, 60, 60);
                    clock.StartCap = LineCap.Round;
                    clock.EndCap = LineCap.Round;
                    clock.LineJoin = LineJoin.Round;
                    graphics.DrawLines(clock, new[] { new PointF(185, 165), new PointF(185, 186), new PointF(199, 195) });
                }
            }
            var output = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            output.SetResolution(96, 96);
            using (Graphics graphics = Graphics.FromImage(output))
            {
                graphics.Clear(Color.Transparent);
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.CompositingQuality = CompositingQuality.HighQuality;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(source, new Rectangle(0, 0, size, size), 0, 0, sampleSize, sampleSize, GraphicsUnit.Pixel);
            }
            return output;
        }
    }

    public static void Generate(string directory)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        byte[][] payloads = new byte[sizes.Length][];
        for (int index = 0; index < sizes.Length; index++)
        {
            using (Bitmap bitmap = Render(sizes[index]))
            using (var stream = new MemoryStream())
            {
                bitmap.Save(stream, ImageFormat.Png);
                payloads[index] = stream.ToArray();
                if (sizes[index] == 256) File.WriteAllBytes(Path.Combine(directory, "Clippo.png"), payloads[index]);
            }
        }
        using (var file = File.Create(Path.Combine(directory, "Clippo.ico")))
        using (var writer = new BinaryWriter(file))
        {
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            for (int index = 0; index < sizes.Length; index++)
            {
                writer.Write((byte)(sizes[index] == 256 ? 0 : sizes[index]));
                writer.Write((byte)(sizes[index] == 256 ? 0 : sizes[index]));
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write((uint)payloads[index].Length);
                writer.Write((uint)offset);
                offset += payloads[index].Length;
            }
            foreach (byte[] payload in payloads) writer.Write(payload);
        }
    }
}
"@
}

$svg = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="Clippo clipboard history">
  <defs><linearGradient id="blue" x1="0" y1="35" x2="0" y2="229" gradientUnits="userSpaceOnUse"><stop stop-color="#1681D4"/><stop offset="1" stop-color="#0061AE"/></linearGradient></defs>
  <rect x="41" y="35" width="148" height="194" rx="20" fill="url(#blue)"/>
  <rect x="58" y="55" width="114" height="158" rx="10" fill="#F7FBFF"/>
  <rect x="83" y="22" width="64" height="36" rx="10" fill="#60CDFF"/>
  <rect x="102" y="11" width="27" height="20" rx="8" fill="#60CDFF"/>
  <path d="M79 92H150M79 121H139M79 150H125" fill="none" stroke="#6CA4D0" stroke-width="10" stroke-linecap="round"/>
  <circle cx="185" cy="185" r="47" fill="#0067C0" stroke="#F7FBFF" stroke-width="6"/>
  <circle cx="185" cy="185" r="30" fill="none" stroke="#FFF" stroke-width="7"/>
  <path d="M185 165V186L199 195" fill="none" stroke="#FFF" stroke-width="7" stroke-linecap="round" stroke-linejoin="round"/>
</svg>
'@
[System.IO.File]::WriteAllText((Join-Path $OutDir 'Clippo.svg'), $svg, [System.Text.UTF8Encoding]::new($false))
[ClippoIconRenderer]::Generate($OutDir)
Write-Output "Generated Clippo.svg, Clippo.png and Clippo.ico (16, 24, 32, 48, 64, 128, 256 px) in $OutDir"
