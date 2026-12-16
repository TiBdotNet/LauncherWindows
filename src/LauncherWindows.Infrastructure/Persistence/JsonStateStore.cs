using System.Text.Json;
using System.Text.Json.Serialization;
using LauncherWindows.Core.Abstractions;
using LauncherWindows.Core.Model;

namespace LauncherWindows.Infrastructure.Persistence;

/// <summary>
/// Stores <see cref="UserState"/> as JSON (default: %AppData%\LauncherWindows\state.json).
/// Writes are atomic (temp file + replace); unreadable files are kept aside instead of being lost.
/// </summary>
public sealed class JsonStateStore(string? filePath = null, IDiagnosticsLog? log = null) : IStateStore
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LauncherWindows");

    public string Location { get; } = filePath ?? Path.Combine(DefaultDirectory, "state.json");

    public UserState Load()
    {
        if (!File.Exists(Location))
        {
            return new UserState();
        }

        try
        {
            var json = File.ReadAllText(Location);
            var state = Migrate(json) ?? new UserState();
            using var doc = JsonDocument.Parse(json);
            if (LegacyItemsMigration.IsLegacy(doc.RootElement) && !File.Exists(Location + ".prototype.bak"))
            {
                // Keep the prototype-format file: the next save rewrites it in the current format.
                File.Copy(Location, Location + ".prototype.bak");
            }

            state.Normalize();
            return state;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
        {
            log?.LogError("Load state", ex);
            TryBackupCorrupt();
            return new UserState();
        }
    }

    public void Save(UserState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.SchemaVersion = UserState.CurrentSchemaVersion;
        Directory.CreateDirectory(Path.GetDirectoryName(Location)!);
        var temp = Location + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(state, Options));
        File.Move(temp, Location, overwrite: true);
    }

    /// <summary>Upgrades older schema versions. Add one step per version bump.</summary>
    internal static UserState? Migrate(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (LegacyItemsMigration.IsLegacy(doc.RootElement))
        {
            return LegacyItemsMigration.Convert(doc.RootElement);
        }

        var version = doc.RootElement.TryGetProperty("schemaVersion", out var v) && v.TryGetInt32(out var n) ? n : 0;
        if (version > UserState.CurrentSchemaVersion)
        {
            // Written by a newer build: read what we understand, unknown members are ignored.
            return JsonSerializer.Deserialize<UserState>(json, Options);
        }

        // Version 0 (pre-release, no schemaVersion field) has the same shape as version 1.
        var state = JsonSerializer.Deserialize<UserState>(json, Options);
        if (state is not null)
        {
            state.SchemaVersion = UserState.CurrentSchemaVersion;
        }

        return state;
    }

    private void TryBackupCorrupt()
    {
        try
        {
            File.Copy(Location, $"{Location}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);
        }
        catch (IOException)
        {
            // Best effort only.
        }
    }
}
