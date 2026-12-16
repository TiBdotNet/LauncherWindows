# LauncherWindows

A glass dock / launcher for the Windows desktop, built with WinUI 3 (Windows App SDK) and deployed **unpackaged**.

Move it anywhere, snap it to a screen edge, resize it, group your shortcuts into categories, and optionally let it replace your desktop icons.

## Download

**[Latest release](https://github.com/TiBdotNet/LauncherWindows/releases/latest)** for Windows 10 (1809 or later) and 11.

| File | Type | For |
|---|---|---|
| `LauncherWindows-<version>-x64-setup.exe` | Installer | Most PCs (Intel / AMD) |
| `LauncherWindows-<version>-arm64-setup.exe` | Installer | ARM PCs (Snapdragon, Surface Pro X…) |
| `LauncherWindows-<version>-x86-setup.exe` | Installer | 32-bit Windows |
| `LauncherWindows-<version>-x64.zip` | Portable | Most PCs (Intel / AMD) |
| `LauncherWindows-<version>-arm64.zip` | Portable | ARM PCs |
| `LauncherWindows-<version>-x86.zip` | Portable | 32-bit Windows |

You don't need .NET or the Windows App SDK installed, whichever version you pick.

**Installer**: run the `setup.exe` and follow the wizard (English or French). It:
- installs the app for your account only, without administrator rights, or for all users if you choose;
- adds a Start menu shortcut, a desktop shortcut and "Start with Windows" if you ask for them;
- passes the language you picked on to the app's first-run assistant.

To update, run the new installer: it closes the dock, replaces it and starts it again. To uninstall: Settings → Apps. Uninstalling shows the desktop icons again if the dock had hidden them, and removes the catalog and settings in `%AppData%\LauncherWindows`.

**Portable**: unzip the archive and run `LauncherWindows.exe`. Nothing is installed (state is still saved in `%AppData%\LauncherWindows`, unless `LAUNCHERWINDOWS_DATA_DIR` points elsewhere).

On first launch, Windows SmartScreen may show "Windows protected your PC", because the files are not signed. Click "More info", then "Run anyway". The release's `SHA256SUMS.txt` file lets you verify the download:

```powershell
Get-FileHash .\LauncherWindows-1.0.0-x64-setup.exe -Algorithm SHA256
```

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

Build what a release contains (self-contained folder, portable zip and installer) for one or more targets. The installer requires [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or later; pass `-NoInstaller` to skip it:

```powershell
.\installer\build.ps1 -Version 1.0.0                                   # win-x64
.\installer\build.ps1 -Version 1.0.0 -Rid win-x64,win-arm64,win-x86    # every target
```

Files are written to `publish\<rid>\` and `dist\`.

Command-line switches: `--settings` opens Settings and `--organize` opens Organize categories once the dock is up. `--restore-desktop-icons` shows the desktop icons again and exits (used by the uninstaller).
Only one dock runs per user session. Launching it again does nothing.

## Publishing a new release

Releases are built by GitHub Actions ([`.github/workflows/release.yml`](.github/workflows/release.yml)). Pushing a version tag is all it takes:

```powershell
git tag 1.0.0
git push origin 1.0.0
```

For each target (win-x64, win-arm64, win-x86), the workflow runs [`installer/build.ps1`](installer/build.ps1): self-contained publish (the app version is taken from the tag), portable zip, and installer from [`installer/LauncherWindows.iss`](installer/LauncherWindows.iss). It then creates the release, attaches the installers, the zips and `SHA256SUMS.txt`, and writes the release notes from the commits. A tag with a suffix (`1.0.0-beta.1`) is published as a pre-release. To publish a tag that was already pushed, run the "Release" workflow manually from the Actions tab and enter the tag.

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
