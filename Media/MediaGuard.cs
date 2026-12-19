namespace Volt;

static class MediaGuard
{
    static readonly string Source = ReadSource();
    static string ReadSource()
    {
        using var stream = typeof(MediaGuard).Assembly.GetManifestResourceStream("Volt.MediaGuard.js");
        if (stream is not null)
        {
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        string diskPath = Path.Combine(AppContext.BaseDirectory, "Media", "MediaGuard.js");
        return File.Exists(diskPath) ? File.ReadAllText(diskPath) : "function(){}";
    }
    public static string Script(bool enabled, bool background, long revision)
        => $"({Source})({(enabled ? "true" : "false")},{(background ? "true" : "false")},{revision});";

    public static string Update(bool enabled, bool background, long revision)
        => $"window.__voltMediaPolicy?.update?.({(enabled ? "true" : "false")},{(background ? "true" : "false")},{revision});";
}
