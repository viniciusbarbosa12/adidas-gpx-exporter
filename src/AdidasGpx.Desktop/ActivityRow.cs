using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace AdidasGpx.Desktop;

public sealed class ActivityRow(Activity activity) : INotifyPropertyChanged
{
    private bool isSelected;
    private string gpsStatus = activity.TracePath is null ? "No local GPS" : "Available (unvalidated)";
    public Activity Activity { get; } = activity;
    public string StartText => Activity.Start.LocalDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    public string Sport => Activity.Sport;
    public string DistanceText => Activity.DistanceMeters is { } d ? (d / 1000).ToString("N2", CultureInfo.CurrentCulture) + " km" : "—";
    public string DurationText => Activity.DurationText;
    public string PaceText => Activity.PaceSecondsPerKm is { } seconds && seconds < long.MaxValue
        ? FormattableString.Invariant($"{(long)Math.Round(seconds) / 60}:{(long)Math.Round(seconds) % 60:00} /km") : "—";
    public bool HasGps => Activity.TracePath is not null;
    public string GpsStatus { get => gpsStatus; set { gpsStatus = value; OnPropertyChanged(); } }
    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (isSelected == value) return;
            isSelected = value && HasGps;
            OnPropertyChanged();
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new(property));
}
