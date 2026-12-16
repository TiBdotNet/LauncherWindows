using LauncherWindows.App.Chrome;
using LauncherWindows.Core.Layout;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace LauncherWindows.App.Views;

/// <summary>
/// Settings, Organize and onboarding share this frame: same glass chrome as the dock, a header that
/// moves the window, a close button, and the view as body.
/// </summary>
internal abstract class AuxiliaryWindow : GlassWindow
{
    private readonly TextBlock _title = new() { Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"], VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _close;

    protected AuxiliaryWindow(AppController app, SizeD sizeDip)
        : base(app.State.Settings.Backdrop, showInSwitchers: true)
    {
        App = app;
        SizeDip = sizeDip;

        _close = new Button
        {
            Content = new FontIcon { Glyph = "\uE711", FontSize = 12 },
            Width = 36,
            Height = 32,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            VerticalAlignment = VerticalAlignment.Top,
        };
        _close.Click += (_, _) => Close();

        var header = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Padding = new Thickness(20, 12, 8, 4) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(_title);
        Grid.SetColumn(_close, 1);
        header.Children.Add(_close);
        EnableDragMove(header);

        Body = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Padding = (Thickness)Application.Current.Resources["GlassContentPadding"],
        };
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.Children.Add(header);
        Grid.SetRow(Body, 1);
        layout.Children.Add(Body);
        Frame.Child = layout;

        Activated += (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated)
            {
                IsTopmost = false;
            }
        };
    }

    protected AppController App { get; }

    protected ContentControl Body { get; }

    protected SizeD SizeDip { get; }

    protected void SetHeader(string title)
    {
        Title = title;
        _title.Text = title;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_close, App.Loc["Common_Close"]);
        ToolTipService.SetToolTip(_close, App.Loc["Common_Close"]);
    }

    public abstract void ApplyStrings();

    public void ShowNear(RectI workArea)
    {
        ApplyStrings();
        CenterOn(workArea, SizeDip);
        BringToFront();
    }
}
