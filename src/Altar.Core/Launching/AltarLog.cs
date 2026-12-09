namespace Altar.Core.Launching;

public static class AltarLog
{
    private static readonly object Gate = new();

    public static string FilePath { get; set; } = Path.Combine(AppContext.BaseDirectory, "altar.log");

    public static void Info(string message) => Write("INFO ", message);
    public static void Error(string message) => Write("ERROR", message);

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {message}{Environment.NewLine}";
        lock (Gate)
        {
            try { File.AppendAllText(FilePath, line); }
            catch {  }
        }
    }
}
