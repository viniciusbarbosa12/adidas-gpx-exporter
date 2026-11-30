namespace AdidasGpx;

public enum ExportOutcome { Exported, Skipped, Failed, Cancelled }
public sealed record ExportResult(string ActivityId, string Path, ExportOutcome Outcome, string Message);

public static class ActivityExporter
{
    public static int Export(Activity activity, string path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (activity.TracePath is null) throw new InvalidDataException("No full GPS trace is cached locally for this activity.");
        if (!path.EndsWith(".gpx", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Output must end in .gpx.");
        var points = GpsTrace.Read(activity.TracePath, ct);
        GpxWriter.Write(path, activity, points, ct);
        return points.Count;
    }

    public static IReadOnlyList<ExportResult> ExportMany(IReadOnlyList<Activity> activities, string directory,
        CancellationToken ct = default, IProgress<OperationProgress>? progress = null)
    {
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("Choose an existing export folder.");
        var results = new List<ExportResult>();
        for (int i = 0; i < activities.Count; i++)
        {
            var activity = activities[i];
            var path = Path.Combine(directory, activity.DefaultFileName);
            if (ct.IsCancellationRequested) results.Add(new(activity.Id, path, ExportOutcome.Cancelled, "Cancelled before export."));
            else if (activity.TracePath is null) results.Add(new(activity.Id, path, ExportOutcome.Skipped, "No local GPS trace."));
            else if (File.Exists(path)) results.Add(new(activity.Id, path, ExportOutcome.Skipped, "Output already exists."));
            else
            {
                try
                {
                    int count = Export(activity, path, ct);
                    results.Add(new(activity.Id, path, ExportOutcome.Exported, $"Exported {count} points."));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    results.Add(new(activity.Id, path, ExportOutcome.Cancelled, "Cancelled during export."));
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                {
                    results.Add(new(activity.Id, path, ExportOutcome.Failed, ex.Message));
                }
            }
            progress?.Report(new("Exporting activities", i + 1, activities.Count));
        }
        return results;
    }
}
