using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using SY.Optimizer.Core.Diagnostics;
using SY.Optimizer.Core.Models;

namespace SY.Optimizer.App.Infrastructure;

/// <summary>Bi (Hebrew/English pair) → current-language string.</summary>
public sealed class BiConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value switch
    {
        Bi b => b.Get(Loc.I.Lang),
        Severity s => Labels.Of(s).Get(Loc.I.Lang),
        Confidence cf => Labels.Of(cf).Get(Loc.I.Lang),
        ModuleKind m => Labels.Of(m).Get(Loc.I.Lang),
        ScanMode sm => Labels.Of(sm).Get(Loc.I.Lang),
        Reversibility r => Labels.Of(r).Get(Loc.I.Lang),
        RebootNeed rb => Labels.Of(rb).Get(Loc.I.Lang),
        null => "",
        _ => value.ToString() ?? "",
    };
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class SeverityBrushConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var key = value switch
        {
            Severity.Critical => "Critical", Severity.High => "High", Severity.Medium => "Medium", Severity.Low => "Low",
            Reversibility.Irreversible => "Critical", Reversibility.PartiallyReversible => "Medium", Reversibility.Reversible => "Ok",
            int score => score >= 80 ? "Ok" : score >= 60 ? "Medium" : score >= 40 ? "High" : "Critical",
            _ => "Info",
        };
        return Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
    }
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class BoolToVisibility : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        var b = value switch { bool x => x, int i => i != 0, string s => !string.IsNullOrEmpty(s), System.Collections.ICollection col => col.Count > 0, null => false, _ => true };
        return b ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class BytesConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value switch
    {
        ulong u => Fmt.Bytes(u), long l => Fmt.Bytes((ulong)Math.Max(0, l)), null => Loc.T("common.na"), _ => value.ToString() ?? "",
    };
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Health score (0–100) → arc geometry for the gauge (270° sweep).</summary>
public sealed class ScoreArcConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c)
    {
        if (value is not int score) { if (p is not "track") return Geometry.Empty; score = 100; }
        var size = 200.0; var r = 88.0; var center = new Point(size / 2, size / 2);
        double start = 135, sweep = 270 * Math.Clamp(score, 0, 100) / 100.0;
        if (p is string s && s == "track") sweep = 270;
        if (sweep <= 0.01) return Geometry.Empty;
        Point P(double deg) => new(center.X + r * Math.Cos(deg * Math.PI / 180), center.Y + r * Math.Sin(deg * Math.PI / 180));
        var fig = new PathFigure { StartPoint = P(start), IsClosed = false };
        fig.Segments.Add(new ArcSegment(P(start + sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true));
        var g = new PathGeometry(); g.Figures.Add(fig); g.Freeze();
        return g;
    }
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

public sealed class FlowDirectionConverter : IValueConverter
{
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value is true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Localization key → text. Re-evaluated when the page is re-templated after a language switch.</summary>
public sealed class LocKeyConverter : IValueConverter, IMultiValueConverter
{
    public static LocKeyConverter I { get; } = new();
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value is string k ? Loc.T(k) : "";
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => Binding.DoNothing;
    // MultiBinding: [key, Loc.Lang] – the second value only triggers re-evaluation when the language changes.
    public object Convert(object[] values, Type t, object? p, CultureInfo c) => values.Length > 0 && values[0] is string k ? Loc.T(k) : "";
    public object[] ConvertBack(object v, Type[] t, object? p, CultureInfo c) => Array.Empty<object>();
}

public sealed class NotConverter : IValueConverter
{
    public static NotConverter I { get; } = new();
    public object Convert(object? value, Type t, object? p, CultureInfo c) => value is not true;
    public object ConvertBack(object? value, Type t, object? p, CultureInfo c) => value is not true;
}

public sealed class ArrayConverter : IMultiValueConverter
{
    public static ArrayConverter I { get; } = new();
    public object Convert(object[] values, Type t, object? p, CultureInfo c) => values.ToArray();
    public object[] ConvertBack(object v, Type[] t, object? p, CultureInfo c) => Array.Empty<object>();
}
