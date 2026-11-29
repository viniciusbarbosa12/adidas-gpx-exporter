using System.Net.Http.Headers;
using System.Text.Json;

namespace AdidasGpx;

public static class StravaUpload
{
    public static async Task UploadAsync(string path, string token, CancellationToken ct = default)
    {
        if (!path.EndsWith(".gpx", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Select a GPX file.");
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri("https://www.strava.com/api/v3/") };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var form = new MultipartFormDataContent();
        using var file = File.OpenRead(path);
        var content = new StreamContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/gpx+xml");
        form.Add(content, "file", Path.GetFileName(path));
        form.Add(new StringContent("gpx"), "data_type");
        using var response = await client.PostAsync("uploads", form, ct);
        var uploadId = await ReadStatus(response, ct);
        if (uploadId is null) return;
        Console.WriteLine($"Upload ID: {uploadId}. Checking processing status...");
        for (int i = 0; i < 10; i++)
        {
            await Task.Delay(TimeSpan.FromSeconds(3), ct);
            using var status = await client.GetAsync($"uploads/{uploadId.Value}", ct);
            if (await ReadStatus(status, ct) is null) return;
        }
        Console.WriteLine("Still processing. Check your Strava activities before retrying to avoid duplicates.");
    }

    private static async Task<long?> ReadStatus(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Strava returned HTTP {(int)response.StatusCode}. Check token/scope, rate limits and the Strava website before retrying.");
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(error.GetString()))
            throw new InvalidOperationException($"Strava upload error: {error.GetString()}");
        if (root.TryGetProperty("activity_id", out var activity) && activity.ValueKind == JsonValueKind.Number && activity.TryGetInt64(out long id) && id > 0)
        {
            Console.WriteLine($"Activity ready: https://www.strava.com/activities/{id}"); return null;
        }
        if (root.TryGetProperty("id", out var upload) && upload.TryGetInt64(out long uploadId) && uploadId > 0) return uploadId;
        throw new InvalidDataException("Unexpected Strava upload response. Check Strava before retrying.");
    }
}
