using AdidasGpx.Desktop;
using AdidasGpx.Tests;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(AdidasGpx.Desktop.Tests.TestAppBuilder))]

namespace AdidasGpx.Desktop.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

public class DesktopTests
{
    [AvaloniaFact]
    public async Task WindowLoadsActivitiesAndSearchBindingUpdatesTheTable()
    {
        using var fixture = new SyntheticSource();
        using var model = new MainWindowViewModel();
        var window = new MainWindow(model);
        window.Show();
        try
        {
            Assert.False(window.FindControl<Button>("ExportCurrentButton")!.IsEnabled);
            Assert.False(window.FindControl<Button>("ExportSelectedButton")!.IsEnabled);
            await model.LoadAsync(fixture.Documents);
            Dispatcher.UIThread.RunJobs();
            var grid = window.FindControl<DataGrid>("ActivityGrid")!;
            Assert.Equal(2, grid.ItemsSource.Cast<ActivityRow>().Count());
            Assert.Contains(grid.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Running");
            var row = model.Activities[0];
            model.CurrentActivity = row;
            Dispatcher.UIThread.RunJobs();
            Assert.True(window.FindControl<Button>("ExportCurrentButton")!.IsEnabled);
            Assert.Equal("Available (unvalidated)", row.GpsStatus);
            var search = window.FindControl<TextBox>("SearchBox")!;
            search.Focus();
            window.KeyTextInput("Walking");
            Dispatcher.UIThread.RunJobs();
            Assert.Single(model.Activities);
            Assert.Equal("Walking", model.Activities[0].Sport);
            Assert.False(window.FindControl<Button>("ExportCurrentButton")!.IsEnabled);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task DateFiltersAreInclusiveAndHiddenRowsAreDeselected()
    {
        using var fixture = new SyntheticSource();
        fixture.Execute("UPDATE SportActivity SET startTime=1699913600000 WHERE id='bbbbbbbb-bbbb-4bbb-bbbb-bbbbbbbbbbbb';");
        using var model = new MainWindowViewModel();
        await model.LoadAsync(fixture.Documents);
        model.SelectVisible();
        Assert.True(model.CanExportSelected);
        var day = model.Activities[0].Activity.Start.LocalDateTime.Date;
        model.FromDate = model.ToDate = day;
        Assert.Single(model.Activities);
        model.SearchText = "Walking";
        Assert.Empty(model.Activities);
        Assert.False(model.CanExportSelected);
        model.ResetFilters();
        Assert.Equal(2, model.Activities.Count);
        Assert.All(model.Activities, row => Assert.False(row.IsSelected));
        model.FromDate = day.AddDays(1);
        model.ToDate = day;
        Assert.NotEmpty(model.FilterError);
        Assert.Empty(model.Activities);
        model.ResetFilters();
        Assert.Empty(model.FilterError);
    }

    [AvaloniaFact]
    public async Task ExportsIndividualAndBulkWithClearResults()
    {
        using var fixture = new SyntheticSource();
        using var model = new MainWindowViewModel();
        await model.LoadAsync(fixture.Documents);
        model.CurrentActivity = model.Activities[0];
        string output = Path.Combine(fixture.Root, "single.gpx");
        await model.ExportCurrentAsync(output);
        Assert.True(File.Exists(output));
        Assert.Equal("Validated", model.Activities[0].GpsStatus);
        model.SelectVisible();
        await model.ExportSelectedAsync(fixture.Root);
        Assert.Contains("1 exported", model.Status);
        await model.ExportSelectedAsync(fixture.Root);
        Assert.Contains("1 skipped", model.Status);
        Assert.Contains("already exists", model.Details);
        Assert.False(model.IsBusy);
        Assert.True(model.CanExportSelected);
        model.ClearSelection();
        Assert.False(model.CanExportSelected);
    }

    [AvaloniaFact]
    public async Task FailedAndCancelledImportsPreserveThePreviousSource()
    {
        using var fixture = new SyntheticSource();
        using var model = new MainWindowViewModel();
        await model.LoadAsync(fixture.Documents);
        var previous = model.Activities[0];
        await model.LoadAsync(Path.Combine(fixture.Root, "missing.zip"));
        Assert.Same(previous, model.Activities[0]);
        Assert.Contains("Could not open", model.Status);
        Assert.True(model.HasDetails);
        var progressStates = new List<bool>();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(model.IsProgressIndeterminate)) progressStates.Add(model.IsProgressIndeterminate);
        };
        var loading = model.LoadAsync(fixture.Documents);
        Assert.True(model.IsBusy);
        Assert.Contains(true, progressStates);
        Assert.False(model.CanExportSelected);
        Assert.False(model.CanSelect);
        model.Cancel();
        await loading;
        Assert.Contains("cancelled", model.Status);
        Assert.Same(previous, model.Activities[0]);
        Assert.False(model.IsBusy);
    }

    [AvaloniaFact]
    public async Task ExportFailuresRemainVisibleAndDoNotDisableFurtherWork()
    {
        using var fixture = new SyntheticSource();
        File.WriteAllText(fixture.Trace, "bad");
        using var model = new MainWindowViewModel();
        await model.LoadAsync(fixture.Documents);
        model.CurrentActivity = model.Activities[0];
        await model.ExportCurrentAsync(Path.Combine(fixture.Root, "bad.gpx"));
        Assert.Equal("Invalid / unsupported", model.Activities[0].GpsStatus);
        Assert.True(model.HasDetails);
        Assert.False(File.Exists(Path.Combine(fixture.Root, "bad.gpx")));
        model.SelectVisible();
        await model.ExportSelectedAsync(fixture.Root);
        Assert.Contains("1 failed", model.Status);
        Assert.True(model.IsIdle);
    }

    [Fact]
    public void MissingGpsCannotBeSelectedAndPaceUsesRecordedSummary()
    {
        var row = new ActivityRow(new Activity(SyntheticSource.Id, DateTimeOffset.UnixEpoch, TimeSpan.FromMinutes(25), 1, 5000, null));
        row.IsSelected = true;
        Assert.False(row.IsSelected);
        Assert.Equal("5:00 /km", row.PaceText);
        Assert.Equal("No local GPS", row.GpsStatus);
        Assert.Equal("—", new ActivityRow(row.Activity with { DistanceMeters = 0 }).PaceText);
    }

    [AvaloniaFact]
    public async Task ReplacingAZipSourceReleasesItsExtractedTraces()
    {
        using var fixture = new SyntheticSource();
        var zip = Path.Combine(fixture.Root, "source.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(fixture.Documents, zip);
        using var model = new MainWindowViewModel();
        await model.LoadAsync(zip);
        string extracted = model.Activities[0].Activity.TracePath!;
        Assert.True(File.Exists(extracted));
        await model.LoadAsync(fixture.Documents);
        Assert.False(File.Exists(extracted));
        Assert.True(File.Exists(fixture.Trace));
        Assert.Equal(2, model.Activities.Count);
    }
}
