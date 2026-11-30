using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace AdidasGpx.Desktop;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel model;
    private Task? pending;
    private bool closing;

    public MainWindow() : this(new MainWindowViewModel()) { }
    public MainWindow(MainWindowViewModel model)
    {
        InitializeComponent();
        this.model = model;
        DataContext = model;
        Closing += OnClosing;
    }

    private async void OpenZip(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Open copied Adidas Documents ZIP",
            AllowMultiple = false,
            FileTypeFilter = [new("ZIP archive") { Patterns = ["*.zip"] }]
        });
        if (files.Count > 0) await model.LoadAsync(LocalPath(files[0]));
    });

    private async void OpenFolder(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Select the parent of RTSportActivities and RTSportActivitiesTraceData", AllowMultiple = false });
        if (folders.Count > 0) await model.LoadAsync(LocalPath(folders[0]));
    });

    private async void ExportCurrent(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (!model.CanExportCurrent) return;
        var file = await StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Export activity as GPX (choose a new filename)",
            SuggestedFileName = model.CurrentActivity!.Activity.DefaultFileName,
            DefaultExtension = "gpx",
            ShowOverwritePrompt = false,
            FileTypeChoices = [new("GPX activity") { Patterns = ["*.gpx"] }]
        });
        if (file is not null) await model.ExportCurrentAsync(LocalPath(file));
    });

    private async void ExportSelected(object? sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        if (!model.CanExportSelected) return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Export selected activities here (existing files are skipped)", AllowMultiple = false });
        if (folders.Count > 0) await model.ExportSelectedAsync(LocalPath(folders[0]));
    });

    private static string LocalPath(IStorageItem item) => item.TryGetLocalPath() ?? throw new IOException("Choose a file or folder on your local filesystem.");

    private async Task RunAsync(Func<Task> action)
    {
        if (pending is not null || closing) return;
        try { pending = action(); await pending; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { model.ReportError(ex.Message); }
        finally { pending = null; }
    }

    private void SelectVisible(object? sender, RoutedEventArgs e) => model.SelectVisible();
    private void ClearSelection(object? sender, RoutedEventArgs e) => model.ClearSelection();
    private void ResetFilters(object? sender, RoutedEventArgs e) => model.ResetFilters();
    private void CancelOperation(object? sender, RoutedEventArgs e) => model.Cancel();

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (pending is not null)
        {
            e.Cancel = true;
            if (closing) return;
            closing = true;
            model.Cancel();
            try { await pending; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { model.ReportError(ex.Message); }
            pending = null;
            Close();
            return;
        }
        model.Dispose();
    }
}
