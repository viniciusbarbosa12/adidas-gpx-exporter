using System.Diagnostics;
using Xunit;

namespace AdidasGpx.Tests;

public class CliTests
{
    [Theory]
    [InlineData("--help", 0, "AdidasGpx export")]
    [InlineData("list", 1, "Invalid arguments")]
    [InlineData("export", 1, "Invalid arguments")]
    [InlineData("upload sample.gpx", 1, "STRAVA_ACCESS_TOKEN")]
    public async Task PreservesHelpArgumentsAndUploadTokenRequirement(string arguments, int exitCode, string expected)
    {
        var result = await Run(arguments.Split(' '));
        Assert.Equal(exitCode, result.ExitCode);
        Assert.Contains(expected, result.Output);
    }

    [Fact]
    public async Task SupportsListExportAndInteractiveSelection()
    {
        using var fixture = new SyntheticSource();
        var listed = await Run(["list", fixture.Documents]);
        Assert.Equal(0, listed.ExitCode);
        Assert.Contains("2 activities; 1 with a local GPS trace", listed.Output);
        Assert.Contains("UTC", listed.Output);
        var output = Path.Combine(fixture.Root, "cli.gpx");
        Assert.Equal(0, (await Run(["export", fixture.Documents, SyntheticSource.Id, output])).ExitCode);
        Assert.Equal(1, (await Run(["export", fixture.Documents, SyntheticSource.Id, output])).ExitCode);
        var interactive = Path.Combine(fixture.Root, "interactive.gpx");
        Assert.Equal(0, (await Run([fixture.Documents], $"1{Environment.NewLine}{interactive}{Environment.NewLine}")).ExitCode);
        Assert.Equal(File.ReadAllBytes(output), File.ReadAllBytes(interactive));
        Assert.Equal(1, (await Run(["export", fixture.Documents, SyntheticSource.NoGpsId, Path.Combine(fixture.Root, "missing.gpx")])).ExitCode);
    }

    private static async Task<(int ExitCode, string Output)> Run(string[] args, string input = "")
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = directory.Parent!.Name;
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src", "AdidasGpx"))) directory = directory.Parent;
        Assert.NotNull(directory);
        var dll = Path.Combine(directory.FullName, "src", "AdidasGpx", "bin", configuration, "net10.0", "AdidasGpx.dll");
        var packaged = Environment.GetEnvironmentVariable("ADIDAS_GPX_PACKAGED_CLI");
        var start = new ProcessStartInfo(packaged ?? "dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, CreateNoWindow = true };
        if (packaged is null) start.ArgumentList.Add(dll);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        start.Environment.Remove("STRAVA_ACCESS_TOKEN");
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { process.Kill(entireProcessTree: true); throw; }
        return (process.ExitCode, await stdout + await stderr);
    }
}
