using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Citrus.Core.Updates;

namespace Citrus.Core.Tests;

public sealed class AuditImprovementsTests
{
    [Theory]
    [InlineData("pdf.split")]
    [InlineData("pdf.images")]
    [InlineData("pdf.jpg")]
    [InlineData("pdf.text")]
    [InlineData("pdf.docx")]
    [InlineData("pdf.pptx")]
    [InlineData("pdf.xlsx")]
    [InlineData("pdf.epub")]
    [InlineData("pdf.markdown")]
    public void Page_selection_validation_applies_to_all_page_selectable_pdf_operations(string operationId)
    {
        Assert.True(OperationOptionsValidator.SupportsPageSelection(operationId));
        var op = new OperationDescriptor(operationId, operationId, OperationMode.Convert, ".out", false, true);
        InputInspection[] inspections = [new("sample.pdf", null, 3, null)];
        Assert.Null(OperationOptionsValidator.GetError(op, new() { PageSelection = "1,2-3" }, inspections));
        Assert.NotNull(OperationOptionsValidator.GetError(op, new() { PageSelection = "1,4" }, inspections));
        Assert.NotNull(OperationOptionsValidator.GetError(op, new() { PageSelection = "2,2" }, inspections));
    }

    [Theory]
    [InlineData(-86400, true)]
    [InlineData(0, true)]
    [InlineData(12.5, true)]
    [InlineData(86400, true)]
    [InlineData(-86401, false)]
    [InlineData(86401, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    public void Subtitle_shift_validation_enforces_bounds(double shiftSeconds, bool valid)
    {
        var op = new OperationDescriptor("subtitle.shift", "Shift timing", OperationMode.Tools, null, false, true);
        string? error = OperationOptionsValidator.GetError(op, new() { SubtitleShiftSeconds = shiftSeconds }, []);
        Assert.Equal(valid, error is null);
    }

    [Fact]
    public async Task GitHub_update_client_rejects_legacy_owner_download_url()
    {
        byte[] payload = Encoding.UTF8.GetBytes("installer-bytes");
        string digest = Convert.ToHexStringLower(SHA256.HashData(payload));
        var legacy = new[]
        {
            new Dictionary<string, object>
            {
                ["id"] = 10L, ["tag_name"] = "v0.3.0-preview.12", ["draft"] = false, ["prerelease"] = true,
                ["published_at"] = "2026-10-26T01:00:00Z",
                ["assets"] = new[]
                {
                    new Dictionary<string, object>
                    {
                        ["id"] = 20L, ["name"] = "Citrus-Setup.exe", ["state"] = "uploaded",
                        ["size"] = payload.Length, ["digest"] = "sha256:" + digest,
                        ["browser_download_url"] = "https://github.com/Skytuhua/Citrus/releases/download/v0.3.0-preview.12/Citrus-Setup.exe"
                    }
                }
            }
        };
        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(legacy), Encoding.UTF8, "application/json")
        }));
        var candidate = await new GitHubUpdateClient(client).CheckAsync("0.3.0-preview.11", true);
        Assert.Null(candidate);
    }

    [Fact]
    public async Task Canceling_completed_job_is_safe_after_token_disposal()
    {
        var op = new OperationDescriptor("fake.ok", "OK", OperationMode.Convert, ".txt", false, false);
        var queue = new JobQueue([new StubEngine(op)]);
        var job = queue.Enqueue(new(op, ["a.txt"], new(), null));
        await job.Completion;
        Assert.Equal(ConversionJobState.Succeeded, job.State);
        job.Cancel();
    }

    [Fact]
    public async Task Output_writer_protects_existing_directory_when_writing_file_and_existing_file_when_writing_directory()
    {
        string temp = Path.Combine(Path.GetTempPath(), "citrus-collision-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var writer = new OutputWriter();
            string existingDir = Path.Combine(temp, "report.txt");
            Directory.CreateDirectory(existingDir);
            string marker = Path.Combine(existingDir, "keep.txt");
            await File.WriteAllTextAsync(marker, "preserve");

            string fileOut = await writer.WriteFileAsync(existingDir, (staging, ct) => File.WriteAllTextAsync(staging, "new file", ct), CancellationToken.None);
            Assert.Equal(Path.Combine(temp, "report (1).txt"), fileOut);
            Assert.Equal("new file", await File.ReadAllTextAsync(fileOut));
            Assert.Equal("preserve", await File.ReadAllTextAsync(marker));

            string existingFile = Path.Combine(temp, "bundle-extracted");
            await File.WriteAllTextAsync(existingFile, "original file");

            string dirOut = await writer.WriteDirectoryAsync(existingFile, (staging, ct) => File.WriteAllTextAsync(Path.Combine(staging, "inside.txt"), "extracted", ct), CancellationToken.None);
            Assert.Equal(Path.Combine(temp, "bundle-extracted (1)"), dirOut);
            Assert.Equal("original file", await File.ReadAllTextAsync(existingFile));
            Assert.Equal("extracted", await File.ReadAllTextAsync(Path.Combine(dirOut, "inside.txt")));
        }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(reply(request));
    }

    private sealed class StubEngine(OperationDescriptor op) : IConversionEngine
    {
        public IReadOnlyList<OperationDescriptor> Operations { get; } = [op];
        public bool CanExecute(OperationRequest request) => request.Operation.Id == op.Id;
        public Task<ConversionResult> ExecuteAsync(OperationRequest request, IProgress<ConversionProgress>? progress, CancellationToken cancellationToken) =>
            Task.FromResult(new ConversionResult(["out.txt"]));
    }
}
