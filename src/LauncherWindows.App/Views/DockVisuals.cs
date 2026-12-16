using LauncherWindows.App.Services;
using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace LauncherWindows.App.Views;

/// <summary>Builds the controls shared by the dock and the category strip, sized from <see cref="DockMetrics"/>.</summary>
internal static class DockVisuals
{
    public const string GearGlyph = "\uE713";
    public const string RecycleBinGlyph = "\uE74D";
    public const string FolderGlyph = "\uE8B7";
    public const string InfoGlyph = "\uE946";
    public const string PinGlyph = "\uE718";
    public const string AppGlyph = "\uE7C3";

    public static Brush ResourceBrush(string key) => (Brush)Application.Current.Resources[key];

    public static Button Button(DockMetrics m, string title, UIElement content)
    {
        var button = new Button
        {
            Width = m.ButtonSize,
            Height = m.ButtonSize,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            CornerRadius = new CornerRadius(m.CornerRadius),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = content,
        };
        SetLabel(button, title);
        return button;
    }

    /// <summary>When on, labels open as soon as the pointer enters instead of after the system hover delay.</summary>
    public static bool InstantTooltips { get; set; } = true;

    public static void SetLabel(FrameworkElement element, string title)
    {
        AutomationProperties.SetName(element, title);
        if (ToolTipService.GetToolTip(element) is ToolTip existing)
        {
            existing.Content = title; // Relabel (e.g. language or bin state change): handlers are already attached.
            return;
        }

        var tip = new ToolTip { Content = title };
        ToolTipService.SetToolTip(element, tip);
        element.PointerEntered += (_, _) =>
        {
            if (InstantTooltips)
            {
                tip.IsOpen = true;
            }
        };
        element.PointerExited += (_, _) => tip.IsOpen = false;
        element.PointerCanceled += (_, _) => tip.IsOpen = false;
        element.PointerCaptureLost += (_, _) => tip.IsOpen = false;
    }

    /// <summary>Shortcut icon at the exact pixel size; a generic glyph shows until (or if never) the icon loads.</summary>
    public static FrameworkElement Icon(ShortcutEntry entry, double sizeDip, double rasterScale, IconCache icons)
    {
        var image = new Image { Width = sizeDip, Height = sizeDip, Stretch = Stretch.Uniform };
        var fallback = new FontIcon { Glyph = entry.IsDirectory ? FolderGlyph : AppGlyph, FontSize = Math.Round(sizeDip * 0.6), Opacity = 0.7 };
        icons.SetIcon(image, entry, sizeDip, rasterScale, () => fallback.Visibility = Visibility.Collapsed);
        return new Grid { Width = sizeDip, Height = sizeDip, Children = { fallback, image } };
    }

    public static FontIcon Glyph(string glyph, double size) => new() { Glyph = glyph, FontSize = size };

    public static Button ShortcutButton(DockMetrics m, ShortcutEntry entry, double rasterScale, IconCache icons) =>
        Button(m, entry.Title, Icon(entry, m.IconSize, rasterScale, icons));

    /// <summary>
    /// Shortcut with its name: icon above a two-line caption (<paramref name="stacked"/>, tiles) or
    /// beside a one-line label (list).
    /// </summary>
    public static Button LabeledShortcutButton(DockMetrics m, ShortcutEntry entry, double width, double height, bool stacked, double rasterScale, IconCache icons)
    {
        var fontSize = Math.Max(10, Math.Round(12 * m.Scale));
        var label = new TextBlock
        {
            Text = entry.Title,
            FontSize = fontSize,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = stacked ? TextWrapping.WrapWholeWords : TextWrapping.NoWrap,
            MaxLines = stacked ? 2 : 1,
            TextAlignment = stacked ? TextAlignment.Center : TextAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            LineHeight = Math.Round(fontSize * 1.25),
        };

        FrameworkElement content;
        if (stacked)
        {
            var icon = Icon(entry, m.IconSize, rasterScale, icons);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            content = new StackPanel { Spacing = Math.Round(4 * m.Scale), Children = { icon, label }, VerticalAlignment = VerticalAlignment.Top };
        }
        else
        {
            var iconSize = Math.Round(m.IconSize * 0.75);
            var row = new Grid { ColumnSpacing = Math.Round(10 * m.Scale) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(iconSize) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Icon(entry, iconSize, rasterScale, icons));
            Grid.SetColumn(label, 1);
            row.Children.Add(label);
            content = row;
        }

        var button = new Button
        {
            Width = width,
            Height = height,
            Padding = stacked ? new Thickness(4, Math.Round(6 * m.Scale), 4, 2) : new Thickness(Math.Round(8 * m.Scale), 0, Math.Round(8 * m.Scale), 0),
            BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            CornerRadius = new CornerRadius(m.CornerRadius),
            HorizontalContentAlignment = stacked ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
            VerticalContentAlignment = stacked ? VerticalAlignment.Top : VerticalAlignment.Center,
            Content = content,
        };
        SetLabel(button, entry.Title);
        return button;
    }

    /// <summary>A category shown as a fan of its first shortcuts (see <see cref="FanTile"/>), or a folder glyph when empty.</summary>
    public static Button CategoryButton(DockMetrics m, string title, IReadOnlyList<ShortcutEntry> preview, double rasterScale, IconCache icons, out FanTile? fan)
    {
        if (preview.Count == 0)
        {
            fan = null;
            return Button(m, title, Glyph(FolderGlyph, m.GlyphSize));
        }

        var tile = new FanTile(m, preview, rasterScale, icons);
        var button = Button(m, title, tile.Root);
        button.AddHandler(UIElement.PointerEnteredEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => tile.SetHover(true)), true);
        button.AddHandler(UIElement.PointerExitedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => tile.SetHover(false)), true);
        button.AddHandler(UIElement.PointerCanceledEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => tile.SetHover(false)), true);
        fan = tile;
        return button;
    }

    /// <summary>Separator sized to match <see cref="DockMetrics.SeparatorLength"/> along the main axis.</summary>
    public static FrameworkElement Separator(DockMetrics m, DockOrientation orientation)
    {
        var horizontal = orientation == DockOrientation.Horizontal;
        var span = Math.Round(m.ButtonSize * 0.6);
        return new Rectangle
        {
            Width = horizontal ? m.SeparatorThickness : span,
            Height = horizontal ? span : m.SeparatorThickness,
            Margin = horizontal ? new Thickness(m.SeparatorGap, 0, m.SeparatorGap, 0) : new Thickness(0, m.SeparatorGap, 0, m.SeparatorGap),
            Fill = ResourceBrush("GlassBorderBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static MenuFlyoutItem MenuItem(string text, Action action, string? glyph = null, bool enabled = true)
    {
        var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
        if (glyph is not null)
        {
            item.Icon = new FontIcon { Glyph = glyph };
        }

        item.Click += (_, _) => action();
        return item;
    }
}
