#:package SkiaSharp@3.119.4

// Draws the VibeClone application icon: src/VibeClone/Assets/vibeclone.ico, Assets/vibeclone.png (sidebar title),
// tools/vibeclone.icns (Mac application, see BuildLocalMacApp.cs) and a 512 px PNG in docs. Run it again after changing the drawing:
//
//     dotnet run tools/NewAppIcon.cs [-- <folder>]     (<folder>: writes the files there instead, to try a drawing)
//
// Neon style: dark rounded square with a violet neon rim, two straight "sync" arrows as neon tubes (cyan to the right,
// magenta to the left). Each size of the .ico is drawn on its own (not scaled down from 256 px), so small sizes stay
// sharp. The .ico holds PNG-compressed images (supported by Windows since Vista).

using SkiaSharp;

var root = Path.GetDirectoryName((string)AppContext.GetData("EntryPointFileDirectoryPath")!)!;
var assetsFolder = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(root, "src", "VibeClone", "Assets");
// Not in Assets, which is built into the application
var toolsFolder = args.Length > 0 ? assetsFolder : Path.Combine(root, "tools");
var docsFolder = args.Length > 0 ? assetsFolder : Path.Combine(root, "docs");
Directory.CreateDirectory(assetsFolder);

Write(Path.Combine(assetsFolder, "vibeclone.ico"), CreateIco([16, 20, 24, 32, 40, 48, 64, 128, 256]));
Write(Path.Combine(toolsFolder, "vibeclone.icns"), CreateIcns());
// Shown next to the title in the sidebar (at 28 px: 96 px stays sharp on high-DPI screens)
Write(Path.Combine(assetsFolder, "vibeclone.png"), DrawIcon(96));
// For the repository page and the documentation
Write(Path.Combine(docsFolder, "vibeclone-icon.png"), DrawIcon(512));

static void Write(string path, byte[] content)
{
    File.WriteAllBytes(path, content);
    Console.WriteLine($"Icon written: {path}");
}

// ICO: ICONDIR (6 bytes), one ICONDIRENTRY (16 bytes) per image, then the PNG data.
static byte[] CreateIco(int[] sizes)
{
    var images = sizes.Select(DrawIcon).ToArray();
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    writer.Write((ushort)0); // reserved
    writer.Write((ushort)1); // type: icon
    writer.Write((ushort)sizes.Length);
    var offset = 6 + 16 * sizes.Length;
    foreach (var (size, image) in sizes.Zip(images))
    {
        var dimension = (byte)(size >= 256 ? 0 : size); // 0 means 256
        writer.Write(dimension); // width
        writer.Write(dimension); // height
        writer.Write((byte)0);   // no palette
        writer.Write((byte)0);   // reserved
        writer.Write((ushort)1); // color planes
        writer.Write((ushort)32); // bits per pixel
        writer.Write((uint)image.Length);
        writer.Write((uint)offset);
        offset += image.Length;
    }
    foreach (var image in images) writer.Write(image);
    writer.Flush();
    return stream.ToArray();
}

// ICNS: "icns" and the file size, then for each image its type, its size (these 8 bytes included) and the PNG data.
// Numbers are big-endian.
static byte[] CreateIcns()
{
    // 16, 32, 128, 256 and 512 points for Retina screens (twice as many pixels), then 128, 256 and 512 for the others
    (string Type, int Size)[] images =
        [("ic11", 32), ("ic12", 64), ("ic13", 256), ("ic14", 512), ("ic10", 1024), ("ic07", 128), ("ic08", 256), ("ic09", 512)];
    var content = images.SelectMany(i => Block(i.Type, DrawIcon(i.Size))).ToArray();
    return Block("icns", content);

    static byte[] Block(string type, byte[] data)
    {
        var size = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(size, 8 + data.Length);
        return [.. System.Text.Encoding.ASCII.GetBytes(type), .. size, .. data];
    }
}

// The icon as a PNG. The drawing is described in a 256 x 256 space, scaled to each size.
static byte[] DrawIcon(int size)
{
    // Colors are blended in linear light (gamma-corrected): blended as sRGB values, the halos would be much fainter
    using var linear = SKColorSpace.CreateSrgbLinear();
    using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.RgbaF16, SKAlphaType.Premul, linear));
    var canvas = surface.Canvas;
    canvas.Clear(SKColors.Transparent);
    canvas.Scale(size / 256f);

    // Small sizes (taskbar, title bar, Alt+Tab: Windows decides their size) use a compact layout so the
    // drawing fills the box: square edge to edge, no rim, bigger arrows, shorter halo.
    var compact = size <= 48;

    // Background: dark rounded square
    var margin = compact ? 1f : 8f;
    var radius = compact ? 48f : 56f;
    var square = new SKRoundRect(new SKRect(margin, margin, 256 - margin, 256 - margin), radius);
    using (var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(256, 256),
        [SKColor.Parse("#14102E"), SKColor.Parse("#05050F")], SKShaderTileMode.Clamp))
    using (var background = new SKPaint { Shader = shader, IsAntialias = true })
        canvas.DrawRoundRect(square, background);

    // Neon rim inside the square (clipped, so its halo stays inside)
    if (!compact)
    {
        const float inset = 14;
        var rimRect = square.Rect;
        rimRect.Inflate(-inset, -inset);
        using var rim = new SKPath();
        rim.AddRoundRect(new SKRoundRect(rimRect, radius - inset + 6));
        canvas.Save();
        canvas.ClipRoundRect(square, antialias: true);
        DrawNeon(canvas, rim, "#8B5CF6", width: 5, glow: 2.2f);
        canvas.Restore();
    }

    // Two straight arrows: the top one goes right (cyan), the bottom one goes left (magenta)
    if (compact)
    {
        var width = size <= 24 ? 26f : 22f;
        DrawArrow(canvas, tail: 40, tip: 216, y: 78, head: 36, "#22E4FF", width, glow: 1.2f);
        DrawArrow(canvas, tail: 216, tip: 40, y: 178, head: 36, "#FF2BD6", width, glow: 1.2f);
    }
    else
    {
        DrawArrow(canvas, tail: 66, tip: 190, y: 92, head: 24, "#22E4FF", width: 15, glow: 2.2f);
        DrawArrow(canvas, tail: 190, tip: 66, y: 164, head: 24, "#FF2BD6", width: 15, glow: 2.2f);
    }

    using var srgb = SKColorSpace.CreateSrgb();
    using var bitmap = new SKBitmap(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul, srgb));
    using var drawing = surface.Snapshot();
    drawing.ReadPixels(bitmap.PeekPixels());
    using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
    return png.ToArray();
}

// A line ending in an open chevron; head: length and half-height of the chevron.
static void DrawArrow(SKCanvas canvas, float tail, float tip, float y, float head, string color, float width, float glow)
{
    var back = tip - Math.Sign(tip - tail) * head;
    using var path = new SKPath();
    path.MoveTo(tail, y);
    path.LineTo(tip, y);
    path.MoveTo(back, y - head);
    path.LineTo(tip, y);
    path.LineTo(back, y + head);
    DrawNeon(canvas, path, color, width, glow);
}

// Neon tube: halo (wide, faint strokes), colored tube, then a white-hot core.
static void DrawNeon(SKCanvas canvas, SKPath path, string color, float width, float glow)
{
    // Many thin, faint layers: their sum fades smoothly from the tube outwards
    // (widths squared, so the layers crowd near the tube and the halo dies out softly)
    const int steps = 32;
    var tube = SKColor.Parse(color);
    for (var i = 0; i < steps; i++)
        Stroke(tube.WithAlpha(6), width * (1 + glow * MathF.Pow(1 - i / (float)steps, 2)));
    Stroke(tube, width);
    Stroke(SKColors.White.WithAlpha(235), width * 0.4f);

    void Stroke(SKColor strokeColor, float strokeWidth)
    {
        using var paint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            Color = strokeColor,
            StrokeWidth = strokeWidth,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            IsAntialias = true,
        };
        canvas.DrawPath(path, paint);
    }
}
