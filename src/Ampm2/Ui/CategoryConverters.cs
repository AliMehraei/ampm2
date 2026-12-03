using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Ampm2.Sys;

namespace Ampm2.Ui;

/// <summary>
/// A Saved list category heading's colour (<see cref="SavedCategories.ColorFor"/>), from the group's name.
/// ConverterParameter: "solid" (the swatch), "soft" (the count pill's background) or "text" (the count).
/// No category uses the theme's neutral colours.
/// </summary>
public sealed class CategoryBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var mode = parameter as string ?? "solid";
        var hex = value is string name && name != SavedCategories.NoCategory ? SavedCategories.ColorFor(name) : null;
        if (hex == null)
            return Application.Current.Resources[mode switch { "soft" => "Surface2", "text" => "TextDim", _ => "TextFaint" }] as Brush ?? Brushes.Gray;
        var c = (Color)ColorConverter.ConvertFromString(hex);
        if (mode == "soft") c.A = 0x2E;                    // about 18%: a tint that works on dark and light
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>"● 2 running" for a category group's visible apps that pm2 runs now; "" when none.</summary>
public sealed class GroupRunningConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        int n = value is IEnumerable items
            ? items.OfType<SavedApp>().Count(a => a.Pm2State == "online") + items.OfType<ProcessItem>().Count(p => p.IsOnline)
            : 0;
        return n == 0 ? "" : $"● {n} running";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
