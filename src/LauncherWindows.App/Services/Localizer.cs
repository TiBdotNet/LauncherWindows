using System.Globalization;
using System.Resources;
using LauncherWindows.Core.Model;

namespace LauncherWindows.App.Services;

/// <summary>
/// UI strings from Strings/Resources*.resx. Language can change at runtime: views listen to
/// <see cref="LanguageChanged"/> and re-apply their texts.
/// </summary>
public sealed class Localizer
{
    private static readonly ResourceManager Resources = new("LauncherWindows.App.Strings.Resources", typeof(Localizer).Assembly);

    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");

    public event EventHandler? LanguageChanged;

    public string this[string key] => Resources.GetString(key, Culture) ?? key;

    public void SetLanguage(string languageTag)
    {
        var culture = CultureInfo.GetCultureInfo(languageTag);
        if (Equals(culture, Culture))
        {
            return;
        }

        Culture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string Format(string key, params object[] args) => string.Format(Culture, this[key], args);

    public string CategoryName(Category category) =>
        !string.IsNullOrWhiteSpace(category.Name) ? category.Name : this["Category_" + category.BuiltIn];

    /// <summary>Native name of a supported language, shown the same whatever the current UI language.</summary>
    public static string LanguageDisplayName(string tag) => tag switch
    {
        "fr-FR" => "Français",
        _ => "English",
    };
}
