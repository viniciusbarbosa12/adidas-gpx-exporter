using AdidasGpx;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;

var root = Directory.CreateTempSubdirectory("adidas-test-").FullName;
try
{
    // All fixture values are synthetic, not from a user's workout.
    var id = Guid.Parse("aaaaaaaa-aaaa-4aaa-aaaa-aaaaaaaaaaaa").ToString();
    var noGps = Guid.Parse("bbbbbbbb-bbbb-4bbb-bbbb-bbbbbbbbbbbb").ToString();
    var sample = Path.Combine(root, "sample");
    var dbDir = Directory.CreateDirectory(Path.Combine(sample, "RTSportActivities")).FullName;
    var dbPath = Path.Combine(dbDir, "sport-activities-fixture.sqlite");
    using (var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString()))
    {
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE SportActivity(id TEXT, startTime INTEGER, duration REAL, sportType INTEGER,
            trackMetricsFeature TEXT, deletedAt INTEGER, serverDeletedAt INTEGER, invalid INTEGER);
            INSERT INTO SportActivity VALUES ($id, 1700000000000, 2000, 1, '{"distance":15}', NULL, NULL, 0);
            INSERT INTO SportActivity VALUES ($noGps, 1699999000000, 1000, 19, NULL, NULL, NULL, 0);
            INSERT INTO SportActivity VALUES ('cccccccc-cccc-4ccc-cccc-cccccccccccc', 1699999000000, 1000, 1, NULL, 1, NULL, 0);
            """;
        cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$noGps", noGps);
        cmd.ExecuteNonQuery();
    }
    var dir = Directory.CreateDirectory(Path.Combine(sample, "RTSportActivitiesTraceData", id, "traces")).FullName;
    var raw = new byte[4 + 2 * GpsTrace.RecordSize];
    BinaryPrimitives.WriteUInt32BigEndian(raw, 2);
    Put(0, 1700000000000L, 120.25f, 0.5f, 10.25f);
    Put(1, 1700000002000L, 120.2501f, 0.5001f, 12.5f);
    File.WriteAllBytes(Path.Combine(dir, "gps.bin"), raw);
    var decoded = GpsTrace.Decode(raw);
    Check(decoded.Count == 2 && decoded[0].Latitude == 0.5 && decoded[0].Longitude == 120.25, "coordinate order and count");
    Check(decoded[1].Time.ToUnixTimeMilliseconds() == 1700000002000L && decoded[1].Elevation == 12.5, "time and altitude");
    Reject(raw[..^1], "truncated binary");
    var reversed = (byte[])raw.Clone(); BinaryPrimitives.WriteInt64BigEndian(reversed.AsSpan(42), 1699999999000L);
    Reject(reversed, "reversed time");
    var invalid = (byte[])raw.Clone(); BinaryPrimitives.WriteSingleBigEndian(invalid.AsSpan(16), 91);
    Reject(invalid, "invalid latitude");
    var zip = Path.Combine(root, "sample.zip"); ZipFile.CreateFromDirectory(sample, zip, CompressionLevel.Fastest, true);
    foreach (var input in new[] { sample, zip })
    {
        using var source = ActivitySource.Open(input);
        var activities = source.List();
        Check(activities.Count == 2 && activities[0].Id == id && activities[1].TracePath is null, "database selection and missing GPS");
        Check(activities[0].DistanceMeters == 15 && activities[0].Duration == TimeSpan.FromSeconds(2), "database units");
        var output = Path.Combine(root, Guid.NewGuid() + ".gpx");
        GpxWriter.Write(output, activities[0], GpsTrace.Read(activities[0].TracePath!));
        XNamespace ns = "http://www.topografix.com/GPX/1/1";
        var points = XDocument.Load(output).Descendants(ns + "trkpt").ToArray();
        Check(points.Length == 2 && (string?)points[0].Attribute("lat") == "0.5" && (string?)points[0].Attribute("lon") == "120.25", "GPX coordinates");
        Check((string?)points[0].Element(ns + "time") == "2023-11-14T22:13:20.000Z", "UTC GPX time");
        try { GpxWriter.Write(output, activities[0], decoded); throw new Exception("Expected no overwrite"); } catch (IOException) { }
    }
    Console.WriteLine("All synthetic checks passed.");
    void Put(int i, long time, float lon, float lat, float ele)
    {
        var r = raw.AsSpan(4 + i * GpsTrace.RecordSize);
        BinaryPrimitives.WriteInt64BigEndian(r, time); BinaryPrimitives.WriteSingleBigEndian(r[8..], lon);
        BinaryPrimitives.WriteSingleBigEndian(r[12..], lat); BinaryPrimitives.WriteSingleBigEndian(r[16..], ele);
    }
}
finally { Directory.Delete(root, true); }
static void Check(bool value, string name) { if (!value) throw new Exception("Failed: " + name); Console.WriteLine("PASS: " + name); }
static void Reject(byte[] data, string name) { try { GpsTrace.Decode(data); throw new Exception("Expected rejection: " + name); } catch (InvalidDataException) { Console.WriteLine("PASS: " + name); } }
