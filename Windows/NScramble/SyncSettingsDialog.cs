using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace NScramble;

/// <summary>Server URL (settings file), API key (Credential Manager) and auto sync, as the Apple app's sync sheet.</summary>
internal sealed class SyncSettingsDialog : ContentDialog
{
    private readonly AppModel model;
    private readonly TextBox url;
    private readonly PasswordBox apiKey;
    private readonly CheckBox autoSync;
    private readonly TextBlock error;

    public SyncSettingsDialog(AppModel model, XamlRoot xamlRoot)
    {
        this.model = model;
        XamlRoot = xamlRoot;
        Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"];
        Title = "Sync";
        PrimaryButtonText = "Save";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;
        if (model.HasApiKey)
        {
            SecondaryButtonText = "Remove key";
        }

        url = new TextBox
        {
            Header = "Server URL",
            PlaceholderText = "https://sync.example.com",
            Text = model.SyncUrl,
            IsSpellCheckEnabled = false,
            InputScope = new InputScope { Names = { new InputScopeName(InputScopeNameValue.Url) } },
        };
        apiKey = new PasswordBox
        {
            Header = "API key",
            PlaceholderText = model.HasApiKey ? "Saved in Credential Manager – enter to replace" : "API key",
        };
        autoSync = new CheckBox
        {
            Content = "Sync automatically (on launch, hourly, and every 10 solves)",
            IsChecked = model.AutoSync,
        };
        error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
            Visibility = Visibility.Collapsed,
        };
        Content = new StackPanel { Spacing = 16, Width = 420, Children = { url, apiKey, autoSync, error } };

        url.TextChanged += (_, _) => UpdateCanSave();
        apiKey.PasswordChanged += (_, _) => UpdateCanSave();
        UpdateCanSave();

        PrimaryButtonClick += (_, e) =>
        {
            if (model.SaveSyncSettings(url.Text, apiKey.Password) is { } message)
            {
                e.Cancel = true;
                error.Text = message;
                error.Visibility = Visibility.Visible;
                return;
            }
            model.AutoSync = autoSync.IsChecked == true;
        };
        SecondaryButtonClick += (_, _) => model.RemoveApiKey();
    }

    private void UpdateCanSave() =>
        IsPrimaryButtonEnabled = url.Text.Trim().Length > 0 && (model.HasApiKey || apiKey.Password.Trim().Length > 0);
}
