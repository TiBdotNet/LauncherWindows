using LauncherWindows.App.Services;
using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Microsoft.UI.Xaml.Controls;

namespace LauncherWindows.App.Views;

/// <summary>
/// Settings panel. Edits a copy of the settings; "Save" applies everything at once
/// (language, chrome, size, startup, desktop icons) and persists.
/// </summary>
internal sealed class SettingsWindow : AuxiliaryWindow
{
    private readonly SettingsView _view = new();
    private readonly AppSettings _draft;

    public SettingsWindow(AppController app)
        : base(app, new SizeD(440, 640))
    {
        _draft = app.State.Settings.Clone();
        Body.Content = _view;

        foreach (var tag in AppSettings.SupportedLanguages)
        {
            _view.LanguageBox.Items.Add(new ComboBoxItem { Content = Localizer.LanguageDisplayName(tag), Tag = tag });
        }

        _view.LanguageBox.SelectedIndex = Math.Max(0, AppSettings.SupportedLanguages.ToList().IndexOf(_draft.Language));
        _view.IconSizeSlider.Minimum = AppSettings.IconSizeMin;
        _view.IconSizeSlider.Maximum = AppSettings.IconSizeMax;
        _view.IconSizeSlider.Value = _draft.IconSize;
        _view.ScaleSlider.Minimum = AppSettings.ScaleMin;
        _view.ScaleSlider.Maximum = AppSettings.ScaleMax;
        _view.ScaleSlider.Value = _draft.ScalePercent;
        _view.TransparencySlider.Minimum = AppSettings.TransparencyMin;
        _view.TransparencySlider.Maximum = AppSettings.TransparencyMax;
        _view.TransparencySlider.Value = _draft.Transparency;
        _view.BlurSlider.Minimum = AppSettings.BlurMin;
        _view.BlurSlider.Maximum = AppSettings.BlurMax;
        _view.BlurSlider.Value = _draft.Blur;
        UpdateBlurEnabled();
        _view.AlwaysOnTopSwitch.IsOn = _draft.AlwaysOnTop;
        _view.StartWithWindowsSwitch.IsOn = _draft.StartWithWindows;
        _view.HideDesktopIconsSwitch.IsOn = _draft.HideDesktopIcons;
        _view.InstantTooltipsSwitch.IsOn = _draft.InstantTooltips;
        _view.SyncDesktopSwitch.IsOn = _draft.SyncDesktop;

        _view.IconSizeSlider.ValueChanged += (_, _) => UpdateSliderHeaders();
        _view.ScaleSlider.ValueChanged += (_, _) => UpdateSliderHeaders();

        // Live preview on every open window; Save keeps it, Cancel or closing puts the saved value back.
        _view.TransparencySlider.ValueChanged += (_, _) =>
        {
            UpdateSliderHeaders();
            Chrome.GlassAppearance.Transparency = (int)Math.Round(_view.TransparencySlider.Value);
        };
        _view.BlurSlider.ValueChanged += (_, _) =>
        {
            UpdateSliderHeaders();
            Chrome.GlassAppearance.Blur = (int)Math.Round(_view.BlurSlider.Value);
        };
        _view.BackdropBox.SelectionChanged += (_, _) => UpdateBlurEnabled();
        Closed += (_, _) =>
        {
            Chrome.GlassAppearance.Transparency = App.State.Settings.Transparency;
            Chrome.GlassAppearance.Blur = App.State.Settings.Blur;
        };
        _view.SaveButton.Click += (_, _) => Save();
        _view.CancelButton.Click += (_, _) => Close();
        _view.ImportButton.Click += async (_, _) =>
        {
            _view.ImportButton.IsEnabled = false;
            var added = await App.ImportDesktopAsync();
            _view.ImportStatus.Text = App.Loc.Format("Settings_ImportResult", added);
            _view.ImportButton.IsEnabled = true;
        };
        _view.OrganizeButton.Click += (_, _) => App.ToggleCatalog();
    }

    public override void ApplyStrings()
    {
        var loc = App.Loc;
        SetHeader(loc["Settings_Title"]);
        _view.AppearanceHeader.Text = loc["Settings_SectionAppearance"];
        _view.BehaviorHeader.Text = loc["Settings_SectionBehavior"];
        _view.ShortcutsHeader.Text = loc["Settings_SectionShortcuts"];
        _view.LanguageBox.Header = loc["Settings_Language"];

        var backdropIndex = _view.BackdropBox.SelectedIndex >= 0 ? _view.BackdropBox.SelectedIndex : (int)_draft.Backdrop;
        _view.BackdropBox.Header = loc["Settings_Backdrop"];
        _view.BackdropBox.Items.Clear();
        _view.BackdropBox.Items.Add(new ComboBoxItem { Content = loc["Settings_BackdropAcrylic"], Tag = BackdropKind.Acrylic });
        _view.BackdropBox.Items.Add(new ComboBoxItem { Content = loc["Settings_BackdropMica"], Tag = BackdropKind.Mica });
        _view.BackdropBox.Items.Add(new ComboBoxItem { Content = loc["Settings_BackdropClear"], Tag = BackdropKind.Clear });
        _view.BackdropBox.SelectedIndex = backdropIndex;
        FillEnumBox(_view.StripLayoutBox, "Settings_StripLayout", _draft.StripLayout);
        FillEnumBox(_view.StripAnimationBox, "Settings_StripAnimation", _draft.StripAnimation);

        UpdateSliderHeaders();
        _view.TransparencyHelp.Text = loc["Settings_TransparencyHelp"];
        _view.BlurHelp.Text = loc["Settings_BlurHelp"];
        _view.AlwaysOnTopSwitch.Header = loc["Settings_AlwaysOnTop"];
        _view.StartWithWindowsSwitch.Header = loc["Settings_StartWithWindows"];
        _view.HideDesktopIconsSwitch.Header = loc["Settings_HideDesktopIcons"];
        _view.InstantTooltipsSwitch.Header = loc["Settings_InstantTooltips"];
        _view.SyncDesktopSwitch.Header = loc["Settings_SyncDesktop"];
        _view.SyncDesktopHelp.Text = loc["Settings_SyncDesktopHelp"];
        _view.HideDesktopIconsHelp.Text = loc["Settings_HideDesktopIconsHelp"];
        _view.ImportText.Text = loc["Settings_ImportDesktop"];
        _view.OrganizeText.Text = loc["Settings_Organize"];
        _view.SaveButton.Content = loc["Settings_Save"];
        _view.CancelButton.Content = loc["Settings_Cancel"];
        foreach (var toggle in new[] { _view.AlwaysOnTopSwitch, _view.StartWithWindowsSwitch, _view.InstantTooltipsSwitch, _view.SyncDesktopSwitch, _view.HideDesktopIconsSwitch })
        {
            toggle.OnContent = loc["Common_On"];
            toggle.OffContent = loc["Common_Off"];
        }
    }

    /// <summary>Fills a combo box with an enum's values, labelled "&lt;prefix&gt;&lt;Value&gt;", keeping the current pick across language changes.</summary>
    private void FillEnumBox<T>(ComboBox box, string prefix, T initial)
        where T : struct, Enum
    {
        var selected = box.SelectedItem is ComboBoxItem { Tag: T current } ? current : initial;
        box.Header = App.Loc[prefix];
        box.Items.Clear();
        foreach (var value in Enum.GetValues<T>())
        {
            box.Items.Add(new ComboBoxItem { Content = App.Loc[prefix + value], Tag = value });
            if (EqualityComparer<T>.Default.Equals(value, selected))
            {
                box.SelectedIndex = box.Items.Count - 1;
            }
        }
    }

    /// <summary>The blur only applies to clear glass (Acrylic and Mica have the system's fixed blur).</summary>
    private void UpdateBlurEnabled()
    {
        var kind = (_view.BackdropBox.SelectedItem as ComboBoxItem)?.Tag is BackdropKind k ? k : _draft.Backdrop;
        _view.BlurSlider.IsEnabled = kind == BackdropKind.Clear;
    }

    private void UpdateSliderHeaders()
    {
        var loc = App.Loc;
        _view.IconSizeSlider.Header = loc.Format("Settings_IconSize", (int)Math.Round(_view.IconSizeSlider.Value));
        _view.ScaleSlider.Header = loc.Format("Settings_Scale", (int)Math.Round(_view.ScaleSlider.Value));
        _view.TransparencySlider.Header = loc.Format("Settings_Transparency", (int)Math.Round(_view.TransparencySlider.Value));
        _view.BlurSlider.Header = loc.Format("Settings_Blur", (int)Math.Round(_view.BlurSlider.Value));
    }

    /// <summary>The dock was resized directly: keep the slider in sync so Save does not undo it.</summary>
    public void SyncScale(int scalePercent)
    {
        _draft.ScalePercent = scalePercent;
        _view.ScaleSlider.Value = scalePercent;
    }

    private void Save()
    {
        var settings = App.State.Settings.Clone();
        settings.Language = (_view.LanguageBox.SelectedItem as ComboBoxItem)?.Tag as string ?? settings.Language;
        settings.Backdrop = (_view.BackdropBox.SelectedItem as ComboBoxItem)?.Tag is BackdropKind kind ? kind : settings.Backdrop;
        settings.StripLayout = (_view.StripLayoutBox.SelectedItem as ComboBoxItem)?.Tag is StripLayout layout ? layout : settings.StripLayout;
        settings.StripAnimation = (_view.StripAnimationBox.SelectedItem as ComboBoxItem)?.Tag is StripAnimation animation ? animation : settings.StripAnimation;
        settings.IconSize = (int)Math.Round(_view.IconSizeSlider.Value);
        settings.ScalePercent = (int)Math.Round(_view.ScaleSlider.Value);
        settings.Transparency = (int)Math.Round(_view.TransparencySlider.Value);
        settings.Blur = (int)Math.Round(_view.BlurSlider.Value);
        settings.AlwaysOnTop = _view.AlwaysOnTopSwitch.IsOn;
        settings.StartWithWindows = _view.StartWithWindowsSwitch.IsOn;
        settings.HideDesktopIcons = _view.HideDesktopIconsSwitch.IsOn;
        settings.InstantTooltips = _view.InstantTooltipsSwitch.IsOn;
        settings.SyncDesktop = _view.SyncDesktopSwitch.IsOn;
        App.ApplySettings(settings);
        Close();
    }
}
