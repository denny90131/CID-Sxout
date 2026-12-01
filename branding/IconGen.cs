#:package Svg.Skia@5.2.4
#:property PublishAot=false

// 由 branding/icon.svg 產生 PNG 與 Windows ICO。
// 用法（於 branding 資料夾）: dotnet run IconGen.cs -- icon.svg <輸出資料夾>
// 輸出: icon-{16,32,48,256,512,1024}.png、AppIcon.ico（PNG 壓縮，16~256）。
using SkiaSharp;
using Svg.Skia;

string svgPath = args[0];
string outDir = args[1];
Directory.CreateDirectory(outDir);

using var svg = new SKSvg();
svg.Load(svgPath);
SKPicture picture = svg.Picture ?? throw new InvalidOperationException("SVG 載入失敗");
SKRect bounds = picture.CullRect;

byte[] Render(int size)
{
    using var bitmap = new SKBitmap(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
    using var canvas = new SKCanvas(bitmap);
    canvas.Clear(SKColors.Transparent);
    canvas.Scale(size / bounds.Width, size / bounds.Height);
    canvas.DrawPicture(picture);
    canvas.Flush();
    using var image = SKImage.FromBitmap(bitmap);
    using var data = image.Encode(SKEncodedImageFormat.Png, 100);
    return data.ToArray();
}

foreach (int size in new[] { 16, 32, 48, 256, 512, 1024 })
{
    File.WriteAllBytes(Path.Combine(outDir, $"icon-{size}.png"), Render(size));
}

int[] icoSizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
byte[][] images = icoSizes.Select(Render).ToArray();
using (var fs = File.Create(Path.Combine(outDir, "AppIcon.ico")))
using (var w = new BinaryWriter(fs))
{
    // ICONDIR
    w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)icoSizes.Length);
    int offset = 6 + 16 * icoSizes.Length;
    for (int i = 0; i < icoSizes.Length; i++)
    {
        // ICONDIRENTRY：256 以 0 表示
        int s = icoSizes[i];
        w.Write((byte)(s >= 256 ? 0 : s)); w.Write((byte)(s >= 256 ? 0 : s));
        w.Write((byte)0); w.Write((byte)0);
        w.Write((ushort)1); w.Write((ushort)32);
        w.Write(images[i].Length); w.Write(offset);
        offset += images[i].Length;
    }
    foreach (byte[] img in images) w.Write(img);
}
Console.WriteLine($"已輸出至 {outDir}");
