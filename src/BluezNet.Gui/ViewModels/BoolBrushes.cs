using Avalonia.Data.Converters;
using Avalonia.Media;

namespace BluezNet.Gui.ViewModels;

/// <summary>Value converters for simple status indicators in the view.</summary>
public static class BoolBrushes
{
    /// <summary>Maps adapter "powered" → a green/grey status dot.</summary>
    public static readonly IValueConverter PoweredBrush =
        new FuncValueConverter<bool, IBrush>(powered =>
            powered ? new SolidColorBrush(Color.FromRgb(0x2E, 0xCC, 0x71))
                    : new SolidColorBrush(Color.FromRgb(0x95, 0xA5, 0xA6)));
}