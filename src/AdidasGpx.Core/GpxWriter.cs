using System.Globalization;
using System.Xml;

namespace AdidasGpx;

public static class GpxWriter
{
    public static void Write(string output, Activity activity, IReadOnlyList<GpsPoint> points, CancellationToken ct = default)
    {
        if (points.Count < 2) throw new InvalidDataException("At least two points are required.");
        ct.ThrowIfCancellationRequested();
        output = Path.GetFullPath(output);
        if (File.Exists(output)) throw new IOException("Output file already exists. Choose another filename.");
        var temporary = Path.Combine(Path.GetDirectoryName(output)!, $".adidas-gpx-{Guid.NewGuid():N}.tmp");
        try
        {
            WriteFile(temporary, activity, points, ct);
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, output, overwrite: false);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void WriteFile(string output, Activity activity, IReadOnlyList<GpsPoint> points, CancellationToken ct)
    {
        const string ns = "http://www.topografix.com/GPX/1/1";
        using var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
        using var xml = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true });
        xml.WriteStartDocument();
        xml.WriteStartElement("gpx", ns);
        xml.WriteAttributeString("version", "1.1");
        xml.WriteAttributeString("creator", "Adidas GPX Exporter (unofficial)");
        xml.WriteStartElement("trk", ns);
        xml.WriteElementString("name", ns, $"{activity.Sport} {activity.Start:yyyy-MM-dd}");
        if (activity.GpxType is { } type) xml.WriteElementString("type", ns, type);
        xml.WriteStartElement("trkseg", ns);
        foreach (var point in points)
        {
            ct.ThrowIfCancellationRequested();
            xml.WriteStartElement("trkpt", ns);
            xml.WriteAttributeString("lat", point.Latitude.ToString("R", CultureInfo.InvariantCulture));
            xml.WriteAttributeString("lon", point.Longitude.ToString("R", CultureInfo.InvariantCulture));
            xml.WriteElementString("ele", ns, point.Elevation.ToString("R", CultureInfo.InvariantCulture));
            xml.WriteElementString("time", ns, point.Time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            xml.WriteEndElement();
        }
        xml.WriteEndElement(); xml.WriteEndElement(); xml.WriteEndElement();
    }
}
