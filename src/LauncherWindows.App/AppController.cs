using LauncherWindows.App.Chrome;
using LauncherWindows.App.Services;
using LauncherWindows.App.Views;
using LauncherWindows.Core.Cataloging;
using LauncherWindows.Core.Model;
using Microsoft.UI.Xaml;

namespace LauncherWindows.App;

/// <summary>
/// Application orchestrator: owns the user state and the windows, applies settings, and routes every
/// catalog change through <see cref="CatalogService"/> followed by one refresh + save.
/// </summary>
internal sealed class AppController
{
    private SettingsWindow? _settings;
    private CatalogWindow? _catalogWindow;
    private OnboardingWindow? _onboarding;
    private CategoryStripWindow? _strip;
    private bool _exiting;
    private TrayIcon? _tray;
    private IDisposable? _desktopWatch;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _desktopSyncTimer;

    public AppController(AppServices services)
    {
        Services = services;
        State = services.Store.Load();
        Catalog = new CatalogService(State.Catalog);
        IconCache = new IconCache(services.Icons);
    }

    public AppServices Services { get; }

    public UserState State { get; }

    public CatalogService Catalog { get; }

    public Localizer Loc { get; } = new();

    public IconCache IconCache { get; }

    public DockWindow? Dock { get; private set; }

    public void Start()
    {
        if (!State.Settings.FirstRunCompleted && InstallerLanguage() is { } installerLanguage)
        {
            State.Settings.Language = installerLanguage;
        }

        Loc.SetLanguage(State.Settings.Language);
        Views.DockVisuals.InstantTooltips = State.Settings.InstantTooltips;
        GlassAppearance.Transparency = State.Settings.Transparency;
        GlassAppearance.Blur = State.Settings.Blur;
        Loc.LanguageChanged += (_, _) => RefreshAll();
        ApplySystemIntegration(previous: null);

        Dock = new DockWindow(this);
        Dock.Closed += (_, _) => Exit();
        Dock.Rebuild();
        Dock.ApplyChrome();
        Dock.Activate();
        StartTray();
        StartDesktopSync();

        if (!State.Settings.FirstRunCompleted)
        {
            ShowOnboarding();
        }
        else
        {
            // Optional switches, e.g. for a Start menu shortcut straight to a panel.
            var args = Environment.GetCommandLineArgs();
            if (args.Contains("--settings", StringComparer.OrdinalIgnoreCase))
            {
                ToggleSettings();
            }
            else if (args.Contains("--organize", StringComparer.OrdinalIgnoreCase))
            {
                ToggleCatalog();
            }
        }
    }

    // ---- Persistence ----

    public void SaveState()
    {
        try
        {
            Services.Store.Save(State);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppServices.Log.LogError("Save state", ex);
        }
    }

    /// <summary>Called after any catalog mutation: refresh every view that shows the catalog, then persist.</summary>
    public void OnCatalogChanged()
    {
        Dock?.Rebuild();
        _strip?.Refresh();
        _catalogWindow?.Refresh();
        SaveState();
    }

    private void RefreshAll()
    {
        Dock?.Rebuild();
        _strip?.Hide();
        _settings?.ApplyStrings();
        _catalogWindow?.Refresh();
        _onboarding?.ApplyStrings();
    }

    // ---- Launching ----

    public void Launch(ShortcutEntry entry) => Services.Launcher.Launch(entry);

    // ---- Catalog operations (UI entry points) ----

    public void Pin(DockSlotKind kind, string id)
    {
        Catalog.Pin(kind, id);
        OnCatalogChanged();
    }

    /// <summary>A shortcut dragged out of an opened category and dropped on the dock at a slot index (null: at the end).</summary>
    public void PinShortcutAt(string shortcutId, int? index)
    {
        Catalog.PinOrMove(DockSlotKind.Shortcut, shortcutId, index);
        OnCatalogChanged();
    }

    public void Unpin(DockSlotKind kind, string id)
    {
        Catalog.Unpin(kind, id);
        if (kind == DockSlotKind.Category && _strip?.CategoryId == id)
        {
            _strip.Hide();
        }

        OnCatalogChanged();
    }

    /// <summary>Dock item dragged to a new place: <paramref name="to"/> is its index once removed from <paramref name="from"/>.</summary>
    public void MoveSlot(int from, int to)
    {
        Catalog.MoveSlot(from, to);
        OnCatalogChanged();
    }

    public void AddSeparatorAfter(int slotIndex)
    {
        Catalog.Pin(DockSlotKind.Separator, string.Empty, slotIndex + 1);
        OnCatalogChanged();
    }

    public void MoveShortcut(string shortcutId, string? categoryId)
    {
        Catalog.MoveShortcut(shortcutId, categoryId);
        OnCatalogChanged();
    }

    public void RemoveShortcut(string shortcutId)
    {
        Catalog.RemoveShortcut(shortcutId);
        OnCatalogChanged();
    }

    public Category CreateCategory(string name)
    {
        var category = Catalog.CreateCategory(name);
        OnCatalogChanged();
        return category;
    }

    public void RenameCategory(string id, string name)
    {
        Catalog.RenameCategory(id, name);
        OnCatalogChanged();
    }

    public void DissolveCategory(string id)
    {
        if (_strip?.CategoryId == id)
        {
            _strip.Hide();
        }

        Catalog.DissolveCategory(id);
        OnCatalogChanged();
    }

    /// <summary>Files dropped on the dock (or on a category strip): described exactly like a desktop import, then deduplicated.</summary>
    public async Task AddDroppedAsync(IReadOnlyList<string> paths, string? categoryId, int? insertIndex)
    {
        var descriptors = await Task.Run(() => paths.Select(Services.Describer.Describe).OfType<ShortcutDescriptor>().ToList());
        foreach (var descriptor in descriptors)
        {
            if (categoryId is null)
            {
                Catalog.DropOnDock(descriptor, insertIndex);
                if (insertIndex is int i)
                {
                    insertIndex = i + 1;
                }
            }
            else
            {
                var entry = Catalog.AddOrGet(descriptor, out _);
                Catalog.MoveShortcut(entry.Id, categoryId);
            }
        }

        if (descriptors.Count > 0)
        {
            OnCatalogChanged();
        }
    }

    // ---- Notification area ----

    private void StartTray()
    {
        try
        {
            _tray = new TrayIcon(
                "LauncherWindows",
                ShowDock,
                () =>
                [
                    (Loc["Tray_ShowDock"], ShowDock),
                    (Loc["Menu_Organize"], ToggleCatalog),
                    (Loc["Menu_Settings"], ToggleSettings),
                    null,
                    (Loc["Menu_Exit"], Exit),
                ]);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or DllNotFoundException or EntryPointNotFoundException)
        {
            AppServices.Log.LogError("Tray icon", ex);
        }
    }

    public void ShowDock()
    {
        if (Dock is null)
        {
            return;
        }

        Dock.AppWindow.Show();
        Dock.BringToFront();
    }

    // ---- Desktop sync ----

    /// <summary>Adds what is on the desktop now, then watches it so new files and shortcuts show up on their own.</summary>
    private void StartDesktopSync()
    {
        var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _desktopSyncTimer = queue.CreateTimer();
        _desktopSyncTimer.Interval = TimeSpan.FromSeconds(1.5); // Coalesce bursts (a .lnk is created, then written).
        _desktopSyncTimer.IsRepeating = false;
        _desktopSyncTimer.Tick += async (_, _) => await SyncDesktopAsync();
        try
        {
            _desktopWatch = Services.DesktopSource.Watch(() => queue.TryEnqueue(() =>
            {
                _desktopSyncTimer.Stop();
                _desktopSyncTimer.Start();
            }));
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            AppServices.Log.LogError("Desktop watcher", ex);
        }

        _desktopSyncTimer.Start();
    }

    private async Task SyncDesktopAsync()
    {
        if (_exiting || !State.Settings.SyncDesktop || !State.Settings.FirstRunCompleted)
        {
            return;
        }

        var descriptors = await Task.Run(() =>
            Services.DesktopSource.EnumerateDesktopItems().Select(Services.Describer.Describe).OfType<ShortcutDescriptor>().ToList());
        if (Catalog.SyncDesktop(descriptors) > 0)
        {
            OnCatalogChanged();
        }
    }

    /// <summary>Re-reads the desktop and merges new shortcuts into categories. Returns how many were added.</summary>
    public async Task<int> ImportDesktopAsync()
    {
        var descriptors = await Task.Run(() =>
            Services.DesktopSource.EnumerateDesktopItems().Select(Services.Describer.Describe).OfType<ShortcutDescriptor>().ToList());
        var added = Catalog.MergeImport(descriptors);
        OnCatalogChanged();
        return added;
    }

    // ---- Category strip ----

    public void ToggleCategory(string categoryId)
    {
        if (Dock is null || Catalog.FindCategory(categoryId) is not { } category || Dock.CategoryButton(categoryId) is not { } anchor)
        {
            return;
        }

        _strip ??= new CategoryStripWindow(this);
        if (_strip.CategoryId == categoryId && _strip.IsShown)
        {
            _strip.Hide();
            return;
        }

        if (_strip.WasJustClosed(categoryId))
        {
            return;
        }

        _strip.ShowFor(category, Dock, anchor);
    }

    public void HideCategoryStrip() => _strip?.Hide();

    // ---- Settings / organizer / onboarding windows (one instance each, toggled) ----

    public void ToggleSettings()
    {
        if (_settings is not null)
        {
            _settings.Close();
            return;
        }

        HideCategoryStrip();
        _settings = new SettingsWindow(this);
        _settings.Closed += (_, _) =>
        {
            _settings = null;
            UpdateDockTopmost();
        };
        _settings.ShowNear(Dock!.CurrentWorkArea());
        UpdateDockTopmost();
    }

    public void ToggleCatalog()
    {
        if (_catalogWindow is not null)
        {
            _catalogWindow.Close();
            return;
        }

        HideCategoryStrip();
        _catalogWindow = new CatalogWindow(this);
        _catalogWindow.Closed += (_, _) =>
        {
            _catalogWindow = null;
            UpdateDockTopmost();
        };
        _catalogWindow.ShowNear(Dock!.CurrentWorkArea());
        UpdateDockTopmost();
    }

    private void ShowOnboarding()
    {
        _onboarding = new OnboardingWindow(this);
        _onboarding.Closed += (_, _) =>
        {
            _onboarding = null;
            UpdateDockTopmost();
        };
        _onboarding.ShowNear(Dock!.CurrentWorkArea());
        UpdateDockTopmost();
    }

    private void UpdateDockTopmost() =>
        Dock?.SetAuxiliaryWindowOpen(_settings is not null || _catalogWindow is not null || _onboarding is not null);

    /// <summary>Onboarding finished (continued or skipped): never shown again.</summary>
    public async Task CompleteOnboardingAsync(bool importDesktop, bool hideDesktopIcons, string language)
    {
        var settings = State.Settings.Clone();
        settings.FirstRunCompleted = true;
        settings.HideDesktopIcons = hideDesktopIcons;
        settings.SyncDesktop = importDesktop;
        settings.Language = language;
        ApplySettings(settings);
        if (importDesktop)
        {
            await ImportDesktopAsync();
        }
    }

    // ---- Settings ----

    /// <summary>Applies a full settings object: language, chrome, size, startup and desktop icons, then saves.</summary>
    public void ApplySettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Normalize();
        var previous = State.Settings;
        State.Settings = settings;

        ApplySystemIntegration(previous);
        Views.DockVisuals.InstantTooltips = settings.InstantTooltips;
        GlassAppearance.Transparency = settings.Transparency;
        GlassAppearance.Blur = settings.Blur;
        if (settings.SyncDesktop && !previous.SyncDesktop)
        {
            _desktopSyncTimer?.Start();
        }
        if (!string.Equals(previous.Language, settings.Language, StringComparison.OrdinalIgnoreCase))
        {
            Loc.SetLanguage(settings.Language); // raises LanguageChanged → RefreshAll
        }

        Dock?.ApplyChrome();
        Dock?.Rebuild();
        _strip?.Hide();
        SaveState();
    }

    /// <summary>The dock was resized by hand: scale already updated in state.</summary>
    public void OnDockScaleChanged()
    {
        _settings?.SyncScale(State.Settings.ScalePercent);
        SaveState();
    }

    private void ApplySystemIntegration(AppSettings? previous)
    {
        var s = State.Settings;
        try
        {
            if (previous is null || previous.StartWithWindows != s.StartWithWindows || Services.Startup.IsEnabled != s.StartWithWindows)
            {
                Services.Startup.SetEnabled(s.StartWithWindows);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            AppServices.Log.LogError("Startup registration", ex);
        }

        // Only touch the desktop when the user changed the option (or at startup when it is on),
        // so the launcher never fights the user's own Explorer setting.
        if (previous is null ? s.HideDesktopIcons : previous.HideDesktopIcons != s.HideDesktopIcons)
        {
            Services.DesktopIcons.SetVisible(!s.HideDesktopIcons);
        }
    }

    /// <summary>
    /// Language picked in the installer (HKCU for a per-user install, HKLM for all users), if supported.
    /// Only used until the first-run assistant has been completed.
    /// </summary>
    private static string? InstallerLanguage()
    {
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            try
            {
                using var key = root.OpenSubKey(@"Software\LauncherWindows");
                if (key?.GetValue("Language") is string language
                    && AppSettings.SupportedLanguages.FirstOrDefault(l => l.Equals(language, StringComparison.OrdinalIgnoreCase)) is { } supported)
                {
                    return supported;
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                AppServices.Log.LogError("Installer language", ex);
            }
        }

        return null;
    }

    public void Exit()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        _desktopSyncTimer?.Stop();
        _desktopWatch?.Dispose();
        _tray?.Dispose();
        SaveState();
        _settings?.Close();
        _catalogWindow?.Close();
        _onboarding?.Close();
        _strip?.Close();
        Dock?.Close();
        Application.Current.Exit();
    }
}
