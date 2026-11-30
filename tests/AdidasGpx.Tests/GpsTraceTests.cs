using System.Buffers.Binary;
using Xunit;

namespace AdidasGpx.Tests;

public class GpsTraceTests
{
    [Fact]
    public void PreservesCoordinateOrderElevationAndMilliseconds()
    {
        var points = GpsTrace.Decode(SyntheticSource.GpsBytes());
        Assert.Equal(2, points.Count);
        Assert.Equal(120.25, points[0].Longitude);
        Assert.Equal(0.5, points[0].Latitude);
        Assert.Equal(12.5, points[1].Elevation);
        Assert.Equal(1700000002000L, points[1].Time.ToUnixTimeMilliseconds());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(41)]
    [InlineData(79)]
    public void RejectsIncompleteLayouts(int length) => Assert.Throws<InvalidDataException>(() => GpsTrace.Decode(SyntheticSource.GpsBytes()[..length]));

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(3u)]
    [InlineData(uint.MaxValue)]
    public void RejectsIncorrectCounts(uint count)
    {
        var data = SyntheticSource.GpsBytes();
        BinaryPrimitives.WriteUInt32BigEndian(data, count);
        Assert.Throws<InvalidDataException>(() => GpsTrace.Decode(data));
    }

    [Theory]
    [InlineData(12, 181f)]
    [InlineData(16, 91f)]
    [InlineData(12, float.NaN)]
    [InlineData(16, float.PositiveInfinity)]
    [InlineData(20, float.NegativeInfinity)]
    public void RejectsInvalidCoordinates(int offset, float value)
    {
        var data = SyntheticSource.GpsBytes();
        BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(offset), value);
        Assert.Throws<InvalidDataException>(() => GpsTrace.Decode(data));
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(253402300800000L)]
    [InlineData(1699999999999L)]
    public void RejectsInvalidOrDecreasingTime(long time)
    {
        var data = SyntheticSource.GpsBytes();
        BinaryPrimitives.WriteInt64BigEndian(data.AsSpan(42), time);
        Assert.Throws<InvalidDataException>(() => GpsTrace.Decode(data));
    }

    [Fact]
    public void AllowsEqualTimesAndBoundaryCoordinates()
    {
        var data = SyntheticSource.GpsBytes();
        BinaryPrimitives.WriteInt64BigEndian(data.AsSpan(42), 1700000000000L);
        BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(12), -180);
        BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(16), -90);
        Assert.Equal(2, GpsTrace.Decode(data).Count);
    }

    [Fact]
    public void ChecksCancellationAndFileSizeBeforeAllocating()
    {
        using var fixture = new SyntheticSource();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => GpsTrace.Decode(SyntheticSource.GpsBytes(), cancellation.Token));
        using (var file = File.OpenWrite(fixture.Trace)) file.SetLength(GpsTrace.MaxFileBytes + 1);
        Assert.Throws<InvalidDataException>(() => GpsTrace.Read(fixture.Trace));
    }
}
