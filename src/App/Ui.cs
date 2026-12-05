using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace SideGripX.App;

/// <summary>The small building blocks every page shares, styled like grouped settings on a Mac.</summary>
public static class Ui
{
    public static readonly FontFamily Mono = new("Cascadia Mono,Consolas,SF Mono,Menlo,DejaVu Sans Mono,monospace");

    public static TextBlock Text(string text, string classes = "", double size = 13) => new TextBlock
    { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }.With(classes);

    public static TextBlock Wrapped(string text, string classes = "", double size = 13)
    {
        var t = Text(text, classes, size);
        (t.TextWrapping, t.TextTrimming) = (TextWrapping.Wrap, TextTrimming.None);
        return t;
    }

    public static T With<T>(this T control, string classes) where T : Control
    {
        control.Classes.AddRange(classes.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return control;
    }

    public static T Named<T>(this T control, string name) where T : Control
    {
        control.Name = name;
        return control;
    }

    public static T At<T>(this T control, int column, int row = 0) where T : Control
    {
        Grid.SetColumn(control, column);
        Grid.SetRow(control, row);
        return control;
    }

    public static StackPanel Column(double spacing, params Control?[] items) => Stack(Orientation.Vertical, spacing, items);
    public static StackPanel Line(double spacing, params Control?[] items) => Stack(Orientation.Horizontal, spacing, items);

    private static StackPanel Stack(Orientation o, double spacing, Control?[] items)
    {
        var p = new StackPanel { Orientation = o, Spacing = spacing };
        p.Children.AddRange(items.OfType<Control>());
        return p;
    }

    public static Grid Columns(string widths, params Control?[] items)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(widths) };
        for (var i = 0; i < items.Length; i++) if (items[i] is { } c) g.Children.Add(c.At(i));
        return g;
    }

    public static Button Button(string text, Action run, string style = "capsule")
    {
        var b = new Button { Content = text, VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center }.With(style);
        b.Click += (_, _) => run();
        return b;
    }

    public static Button Button(string text, Func<Task> run, string style = "capsule")
    {
        var b = new Button { Content = text, VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center }.With(style);
        b.Click += async (_, _) => await run();
        return b;
    }

    /// <summary>A rounded group of rows with lines between them.</summary>
    public static Border Card(IEnumerable<Control?> rows)
    {
        var p = new StackPanel();
        foreach (var row in rows.OfType<Control>())
        {
            if (p.Children.Count > 0) p.Children.Add(new Border { Margin = new Thickness(14, 0, 0, 0) }.With("line"));
            p.Children.Add(row);
        }
        return new Border { Child = p, IsVisible = p.Children.Count > 0 }.With("card");
    }

    /// <summary>A section of a settings page: a heading, its rows, and a note below.</summary>
    public static Control Section(string? heading, IEnumerable<Control?> rows, string? footer = null) => Column(0,
        heading == null ? null : Text(heading, "heading"),
        Card(rows),
        footer == null ? null : Wrapped(footer, "secondary small").With("").Also(t => t.Margin = new Thickness(4, 6, 0, 0)));

    public static T Also<T>(this T value, Action<T> change) { change(value); return value; }

    /// <summary>A title, an optional grey line below it, and controls on the right.</summary>
    public static Border Row(string title, string? detail, params Control?[] right)
    {
        var text = Column(1, Text(title), detail == null ? null : Wrapped(detail, "secondary", 11));
        text.VerticalAlignment = VerticalAlignment.Center;
        var controls = Line(8, right);
        controls.VerticalAlignment = VerticalAlignment.Center;
        return new Border { MinHeight = 40, Padding = new Thickness(14, 7, 12, 7), Child = Columns("*,Auto", text, controls) };
    }

    public static Border Toggle(string title, string? detail, bool on, Action<bool> changed)
    {
        var t = new ToggleSwitch { IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(t, title);
        t.IsCheckedChanged += (_, _) => changed(t.IsChecked == true);
        return Row(title, detail, t);
    }

    public static ComboBox Choice<T>(IEnumerable<(T Value, string Text)> items, T selected, Action<T> changed, double width = 220)
    {
        var list = items.ToList();
        var box = new ComboBox { Width = width, ItemsSource = list.Select(i => i.Text).ToList(), SelectedIndex = Math.Max(0, list.FindIndex(i => Equals(i.Value, selected))) };
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) changed(list[box.SelectedIndex].Value); };
        return box;
    }

    /// <summary>A green tick or an orange warning, then a title and a grey explanation.</summary>
    public static Control Check(bool ok, string title, string detail, bool info = false)
    {
        var mark = Text(ok ? "✓" : info ? "ⓘ" : "⚠", ok ? "success" : info ? "secondary" : "warning", 15);
        mark.FontWeight = FontWeight.Bold;
        mark.Width = 22;
        AutomationProperties.SetName(mark, ok ? "OK" : "Problem");
        var d = Wrapped(detail, "secondary");
        return Columns("22,130,*", mark, Text(title), d);
    }

    public static string Short(string text, int length = 12)
    {
        var line = text.Replace("\n", " ");
        return line.Length > length ? line[..(length - 1)] + "…" : line;
    }
}
