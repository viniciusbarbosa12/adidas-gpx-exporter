using System.Buffers.Binary;

namespace AdidasGpx;

public readonly record struct GpsPoint(DateTimeOffset Time, double Latitude, double Longitude, double Elevation);

public static class GpsTrace
{
    public const int RecordSize = 38;
    public const int HeaderSize = 4;
    public const long MaxFileBytes = 64L * 1024 * 1024;

    public static IReadOnlyList<GpsPoint> Read(string path, CancellationToken ct = default)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxFileBytes) throw new InvalidDataException("GPS trace exceeds the 64 MiB safety limit.");
        var data = new byte[checked((int)stream.Length)];
        int offset = 0;
        while (offset < data.Length)
        {
            ct.ThrowIfCancellationRequested();
            int read = stream.Read(data, offset, Math.Min(81920, data.Length - offset));
            if (read == 0) throw new InvalidDataException("GPS trace changed or was truncated while reading.");
            offset += read;
        }
        return Decode(data, ct);
    }

    public static IReadOnlyList<GpsPoint> Decode(ReadOnlySpan<byte> data, CancellationToken ct = default)
    {
        if (data.Length < HeaderSize) throw new InvalidDataException("Missing GPS header.");
        uint count = BinaryPrimitives.ReadUInt32BigEndian(data);
        if (count < 2 || HeaderSize + (long)count * RecordSize != data.Length)
            throw new InvalidDataException("Unsupported GPS layout or incomplete trace (expected 38-byte records and at least two points).");
        var points = new List<GpsPoint>((int)count);
        for (int i = 0; i < count; i++)
        {
            if (i % 1024 == 0) ct.ThrowIfCancellationRequested();
            var r = data.Slice(HeaderSize + i * RecordSize, RecordSize);
            var ms = BinaryPrimitives.ReadInt64BigEndian(r);
            var lon = BinaryPrimitives.ReadSingleBigEndian(r[8..]);
            var lat = BinaryPrimitives.ReadSingleBigEndian(r[12..]);
            var ele = BinaryPrimitives.ReadSingleBigEndian(r[16..]);
            if (!float.IsFinite(lat) || !float.IsFinite(lon) || !float.IsFinite(ele) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180)
                throw new InvalidDataException($"Invalid coordinates at record {i}.");
            if (ms < 0 || ms > 253402300799999L)
                throw new InvalidDataException($"Invalid timestamp at record {i}.");
            var time = DateTimeOffset.FromUnixTimeMilliseconds(ms);
            if (points.Count > 0 && time < points[^1].Time)
                throw new InvalidDataException($"Non-monotonic timestamps at record {i}.");
            points.Add(new(time, lat, lon, ele));
        }
        return points;
    }
}
