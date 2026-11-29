using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace AdidasGpx;

public sealed record Activity(string Id, DateTimeOffset Start, TimeSpan? Duration, int SportType,
    double? DistanceMeters, string? TracePath)
{
    public string Sport => SportType switch { 1 => "Running", 19 => "Walking", _ => $"Sport {SportType}" };
    public string? GpxType => SportType switch { 1 => "running", 19 => "walking", _ => null };
    public string DefaultFileName => $"adidas-{Start:yyyyMMdd-HHmmss}-{Id}.gpx";
}

public sealed class ActivitySource : IDisposable
{
    private readonly string scratch;
    private readonly string root;
    private ActivitySource(string scratch, string root) => (this.scratch, this.root) = (scratch, root);

    public static ActivitySource Open(string input)
    {
        input = Path.GetFullPath(input);
        var scratch = Directory.CreateTempSubdirectory("adidas-gpx-").FullName;
        try
        {
            if (Directory.Exists(input)) return new(scratch, input);
            if (!File.Exists(input) || !input.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose an Adidas Documents folder or ZIP archive.");
            // Extract only the activity databases (including WAL) and binary GPS traces.
            using var zip = ZipFile.OpenRead(input);
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                var parts = entry.FullName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2 || parts.Any(p => p is "." or ".." || p.Contains(':'))) continue;
                var db = parts[^2] == "RTSportActivities" && IsDatabaseFile(parts[^1]);
                var trace = parts.Length >= 4 && parts[^4] == "RTSportActivitiesTraceData" &&
                    Guid.TryParse(parts[^3], out _) && parts[^2] == "traces" && parts[^1] == "gps.bin";
                if (!db && !trace) continue;
                total = checked(total + entry.Length);
                if (total > 512L * 1024 * 1024) throw new InvalidDataException("Selected ZIP data exceeds 512 MiB.");
                var destination = Path.GetFullPath(Path.Combine(scratch, Path.Combine(parts)));
                if (!destination.StartsWith(scratch + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new InvalidDataException("Invalid ZIP entry path.");
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, overwrite: false);
            }
            return new(scratch, scratch);
        }
        catch { Directory.Delete(scratch, true); throw; }
    }

    private static bool IsDatabaseFile(string name) => name.StartsWith("sport-activities-", StringComparison.Ordinal) &&
        (name.EndsWith(".sqlite", StringComparison.Ordinal) || name.EndsWith(".sqlite-wal", StringComparison.Ordinal));

    public IReadOnlyList<Activity> List()
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        var databases = Directory.EnumerateFiles(root, "sport-activities-*.sqlite", options)
            .Where(p => Path.GetFileName(Path.GetDirectoryName(p)) == "RTSportActivities").ToArray();
        if (databases.Length == 0) throw new InvalidDataException("No Adidas SportActivity database found. Copy the app's Documents, not its full phone backup.");
        var activities = new Dictionary<string, Activity>(StringComparer.OrdinalIgnoreCase);
        foreach (var db in databases)
        {
            var baseDir = Directory.GetParent(Path.GetDirectoryName(db)!)!.FullName;
            var copy = Path.Combine(Directory.CreateTempSubdirectory("db-").FullName, Path.GetFileName(db));
            // Keep SQLite side effects away from the source, and preserve committed WAL rows.
            try
            {
                File.Copy(db, copy);
                if (File.Exists(db + "-wal")) File.Copy(db + "-wal", copy + "-wal");
                using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copy, Pooling = false }.ToString());
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT id, startTime, duration, sportType, trackMetricsFeature
                    FROM SportActivity
                    WHERE deletedAt IS NULL AND serverDeletedAt IS NULL AND COALESCE(invalid, 0) = 0
                    ORDER BY startTime DESC
                    """;
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    if (reader.IsDBNull(0) || reader.IsDBNull(1) || !Guid.TryParse(reader.GetString(0), out var guid)) continue;
                    var id = guid.ToString();
                    var candidate = Path.Combine(baseDir, "RTSportActivitiesTraceData", id, "traces", "gps.bin");
                    var activity = new Activity(id, DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(1)),
                        reader.IsDBNull(2) ? null : TimeSpan.FromMilliseconds(reader.GetDouble(2)),
                        reader.IsDBNull(3) ? -1 : reader.GetInt32(3),
                        reader.IsDBNull(4) ? null : ReadDistance(reader.GetString(4)), File.Exists(candidate) ? candidate : null);
                    if (!activities.TryGetValue(id, out var existing) || (existing.TracePath is null && activity.TracePath is not null))
                        activities[id] = activity;
                }
            }
            finally { Directory.Delete(Path.GetDirectoryName(copy)!, true); }
        }
        return activities.Values.OrderByDescending(a => a.Start).ToArray();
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
    public void Dispose() => Directory.Delete(scratch, true);
}
