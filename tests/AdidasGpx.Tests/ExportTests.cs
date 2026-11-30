using System.Collections;
using System.Globalization;
using System.Xml.Linq;
using Xunit;

namespace AdidasGpx.Tests;

public class ExportTests
{
    [Fact]
    public void PreservesGpxValuesUnderDifferentCultureAndNeverOverwrites()
    {
        using var fixture = new SyntheticSource();
        using var source = ActivitySource.Open(fixture.Documents);
        var activity = source.List()[0];
        var output = Path.Combine(fixture.Root, "run.gpx");
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
            Assert.Equal(2, ActivityExporter.Export(activity, output));
        }
        finally { CultureInfo.CurrentCulture = culture; }
        XNamespace ns = "http://www.topografix.com/GPX/1/1";
        var document = XDocument.Load(output);
        Assert.Equal("1.1", (string?)document.Root!.Attribute("version"));
        Assert.Equal("running", (string?)document.Descendants(ns + "type").Single());
        var points = document.Descendants(ns + "trkpt").ToArray();
        Assert.Equal(2, points.Length);
        var decoded = GpsTrace.Read(fixture.Trace);
        for (int i = 0; i < points.Length; i++)
        {
            Assert.Equal(decoded[i].Latitude, double.Parse(points[i].Attribute("lat")!.Value, CultureInfo.InvariantCulture));
            Assert.Equal(decoded[i].Longitude, double.Parse(points[i].Attribute("lon")!.Value, CultureInfo.InvariantCulture));
            Assert.Equal(decoded[i].Elevation, double.Parse(points[i].Element(ns + "ele")!.Value, CultureInfo.InvariantCulture));
            Assert.Equal(decoded[i].Time, DateTimeOffset.Parse(points[i].Element(ns + "time")!.Value, CultureInfo.InvariantCulture));
        }
        Assert.Equal("2023-11-14T22:13:20.000Z", points[0].Element(ns + "time")!.Value);
        var original = File.ReadAllBytes(output);
        Assert.Throws<IOException>(() => ActivityExporter.Export(activity, output));
        Assert.Equal(original, File.ReadAllBytes(output));
    }

    [Fact]
    public void FailedOrCancelledWriteLeavesNoFinalOrTemporaryFile()
    {
        using var fixture = new SyntheticSource();
        using var source = ActivitySource.Open(fixture.Documents);
        var activity = source.List()[0];
        var output = Path.Combine(fixture.Root, "run.gpx");
        var points = GpsTrace.Read(fixture.Trace);
        Assert.Throws<IOException>(() => GpxWriter.Write(output, activity, new InterruptedPoints(points)));
        Assert.False(File.Exists(output));
        Assert.Empty(Directory.GetFiles(fixture.Root, ".adidas-gpx-*.tmp"));
        using var cancellation = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => GpxWriter.Write(output, activity, new InterruptedPoints(points, cancellation), cancellation.Token));
        Assert.False(File.Exists(output));
        Assert.Empty(Directory.GetFiles(fixture.Root, ".adidas-gpx-*.tmp"));
    }

    [Fact]
    public void BatchContinuesAfterBadTraceAndSkipsMissingAndExistingFiles()
    {
        using var fixture = new SyntheticSource();
        using var source = ActivitySource.Open(fixture.Documents);
        var activities = source.List();
        var badTrace = Path.Combine(fixture.Root, "invalid.bin");
        File.WriteAllText(badTrace, "bad");
        var bad = activities[0] with { Id = Guid.NewGuid().ToString(), TracePath = badTrace };
        var result = ActivityExporter.ExportMany([bad, activities[1], activities[0]], fixture.Root);
        Assert.Equal(new[] { ExportOutcome.Failed, ExportOutcome.Skipped, ExportOutcome.Exported }, result.Select(r => r.Outcome));
        Assert.Equal(ExportOutcome.Skipped, ActivityExporter.ExportMany([activities[0]], fixture.Root)[0].Outcome);
        Assert.Empty(Directory.GetFiles(fixture.Root, ".adidas-gpx-*.tmp"));
    }

    [Fact]
    public void BatchCancellationPreservesCompletedExports()
    {
        using var fixture = new SyntheticSource();
        using var source = ActivitySource.Open(fixture.Documents);
        var activity = source.List()[0];
        using var cancellation = new CancellationTokenSource();
        var progress = new ImmediateProgress(p => cancellation.Cancel());
        var result = ActivityExporter.ExportMany([activity, activity with { Id = Guid.NewGuid().ToString() }], fixture.Root, cancellation.Token, progress);
        Assert.Equal(ExportOutcome.Exported, result[0].Outcome);
        Assert.True(File.Exists(result[0].Path));
        Assert.Equal(ExportOutcome.Cancelled, result[1].Outcome);
        Assert.False(File.Exists(result[1].Path));
    }

    [Fact]
    public void FormatsLongDurationAndCalculatesPaceSafely()
    {
        var activity = new Activity(SyntheticSource.Id, DateTimeOffset.UnixEpoch, TimeSpan.FromHours(25), 1, 250000, null);
        Assert.Equal("25:00:00", activity.DurationText);
        Assert.Equal(360, activity.PaceSecondsPerKm);
        Assert.Null((activity with { DistanceMeters = 0 }).PaceSecondsPerKm);
        Assert.Null((activity with { Duration = null }).PaceSecondsPerKm);
        Assert.Null((activity with { DistanceMeters = double.Epsilon }).PaceSecondsPerKm);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            Assert.StartsWith("adidas-19700101-000000-", activity.DefaultFileName);
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    private sealed class InterruptedPoints(IReadOnlyList<GpsPoint> points, CancellationTokenSource? cancellation = null) : IReadOnlyList<GpsPoint>
    {
        public int Count => points.Count;
        public GpsPoint this[int index] => points[index];
        public IEnumerator<GpsPoint> GetEnumerator()
        {
            yield return points[0];
            if (cancellation is null) throw new IOException("Synthetic interrupted write");
            cancellation.Cancel();
            yield return points[1];
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class ImmediateProgress(Action<OperationProgress> action) : IProgress<OperationProgress>
    {
        public void Report(OperationProgress value) => action(value);
    }
}
