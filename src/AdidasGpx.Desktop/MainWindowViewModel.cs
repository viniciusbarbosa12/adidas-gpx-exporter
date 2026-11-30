using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AdidasGpx.Desktop;

public sealed class MainWindowViewModel : INotifyPropertyChanged, IDisposable
{
    private ActivitySource? source;
    private List<ActivityRow> all = [];
    private CancellationTokenSource? operation;
    private string searchText = "";
    private DateTime? fromDate;
    private DateTime? toDate;
    private ActivityRow? currentActivity;
    private bool isBusy;
    private string status = "Open your copied iOS Documents folder or ZIP to get started.";
    private string details = "";
    private string sourceName = "No source selected";
    private double progress;
    private bool updatingSelection;
    public ObservableCollection<ActivityRow> Activities { get; } = [];
    public string SearchText { get => searchText; set { searchText = value; RefreshFilter(); OnPropertyChanged(); } }
    public DateTime? FromDate { get => fromDate; set { fromDate = value; RefreshFilter(); OnPropertyChanged(); } }
    public DateTime? ToDate { get => toDate; set { toDate = value; RefreshFilter(); OnPropertyChanged(); } }
    public ActivityRow? CurrentActivity { get => currentActivity; set { currentActivity = value; OnPropertyChanged(); NotifyActions(); } }
    public bool IsBusy { get => isBusy; private set { isBusy = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsIdle)); OnPropertyChanged(nameof(IsProgressIndeterminate)); NotifyActions(); } }
    public bool IsIdle => !IsBusy;
    public bool CanExportCurrent => IsIdle && CurrentActivity?.HasGps == true;
    public bool CanExportSelected => IsIdle && Activities.Any(a => a.IsSelected);
    public bool CanSelect => IsIdle && Activities.Any(a => a.HasGps);
    public bool HasActivities => Activities.Count > 0;
    public bool ShowEmpty => !HasActivities && IsIdle;
    public bool HasDetails => !string.IsNullOrEmpty(Details);
    public string SelectionText => $"{Activities.Count} of {all.Count} activities · {Activities.Count(a => a.IsSelected)} selected";
    public string FilterError => FromDate?.Date > ToDate?.Date ? "The start date must be on or before the end date." : "";
    public string EmptyText => all.Count == 0 ? "Your activities will appear here" : "No activities match these filters";
    public string Status { get => status; private set { status = value; OnPropertyChanged(); } }
    public string Details { get => details; private set { details = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasDetails)); } }
    public string SourceName { get => sourceName; private set { sourceName = value; OnPropertyChanged(); } }
    public double Progress { get => progress; private set { progress = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsProgressIndeterminate)); } }
    public bool IsProgressIndeterminate => IsBusy && Progress == 0;

    public async Task LoadAsync(string input)
    {
        if (IsBusy) return;
        BeginOperation("Opening activity source…");
        var cancellation = operation!;
        ActivitySource? opened = null;
        try
        {
            var reporting = CreateProgress(cancellation);
            var loaded = await Task.Run(() =>
            {
                opened = ActivitySource.Open(input, cancellation.Token, reporting);
                return opened.List(cancellation.Token, reporting);
            });
            cancellation.Token.ThrowIfCancellationRequested();
            int previousWarnings = source?.Warnings.Count ?? 0;
            source?.Dispose();
            var cleanupWarnings = source?.Warnings.Skip(previousWarnings).ToArray() ?? [];
            source = opened!;
            opened = null;
            foreach (var row in all) row.PropertyChanged -= RowChanged;
            all = loaded.Select(a => new ActivityRow(a)).ToList();
            foreach (var row in all) row.PropertyChanged += RowChanged;
            searchText = "";
            fromDate = toDate = null;
            OnPropertyChanged(nameof(SearchText));
            OnPropertyChanged(nameof(FromDate));
            OnPropertyChanged(nameof(ToDate));
            CurrentActivity = null;
            RefreshFilter();
            SourceName = Path.GetFileName(Path.TrimEndingDirectorySeparator(input));
            Details = string.Join(Environment.NewLine, source.Warnings.Concat(cleanupWarnings));
            Status = $"Loaded {all.Count} activities. {all.Count(a => a.HasGps)} have a local GPS file; validation happens on export.";
        }
        catch (OperationCanceledException) { Status = "Opening cancelled. Your previous source is still available."; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status = "Could not open this source. Your previous source is still available.";
            Details = ex.Message;
        }
        finally
        {
            opened?.Dispose();
            EndOperation();
        }
    }

    public async Task ExportCurrentAsync(string path)
    {
        if (!CanExportCurrent) return;
        var row = CurrentActivity!;
        BeginOperation("Validating GPS and exporting activity…");
        var cancellation = operation!;
        try
        {
            int count = await Task.Run(() => ActivityExporter.Export(row.Activity, path, cancellation.Token));
            row.GpsStatus = "Validated";
            Status = $"Exported {count} GPS points.";
            Details = "Saved to " + Path.GetFullPath(path);
        }
        catch (OperationCanceledException) { Status = "Export cancelled. No incomplete GPX was saved."; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (ex is InvalidDataException) row.GpsStatus = "Invalid / unsupported";
            Status = "Could not export this activity.";
            Details = ex.Message;
        }
        finally { EndOperation(); }
    }

    public async Task ExportSelectedAsync(string directory)
    {
        if (!CanExportSelected) return;
        var selected = Activities.Where(a => a.IsSelected).ToArray();
        BeginOperation("Exporting selected activities…");
        var cancellation = operation!;
        try
        {
            var reporting = CreateProgress(cancellation);
            var results = await Task.Run(() => ActivityExporter.ExportMany(selected.Select(a => a.Activity).ToArray(), directory, cancellation.Token, reporting));
            var byId = results.ToDictionary(r => r.ActivityId);
            foreach (var row in selected)
            {
                if (byId[row.Activity.Id].Outcome == ExportOutcome.Exported) row.GpsStatus = "Validated";
                else if (byId[row.Activity.Id].Outcome == ExportOutcome.Failed) row.GpsStatus = "Export failed (see details)";
            }
            Status = string.Join(" · ", Enum.GetValues<ExportOutcome>().Select(outcome => $"{results.Count(r => r.Outcome == outcome)} {outcome.ToString().ToLowerInvariant()}"));
            Details = string.Join(Environment.NewLine, results.Select(r => $"{r.Outcome}: {Path.GetFileName(r.Path)} — {r.Message}"));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status = "Could not complete the export.";
            Details = ex.Message;
        }
        finally { EndOperation(); }
    }

    public void SelectVisible()
    {
        if (IsBusy) return;
        updatingSelection = true;
        foreach (var row in Activities) row.IsSelected = row.HasGps;
        updatingSelection = false;
        NotifyActions();
    }

    public void ClearSelection()
    {
        if (IsBusy) return;
        updatingSelection = true;
        foreach (var row in all) row.IsSelected = false;
        updatingSelection = false;
        NotifyActions();
    }

    public void ResetFilters()
    {
        SearchText = "";
        FromDate = ToDate = null;
    }

    public void Cancel() => operation?.Cancel();
    public void ReportError(string message) { Status = "The operation could not be started."; Details = message; }

    private void RefreshFilter()
    {
        var filtered = all.Where(row => string.IsNullOrEmpty(FilterError) &&
            (FromDate is null || row.Activity.Start.LocalDateTime.Date >= FromDate.Value.Date) &&
            (ToDate is null || row.Activity.Start.LocalDateTime.Date <= ToDate.Value.Date) &&
            (string.IsNullOrWhiteSpace(SearchText) || $"{row.Activity.Id} {row.Sport} {row.StartText}".Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
        var visible = filtered.ToHashSet();
        updatingSelection = true;
        foreach (var row in all.Where(r => !visible.Contains(r))) row.IsSelected = false;
        updatingSelection = false;
        Activities.Clear();
        foreach (var row in filtered) Activities.Add(row);
        if (CurrentActivity is not null && !visible.Contains(CurrentActivity)) CurrentActivity = null;
        OnPropertyChanged(nameof(FilterError));
        OnPropertyChanged(nameof(EmptyText));
        NotifyActions();
    }

    private IProgress<OperationProgress> CreateProgress(CancellationTokenSource cancellation) => new Progress<OperationProgress>(value =>
    {
        if (operation != cancellation || cancellation.IsCancellationRequested) return;
        Progress = value.Percentage;
        Status = $"{value.Message} ({value.Completed}/{value.Total})";
    });

    private void BeginOperation(string message)
    {
        operation = new CancellationTokenSource();
        Details = "";
        Progress = 0;
        Status = message;
        IsBusy = true;
    }

    private void EndOperation()
    {
        operation?.Dispose();
        operation = null;
        IsBusy = false;
        Progress = 0;
    }

    private void RowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!updatingSelection && e.PropertyName == nameof(ActivityRow.IsSelected)) NotifyActions();
    }

    private void NotifyActions()
    {
        foreach (var property in new[] { nameof(CanExportCurrent), nameof(CanExportSelected), nameof(CanSelect), nameof(SelectionText), nameof(HasActivities), nameof(ShowEmpty) }) OnPropertyChanged(property);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new(property));
    public void Dispose()
    {
        if (IsBusy) throw new InvalidOperationException("Cancel and await the current operation before closing the source.");
        source?.Dispose();
        source = null;
        foreach (var row in all) row.PropertyChanged -= RowChanged;
    }
}
