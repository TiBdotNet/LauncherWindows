# LauncherWindows

A glass dock / launcher for the Windows desktop, built with WinUI 3 (Windows App SDK) and deployed **unpackaged**.

Move it anywhere, snap it to a screen edge, resize it, group your shortcuts into categories, and optionally let it replace your desktop icons.

## Features

- **Glass dock**: Acrylic by default, Mica optional; same rounded border on every window; no system title bar.
- **Placement**: floating island or docked top / bottom / left / right of the monitor's work area. Snapping uses a threshold plus hysteresis so the bar does not flicker between modes. Works across monitors; position and mode are restored at startup.
- **Contents**: shortcuts (path, arguments, working directory, icon), categories that open a fold-out strip, separators, the Recycle Bin (badge when not empty, empty from its menu), and a settings gear.
- **Resize from the edges**: the dock is resized from its glass chrome (no Windows frame). Resizing changes the launcher scale. Icons are extracted again at the new pixel size, so they stay sharp.
- **Drag and drop**: drop files, folders, `.lnk` or `.url` shortcuts onto the dock or onto an open category strip. Duplicates are detected.
- **First-run assistant**: import desktop shortcuts, sorted into categories (Folders, Games, Internet, Media, Development, Office, Applications), and optionally hide desktop icons.
- **Organize categories**: create, rename and ungroup categories, and move shortcuts by drag-and-drop or from context menus. The window shows what is pinned on the dock and what is catalog-only.
- **Settings**: language (English / Français), always on top, hide desktop icons, start with Windows, Acrylic or Mica, icon size (32–64 px), launcher scale (75–150 %).
- **Accessibility**: tooltips, UI Automation names and a 32 DIP minimum hit target.

## Requirements

- Windows 10 1809 or later (Windows 11 recommended for rounded corners and Mica)
- [.NET 11 SDK](https://dotnet.microsoft.com/download) to build

## Build and run

```powershell
dotnet build LauncherWindows.slnx -p:Platform=x64
dotnet test  LauncherWindows.slnx -p:Platform=x64
dotnet run --project src/LauncherWindows.App -p:Platform=x64
```

Publish a self-contained folder (no Windows App SDK runtime install needed):

```powershell
dotnet publish src/LauncherWindows.App -c Release -p:Platform=x64 -r win-x64 --self-contained
```

Command-line switches: `--settings` opens Settings and `--organize` opens Organize categories once the dock is up.
Only one dock runs per user session. Launching it again does nothing.

## Data

| What | Where |
| --- | --- |
| User state (catalog, layout, settings), versioned schema | `%AppData%\LauncherWindows\state.json` |
| Diagnostics log (rotated at 1 MB) | `%AppData%\LauncherWindows\logs\launcher.log` |
| "Start with Windows" | `LauncherWindows.lnk` in the user's Startup folder |

Set `LAUNCHERWINDOWS_DATA_DIR` to use a different data folder, for example for development or a portable setup.

## Architecture

```
src/
  LauncherWindows.Core            Domain model, catalog rules, category classifier, layout math. No UI, no Win32.
  LauncherWindows.Infrastructure  Adapters: JSON state store, .lnk/.url resolution, shell icons, Recycle Bin,
                                  startup registration, desktop icon visibility, diagnostics log.
  LauncherWindows.App             WinUI 3 views, view models, localization, window chrome, orchestration.
tests/
  LauncherWindows.Tests           xUnit tests for layout, catalog, classification, persistence and resources.
```

- **One path for shortcut descriptions**: desktop import, drag-and-drop and onboarding all call `IShortcutDescriber`, then `CatalogService`, which handles deduplication and categorization.
- **Testable layout**: `DockMetrics` (sizes from icon size and scale), `DockLayoutEngine` (placement, snapping with hysteresis, clamping to the work area, strip placement, resize-to-scale) and `DockComposer` are pure functions.
- **Localization**: UI strings live in `src/LauncherWindows.App/Strings/Resources*.resx`. A test checks that English and French have the same keys. The language switches at runtime without a restart.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

GPL-3.0. See [LICENSE](LICENSE).
