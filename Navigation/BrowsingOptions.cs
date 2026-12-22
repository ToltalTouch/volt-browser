using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace Volt;

sealed partial class BrowserWindow
{
    public sealed class SidebarItemModel
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Title { get; set; } = "";
        public string Url { get; set; } = "";
    }

    public sealed class HistoryVisit
    {
        public string Url { get; set; } = "";
        public string Title { get; set; } = "";
        public DateTime VisitedAtUtc { get; set; } = DateTime.UtcNow;
    }

    sealed class BrowsingPreferences
    {
        public int SleepMinutes { get; set; } = 5;
        public int PriorityTabs { get; set; } = 0;
        public List<string> History { get; set; } = new();
        public List<HistoryVisit> DetailedHistory { get; set; } = new();
        public string HistoryAutoDelete { get; set; } = "never";
        public bool ShowBookmarksBar { get; set; } = true;
        public Dictionary<string, double> SiteZoomLevels { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public bool RestoreTabsOnStartup { get; set; } = true;
        public List<string> SavedSessionTabs { get; set; } = new();
        public List<SidebarItemModel> SidebarItems { get; set; } = new();
        public bool BlockAds { get; set; } = true;
        public bool IgnoreAdblockWarnings { get; set; } = true;
        public HashSet<string> AdBlockWhitelist { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }
    BrowsingPreferences browsing = new();
    AddressSuggestions? addressSuggestions;
    int sleepMinutes => browsing.SleepMinutes;
    string BrowsingFile => AppPaths.BrowsingFile;

    void LoadBrowsingPreferences()
    {
        try
        {
            if(File.Exists(BrowsingFile) && new FileInfo(BrowsingFile).Length<=1_500_000)
                browsing=JsonSerializer.Deserialize<BrowsingPreferences>(File.ReadAllText(BrowsingFile)) ?? new();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) { }
        if(!new[]{0,1,3,5,10,15,30,60}.Contains(browsing.SleepMinutes))browsing.SleepMinutes=5;
        browsing.PriorityTabs=Math.Clamp(browsing.PriorityTabs,0,100);
        browsing.History=(browsing.History ?? new()).Where(SafeSuggestion).Distinct(StringComparer.OrdinalIgnoreCase).Take(1000).ToList();
        var normalizedZooms = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (browsing.SiteZoomLevels is not null)
        {
            foreach (var (rawHost, zoom) in browsing.SiteZoomLevels)
            {
                if (zoom < 0.25 || zoom > 5.0 || Math.Abs(zoom - 1.0) < 0.01) continue;
                string host = NormalizeSiteHost(rawHost);
                if (!string.IsNullOrEmpty(host)) normalizedZooms[host] = Math.Round(zoom, 2);
            }
        }
        browsing.SiteZoomLevels = normalizedZooms;
        browsing.SavedSessionTabs ??= new();
        browsing.SidebarItems ??= new();
        var normalizedWhitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (browsing.AdBlockWhitelist is not null)
        {
            foreach (var rawHost in browsing.AdBlockWhitelist)
            {
                string host = NormalizeSiteHost(rawHost);
                if (!string.IsNullOrEmpty(host)) normalizedWhitelist.Add(host);
            }
        }
        browsing.AdBlockWhitelist = normalizedWhitelist;
        browsing.DetailedHistory ??= new();
        if (browsing.HistoryAutoDelete is not ("never" or "week" or "month"))
            browsing.HistoryAutoDelete = "never";

        if (browsing.DetailedHistory.Count == 0 && browsing.History.Count > 0)
        {
            var now = DateTime.UtcNow;
            for (int i = 0; i < browsing.History.Count; i++)
            {
                string u = browsing.History[i];
                if (SafeSuggestion(u))
                    browsing.DetailedHistory.Add(new HistoryVisit { Url = u, Title = "", VisitedAtUtc = now.AddMinutes(-i) });
            }
        }
        else
        {
            browsing.DetailedHistory = browsing.DetailedHistory
                .Where(v => SafeSuggestion(v.Url))
                .OrderByDescending(v => v.VisitedAtUtc)
                .Take(2000)
                .ToList();
        }
        ApplyHistoryAutoDelete(save: false);
    }

    void ApplyHistoryAutoDelete(bool save = true)
    {
        if (browsing.HistoryAutoDelete is "week" or "month")
        {
            TimeSpan maxAge = browsing.HistoryAutoDelete == "week" ? TimeSpan.FromDays(7) : TimeSpan.FromDays(30);
            DateTime cutoff = DateTime.UtcNow - maxAge;
            browsing.DetailedHistory.RemoveAll(v => v.VisitedAtUtc < cutoff);
            SyncHistoryUrlsFromDetailed();
            if (save)
            {
                SaveBrowsingPreferences();
                RefreshAddressSuggestions();
            }
        }
    }

    void SyncHistoryUrlsFromDetailed()
    {
        browsing.History = browsing.DetailedHistory
            .Select(v => v.Url)
            .Where(SafeSuggestion)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(1000)
            .ToList();
    }

    void ClearAllHistory()
    {
        browsing.History.Clear();
        browsing.DetailedHistory.Clear();
        SaveBrowsingPreferences();
        RefreshAddressSuggestions();
        status.Text = "Histórico de endereços limpo com sucesso.";
    }

    bool IsAdBlockPausedFor(string? url)
    {
        return GetSiteKey(url) is { } host && browsing.AdBlockWhitelist.Contains(host);
    }

    static string NormalizeSiteHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return "";
        string h = host.Trim().ToLowerInvariant();
        if (h.StartsWith("www.", StringComparison.Ordinal) && h.Length > 4)
            h = h[4..];
        return h;
    }

    static string? GetSiteKey(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !ResourcePolicy.IsHttp(url)) return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        string host = NormalizeSiteHost(uri.Host);
        return string.IsNullOrEmpty(host) ? null : host;
    }

    double GetSavedZoom(string? url)
    {
        if (GetSiteKey(url) is { } host && browsing.SiteZoomLevels.TryGetValue(host, out double zoom))
        {
            if (zoom >= 0.25 && zoom <= 5.0) return zoom;
        }
        return 1.0;
    }

    void SaveSiteZoom(string? url, double zoom)
    {
        if (GetSiteKey(url) is not { } host) return;
        if (Math.Abs(zoom - 1.0) < 0.01)
        {
            if (browsing.SiteZoomLevels.Remove(host))
                SaveBrowsingPreferences();
        }
        else if (zoom >= 0.25 && zoom <= 5.0)
        {
            browsing.SiteZoomLevels[host] = Math.Round(zoom, 2);
            SaveBrowsingPreferences();
        }
    }

    void SaveBrowsingPreferences()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(BrowsingFile)!);
            string temp=BrowsingFile+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,JsonSerializer.Serialize(browsing));File.Move(temp,BrowsingFile,true);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        { status.Text="Preferência aplicada, mas não foi possível salvá-la."; }
    }

    static bool SafeSuggestion(string url) => url is not null && url.Length<=2048 && ResourcePolicy.IsHttp(url)
        && Uri.TryCreate(url,UriKind.Absolute,out var uri) && uri.UserInfo.Length==0;

    void RefreshAddressSuggestions()
    {
        var values=bookmarks.Select(b=>b.Url).Concat(browsing.History).Where(SafeSuggestion)
            .SelectMany(url=>new[]{url,url[(url.IndexOf("://",StringComparison.Ordinal)+3)..]})
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(500).ToArray();
        addressSuggestions?.SetValues(values);
    }

    void RememberAddress(string url, string? title = null)
    {
        if(!SafeSuggestion(url))return;
        browsing.History.RemoveAll(u=>u.Equals(url,StringComparison.OrdinalIgnoreCase));
        browsing.History.Insert(0,url);
        if(browsing.History.Count>1000)browsing.History.RemoveRange(1000,browsing.History.Count-1000);

        browsing.DetailedHistory.RemoveAll(v => v.Url.Equals(url, StringComparison.OrdinalIgnoreCase));
        browsing.DetailedHistory.Insert(0, new HistoryVisit
        {
            Url = url,
            Title = string.IsNullOrWhiteSpace(title) ? "" : title.Trim(),
            VisitedAtUtc = DateTime.UtcNow
        });
        if (browsing.DetailedHistory.Count > 2000)
            browsing.DetailedHistory.RemoveRange(2000, browsing.DetailedHistory.Count - 2000);

        SaveBrowsingPreferences();RefreshAddressSuggestions();
    }

    bool HasPositionPriority(BrowserTab tab) => ResourcePolicy.PositionPriority(tabs.TabPages.IndexOf(tab.Page),browsing.PriorityTabs);

    void ResumePriorityTabs()
    {
        foreach(var tab in items.Values.Where(HasPositionPriority))
        {
            if(tab.Ready && tab.View!.CoreWebView2.IsSuspended)
            {
                tab.View.CoreWebView2.Resume();
                tab.SleepResult = "Mantida ativa por prioridade";
            }
            else if(tab.Unloaded && tab.Url is { } url)
            {
                _ = NavigateTab(tab,url);
            }
        }
    }

    void SetSleepMinutes(int minutes)
    {
        browsing.SleepMinutes = minutes;
        SaveBrowsingPreferences();
        UpdateModernMenuValues();
        foreach (var tab in items.Values)
            if (tab.Ready && tab.View!.CoreWebView2.IsSuspended) { tab.View.CoreWebView2.Resume(); tab.HiddenSince = DateTime.UtcNow; }
        status.Text = minutes > 0 ? $"Tempo para modo de economia: {minutes} minuto(s)." : "Modo de economia por tempo desativado.";
    }

    void SetPriorityTabs(int count)
    {
        browsing.PriorityTabs = Math.Clamp(count, 0, 100);
        SaveBrowsingPreferences();
        UpdateModernMenuValues();
        ResumePriorityTabs();
        UpdateChrome();
        status.Text = browsing.PriorityTabs > 0
            ? $"Prioridade: as primeiras {browsing.PriorityTabs} abas não entrarão em modo de economia."
            : "Modo de economia configurado para todas as abas elegíveis.";
    }

    void BuildBrowserMenu(Button menuButton)
    {
        address.AutoCompleteMode = AutoCompleteMode.None;
        address.AutoCompleteSource = AutoCompleteSource.None;
        addressSuggestions = new AddressSuggestions(this, address, Navigate, darkMode);
        RefreshAddressSuggestions();

        InitializeModernToolsMenu(menuButton);
    }

    void ClearFavicon(BrowserTab tab)
    {
        tab.IconRevision++;tab.Favicon?.Dispose();tab.Favicon=null;browserTabHeader?.Invalidate();
    }

    async Task UpdateFavicon(BrowserTab tab,BrowserView view)
    {
        int revision=++tab.IconRevision;
        try
        {
            using var stream=await view.CoreWebView2.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
            if (stream == null) return;
            using var bytes=new MemoryStream();var buffer=new byte[8192];int read;
            while((read=await stream.ReadAsync(buffer))>0)
            {if(bytes.Length+read>1_048_576)return;bytes.Write(buffer,0,read);}
            if(closing || tab.View!=view || revision!=tab.IconRevision || !items.ContainsKey(tab.Page) || bytes.Length==0)return;
            bytes.Position=0;using var image=Image.FromStream(bytes);
            var highRes=new Bitmap(32,32);
            using(var g=Graphics.FromImage(highRes))
            {
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(image,0,0,32,32);
            }
            tab.Favicon?.Dispose();tab.Favicon=highRes;browserTabHeader?.Invalidate();
        }
        catch(Exception ex) when(ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException or IOException or ObjectDisposedException) { }
    }
}
