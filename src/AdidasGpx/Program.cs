using AdidasGpx;
using System.Globalization;

try
{
    if (args.Length == 0 || args[0] is "--help" or "-h")
    {
        Console.WriteLine("""
            Adidas GPX Exporter (unofficial)
              AdidasGpx <folder-or-zip>                        Interactive selection
              AdidasGpx list <folder-or-zip>                   List activities
              AdidasGpx export <folder-or-zip> <id> [out.gpx] Export one activity
              AdidasGpx upload <file.gpx>                      Upload via Strava API (optional)
            Dates in list are UTC. GPS means a local trace exists, not necessarily valid.
            """);
        return 0;
    }
    if (args[0] == "upload" && args.Length == 2)
    {
        var token = Environment.GetEnvironmentVariable("STRAVA_ACCESS_TOKEN");
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("Set STRAVA_ACCESS_TOKEN with an OAuth token authorized for activity:write.");
        await StravaUpload.UploadAsync(args[1], token);
        return 0;
    }
    bool list = args[0] == "list", export = args[0] == "export";
    if (list && args.Length != 2 || export && args.Length is not (3 or 4) || !list && !export && args.Length != 1)
        throw new ArgumentException("Invalid arguments. See --help.");
    using var source = ActivitySource.Open(list || export ? args[1] : args[0]);
    var activities = source.List();
    if (export)
    {
        var activity = activities.SingleOrDefault(a => a.Id.Equals(args[2], StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("Activity ID not found.");
        Export(activity, args.Length == 4 ? args[3] : activity.DefaultFileName);
        return 0;
    }
    var available = activities.Where(a => a.TracePath is not null).ToArray();
    Console.WriteLine($"{activities.Count} activities; {available.Length} with a local GPS trace.");
    if (list)
    {
        foreach (var a in activities) Print(a);
        return 0;
    }
    if (available.Length == 0) return 0;
    for (int i = 0; i < available.Length; i++) { Console.Write($"{i + 1,3}. "); Print(available[i]); }
    Console.Write("Choose a number to export (Enter cancels): ");
    var choice = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(choice)) return 0;
    if (!int.TryParse(choice, out var number) || number < 1 || number > available.Length) throw new ArgumentException("Invalid activity number.");
    var selected = available[number - 1];
    Console.Write($"Output file [{selected.DefaultFileName}]: ");
    var output = Console.ReadLine();
    Export(selected, string.IsNullOrWhiteSpace(output) ? selected.DefaultFileName : output.Trim());
    return 0;
}
catch (Exception ex) when (ex is not OutOfMemoryException)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 1;
}

static void Print(Activity a)
{
    var km = a.DistanceMeters is { } d ? (d / 1000).ToString("F2", CultureInfo.InvariantCulture) + " km" : "-- km";
    var duration = a.Duration?.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture) ?? "--:--:--";
    Console.WriteLine($"{a.Start:yyyy-MM-dd HH:mm:ss} UTC | {a.Sport,-12} | {km,10} | {duration} | {(a.TracePath is null ? "no GPS" : "GPS")} | {a.Id}");
}

static void Export(Activity a, string path)
{
    if (a.TracePath is null) throw new InvalidDataException("No full GPS trace is cached locally for this activity.");
    if (!path.EndsWith(".gpx", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Output must end in .gpx.");
    var points = GpsTrace.Read(a.TracePath);
    GpxWriter.Write(path, a, points);
    Console.WriteLine($"Exported {points.Count} points to {Path.GetFullPath(path)}");
    Console.WriteLine("Import: https://www.strava.com/upload/select");
}
