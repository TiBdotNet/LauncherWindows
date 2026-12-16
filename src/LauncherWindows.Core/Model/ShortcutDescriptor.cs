namespace LauncherWindows.Core.Model;

/// <summary>
/// Normalized description of something the user wants to launch, produced once from a path
/// (desktop import, drag-and-drop, onboarding all go through the same describer).
/// </summary>
public sealed record ShortcutDescriptor
{
    public required string Title { get; init; }

    public required string TargetPath { get; init; }

    public string Arguments { get; init; } = string.Empty;

    public string WorkingDirectory { get; init; } = string.Empty;

    public string IconPath { get; init; } = string.Empty;

    public int IconIndex { get; init; }

    public string? SourcePath { get; init; }

    public string? Url { get; init; }

    public bool IsDirectory { get; init; }

    /// <summary>Real target of a .lnk when it differs from <see cref="TargetPath"/> (used only for classification).</summary>
    public string? ResolvedTarget { get; init; }

    public ShortcutEntry ToEntry() => new()
    {
        Title = Title,
        TargetPath = TargetPath,
        Arguments = Arguments,
        WorkingDirectory = WorkingDirectory,
        IconPath = IconPath,
        IconIndex = IconIndex,
        SourcePath = SourcePath,
        Url = Url,
        IsDirectory = IsDirectory,
    };
}
