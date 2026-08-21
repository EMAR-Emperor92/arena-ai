using System.Windows.Media;

namespace ArenaGameManager.Models;

public static class UiColors
{
    public static readonly Brush Ok = Frozen("#22C55E");
    public static readonly Brush Danger = Frozen("#EF4444");

    private static SolidColorBrush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
