using LauncherWindows.App.Services;
using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Microsoft.UI.Xaml.Controls;

namespace LauncherWindows.App.Views;

/// <summary>
/// First-run assistant. Shown until the user continues or skips; both mark the first run as done.
/// Picking a language here switches the whole UI immediately.
/// </summary>
internal sealed class OnboardingWindow : AuxiliaryWindow
{
    private readonly OnboardingView _view = new();
    private bool _completed;

    public OnboardingWindow(AppController app)
        : base(app, new SizeD(500, 470))
    {
        Body.Content = _view;
        foreach (var tag in AppSettings.SupportedLanguages)
        {
            _view.LanguageBox.Items.Add(new ComboBoxItem { Content = Localizer.LanguageDisplayName(tag), Tag = tag });
        }

        _view.LanguageBox.SelectedIndex = Math.Max(0, AppSettings.SupportedLanguages.ToList().IndexOf(app.State.Settings.Language));
        _view.LanguageBox.SelectionChanged += (_, _) =>
        {
            if (SelectedLanguage is { } tag)
            {
                App.Loc.SetLanguage(tag); // live preview; persisted on Continue/Skip
            }
        };

        _view.ContinueButton.Click += async (_, _) => await CompleteAsync(_view.ImportCheck.IsChecked == true, _view.HideIconsCheck.IsChecked == true);
        _view.SkipButton.Click += async (_, _) => await CompleteAsync(false, false);
        Closed += async (_, _) =>
        {
            // Closing with the X counts as "skip" so the assistant does not come back on every launch.
            if (!_completed)
            {
                _completed = true;
                await App.CompleteOnboardingAsync(false, false, SelectedLanguage ?? App.State.Settings.Language);
            }
        };
    }

    private string? SelectedLanguage => (_view.LanguageBox.SelectedItem as ComboBoxItem)?.Tag as string;

    public override void ApplyStrings()
    {
        var loc = App.Loc;
        SetHeader(loc["Onboarding_Title"]);
        _view.BodyText.Text = loc["Onboarding_Body"];
        _view.LanguageBox.Header = loc["Settings_Language"];
        _view.ImportCheck.Content = loc["Onboarding_Import"];
        _view.HideIconsCheck.Content = loc["Onboarding_HideIcons"];
        _view.HintText.Text = loc["Onboarding_Hint"];
        _view.ContinueButton.Content = loc["Onboarding_Continue"];
        _view.SkipButton.Content = loc["Onboarding_Skip"];
    }

    private async Task CompleteAsync(bool import, bool hideIcons)
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        _view.ContinueButton.IsEnabled = false;
        _view.SkipButton.IsEnabled = false;
        await App.CompleteOnboardingAsync(import, hideIcons, SelectedLanguage ?? App.State.Settings.Language);
        Close();
    }
}
