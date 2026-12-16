# Contributing

Thanks for helping! Bug reports, fixes and small focused features are welcome.

## Getting started

1. Install the .NET 11 SDK on Windows 10 1809 or later.
2. `dotnet build LauncherWindows.slnx -p:Platform=x64`
3. `dotnet test LauncherWindows.slnx -p:Platform=x64`
4. While developing, keep your real dock data out of the way:
   `$env:LAUNCHERWINDOWS_DATA_DIR = "$env:TEMP\lw-dev"; dotnet run --project src/LauncherWindows.App -p:Platform=x64`

## Where code goes

| Change | Project |
| --- | --- |
| Rules, model, layout or sizing math | `LauncherWindows.Core`, with tests in `LauncherWindows.Tests` |
| Talking to Windows or the file system | `LauncherWindows.Infrastructure`, behind a port in `Core/Abstractions` |
| Windows, controls, menus, view models | `LauncherWindows.App` |

- Keep `Core` free of UI and Win32 so it stays unit-testable.
- Catalog changes go through `CatalogService`. In the app, call `AppController.OnCatalogChanged()` afterwards so every view refreshes and the state is saved.
- Any change to the persisted shape needs a bump of `UserState.CurrentSchemaVersion` and a migration step in `JsonStateStore.Migrate`.

## Strings

No user-visible text in code or XAML. Add each key to **both** `Strings/Resources.resx` (English) and `Strings/Resources.fr-FR.resx` (French). The test suite fails when the keys differ.

## Style

- Follow `.editorconfig`: file-scoped namespaces, 4-space indent, `var` when the type is obvious.
- The build must stay warning-free.
- Write commit messages in the imperative ("Add …", "Fix …"). Keep each PR to one topic.

## Pull requests

CI builds the solution and runs the tests on Windows. In the PR, describe what you changed and how you tested it. Add a screenshot for visual changes.
