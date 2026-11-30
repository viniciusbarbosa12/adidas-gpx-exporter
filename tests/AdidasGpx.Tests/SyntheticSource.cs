using System.Buffers.Binary;
using Microsoft.Data.Sqlite;

namespace AdidasGpx.Tests;

public sealed class SyntheticSource : IDisposable
{
    public const string Id = "aaaaaaaa-aaaa-4aaa-aaaa-aaaaaaaaaaaa";
    public const string NoGpsId = "bbbbbbbb-bbbb-4bbb-bbbb-bbbbbbbbbbbb";
    public string Root { get; } = Directory.CreateTempSubdirectory("adidas-test-").FullName;
    public string Documents => Path.Combine(Root, "Documents");
    public string Database => Path.Combine(Documents, "RTSportActivities", "sport-activities-fixture.sqlite");
    public string Trace => Path.Combine(Documents, "RTSportActivitiesTraceData", Id, "traces", "gps.bin");

    public SyntheticSource()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Database)!);
        Execute("""
            CREATE TABLE SportActivity(id TEXT, startTime INTEGER, duration REAL, sportType INTEGER,
            trackMetricsFeature TEXT, deletedAt INTEGER, serverDeletedAt INTEGER, invalid INTEGER);
            INSERT INTO SportActivity VALUES ('aaaaaaaa-aaaa-4aaa-aaaa-aaaaaaaaaaaa', 1700000000000, 2000, 1, '{"distance":15}', NULL, NULL, 0);
            INSERT INTO SportActivity VALUES ('bbbbbbbb-bbbb-4bbb-bbbb-bbbbbbbbbbbb', 1699999000000, 1000, 19, NULL, NULL, NULL, 0);
            """);
        Directory.CreateDirectory(Path.GetDirectoryName(Trace)!);
        File.WriteAllBytes(Trace, GpsBytes());
    }

    public SqliteConnection Connect()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Database, Pooling = false }.ToString());
        db.Open();
        return db;
    }

    public void Execute(string sql)
    {
        using var db = Connect();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public static byte[] GpsBytes()
    {
        var data = new byte[4 + 2 * GpsTrace.RecordSize];
        BinaryPrimitives.WriteUInt32BigEndian(data, 2);
        for (int i = 0; i < 2; i++)
        {
            var record = data.AsSpan(4 + i * GpsTrace.RecordSize);
            BinaryPrimitives.WriteInt64BigEndian(record, 1700000000000L + i * 2000);
            BinaryPrimitives.WriteSingleBigEndian(record[8..], 120.25f + i * 0.0001f);
            BinaryPrimitives.WriteSingleBigEndian(record[12..], 0.5f + i * 0.0001f);
            BinaryPrimitives.WriteSingleBigEndian(record[16..], 10.25f + i * 2.25f);
        }
        return data;
    }

    public void Dispose() => Directory.Delete(Root, true);
}
