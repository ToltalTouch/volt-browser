using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Volt;

public static class BrowserImport
{
    public record ImportedBookmark(string Title, string Url);

    public record BrowserProfile(
        string Name,
        string BookmarkPath,
        string HistoryPath,
        bool HasBookmarks,
        bool HasHistory)
    {
        public bool IsAvailable => HasBookmarks || HasHistory;
    }

    public static List<BrowserProfile> GetDetectedBrowsers()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        var candidates = new (string Name, string ProfileDir)[]
        {
            ("Microsoft Edge", Path.Combine(localAppData, @"Microsoft\Edge\User Data\Default")),
            ("Google Chrome", Path.Combine(localAppData, @"Google\Chrome\User Data\Default")),
            ("Brave", Path.Combine(localAppData, @"BraveSoftware\Brave-Browser\User Data\Default")),
            ("Opera", Path.Combine(appData, @"Opera Software\Opera Stable")),
            ("Opera GX", Path.Combine(appData, @"Opera Software\Opera GX Stable")),
            ("Vivaldi", Path.Combine(localAppData, @"Vivaldi\User Data\Default"))
        };

        var list = new List<BrowserProfile>(candidates.Length);
        foreach (var (name, dir) in candidates)
        {
            string bookmarkPath = Path.Combine(dir, "Bookmarks");
            string historyPath = Path.Combine(dir, "History");
            bool hasBookmarks = false;
            bool hasHistory = false;
            try { hasBookmarks = File.Exists(bookmarkPath); } catch { }
            try { hasHistory = File.Exists(historyPath); } catch { }
            list.Add(new BrowserProfile(name, bookmarkPath, historyPath, hasBookmarks, hasHistory));
        }

        return list;
    }

    public static List<ImportedBookmark> ReadChromiumBookmarks(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            // Use FileShare.ReadWrite so we can read bookmarks even while Chrome/Edge is currently running
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            string json = reader.ReadToEnd();
            return ParseChromiumBookmarksJson(json);
        }
        catch
        {
            return new();
        }
    }

    public static List<ImportedBookmark> ParseChromiumBookmarksJson(string jsonContent)
    {
        var result = new List<ImportedBookmark>();
        if (string.IsNullOrWhiteSpace(jsonContent)) return result;

        try
        {
            using var doc = JsonDocument.Parse(jsonContent);
            if (!doc.RootElement.TryGetProperty("roots", out var roots))
                return result;

            foreach (var prop in roots.EnumerateObject())
            {
                ExtractChildren(prop.Value, result);
            }
        }
        catch (JsonException)
        {
            // Return any partially parsed bookmarks or empty
        }

        return result;
    }

    static void ExtractChildren(JsonElement element, List<ImportedBookmark> result)
    {
        if (element.ValueKind != JsonValueKind.Object) return;

        if (element.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in children.EnumerateArray())
            {
                if (child.TryGetProperty("type", out var typeProp) && typeProp.GetString() == "url")
                {
                    string name = child.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    string url = child.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";

                    if (IsValidHttpUrl(url))
                    {
                        if (string.IsNullOrWhiteSpace(name)) name = url;
                        result.Add(new ImportedBookmark(name, url));
                    }
                }
                else
                {
                    ExtractChildren(child, result);
                }
            }
        }
    }

    public static List<ImportedBookmark> ParseHtmlBookmarks(string htmlContent)
    {
        var result = new List<ImportedBookmark>();
        if (string.IsNullOrWhiteSpace(htmlContent)) return result;

        var matches = Regex.Matches(htmlContent, @"<a\s+(?:[^>]*?\s+)?href=""([^""]*)""[^>]*>(.*?)<\/a>", RegexOptions.IgnoreCase);
        foreach (Match m in matches)
        {
            string url = m.Groups[1].Value.Trim();
            string rawTitle = m.Groups[2].Value.Trim();
            string title = System.Net.WebUtility.HtmlDecode(rawTitle);

            // Strip nested HTML tags from title
            title = Regex.Replace(title, @"<[^>]+>", "").Trim();

            if (IsValidHttpUrl(url))
            {
                if (string.IsNullOrWhiteSpace(title)) title = url;
                result.Add(new ImportedBookmark(title, url));
            }
        }

        return result;
    }

    public static List<string> ReadChromiumHistory(string historyPath, int maxCount = 500)
    {
        var urls = new List<string>();
        if (string.IsNullOrWhiteSpace(historyPath) || !File.Exists(historyPath))
            return urls;

        string? tempCopy = null;
        IntPtr db = IntPtr.Zero;
        IntPtr stmt = IntPtr.Zero;
        try
        {
            tempCopy = Path.Combine(Path.GetTempPath(), $"volt-hist-{Guid.NewGuid():N}.db");
            using (var src = new FileStream(historyPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var dst = new FileStream(tempCopy, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                src.CopyTo(dst);
            }

            const int SQLITE_OPEN_READONLY = 1;
            const int SQLITE_OK = 0;
            const int SQLITE_ROW = 100;

            if (NativeSqlite.sqlite3_open_v2(tempCopy, out db, SQLITE_OPEN_READONLY, IntPtr.Zero) != SQLITE_OK || db == IntPtr.Zero)
                return urls;

            string sql = $"SELECT url FROM urls WHERE url LIKE 'http%' ORDER BY last_visit_time DESC LIMIT {Math.Clamp(maxCount, 1, 2000)}";
            if (NativeSqlite.sqlite3_prepare_v2(db, sql, -1, out stmt, IntPtr.Zero) != SQLITE_OK || stmt == IntPtr.Zero)
                return urls;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (NativeSqlite.sqlite3_step(stmt) == SQLITE_ROW)
            {
                IntPtr ptr = NativeSqlite.sqlite3_column_text(stmt, 0);
                if (ptr == IntPtr.Zero) continue;
                string? url = Marshal.PtrToStringUTF8(ptr);
                if (!string.IsNullOrWhiteSpace(url) && IsValidHttpUrl(url) && seen.Add(url))
                {
                    urls.Add(url);
                }
            }
        }
        catch
        {
            // Ignore unreadable or locked DB errors gracefully
        }
        finally
        {
            if (stmt != IntPtr.Zero) try { NativeSqlite.sqlite3_finalize(stmt); } catch { }
            if (db != IntPtr.Zero) try { NativeSqlite.sqlite3_close_v2(db); } catch { }
            if (tempCopy is not null) try { File.Delete(tempCopy); } catch { }
        }

        return urls;
    }

    public static List<string> ParseGoogleTakeoutHistoryJson(string jsonContent, int maxCount = 1000)
    {
        var urls = new List<string>();
        if (string.IsNullOrWhiteSpace(jsonContent)) return urls;

        try
        {
            using var doc = JsonDocument.Parse(jsonContent);
            if (!doc.RootElement.TryGetProperty("Browser History", out var historyArray) || historyArray.ValueKind != JsonValueKind.Array)
                return urls;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in historyArray.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) continue;
                if (!entry.TryGetProperty("url", out var urlProp) || urlProp.ValueKind != JsonValueKind.String) continue;
                string? url = urlProp.GetString();
                if (!string.IsNullOrWhiteSpace(url) && IsValidHttpUrl(url) && seen.Add(url))
                {
                    urls.Add(url);
                    if (urls.Count >= maxCount) break;
                }
            }
        }
        catch (JsonException)
        {
            // Return partially parsed items or empty
        }

        return urls;
    }

    static bool IsValidHttpUrl(string? url)
    {
        return !string.IsNullOrWhiteSpace(url)
            && url.Length <= 2048
            && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
    }

    static class NativeSqlite
    {
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int sqlite3_open_v2(string filename, out IntPtr ppDb, int flags, IntPtr zVfs);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern int sqlite3_prepare_v2(IntPtr db, string zSql, int nByte, out IntPtr ppStmt, IntPtr pzTail);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_step(IntPtr pStmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr sqlite3_column_text(IntPtr pStmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_finalize(IntPtr pStmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        public static extern int sqlite3_close_v2(IntPtr db);
    }
}
