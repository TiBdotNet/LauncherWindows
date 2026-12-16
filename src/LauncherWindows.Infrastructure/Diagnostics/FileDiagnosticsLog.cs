using LauncherWindows.Core.Abstractions;

namespace LauncherWindows.Infrastructure.Diagnostics;

/// <summary>Plain-text diagnostics log (%AppData%\LauncherWindows\logs\launcher.log), rotated at 1 MB.</summary>
public sealed class FileDiagnosticsLog(string directory) : IDiagnosticsLog
{
    private const long MaxBytes = 1024 * 1024;
    private readonly Lock _gate = new();

    public string FilePath => Path.Combine(directory, "launcher.log");

    public void LogError(string context, Exception exception) => Write("ERROR", $"{context}: {exception}");

    public void LogInfo(string message) => Write("INFO", message);

    private void Write(string level, string message)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > MaxBytes)
                {
                    File.Move(FilePath, FilePath + ".1", overwrite: true);
                }

                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}");
            }
            catch (IOException)
            {
                // Diagnostics must never take the app down.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
