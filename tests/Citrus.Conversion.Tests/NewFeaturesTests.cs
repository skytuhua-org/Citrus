using Citrus.Core;
using ImageMagick;
using PdfSharp.Pdf;

namespace Citrus.Conversion.Tests;

public sealed class NewFeaturesTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "citrus-features-" + Guid.NewGuid().ToString("N"));
    public NewFeaturesTests() => Directory.CreateDirectory(root);
    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    [Fact]
    public async Task Archive_engine_creates_and_extracts_multifile_tar_gz()
    {
        string first = Path.Combine(root, "alpha.txt"), second = Path.Combine(root, "beta.txt");
        await File.WriteAllTextAsync(first, "hello alpha");
        await File.WriteAllTextAsync(second, "hello beta");
        var engine = new ArchiveEngine();
        var tarGz = engine.Operations.Single(o => o.Id == "archive.targz");
        var created = await engine.ExecuteAsync(new(tarGz, [first, second], new(), root), null, CancellationToken.None);
        string archive = Assert.Single(created.Outputs);
        Assert.EndsWith(".tar.gz", archive, StringComparison.OrdinalIgnoreCase);

        var extract = engine.Operations.Single(o => o.Id == "archive.extract");
        var extracted = await engine.ExecuteAsync(new(extract, [archive], new(), root), null, CancellationToken.None);
        string folder = Assert.Single(extracted.Outputs);
        Assert.Equal("hello alpha", await File.ReadAllTextAsync(Path.Combine(folder, "alpha.txt")));
        Assert.Equal("hello beta", await File.ReadAllTextAsync(Path.Combine(folder, "beta.txt")));
    }

    [Fact]
    public void Archive_engine_accepts_7z_for_extraction()
    {
        string path = Path.Combine(root, "bundle.7z");
        File.WriteAllBytes(path, [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C]);
        var engine = new ArchiveEngine();
        var extract = engine.Operations.Single(o => o.Id == "archive.extract");
        Assert.True(engine.CanExecute(new(extract, [path], new(), root)));
    }

    [Fact]
    public async Task Image_engine_converts_large_png_to_bounded_ico_and_back()
    {
        string png = Path.Combine(root, "logo.png");
        using (var source = new MagickImage(MagickColors.Orange, 512, 256))
            await source.WriteAsync(png, MagickFormat.Png);

        var engine = new ImageEngine();
        var toIco = engine.Operations.Single(o => o.Id == "image.convert.ico");
        var icoResult = await engine.ExecuteAsync(new(toIco, [png], new(), root), null, CancellationToken.None);
        string ico = Assert.Single(icoResult.Outputs);
        Assert.EndsWith(".ico", ico, StringComparison.OrdinalIgnoreCase);
        using (var check = new MagickImage(ico))
        {
            Assert.Equal(256u, check.Width);
            Assert.Equal(128u, check.Height);
        }

        var toPng = engine.Operations.Single(o => o.Id == "image.convert.png");
        var roundTrip = await engine.ExecuteAsync(new(toPng, [ico], new(), root), null, CancellationToken.None);
        Assert.True(File.Exists(Assert.Single(roundTrip.Outputs)));
    }

    [Fact]
    public async Task Image_engine_applies_grayscale_and_flips_preserving_originals()
    {
        string png = Path.Combine(root, "gradient.png");
        using (var source = new MagickImage(MagickColors.Red, 4, 4))
        {
            using var pixels = source.GetPixels();
            pixels.SetPixel(0, 0, [255, 0, 0]);
            pixels.SetPixel(3, 0, [0, 255, 0]);
            pixels.SetPixel(0, 3, [0, 0, 255]);
            await source.WriteAsync(png, MagickFormat.Png);
        }
        var engine = new ImageEngine();
        foreach (string id in new[] { "image.grayscale", "image.flip.horizontal", "image.flip.vertical" })
        {
            var op = engine.Operations.Single(o => o.Id == id);
            var result = await engine.ExecuteAsync(new(op, [png], new(), root), null, CancellationToken.None);
            string output = Assert.Single(result.Outputs);
            Assert.True(File.Exists(output));
            using var check = new MagickImage(output);
            Assert.Equal(4u, check.Width);
            Assert.Equal(4u, check.Height);
            if (id == "image.grayscale")
            {
                using var px = check.GetPixels();
                var c = px.GetPixel(0, 0).ToColor()!;
                Assert.Equal(c.R, c.G);
                Assert.Equal(c.G, c.B);
            }
        }
    }

    [Fact]
    public async Task Subtitle_engine_shifts_srt_and_vtt_timestamps_and_clamps_negative_values()
    {
        string srt = Path.Combine(root, "clip.srt");
        await File.WriteAllTextAsync(srt, "1\n00:00:01,000 --> 00:00:03,500\nFirst line\n\n2\n00:00:05,000 --> 00:00:07,000\nSecond line\n");
        var engine = new SubtitleEngine();
        var shift = engine.Operations.Single(o => o.Id == "subtitle.shift");

        var forward = await engine.ExecuteAsync(new(shift, [srt], new() { SubtitleShiftSeconds = 2.5 }, root), null, CancellationToken.None);
        string forwardText = await File.ReadAllTextAsync(Assert.Single(forward.Outputs));
        Assert.Contains("00:00:03,500 --> 00:00:06,000", forwardText);
        Assert.Contains("00:00:07,500 --> 00:00:09,500", forwardText);

        var backward = await engine.ExecuteAsync(new(shift, [srt], new() { SubtitleShiftSeconds = -2.0 }, root), null, CancellationToken.None);
        string backwardText = await File.ReadAllTextAsync(Assert.Single(backward.Outputs));
        Assert.Contains("00:00:00,000 --> 00:00:01,500", backwardText);
        Assert.Contains("00:00:03,000 --> 00:00:05,000", backwardText);

        string vtt = Path.Combine(root, "clip.vtt");
        await File.WriteAllTextAsync(vtt, "WEBVTT\n\ncue-1\n00:00:10.000 --> 00:00:12.000 align:start\nHello VTT\n");
        var vttShifted = await engine.ExecuteAsync(new(shift, [vtt], new() { SubtitleShiftSeconds = 1.25 }, root), null, CancellationToken.None);
        string vttText = await File.ReadAllTextAsync(Assert.Single(vttShifted.Outputs));
        Assert.StartsWith("WEBVTT", vttText);
        Assert.Contains("cue-1\n00:00:11.250 --> 00:00:13.250 align:start\nHello VTT", vttText);
    }

    [Fact]
    public async Task Input_inspector_reads_page_count_for_pdf_jpg_and_pdf_docx()
    {
        string pdf = Path.Combine(root, "doc.pdf");
        using (var doc = new PdfDocument()) { doc.AddPage(); doc.AddPage(); doc.AddPage(); doc.Save(pdf); }
        var inspector = new InputInspector(new MediaProcess(Path.Combine(root, "missing"), Path.Combine(root, "missing")));
        var pdfEngine = new PdfEngine();
        foreach (string id in new[] { "pdf.jpg", "pdf.docx", "pdf.markdown" })
        {
            var op = pdfEngine.Operations.Single(o => o.Id == id);
            var inspected = await inspector.InspectAsync(new(op, [pdf], new(), null, []), CancellationToken.None);
            Assert.Equal(3, Assert.Single(inspected).PageCount);
        }
    }
}
