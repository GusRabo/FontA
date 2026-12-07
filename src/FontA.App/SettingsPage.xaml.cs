using FontA.Core.Library;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FontA.App;

public sealed partial class SettingsPage : UserControl
{
    private readonly MainWindow _main;
    private readonly AppSettings _settings;
    private bool _loading = true; // XAML and Load() raise change events; ignore them until the window is set up

    public SettingsPage(MainWindow main)
    {
        InitializeComponent();
        _main = main;
        _settings = main.Settings;
        var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "unknown";
        var how = FontA.Core.Activation.PackageIdentity.IsPackaged ? "Microsoft Store version" : _main.Updates.IsReady ? "installed" : "not installed (development build)";
        VersionText.Text = $"FontA {version}  ·  {how}  ·  library layout {FontLibrary.SchemaVersion}";

        LoadValues();
        _ = ShowStartupStateAsync();
        RebuildFolders();
        RebuildDocumentFolders();
        main.FoldersChanged += () => { RebuildFolders(); RebuildDocumentFolders(); };
        main.DocumentStatusChanged += ShowDocumentStatus;
        ShowDocumentStatus();
        _loading = false;
    }

    /// <summary>Says so when Windows itself won't start FontA; in the Store version, shows what Windows has recorded.</summary>
    private async Task ShowStartupStateAsync()
    {
        string? note = _main.StartupNote;
        if (FontA.Core.Activation.PackageIdentity.IsPackaged)
        {
            var (enabled, why) = await StoreStartup.GetAsync();
            _loading = true; StartToggle.IsOn = enabled; _loading = false;
            note = why;
        }
        ShowStartupNote(note);
    }

    private void ShowStartupNote(string? note)
    {
        StartNote.Text = note ?? "";
        StartNote.Visibility = note == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task SetStoreStartupAsync(bool on)
    {
        var (enabled, why) = await StoreStartup.SetAsync(on);
        _settings.StartWithWindows = enabled;
        _loading = true; StartToggle.IsOn = enabled; _loading = false;
        ShowStartupNote(why);
    }

    private void ShowDocumentStatus() => DocStatusText.Text = _main.DocumentStatus;

    private async void OnAddDocumentFolder(object sender, RoutedEventArgs e) => await _main.AddDocumentFolderViaPickerAsync();

    private void OnScanDocuments(object sender, RoutedEventArgs e) => _main.OnDocumentSettingsChanged();

    private void RebuildDocumentFolders()
    {
        DocFolderList.Children.Clear();
        var folders = _main.Library.DocumentFolders();
        if (folders.Count == 0)
        {
            DocFolderList.Children.Add(new TextBlock { Text = "No folders yet. Add the places you keep your Illustrator, InDesign, Photoshop and After Effects projects.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach (var folder in folders)
        {
            var row = new Grid { ColumnSpacing = 12, MinHeight = 40 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = folder, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!Directory.Exists(folder))
                text.Children.Add(new TextBlock
                {
                    Text = "Not available right now. Fonts won't be deactivated until it returns or you remove it.",
                    Opacity = 0.7,
                    Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"]
                });
            row.Children.Add(text);
            var remove = new Button { Content = "Remove" };
            remove.Click += (_, _) => _main.RemoveDocumentFolder(folder);
            Grid.SetColumn(remove, 1);
            row.Children.Add(remove);
            DocFolderList.Children.Add(row);
        }
    }

    private void LoadValues()
    {
        RescanToggle.IsOn = _settings.RescanOnStartup;
        WatchToggle.IsOn = _settings.WatchFolders;
        SystemFontsToggle.IsOn = _settings.ShowSystemFonts;
        TrayToggle.IsOn = _settings.HideToTray;
        StartToggle.IsOn = _settings.StartWithWindows;
        HiddenToggle.IsOn = _settings.StartHidden;
        ExitToggle.IsOn = _settings.DeactivateOnExit;
        UnusedToggle.IsOn = _settings.UnusedEnabled;
        DocsToggle.IsOn = _settings.DocumentScanEnabled;
        RecentToggle.IsOn = _settings.UseRecentDocuments;
        DocsPanel.Visibility = DocsToggle.IsOn ? Visibility.Visible : Visibility.Collapsed;
        UpdateToggle.IsOn = _settings.AutoUpdate && _main.Updates.IsReady;
        UpdateToggle.IsEnabled = CheckUpdatesButton.IsEnabled = _main.Updates.IsReady;
        UpdateNote.Text = _main.Updates.Describe();
        UpdateStatusText.Text = _main.Updates.HasPending ? $"FontA {_main.Updates.PendingVersion} is ready; it installs when you quit FontA." : "";
        DaysBox.Value = _settings.UnusedDays;
    }

    private void OnToggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var toggle = (ToggleSwitch)sender;
        bool on = toggle.IsOn;

        if (toggle == RescanToggle) _settings.RescanOnStartup = on;
        else if (toggle == WatchToggle) _settings.WatchFolders = on;
        else if (toggle == SystemFontsToggle) { _settings.ShowSystemFonts = on; _main.ApplySystemFontVisibility(); }
        else if (toggle == TrayToggle) _settings.HideToTray = on;
        else if (toggle == StartToggle) _settings.StartWithWindows = on;
        else if (toggle == HiddenToggle) _settings.StartHidden = on;
        else if (toggle == ExitToggle) _settings.DeactivateOnExit = on;
        else if (toggle == UnusedToggle) _settings.UnusedEnabled = on;
        else if (toggle == DocsToggle) { _settings.DocumentScanEnabled = on; DocsPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed; _main.OnDocumentSettingsChanged(); }
        else if (toggle == RecentToggle) { _settings.UseRecentDocuments = on; _main.OnDocumentSettingsChanged(); }
        else if (toggle == UpdateToggle) _settings.AutoUpdate = on;

        var error = _main.ApplyBehaviorSettings();
        if (error != null && toggle == StartToggle)
        {
            _settings.StartWithWindows = !on;          // the registry change failed, so don't pretend it worked
            _loading = true; StartToggle.IsOn = !on; _loading = false;
        }
        ErrorText.Text = error ?? "";
        ErrorText.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;

        if (toggle == StartToggle)
        {
            if (FontA.Core.Activation.PackageIdentity.IsPackaged) _ = SetStoreStartupAsync(on);
            else ShowStartupNote(_main.StartupNote);
        }
        if (toggle == UnusedToggle) _main.OnUnusedSettingsChanged();
        if (toggle == UpdateToggle && on) OnCheckForUpdates(this, null!);
    }

    private void OnDaysChanged(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (_loading || double.IsNaN(e.NewValue)) return;
        _settings.UnusedDays = (int)e.NewValue;
    }

    private async void OnCheckForUpdates(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatusText.Text = "Checking GitHub…";
        var result = await _main.CheckForUpdatesAsync(manual: true);
        UpdateStatusText.Text = result.Status == UpdateStatus.Downloaded
            ? $"{result.Message} It installs when you quit FontA, or use Restart now in the main window."
            : result.Message;
        CheckUpdatesButton.IsEnabled = _main.Updates.IsReady;
    }

    private void OnCheckNow(object sender, RoutedEventArgs e) => _main.CheckUnusedNow();

    private void OnBack(object sender, RoutedEventArgs e) => _main.CloseSettings();

    private async void OnAddFolder(object sender, RoutedEventArgs e) => await _main.AddFolderViaPickerAsync();

    private void RebuildFolders()
    {
        FolderList.Children.Clear();
        var folders = _main.Library.Folders();
        if (folders.Count == 0)
        {
            FolderList.Children.Add(new TextBlock { Text = "No folders yet. Add one to start building your library.", Opacity = 0.7 });
            return;
        }

        foreach (var folder in folders)
        {
            var row = new Grid { ColumnSpacing = 12, MinHeight = 40 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = folder, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!Directory.Exists(folder))
                text.Children.Add(new TextBlock
                {
                    Text = "Not available right now. Its fonts stay in your library until it returns.",
                    Opacity = 0.7,
                    Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"]
                });
            row.Children.Add(text);

            var remove = new Button { Content = "Remove" };
            remove.Click += async (_, _) => await ConfirmRemoveAsync(folder);
            Grid.SetColumn(remove, 1);
            row.Children.Add(remove);
            FolderList.Children.Add(row);
        }
    }

    private async Task ConfirmRemoveAsync(string folder)
    {
        var dialog = new ContentDialog
        {
            Title = "Remove this folder?",
            Content = $"{folder}\n\nFontA stops reading it and removes its fonts from your library, along with their favorites, tags " +
                      "and collection memberships. The font files themselves are not touched. Fonts you installed for your " +
                      "Windows account stay.",
            PrimaryButtonText = "Remove",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot, RequestedTheme = _settings.LightTheme ? ElementTheme.Light : ElementTheme.Dark
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) _main.RemoveFolder(folder);
    }
}
