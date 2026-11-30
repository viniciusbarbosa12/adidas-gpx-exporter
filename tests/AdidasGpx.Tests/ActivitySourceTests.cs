using System.Buffers.Binary;
using System.IO.Compression;
using Xunit;

namespace AdidasGpx.Tests;

public class ActivitySourceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsDirectoryAndNestedZipWithoutChangingSource(bool zipped)
    {
        using var fixture = new SyntheticSource();
        var original = File.ReadAllBytes(fixture.Database);
        string input = fixture.Documents;
        if (zipped)
        {
            input = Path.Combine(fixture.Root, "sample.zip");
            ZipFile.CreateFromDirectory(fixture.Documents, input, CompressionLevel.Fastest, true);
        }
        string trace;
        var source = ActivitySource.Open(input);
        using (source)
        {
            var activities = source.List();
            Assert.Equal(2, activities.Count);
            Assert.Equal(SyntheticSource.Id, activities[0].Id);
            Assert.Equal(15, activities[0].DistanceMeters);
            Assert.Equal(TimeSpan.FromSeconds(2), activities[0].Duration);
            Assert.Null(activities[1].TracePath);
            trace = activities[0].TracePath!;
            Assert.Equal(2, GpsTrace.Read(trace).Count);
        }
        source.Dispose();
        Assert.Equal(original, File.ReadAllBytes(fixture.Database));
        Assert.Equal(!zipped, File.Exists(trace));
        Assert.False(File.Exists(fixture.Database + "-shm"));
    }

    [Fact]
    public void PreservesCommittedWalRowsAndSourceWal()
    {
        using var fixture = new SyntheticSource();
        using var db = fixture.Connect();
        using var command = db.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; INSERT INTO SportActivity VALUES ('cccccccc-cccc-4ccc-cccc-cccccccccccc',1700000003000,1000,1,NULL,NULL,NULL,0);";
        command.ExecuteNonQuery();
        var originalDb = ReadShared(fixture.Database);
        var originalWal = ReadShared(fixture.Database + "-wal");
        using var source = ActivitySource.Open(fixture.Documents);
        Assert.Equal(3, source.List().Count);
        Assert.Equal(originalDb, ReadShared(fixture.Database));
        Assert.Equal(originalWal, ReadShared(fixture.Database + "-wal"));
    }

    [Fact]
    public void FindsUppercaseUuidDirectory()
    {
        using var fixture = new SyntheticSource();
        var directory = Directory.GetParent(Path.GetDirectoryName(fixture.Trace)!)!.FullName;
        var intermediate = directory + "-rename";
        Directory.Move(directory, intermediate);
        Directory.Move(intermediate, Path.Combine(Path.GetDirectoryName(directory)!, SyntheticSource.Id.ToUpperInvariant()));
        using var source = ActivitySource.Open(fixture.Documents);
        Assert.NotNull(source.List()[0].TracePath);
    }

    [Fact]
    public void SkipsDeletedInvalidRowsAndMalformedDates()
    {
        using var fixture = new SyntheticSource();
        fixture.Execute("""
            INSERT INTO SportActivity VALUES ('cccccccc-cccc-4ccc-cccc-cccccccccccc',1700000003000,1000,1,NULL,1,NULL,0);
            INSERT INTO SportActivity VALUES ('dddddddd-dddd-4ddd-dddd-dddddddddddd',1700000003000,1000,1,NULL,NULL,1,0);
            INSERT INTO SportActivity VALUES ('eeeeeeee-eeee-4eee-eeee-eeeeeeeeeeee',1700000003000,1000,1,NULL,NULL,NULL,1);
            INSERT INTO SportActivity VALUES ('ffffffff-ffff-4fff-ffff-ffffffffffff',9223372036854775807,1000,1,NULL,NULL,NULL,0);
            INSERT INTO SportActivity VALUES ('not-a-uuid',1700000003000,1000,1,NULL,NULL,NULL,0);
            INSERT INTO SportActivity VALUES ('11111111-1111-4111-8111-111111111111','bad timestamp',1000,1,NULL,NULL,NULL,0);
            UPDATE SportActivity SET duration=-2, trackMetricsFeature='{broken' WHERE id='aaaaaaaa-aaaa-4aaa-aaaa-aaaaaaaaaaaa';
            """);
        using var source = ActivitySource.Open(fixture.Documents);
        var activities = source.List();
        Assert.Equal(2, activities.Count);
        Assert.Null(activities[0].Duration);
        Assert.Null(activities[0].DistanceMeters);
        Assert.NotEmpty(source.Warnings);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"distance\":-1}")]
    [InlineData("{\"distance\":\"15\"}")]
    [InlineData("{\"distance\":1e999}")]
    public void HandlesUnavailableDistances(string json)
    {
        using var fixture = new SyntheticSource();
        fixture.Execute($"UPDATE SportActivity SET trackMetricsFeature='{json}';");
        using var source = ActivitySource.Open(fixture.Documents);
        Assert.All(source.List(), a => Assert.Null(a.DistanceMeters));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1e999")]
    [InlineData("1e30")]
    [InlineData("'invalid'")]
    public void InvalidDurationDoesNotDiscardAnOtherwiseUsableActivity(string duration)
    {
        using var fixture = new SyntheticSource();
        fixture.Execute($"UPDATE SportActivity SET duration={duration};");
        using var source = ActivitySource.Open(fixture.Documents);
        Assert.All(source.List(), a => Assert.Null(a.Duration));
        Assert.Equal(2, source.Warnings.Count);
    }

    [Fact]
    public void DuplicateWithoutGpsDoesNotHideAnotherSnapshotsTrace()
    {
        using var fixture = new SyntheticSource();
        string directory = Directory.CreateDirectory(Path.Combine(fixture.Root, "A", "RTSportActivities")).FullName;
        File.Copy(fixture.Database, Path.Combine(directory, "sport-activities-copy.sqlite"));
        using var source = ActivitySource.Open(fixture.Root);
        Assert.NotNull(source.List()[0].TracePath);
        Assert.Contains(source.Warnings, message => message.Contains("occurs more than once"));
    }

    [Fact]
    public void UsesDeterministicDuplicatesAndContinuesPastBrokenDatabase()
    {
        using var fixture = new SyntheticSource();
        var directory = Path.GetDirectoryName(fixture.Database)!;
        fixture.Execute("PRAGMA journal_mode=DELETE;");
        File.Copy(fixture.Database, Path.Combine(directory, "sport-activities-z.sqlite"));
        fixture.Execute("UPDATE SportActivity SET duration=5000;");
        File.WriteAllText(Path.Combine(directory, "sport-activities-broken.sqlite"), "not a database");
        using var source = ActivitySource.Open(fixture.Documents);
        var first = source.List();
        Assert.Equal(TimeSpan.FromSeconds(5), first[0].Duration);
        Assert.Equal(first, source.List());
        Assert.True(source.Warnings.Count >= 3);
    }

    [Fact]
    public void RejectsUnsupportedArchiveAndIgnoresTraversalEntries()
    {
        using var fixture = new SyntheticSource();
        var path = Path.Combine(fixture.Root, "input.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            zip.CreateEntry("../RTSportActivities/sport-activities-escape.sqlite");
            zip.CreateEntry("C:/RTSportActivities/sport-activities-escape.sqlite");
            zip.CreateEntry("account/profile.json");
        }
        using var source = ActivitySource.Open(path);
        Assert.Contains("iOS Documents", Assert.Throws<InvalidDataException>(() => source.List()).Message);
        Assert.False(File.Exists(Path.Combine(fixture.Root, "RTSportActivities", "sport-activities-escape.sqlite")));
    }

    [Fact]
    public void RejectsDeclaredOversizedZipBeforeExtraction()
    {
        using var fixture = new SyntheticSource();
        var path = Path.Combine(fixture.Root, "large.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) zip.CreateEntry("RTSportActivities/sport-activities-large.sqlite");
        var bytes = File.ReadAllBytes(path);
        for (int i = 0; i < bytes.Length - 28; i++)
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i)) == 0x02014b50)
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i + 24), (uint)ActivitySource.MaxSourceBytes + 1);
        File.WriteAllBytes(path, bytes);
        Assert.Throws<InvalidDataException>(() => ActivitySource.Open(path));
    }

    [Fact]
    public void SupportsCancellationAndRejectsUseAfterDisposal()
    {
        using var fixture = new SyntheticSource();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => ActivitySource.Open(fixture.Documents, cancellation.Token));
        var source = ActivitySource.Open(fixture.Documents);
        Assert.Throws<OperationCanceledException>(() => source.List(cancellation.Token));
        source.Dispose();
        Assert.Throws<ObjectDisposedException>(() => source.List());
    }

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
