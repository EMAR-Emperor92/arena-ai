using System.ComponentModel;
using System.Windows.Media;

namespace ArenaGameManager.Models;

public enum AppCategory
{
    Program,
    Game
}

public class AppInfo : INotifyPropertyChanged
{
    public string Name { get; set; } = "";
    public string? Publisher { get; set; }
    public string? Version { get; set; }
    public string? InstallLocation { get; set; }
    public string? ExePath { get; set; }

    /// <summary>Source label: "رجیستری", "Steam", "Epic".</summary>
    public string Source { get; set; } = "رجیستری";

    public AppCategory Category { get; set; } = AppCategory.Program;

    private bool _blocked;

    /// <summary>True when a Windows-Firewall block rule currently exists for this app.</summary>
    public bool IsBlocked
    {
        get => _blocked;
        set
        {
            if (_blocked == value) return;
            _blocked = value;
            OnChanged(nameof(IsBlocked));
            OnChanged(nameof(IsAllowed));
            OnChanged(nameof(StateText));
            OnChanged(nameof(StateBrush));
        }
    }

    /// <summary>True = internet is allowed (no block rule). This is what the animated switch binds to.</summary>
    public bool IsAllowed
    {
        get => !_blocked;
        set => IsBlocked = !value;
    }

    public string StateText => _blocked ? "مسدود" : "مجاز";

    public Brush StateBrush => _blocked ? UiColors.Danger : UiColors.Ok;

    private ImageSource? _icon;
    public ImageSource? Icon
    {
        get => _icon;
        set { _icon = value; OnChanged(nameof(Icon)); }
    }

    public string Subtitle
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Publisher)) parts.Add(Publisher);
            if (!string.IsNullOrWhiteSpace(Version)) parts.Add("نسخه " + Version);
            var loc = !string.IsNullOrWhiteSpace(ExePath) ? ExePath : InstallLocation;
            if (!string.IsNullOrWhiteSpace(loc)) parts.Add(loc);
            return string.Join("   ·   ", parts);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
