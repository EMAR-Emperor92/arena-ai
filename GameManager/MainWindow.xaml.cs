using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ArenaGameManager.Models;
using ArenaGameManager.Services;
using Microsoft.Win32;

namespace ArenaGameManager;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<AppInfo> _view = new();
    private List<AppInfo> _all = new();
    private AppCategory _category = AppCategory.Game;
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        AppList.ItemsSource = _view;
        StatsText.Text = "در حال آماده‌سازی…";
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await ScanAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await ScanAsync();
    }

    private async Task ScanAsync()
    {
        if (_busy) return;
        _busy = true;
        RefreshButton.IsEnabled = false;
        StatsText.Text = "در حال اسکن سیستم…";

        try
        {
            var apps = await Task.Run(InstalledAppsScanner.ScanApps);

            StatsText.Text = "در حال بررسی فایروال ویندوز…";
            var blocked = FirewallService.GetBlockedExePaths();
            foreach (var app in apps)
                app.IsBlocked = blocked.Contains(app.ExePath ?? string.Empty);

            _all = apps;

            int games = apps.Count(a => a.Category == AppCategory.Game);
            int programs = apps.Count(a => a.Category == AppCategory.Program);
            int blockedCount = apps.Count(a => a.IsBlocked);

            GamesTab.Content = $"🎮 بازی‌ها   ({games})";
            ProgramsTab.Content = $"💻 برنامه‌ها   ({programs})";

            ApplyFilter();
            StatsText.Text = $"{games} بازی و {programs} برنامه پیدا شد • {blockedCount} مورد مسدود";
        }
        catch (Exception ex)
        {
            StatsText.Text = "خطا در اسکن";
            Show("خطا در اسکن سیستم:\n" + ex.Message, "خطا", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _busy = false;
            RefreshButton.IsEnabled = true;
        }
    }

    private void GamesTab_Checked(object sender, RoutedEventArgs e)
    {
        ProgramsTab.IsChecked = false;
        _category = AppCategory.Game;
        ApplyFilter();
    }

    private void ProgramsTab_Checked(object sender, RoutedEventArgs e)
    {
        GamesTab.IsChecked = false;
        _category = AppCategory.Program;
        ApplyFilter();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        _view.Clear();

        var query = _all.Where(a => a.Category == _category);
        var term = SearchBox.Text?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            query = query.Where(a =>
                a.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (a.Publisher?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        foreach (var app in query.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
            _view.Add(app);

        EmptyState.Visibility = _view.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ScheduleIconLoad(_view);
    }

    private void ScheduleIconLoad(IEnumerable<AppInfo> items)
    {
        foreach (var app in items)
        {
            if (app.Icon is not null || string.IsNullOrWhiteSpace(app.ExePath)) continue;
            var captured = app;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { captured.Icon = IconHelper.GetIcon(captured.ExePath); }
                catch { /* keep the empty icon slot */ }
            }), DispatcherPriority.Background);
        }
    }

    private async void OnSwitchToggled(object sender, bool isOn)
    {
        if (sender is not FrameworkElement { DataContext: AppInfo app }) return;

        bool allow = isOn; // true = allow internet, false = block internet

        // nothing to unblock when there is no executable — just keep it allowed
        if (allow && string.IsNullOrWhiteSpace(app.ExePath))
            return;

        if (!allow && string.IsNullOrWhiteSpace(app.ExePath))
        {
            var pick = Show(
                $"برای برنامه «{app.Name}» فایل اجرایی مشخصی پیدا نشد.\n" +
                "آیا می‌خواهید فایل اجرایی (exe) را به‌صورت دستی انتخاب کنید؟",
                "انتخاب فایل اجرایی", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (pick != MessageBoxResult.Yes)
            {
                app.IsAllowed = true; // revert the switch
                return;
            }

            var ofd = new OpenFileDialog
            {
                Title = "انتخاب فایل اجرایی برنامه",
                Filter = "برنامه‌ها (*.exe)|*.exe|همه فایل‌ها (*.*)|*.*",
                CheckFileExists = true
            };

            if (ofd.ShowDialog(this) == true)
            {
                app.ExePath = ofd.FileName;
                try { app.Icon = IconHelper.GetIcon(app.ExePath); } catch { }
            }
            else
            {
                app.IsAllowed = true; // revert the switch
                return;
            }
        }

        var (ok, message) = FirewallService.SetBlocked(app.ExePath!, !allow);

        if (!ok)
        {
            app.IsAllowed = !isOn; // revert the switch on failure
            Show(message, "خطا", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            StatsText.Text = $"«{app.Name}» → {message}";
        }
    }

    private void OpenLocation_Click(object sender, RoutedEventArgs e)
    {
        var app = FromMenu(sender);
        if (app is null) return;

        var target = app.ExePath ?? app.InstallLocation;
        if (string.IsNullOrWhiteSpace(target)) return;

        try
        {
            if (File.Exists(target))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{target}\"") { UseShellExecute = true });
            else if (Directory.Exists(target))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{target}\"") { UseShellExecute = true });
        }
        catch { }
    }

    private void ChooseExe_Click(object sender, RoutedEventArgs e)
    {
        var app = FromMenu(sender);
        if (app is null) return;

        var ofd = new OpenFileDialog
        {
            Title = $"انتخاب فایل اجرایی برای «{app.Name}»",
            Filter = "برنامه‌ها (*.exe)|*.exe|همه فایل‌ها (*.*)|*.*",
            CheckFileExists = true
        };

        if (ofd.ShowDialog(this) == true)
        {
            app.ExePath = ofd.FileName;
            try { app.Icon = IconHelper.GetIcon(app.ExePath); } catch { }
            app.IsBlocked = FirewallService.IsBlocked(app.ExePath);
        }
    }

    private static AppInfo? FromMenu(object sender)
    {
        if (sender is MenuItem { Parent: ContextMenu { PlacementTarget: FrameworkElement fe } })
            return fe.DataContext as AppInfo;
        return null;
    }

    private static MessageBoxResult Show(string text, string title, MessageBoxButton button, MessageBoxImage icon)
    {
        return MessageBox.Show(text, title, button, icon, MessageBoxResult.None,
            MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
    }
}
