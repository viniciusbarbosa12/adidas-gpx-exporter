using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace AdidasGpx;

public sealed record Activity(string Id, DateTimeOffset Start, TimeSpan? Duration, int SportType,
    double? DistanceMeters, string? TracePath)
{
    public string Sport => SportType switch { 1 => "Running", 19 => "Walking", _ => $"Sport {SportType}" };
    public string? GpxType => SportType switch { 1 => "running", 19 => "walking", _ => null };
    public string DefaultFileName => FormattableString.Invariant($"adidas-{Start:yyyyMMdd-HHmmss}-{Id}.gpx");
    public string DurationText => Duration is { } d
        ? FormattableString.Invariant($"{(long)d.TotalHours:00}:{d.Minutes:00}:{d.Seconds:00}") : "--:--:--";
    public double? PaceSecondsPerKm
    {
        get
        {
            if (Duration is not { TotalSeconds: > 0 } duration || DistanceMeters is not > 0) return null;
            double pace = duration.TotalSeconds / (DistanceMeters.Value / 1000);
            return double.IsFinite(pace) && pace > 0 ? pace : null;
        }
    }
}

public sealed record OperationProgress(string Message, int Completed, int Total)
{
    public double Percentage => Total > 0 ? 100.0 * Completed / Total : 0;
}

public sealed class ActivitySource : IDisposable
{
    public const long MaxSourceBytes = 512L * 1024 * 1024;
    private readonly string scratch;
    private readonly string root;
    private readonly List<string> warnings = [];
    private bool disposed;
    public IReadOnlyList<string> Warnings => warnings;
    private ActivitySource(string scratch, string root) => (this.scratch, this.root) = (scratch, root);

    public static ActivitySource Open(string input, CancellationToken ct = default, IProgress<OperationProgress>? progress = null)
    {
        ct.ThrowIfCancellationRequested();
        input = Path.GetFullPath(input);
        var scratch = Directory.CreateTempSubdirectory("adidas-gpx-").FullName;
        try
        {
            if (Directory.Exists(input)) return new(scratch, input);
            if (!File.Exists(input) || !input.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose an Adidas Documents folder or ZIP archive.");
            using var zip = ZipFile.OpenRead(input);
            if (zip.Entries.Count > 100000) throw new InvalidDataException("ZIP contains more than 100,000 entries.");
            long total = 0;
            for (int i = 0; i < zip.Entries.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var entry = zip.Entries[i];
                var parts = entry.FullName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2 || parts.Any(p => p is "." or ".." || p.Contains(':'))) continue;
                var db = parts[^2] == "RTSportActivities" && IsDatabaseFile(parts[^1]);
                var trace = parts.Length >= 4 && parts[^4] == "RTSportActivitiesTraceData" &&
                    Guid.TryParse(parts[^3], out _) && parts[^2] == "traces" && parts[^1] == "gps.bin";
                if (!db && !trace) continue;
                total = checked(total + entry.Length);
                if (total > MaxSourceBytes) throw new InvalidDataException("Selected ZIP data exceeds 512 MiB.");
                var destination = Path.GetFullPath(Path.Combine(scratch, Path.Combine(parts)));
                if (!destination.StartsWith(scratch + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new InvalidDataException("Invalid ZIP entry path.");
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                using var source = entry.Open();
                using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
                CopyLimited(source, target, entry.Length, ct);
                progress?.Report(new("Reading ZIP files", i + 1, zip.Entries.Count));
            }
            return new(scratch, scratch);
        }
        catch { DeleteTemporary(scratch); throw; }
    }

    private static bool IsDatabaseFile(string name) => name.StartsWith("sport-activities-", StringComparison.Ordinal) &&
        (name.EndsWith(".sqlite", StringComparison.Ordinal) || name.EndsWith(".sqlite-wal", StringComparison.Ordinal));

    public IReadOnlyList<Activity> List(CancellationToken ct = default, IProgress<OperationProgress>? progress = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        warnings.Clear();
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        var databases = Directory.EnumerateFiles(root, "sport-activities-*.sqlite", options)
            .Where(p => Path.GetFileName(Path.GetDirectoryName(p)) == "RTSportActivities")
            .Order(StringComparer.Ordinal).ToArray();
        if (databases.Length == 0) throw new InvalidDataException("No Adidas SportActivity database found. Select the copied iOS Documents folder or a ZIP containing RTSportActivities and RTSportActivitiesTraceData.");
        var activities = new Dictionary<string, Activity>(StringComparer.OrdinalIgnoreCase);
        int readable = 0;
        for (int i = 0; i < databases.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var db = databases[i];
            var copyDirectory = Directory.CreateDirectory(Path.Combine(scratch, "db-" + Guid.NewGuid().ToString("N"))).FullName;
            var copy = Path.Combine(copyDirectory, Path.GetFileName(db));
            try
            {
                long size = new FileInfo(db).Length + (File.Exists(db + "-wal") ? new FileInfo(db + "-wal").Length : 0);
                if (size > MaxSourceBytes) throw new InvalidDataException("Database and WAL exceed 512 MiB.");
                CopyFile(db, copy, ct);
                if (File.Exists(db + "-wal")) CopyFile(db + "-wal", copy + "-wal", ct);
                using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copy, Pooling = false }.ToString());
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT id, startTime, duration, sportType, trackMetricsFeature
                    FROM SportActivity
                    WHERE deletedAt IS NULL AND serverDeletedAt IS NULL AND COALESCE(invalid, 0) = 0
                    ORDER BY startTime DESC, id
                    """;
                using var reader = command.ExecuteReader();
                var baseDir = Directory.GetParent(Path.GetDirectoryName(db)!)!.FullName;
                var traces = FindTraces(baseDir, ct);
                readable++;
                while (reader.Read())
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        if (reader.IsDBNull(0) || reader.IsDBNull(1) || !Guid.TryParse(reader.GetString(0), out var guid))
                        {
                            warnings.Add("Skipped an activity with a missing date or invalid ID.");
                            continue;
                        }
                        var id = guid.ToString();
                        if (reader.GetValue(1) is not long milliseconds) throw new FormatException("Activity date must be Unix milliseconds stored as an integer.");
                        var start = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
                        TimeSpan? duration = null;
                        if (!reader.IsDBNull(2))
                        {
                            double ms = reader.GetValue(2) is long or double ? reader.GetDouble(2) : double.NaN;
                            if (double.IsFinite(ms) && ms >= 0 && ms < TimeSpan.MaxValue.TotalMilliseconds)
                                duration = TimeSpan.FromMilliseconds(ms);
                            else warnings.Add($"Activity {id}: invalid duration is unavailable.");
                        }
                        traces.TryGetValue(guid, out var trace);
                        var activity = new Activity(id, start, duration, reader.IsDBNull(3) ? -1 : reader.GetInt32(3),
                            reader.IsDBNull(4) ? null : ReadDistance(reader.GetString(4)), trace);
                        if (!activities.TryGetValue(id, out var existing)) activities[id] = activity;
                        else
                        {
                            if (existing.TracePath is null && trace is not null) activities[id] = activity;
                            warnings.Add($"Activity {id} occurs more than once. Preferred a local trace, then the first source in path order.");
                        }
                    }
                    catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException or InvalidCastException or FormatException)
                    {
                        warnings.Add("Skipped an activity with invalid metadata: " + ex.Message);
                    }
                }
            }
            catch (Exception ex) when (ex is SqliteException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                warnings.Add($"Could not read {Path.GetFileName(db)}: {ex.Message}");
            }
            finally
            {
                if (!DeleteTemporary(copyDirectory)) warnings.Add("A temporary database copy could not be removed. Close the app and clean its adidas-gpx temporary folder.");
            }
            progress?.Report(new("Reading activity databases", i + 1, databases.Length));
        }
        if (readable == 0) throw new InvalidDataException("No readable Adidas activity database. " + string.Join(Environment.NewLine, warnings));
        return activities.Values.OrderByDescending(a => a.Start).ThenBy(a => a.Id, StringComparer.Ordinal).ToArray();
    }

    private static Dictionary<Guid, string> FindTraces(string baseDir, CancellationToken ct)
    {
        var result = new Dictionary<Guid, string>();
        var traceRoot = Path.Combine(baseDir, "RTSportActivitiesTraceData");
        if (!Directory.Exists(traceRoot)) return result;
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        foreach (var directory in Directory.EnumerateDirectories(traceRoot, "*", options).Order(StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var path = Path.Combine(directory, "traces", "gps.bin");
            if (Guid.TryParse(Path.GetFileName(directory), out var id) && File.Exists(path)) result.TryAdd(id, path);
        }
        return result;
    }

    private static double? ReadDistance(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("distance", out var d) &&
                d.ValueKind == JsonValueKind.Number && d.TryGetDouble(out var meters) && double.IsFinite(meters) && meters >= 0 ? meters : null;
        }
        catch (JsonException) { return null; }
    }

    private static void CopyFile(string source, string target, CancellationToken ct)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
        CopyLimited(input, output, MaxSourceBytes, ct);
    }

    private static void CopyLimited(Stream input, Stream output, long limit, CancellationToken ct)
    {
        var buffer = new byte[81920];
        long total = 0;
        int count;
        while ((count = input.Read(buffer)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            total += count;
            if (total > limit) throw new InvalidDataException("Source exceeds its expected size or safety limit.");
            output.Write(buffer, 0, count);
        }
    }

    private static bool DeleteTemporary(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (!DeleteTemporary(scratch)) warnings.Add("Temporary files could not be removed. Clean the adidas-gpx temporary folder after closing the app.");
    }
}
