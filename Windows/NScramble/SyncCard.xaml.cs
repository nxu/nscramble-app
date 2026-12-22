using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace NScramble;

public sealed partial class SyncCard : UserControl
{
    public SyncCard()
    {
        InitializeComponent();
    }

    internal event Action? SyncNowClicked;
    internal event Action? SettingsClicked;

    internal bool ShowsTopDivider
    {
        set => TopDivider.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void Update(AppModel model)
    {
        var syncing = model.SyncStatus is SyncStatus.Syncing;
        SyncButtonText.Text = syncing ? "Syncing…" : "Sync now";
        SyncButton.IsEnabled = !syncing;

        var (text, brush) = model.SyncStatus switch
        {
            SyncStatus.Never => (model.HasApiKey ? "Not synced yet" : "No API key", "TextFillColorTertiaryBrush"),
            SyncStatus.Syncing => ("Syncing…", "TextFillColorTertiaryBrush"),
            SyncStatus.Synced synced => ($"Synced {synced.At:t}", "TextFillColorTertiaryBrush"),
            SyncStatus.Failed failed => (failed.Message, "SystemFillColorCriticalBrush"),
            _ => ("", "TextFillColorTertiaryBrush"),
        };
        StatusText.Text = text;
        StatusText.Foreground = (Brush)Application.Current.Resources[brush];
    }

    private void SyncButton_Click(object sender, RoutedEventArgs e) => SyncNowClicked?.Invoke();

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => SettingsClicked?.Invoke();
}
