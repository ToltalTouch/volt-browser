using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Volt;

static class Program
{
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
    [STAThread]
    static void Main(string[] args)
    {
        // Stable identity keeps the running window grouped under VOLT in the taskbar.
        SetCurrentProcessExplicitAppUserModelID("VOLT.Browser");
        ApplicationConfiguration.Initialize();
        string? initialUrl = args.FirstOrDefault(ResourcePolicy.IsHttp);
        Application.Run(new BrowserAppContext(new BrowserWindow(initialUrl)));
    }
}

sealed class BrowserAppContext : ApplicationContext
{
    private static readonly HashSet<Form> activeWindows = new();

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

    public BrowserAppContext(Form initialWindow)
    {
        TrackWindow(initialWindow);
        initialWindow.Show();
    }

    public static void TrackWindow(Form window)
    {
        activeWindows.Add(window);
        window.FormClosed += (s, _) =>
        {
            if (s is Form f) activeWindows.Remove(f);
            if (activeWindows.Count == 0)
            {
                Application.Exit();
            }
        };
    }

    internal static BrowserWindow? FindDropTarget(BrowserWindow source, Point screenPt, out int insertIndex)
    {
        insertIndex = -1;
        var candidates = new Dictionary<IntPtr, BrowserWindow>();
        foreach (var form in activeWindows)
        {
            if (form is BrowserWindow bw && bw != source && !bw.IsDisposed && bw.IsHandleCreated
                && bw.Visible && bw.WindowState != FormWindowState.Minimized)
            {
                candidates[bw.Handle] = bw;
            }
        }
        if (candidates.Count == 0) return null;

        for (var hwnd = GetTopWindow(IntPtr.Zero); hwnd != IntPtr.Zero; hwnd = GetWindow(hwnd, 2))
        {
            if (candidates.TryGetValue(hwnd, out var bw) && bw.TryGetTabDropSlot(screenPt, out insertIndex))
            {
                return bw;
            }
        }
        return null;
    }
}

sealed class BrowserView : WebView2
{
    bool? lastVisible;
    public void SetPageVisible(bool value, bool force = false)
    {
        if (!force && lastVisible == value) return;
        Visible = value;
        // Um TabPage já oculto pode impedir um novo VisibleChanged.
        // Repropagar a visibilidade também nessa situação para o controle nativo.
        OnVisibleChanged(EventArgs.Empty);
        lastVisible = value;
    }
}

sealed class BrowserTab
{
    public BrowserWindow? Owner { get; set; }
    public TabPage Page { get; set; } = new("Nova guia");
    public BrowserView? View { get; set; }
    public string? Url { get; set; }
    public string Title { get; set; } = "Nova guia";
    public Image? Favicon { get; set; }
    public int IconRevision { get; set; }
    public bool Unloaded { get; set; }
    public string SleepResult { get; set; } = "Aguardando";
    public DateTime LoadStarted { get; set; }
    public bool DocumentReady { get; set; }
    public DateTime HiddenSince { get; set; } = DateTime.UtcNow;
    public bool Busy { get; set; }
    public bool Ready => View?.CoreWebView2 is not null;
    public bool Loading { get; set; }
    public bool KeepAwake { get; set; }
    public int Downloads { get; set; }
    public List<CoreWebView2Frame> Frames { get; } = new();
    public bool ApplyingZoom { get; set; }
    public bool PendingSavedZoom { get; set; }
    public string? LastZoomSiteKey { get; set; }
}

sealed partial class BrowserWindow : Form
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    readonly HoverTabs tabs = new() { Dock = DockStyle.Fill, ShowToolTips = true };
    readonly TabPage plusTab = new("+") { ToolTipText = "Abrir nova aba ao lado da selecionada" };
    readonly TextBox address = new() { BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, Font = new("Segoe UI", 12) };
    readonly Label status = new() { Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new(12, 0, 0, 0) };
    readonly Dictionary<TabPage, BrowserTab> items = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 15000 };
    readonly Button back = MakeButton("‹"), forward = MakeButton("›");
    readonly Button bookmarkButton = MakeButton("Favoritar"), downloadsButton = MakeButton("Downloads");
    readonly ChromeButton securityBadge = new()
    {
        Dock = DockStyle.Left, Width = 28, Margin = Padding.Empty, Padding = Padding.Empty,
        Tag = "surface", BackColor = Color.White, ForeColor = Color.FromArgb(92, 111, 132),
        Kind = "search", AccessibleName = "Informações de segurança da conexão", TabStop = false
    };
    readonly ToolTip chromeTips = new() { InitialDelay=400, ReshowDelay=100, AutoPopDelay=5000 };
    CoreWebView2Environment? environment;
    static Task<CoreWebView2Environment>? environmentTask;
    Panel? titleBarPanel;
    string themeFile => AppPaths.ThemeFile;
    string themeMode = "system";
    bool darkMode;
    bool blockTrackers = true;
    bool deepEconomy;
    bool changingTabs;
    bool movingTabs;
    int blocked;
    string memory = "";
    long measuredBytes;
    bool validMemorySample;
    bool automaticMemory = true;
    bool memoryPressure;
    DateTime lastMemoryRelease;
    DateTime measured;
    BrowserTab? previous;
    bool sweeping;
    bool closing;
    bool closingAfterDock;
    bool economy = true;
    bool downloadDialogOpen;
    OutsidePanelClick? outsideDownloadClick;
    Icon? taskbarBigIcon;
    Icon? taskbarSmallIcon;
    bool? appliedTaskbarDark;
    BrowserTab? Current => tabs.SelectedTab is { } page && items.TryGetValue(page, out var tab) ? tab : null;

    public BrowserWindow(string? initialUrl = null) : this(initialUrl, false, true) { }

    internal BrowserWindow(string? initialUrl, bool skipInitialTab, bool checkUpdates)
    {
        LoadBrowsingPreferences();
        Text = "VOLT — Navegue sem peso";
        ApplyTaskbarIcon(force: true);
        HandleCreated += (_, _) => PushTaskbarIconToWindow();
        FormClosed += (_, _) =>
        {
            taskbarBigIcon?.Dispose();
            taskbarBigIcon = null;
            taskbarSmallIcon?.Dispose();
            taskbarSmallIcon = null;
        };
        ShowIcon=true;
        Size = new(1240, 820);
        FormBorderStyle = FormBorderStyle.None;
        Padding = new(2);
        MinimumSize = new(560, 360);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(240, 243, 248);
        Font = new("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        var toolbar = new TableLayoutPanel
        {
            Dock=DockStyle.Top, Height=42, ColumnCount=9, RowCount=1,
            Padding=new(6,4,6,4), AutoSize=false, GrowStyle=TableLayoutPanelGrowStyle.FixedSize, Tag="chrome"
        };
        toolbar.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        foreach(int width in new[]{30,30,32,32}) toolbar.ColumnStyles.Add(new(SizeType.Absolute,width));
        toolbar.ColumnStyles.Add(new(SizeType.Percent,100));
        foreach(int width in new[]{34,34,34,36}) toolbar.ColumnStyles.Add(new(SizeType.Absolute,width));
        var reload=MakeButton("↻");var home=MakeButton("Início");
        var menu=MakeButton("Menu");var favorite=bookmarkButton;var downloads=downloadsButton;
        var pip=MakeButton("PiP");
        pip.AccessibleName="Picture-in-Picture (Vídeo flutuante) [Alt+P]";
        pip.Click+=async(_,_)=>await TogglePictureInPicture();
        favorite.Click+=(_,_)=>AddBookmark();
        downloads.Click+=(_,_)=>ToggleDownloadsDialog();
        toolbar.Controls.Add(back,0,0);toolbar.Controls.Add(forward,1,0);toolbar.Controls.Add(reload,2,0);toolbar.Controls.Add(home,3,0);
        var addressPanel=new RoundedSurface {Dock=DockStyle.Fill,Padding=new(8,0,12,0),BackColor=Color.White,Tag="surface",Margin=new(4,1,6,1)};
        address.Font=new("Segoe UI",10);var addressHost=new CenteredTextHost(address) {Dock=DockStyle.Fill,Tag="surface",BackColor=Color.White};
        securityBadge.Click+=(_,_)=>ShowSiteSecurityInfo();
        chromeTips.SetToolTip(securityBadge,securityBadge.AccessibleName);
        addressPanel.Controls.Add(addressHost);addressPanel.Controls.Add(securityBadge);toolbar.Controls.Add(addressPanel,4,0);
        toolbar.Controls.Add(pip,5,0);toolbar.Controls.Add(favorite,6,0);toolbar.Controls.Add(downloads,7,0);toolbar.Controls.Add(menu,8,0);
        tabs.TabPages.Add(plusTab);
        var tabHeader=new BrowserTabsHeader(tabs,plusTab) {Dock=DockStyle.Fill};
        browserTabHeader=tabHeader;
        tabHeader.NewRequested+=async()=>await AddTab();
        tabHeader.CloseGroupRequested+=CloseTabGroup;
        tabHeader.MoveGroupRequested+=MoveTabGroup;
        tabHeader.EmptyDragRequested+=doubleClick=>{if(doubleClick)ToggleMaximize();else DragWindow();};
        tabHeader.DetachRequested+=(page, screenPt)=>DetachTabLive(page, screenPt, 60f, startWindowDrag: false);
        tabHeader.TearOffRequested+=(page, screenPt, grabOffset)=>DetachTabLive(page, screenPt, grabOffset, startWindowDrag: true);
        tabHeader.DockRequested+=(target, slot)=>DockSingleTabInto(target, slot);
        var titleBar=new Panel {Dock=DockStyle.Top,Height=36,Tag="chrome"};
        titleBarPanel=titleBar;
        var caption=new TableLayoutPanel {Dock=DockStyle.Right,Width=126,ColumnCount=3,RowCount=1,Tag="chrome",Margin=Padding.Empty};
        caption.RowStyles.Add(new(SizeType.Percent,100));
        foreach(int i in new[]{0,1,2}) caption.ColumnStyles.Add(new(SizeType.Percent,33.333f));
        var minimize=MakeButton("Minimizar");var maximize=MakeButton("Maximizar");var exit=MakeButton("Fechar janela");
        minimize.Click+=(_,_)=>WindowState=FormWindowState.Minimized;maximize.Click+=(_,_)=>ToggleMaximize();exit.Click+=(_,_)=>Close();
        Resize+=(_,_)=>
        {
            ((ChromeButton)maximize).Kind=WindowState==FormWindowState.Maximized?"restore":"maximize";
            int top=WindowState==FormWindowState.Maximized?0:2;
            if(Padding.Top!=top)Padding=new(2,top,2,2);
            maximize.Invalidate();
        };
        caption.Controls.Add(minimize,0,0);caption.Controls.Add(maximize,1,0);caption.Controls.Add(exit,2,0);
        titleBar.Controls.Add(tabHeader);titleBar.Controls.Add(caption);
        var content=new BrowserContentPanel {Dock=DockStyle.Fill,Tag="surface"};content.Controls.Add(tabs);
        Controls.Add(content);Controls.Add(bookmarkBar);Controls.Add(toolbar);Controls.Add(titleBar);Controls.Add(status);
        foreach(var button in toolbar.Controls.OfType<Button>().Concat(caption.Controls.OfType<Button>()))
            chromeTips.SetToolTip(button,button.AccessibleName);
        status.Height=22;status.Font=new("Segoe UI",8);status.Padding=new(10,0,0,0);status.Tag="chrome";
        InitializeSidebar(content);
        tabs.CloseRequested += page => { if (items.TryGetValue(page, out var tab)) CloseTab(tab); };
        tabs.ReorderRequested += MoveTab;
        tabs.Selecting += (_, e) =>
        {
            if (e.TabPage != plusTab) return;
            e.Cancel = true;
            if (changingTabs) return;
            BeginInvoke(new Action(() => { if (!closing) _ = AddTab(); }));
        };
        back.Click += (_, _) => { if (Current?.View?.CanGoBack == true) Current.View!.GoBack(); };
        forward.Click += (_, _) => { if (Current?.View?.CanGoForward == true) Current.View!.GoForward(); };
        reload.Click += (_, _) => { if (Current?.Ready == true) Current.View!.Reload(); };
        home.Click += (_, _) => { if (Current is { } tab && (!tab.Ready || MessageBox.Show(this, "Voltar ao início? A página atual será fechada. Salve alterações e aguarde downloads antes de continuar.", "VOLT", MessageBoxButtons.YesNo) == DialogResult.Yes)) ShowHome(tab); };
        address.PreviewKeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Tab && address.SelectionLength > 0 && address.SelectionStart + address.SelectionLength == address.Text.Length)
            {
                e.IsInputKey = true;
            }
        };
        address.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                string raw = address.Text.Trim();
                if (e.Control && !raw.Any(char.IsWhiteSpace) && !raw.Contains('.') && !raw.Contains(':'))
                {
                    raw = $"https://www.{raw}.com";
                }
                addressSuggestions?.Hide();
                Navigate(raw);
            }
        };
        tabs.SelectedIndexChanged += (_, _) => SelectTab();
        try
        {
            string? savedTheme = File.Exists(themeFile) ? File.ReadAllText(themeFile).Trim().ToLowerInvariant() : null;
            themeMode = savedTheme is "dark" or "light" or "system" ? savedTheme : "system";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            themeMode = "system";
        }
        darkMode = ResolveThemeDarkMode(themeMode);
        ApplySidebarLogo(darkMode);
        BrowserTheme.Apply(this, darkMode);
        InitializeBookmarks();
        BuildBrowserMenu(menu);
        InitializeWindowPlacement();
        outsideDownloadClick = new OutsidePanelClick(this, pt =>
        {
            // Não consultar propriedades COM do CoreWebView2 dentro do hook WH_MOUSE_LL
            // (gera RPC_E_CANTCALLOUT_ININPUTSYNCCALL e bloqueava o fechamento ao clicar fora).
            if (!downloadDialogOpen || closing) return false;
            if (downloadsButton.RectangleToScreen(downloadsButton.ClientRectangle).Contains(pt))
                return false;
            // Cliques em menus/popups nativos do próprio WebView2 (ex.: "Excluir ⌄ -> Manter" ou confirmação)
            // caem em uma janela top-level fora da nossa hierarquia (GA_ROOT != Handle): não fechar o diálogo.
            var hit = WindowFromPoint(pt);
            if (hit != IntPtr.Zero)
            {
                var root = GetAncestor(hit, 2); // GA_ROOT
                if (root != IntPtr.Zero && root != Handle)
                    return false;
            }
            if (Current?.View is not { } view || view.IsDisposed || !view.IsHandleCreated)
                return true;
            var viewRect = view.RectangleToScreen(view.ClientRectangle);
            float scale = DeviceDpi / 96f;
            var dialogRect = new Rectangle(
                viewRect.Right - (int)(440 * scale),
                viewRect.Top,
                (int)(440 * scale),
                (int)(540 * scale));
            return !dialogRect.Contains(pt);
        }, CloseDownloadsDialog);
        Deactivate += (_, _) =>
        {
            if (!downloadDialogOpen) return;
            BeginInvoke(new Action(() =>
            {
                if (closing || IsDisposed || !downloadDialogOpen) return;
                if (IsOwnOrWebViewWindow(GetForegroundWindow())) return;
                CloseDownloadsDialog();
            }));
        };
        timer.Tick += async (_, _) => { await SuspendTabs(false); await SweepWhatsApp(); UpdateChrome(); ReleaseMemoryPressure(); };
        Shown += async (_, _) =>
        {
            if (skipInitialTab)
            {
                UpdateChrome();
            }
            else if (initialUrl != null)
            {
                await AddTab(initialUrl);
            }
            else if (browsing.RestoreTabsOnStartup && browsing.SavedSessionTabs.Count > 0)
            {
                var sessionTabs = browsing.SavedSessionTabs.ToArray();
                foreach (var savedUrl in sessionTabs)
                {
                    await AddTab(savedUrl);
                }
            }
            else
            {
                await AddTab();
            }
            timer.Start();
            if (checkUpdates)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var info = await UpdateManager.CheckForUpdatesAsync();
                        if (info.HasUpdate && !closing && IsHandleCreated)
                        {
                            BeginInvoke(new Action(() =>
                            {
                                status.Text = $"🎉 Nova versão do VOLT disponível: v{info.LatestVersion} (atual: v{info.CurrentVersion})! Abra o menu para atualizar.";
                            }));
                        }
                    }
                    catch { }
                });
            }
        };
        FormClosing += (_, _) =>
        {
            closing = true;
            if (!closingAfterDock)
            {
                if (browsing.RestoreTabsOnStartup)
                {
                    browsing.SavedSessionTabs = items.Values
                        .Select(t => t.Url)
                        .Where(u => !string.IsNullOrWhiteSpace(u) && ResourcePolicy.IsHttp(u))
                        .ToList()!;
                }
                else
                {
                    browsing.SavedSessionTabs.Clear();
                }
                SaveBrowsingPreferences();
            }
            restoreRefresh.Cancel();
            addressSuggestions?.Dispose();
            modernToolsPopup?.Dispose();
            timer.Stop();
            outsideWhatsApp?.Dispose();
            DisposeWhatsApp();
            sidebarLogo?.Image?.Dispose();
            foreach (var tab in items.Values)
            {
                DisposeView(tab);
                ClearFavicon(tab);
            }
            timer.Dispose();
            chromeTips.Dispose();
            outsideDownloadClick?.Dispose();
        };
    }

    static bool ResolveThemeDarkMode(string mode) => mode switch
    {
        "dark" => true,
        "light" => false,
        _ => BrowserTheme.IsSystemDarkMode()
    };

    void SyncWithSystemTheme()
    {
        ApplyTaskbarIcon();
        if (themeMode == "system")
        {
            bool systemDark = BrowserTheme.IsSystemDarkMode();
            if (systemDark != darkMode)
            {
                ApplyWindowTheme(systemDark);
            }
        }
    }

    void ApplyTaskbarIcon(bool force = false)
    {
        bool taskbarDark = BrowserTheme.IsTaskbarDarkMode();
        if (!force && appliedTaskbarDark == taskbarDark && taskbarBigIcon is not null) return;

        string resourceName = taskbarDark ? "Volt.AppIconDark" : "Volt.AppIcon";
        var assembly = typeof(BrowserWindow).Assembly;
        using var bigStream = assembly.GetManifestResourceStream(resourceName)
            ?? assembly.GetManifestResourceStream("Volt.AppIcon");
        using var smallStream = assembly.GetManifestResourceStream(resourceName)
            ?? assembly.GetManifestResourceStream("Volt.AppIcon");

        Icon? newBig = null;
        Icon? newSmall = null;
        if (bigStream is not null)
        {
            newBig = new Icon(bigStream, SystemInformation.IconSize);
            newSmall = smallStream is not null
                ? new Icon(smallStream, SystemInformation.SmallIconSize)
                : (Icon)newBig.Clone();
        }
        else if (Icon is null && Icon.ExtractAssociatedIcon(Application.ExecutablePath) is { } exeIcon)
        {
            newBig = exeIcon;
            newSmall = (Icon)exeIcon.Clone();
        }

        if (newBig is null) return;

        var oldBig = taskbarBigIcon;
        var oldSmall = taskbarSmallIcon;
        taskbarBigIcon = newBig;
        taskbarSmallIcon = newSmall;
        appliedTaskbarDark = taskbarDark;
        Icon = newBig;
        PushTaskbarIconToWindow();
        oldBig?.Dispose();
        oldSmall?.Dispose();
    }

    void PushTaskbarIconToWindow()
    {
        if (!IsHandleCreated) return;
        const int WM_SETICON = 0x0080;
        var small = taskbarSmallIcon ?? Icon;
        var big = taskbarBigIcon ?? Icon;
        if (small is not null) SendMessage(Handle, WM_SETICON, (IntPtr)0, small.Handle);
        if (big is not null) SendMessage(Handle, WM_SETICON, (IntPtr)1, big.Handle);
    }

    void ApplySidebarLogo(bool isDark)
    {
        if (sidebarLogo is null) return;
        string resourceName = isDark ? "Volt.AppIconDark" : "Volt.AppIcon";
        var assembly = typeof(BrowserWindow).Assembly;
        using var iconStream = assembly.GetManifestResourceStream(resourceName)
            ?? assembly.GetManifestResourceStream("Volt.AppIcon");
        if (iconStream is null) return;
        using var sizedIcon = new Icon(iconStream, new Size(64, 64));
        var oldImg = sidebarLogo.Image;
        sidebarLogo.Image = sizedIcon.ToBitmap();
        oldImg?.Dispose();
    }

    static void HardenWebViewSettings(CoreWebView2Settings settings)
    {
        settings.AreDevToolsEnabled = false;
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = false;
        settings.IsBuiltInErrorPageEnabled = true;
    }

    void UpdateSecurityBadge(string? url)
    {
        var kind = ResourcePolicy.ConnectionSecurity(url);
        switch (kind)
        {
            case ConnectionSecurityKind.Https:
                securityBadge.Kind = "lock";
                securityBadge.AccentColor = darkMode ? Color.FromArgb(52, 211, 153) : Color.FromArgb(5, 150, 105);
                securityBadge.AccessibleName = "Conexão segura (HTTPS)";
                chromeTips.SetToolTip(securityBadge, "Conexão segura (HTTPS) — Clique para detalhes");
                break;
            case ConnectionSecurityKind.InsecureHttp:
                securityBadge.Kind = "insecure";
                securityBadge.AccentColor = darkMode ? Color.FromArgb(248, 113, 113) : Color.FromArgb(220, 38, 38);
                securityBadge.AccessibleName = "Não seguro (HTTP)";
                chromeTips.SetToolTip(securityBadge, "Não seguro (HTTP) — Conexão sem criptografia. Evite digitar senhas.");
                break;
            case ConnectionSecurityKind.LocalHttp:
                securityBadge.Kind = "local";
                securityBadge.AccentColor = null;
                securityBadge.AccessibleName = "Conexão local (localhost)";
                chromeTips.SetToolTip(securityBadge, "Conexão local (localhost)");
                break;
            default:
                securityBadge.Kind = "search";
                securityBadge.AccentColor = null;
                securityBadge.AccessibleName = "Pesquisar ou digitar endereço";
                chromeTips.SetToolTip(securityBadge, "Nova guia — Digite um endereço ou termo de busca");
                break;
        }
        securityBadge.Invalidate();
    }

    void ShowSiteSecurityInfo()
    {
        string? url = Current?.Url;
        var kind = ResourcePolicy.ConnectionSecurity(url);
        string host = GetSiteKey(url) ?? "Nova guia";
        string connSummary = kind switch
        {
            ConnectionSecurityKind.Https => "Conexão segura (HTTPS)\nOs dados enviados para este site são criptografados pelo motor WebView2/Chromium.",
            ConnectionSecurityKind.InsecureHttp => "ATENÇÃO: Conexão não segura (HTTP)\nOs dados enviados para este site NÃO são criptografados. Evite digitar senhas, cartões ou informações pessoais.",
            ConnectionSecurityKind.LocalHttp => "Conexão local (localhost)\nVocê está acessando um servidor rodando neste próprio computador.",
            _ => "Página inicial nativa do VOLT (sem conexão externa ativa)."
        };
        string protectionSummary =
            $"• Bloqueador de anúncios: {(browsing.BlockAds ? (GetSiteKey(url) is { } h && browsing.AdBlockWhitelist.Contains(h) ? "Pausado neste site" : "Ativo") : "Desativado")}\n" +
            $"• Bloqueio de rastreadores: {(blockTrackers ? "Ativo" : "Desativado")}\n" +
            $"• Bloqueios nesta sessão: {blocked}";
        var icon = kind == ConnectionSecurityKind.InsecureHttp ? MessageBoxIcon.Warning : MessageBoxIcon.Information;
        MessageBox.Show(this, $"{host}\n\n{connSummary}\n\n{protectionSummary}", "Segurança da conexão — VOLT", MessageBoxButtons.OK, icon);
    }

    void SetWebTheme(BrowserView view)
    {
        // Keep the CSS canvas background white so sites without an explicit body background
        // (e.g., OLX) do not inherit a dark canvas behind dark text.
        view.DefaultBackgroundColor = Color.White;
        view.CoreWebView2.Profile.PreferredColorScheme = darkMode
            ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light;
    }

    static Button MakeButton(string label) => new ChromeButton
    {
        Text=label, Dock=DockStyle.Fill, AutoSize=false, BackColor=Color.FromArgb(239,244,248),
        ForeColor=Color.FromArgb(57,72,89), Font=new("Segoe UI",10), Margin=new(1), Padding=Padding.Empty,
        Tag="chrome", AccessibleName=label,
        Kind=label switch { "‹"=>"back", "›"=>"forward", "↻"=>"reload", "Início"=>"home", "Menu"=>"menu", "Favoritar"=>"favorite", "Downloads"=>"download", "PiP"=>"pip", "Tema"=>"theme", "Minimizar"=>"minimize", "Maximizar"=>"maximize", "Fechar janela"=>"close", _=>"" }
    };

    async Task AddTab(string? url = null)
    {
        if (closing) return;
        BrowserTab tab;
        using(var redraw=new ThemeRedraw(this))
        {
            tab=new BrowserTab { Owner = this };tab.Page.Tag=tab;tab.Page.Bounds=tabs.DisplayRectangle;
            tab.Page.BackColor=darkMode?BrowserTheme.Background:Color.FromArgb(240,243,248);
            items.Add(tab.Page,tab);
            // Build and theme the page before selecting it; the old frame covers native handle creation.
            ShowHome(tab);
            int insert=ResourcePolicy.NewTabIndex(tabs.SelectedIndex,items.Count-1);
            changingTabs=true;
            try{tabs.TabPages.Insert(insert,tab.Page);tabs.SelectedTab=tab.Page;}
            finally{changingTabs=false;}
            tabs.MarkOpening(tab.Page);UpdateChrome();
        }
        if (url is null)
        {
            // Finish the originating mouse/keyboard event before assigning focus.
            BeginInvoke(new Action(() =>
            {
                if (closing || Current != tab || tab.Url is not null) return;
                var home = tab.Page.Controls.OfType<HomePage>().FirstOrDefault();
                home?.FocusSearch();
            }));
        }
        if (url is not null) await NavigateTab(tab, url);
        ResumePriorityTabs();UpdateChrome();
    }

    void DisposeView(BrowserTab tab)
    {
        var view = tab.View;
        tab.View = null; tab.Loading = false; tab.Downloads = 0;
        tab.Frames.Clear();
        if (view is not null) { tab.Page.Controls.Remove(view); view.Dispose(); }
    }

    static void ClearPage(BrowserTab tab)
    {
        foreach (Control control in tab.Page.Controls.Cast<Control>().ToArray()) control.Dispose();
        tab.Page.Controls.Clear();
    }

    void ShowHome(BrowserTab tab)
    {
        // Repeated Home clicks keep the existing native controls and their layout.
        if (tab.View is null && tab.Page.Controls.OfType<HomePage>().Any()) return;
        var homePage = new HomePage(input => { if ((tab.Owner ?? this) is { } owner) _ = owner.NavigateTab(tab, ResourcePolicy.Address(input)); })
        {
            Bounds = tab.Page.ClientRectangle,
            Visible = false
        };
        tab.Page.SuspendLayout();
        try
        {
            DisposeView(tab); ClearPage(tab);
            tab.Page.Controls.Add(homePage);
            tab.Page.ResumeLayout(true);
            BrowserTheme.Apply(tab.Page, darkMode);
            homePage.PerformLayout();
            homePage.Visible = true;
        }
        finally { tab.Page.ResumeLayout(true); }
        ClearFavicon(tab); tab.Url = null; tab.Unloaded = false; tab.SleepResult = "Início nativo (sem motor)"; tab.Title = "Nova guia"; tab.Page.Text = tab.Title;
        UpdateChrome();
    }

    void ApplySavedZoom(BrowserTab tab, BrowserView view, string? urlOverride = null)
    {
        string? effectiveUrl = urlOverride ?? tab.Url;
        string? key = GetSiteKey(effectiveUrl);
        if (key is null) return;
        double savedZoom = GetSavedZoom(effectiveUrl);
        tab.LastZoomSiteKey = key;
        if (Math.Abs(view.ZoomFactor - savedZoom) > 0.01)
        {
            tab.ApplyingZoom = true;
            try { view.ZoomFactor = savedZoom; }
            catch { }
            finally { tab.ApplyingZoom = false; }
        }
        if (Current == tab) UpdateZoomDisplay();
    }

    void SetUserZoom(BrowserTab tab, BrowserView view, double nextZoom)
    {
        double clamped = Math.Clamp(Math.Round(nextZoom, 2), 0.25, 5.0);
        string? activeUrl = tab.Ready && ResourcePolicy.IsHttp(view.CoreWebView2.Source) ? view.CoreWebView2.Source : tab.Url;
        tab.PendingSavedZoom = false;
        tab.LastZoomSiteKey = GetSiteKey(activeUrl);
        tab.ApplyingZoom = true;
        try { view.ZoomFactor = clamped; }
        catch { }
        finally { tab.ApplyingZoom = false; }
        SaveSiteZoom(activeUrl, clamped);
        SyncZoomAcrossTabs(activeUrl, clamped, exceptTab: tab);
        if (Current == tab)
        {
            UpdateZoomDisplay();
            if (GetSiteKey(activeUrl) is { } siteHost)
                status.Text = $"Zoom ({siteHost}): {(int)Math.Round(clamped * 100)}%";
        }
    }

    void SyncZoomAcrossTabs(string? url, double zoom, BrowserTab? exceptTab)
    {
        if (GetSiteKey(url) is not { } targetKey) return;
        foreach (var other in items.Values)
        {
            if (other == exceptTab || !other.Ready || other.View is not { } otherView) continue;
            if (GetSiteKey(other.Url) != targetKey) continue;
            if (Math.Abs(otherView.ZoomFactor - zoom) > 0.01)
            {
                other.ApplyingZoom = true;
                try { otherView.ZoomFactor = zoom; }
                catch { }
                finally { other.ApplyingZoom = false; }
            }
        }
    }

    internal bool TryGetTabDropSlot(Point screenPt, out int insertIndex)
    {
        insertIndex = -1;
        if (closing || browserTabHeader is null || titleBarPanel is null || !titleBarPanel.IsHandleCreated) return false;
        var titleRect = titleBarPanel.RectangleToScreen(titleBarPanel.ClientRectangle);
        float scale = DeviceDpi / 96f;
        var dropZone = Rectangle.FromLTRB(
            titleRect.Left - (int)(8 * scale),
            titleRect.Top - (int)(12 * scale),
            titleRect.Right + (int)(8 * scale),
            titleRect.Bottom + (int)(26 * scale));
        if (!dropZone.Contains(screenPt)) return false;
        insertIndex = browserTabHeader.GetInsertSlotForScreenPoint(screenPt);
        return true;
    }

    bool ExtractTab(BrowserTab tab, out bool shouldCloseWindow)
    {
        shouldCloseWindow = false;
        if (closing || !items.ContainsKey(tab.Page)) return false;

        var oldPage = tab.Page;
        var order = tabs.TabPages.Cast<TabPage>().Where(items.ContainsKey).ToList();
        var next = TabCloseSelection.Next(order, new[] { oldPage }, tabs.SelectedTab);

        if (tab.View is { } view && oldPage.Controls.Contains(view))
        {
            oldPage.Controls.Remove(view);
        }

        if (next is null)
        {
            items.Remove(oldPage);
            changingTabs = true;
            movingTabs = true;
            try { tabs.TabPages.Remove(oldPage); }
            finally { movingTabs = false; changingTabs = false; }
            oldPage.Dispose();
            shouldCloseWindow = true;
            return true;
        }

        using (var redraw = new ThemeRedraw(this))
        {
            changingTabs = true;
            movingTabs = true;
            tabs.SuspendLayout();
            try
            {
                tabs.SelectedTab = next;
                items.Remove(oldPage);
                tabs.TabPages.Remove(oldPage);
                oldPage.Dispose();
            }
            finally { movingTabs = false; changingTabs = false; tabs.ResumeLayout(true); }
            SelectTab();
            ResumePriorityTabs();
        }
        return true;
    }

    internal void AttachTransferredTab(BrowserTab tab, int insertIndex = -1)
    {
        if (closing) return;

        string title = string.IsNullOrWhiteSpace(tab.Title) ? "Nova guia" : tab.Title;
        var newPage = new TabPage(title.Length > 24 ? title[..24] + "…" : title)
        {
            Tag = tab,
            ToolTipText = title,
            Bounds = tabs.DisplayRectangle,
            BackColor = darkMode ? BrowserTheme.Background : Color.FromArgb(240, 243, 248)
        };

        tab.Page = newPage;
        tab.Owner = this;

        int slot = insertIndex < 0 ? items.Count : Math.Clamp(insertIndex, 0, items.Count);
        using (var redraw = new ThemeRedraw(this))
        {
            items[newPage] = tab;

            changingTabs = true;
            movingTabs = true;
            tabs.SuspendLayout();
            try
            {
                tabs.TabPages.Insert(slot, newPage);
                tabs.SelectedTab = newPage;
            }
            finally { movingTabs = false; changingTabs = false; tabs.ResumeLayout(true); }

            if (tab.View is { } view)
            {
                view.Dock = DockStyle.Fill;
                newPage.Controls.Add(view);
                if (tab.Ready)
                {
                    SetWebTheme(view);
                    ApplySavedZoom(tab, view);
                }
            }
            else if (!tab.Unloaded)
            {
                ShowHome(tab);
            }

            SelectTab();
            ResumePriorityTabs();
        }

        if (tab.View is { } attachedView)
        {
            attachedView.SetPageVisible(true, force: true);
        }
        browserTabHeader?.Invalidate();
        UpdateChrome();
    }

    void DetachTabLive(TabPage page, Point screenPt, float grabOffsetX, bool startWindowDrag)
    {
        if (closing || !items.TryGetValue(page, out var tab)) return;
        if (items.Count <= 1)
        {
            status.Text = "Arraste a aba para outra janela do VOLT para encaixá-la.";
            return;
        }

        var targetSize = WindowState == FormWindowState.Maximized
            && RestoreBounds.Width >= MinimumSize.Width && RestoreBounds.Height >= MinimumSize.Height
            ? RestoreBounds.Size
            : Size;

        if (!ExtractTab(tab, out _)) return;

        float scale = DeviceDpi / 96f;
        int tabOffsetLeft = (browserTabHeader?.Left ?? 0) + (int)Math.Ceiling(8 * scale);
        int grabX = tabOffsetLeft + (int)Math.Clamp(grabOffsetX, 24 * scale, 170 * scale);
        int grabY = (int)Math.Ceiling(18 * scale);

        var newWindow = new BrowserWindow(initialUrl: null, skipInitialTab: true, checkUpdates: false)
        {
            StartPosition = FormStartPosition.Manual,
            Size = targetSize
        };

        var workingArea = Screen.FromPoint(screenPt).WorkingArea;
        int targetX = startWindowDrag
            ? screenPt.X - grabX
            : Math.Clamp(screenPt.X - grabX, workingArea.Left, Math.Max(workingArea.Left, workingArea.Right - Math.Min(targetSize.Width, workingArea.Width)));
        int targetY = startWindowDrag
            ? screenPt.Y - grabY
            : Math.Clamp(screenPt.Y - grabY, workingArea.Top, Math.Max(workingArea.Top, workingArea.Bottom - Math.Min(targetSize.Height, workingArea.Height)));
        newWindow.Location = new Point(targetX, targetY);

        BrowserAppContext.TrackWindow(newWindow);
        newWindow.Show();
        newWindow.AttachTransferredTab(tab, 0);

        if (startWindowDrag)
        {
            newWindow.Activate();
            newWindow.browserTabHeader?.BeginLiveWindowDrag(tab.Page, new Point(grabX, grabY));
        }
    }

    internal void DockSingleTabInto(BrowserWindow target, int insertIndex)
    {
        if (closing || target.closing || target == this || target.IsDisposed) return;
        if (items.Count != 1) return;

        var tab = items.Values.First();
        if (!ExtractTab(tab, out bool shouldClose)) return;

        Opacity = 1.0;
        target.AttachTransferredTab(tab, insertIndex);
        target.BringToFront();
        target.Activate();

        if (shouldClose)
        {
            closingAfterDock = true;
            Close();
        }
    }

    async Task TogglePictureInPicture()
    {
        if (Current?.Ready != true || Current.View?.CoreWebView2 is not { } core)
        {
            status.Text = "Nenhuma página ativa para Picture-in-Picture.";
            return;
        }

        string js = @"(async function() {
            try {
                if (document.pictureInPictureElement) {
                    await document.exitPictureInPicture();
                    return 'exited';
                }
                const videos = Array.from(document.querySelectorAll('video'));
                if (videos.length === 0) return 'no_video';
                let v = videos.find(x => !x.paused && !x.ended && x.currentTime > 0)
                     || videos.find(x => x.readyState > 1)
                     || videos[0];
                if (v.disablePictureInPicture) v.disablePictureInPicture = false;
                await v.requestPictureInPicture();
                return 'entered';
            } catch(err) {
                return 'error: ' + err.message;
            }
        })()";

        try
        {
            string result = await core.ExecuteScriptAsync(js);
            string clean = result?.Trim('"', ' ', '\r', '\n') ?? "";
            if (clean == "no_video")
            {
                foreach (var frame in Current.Frames)
                {
                    try
                    {
                        string fResult = await frame.ExecuteScriptAsync(js);
                        string fClean = fResult?.Trim('"', ' ', '\r', '\n') ?? "";
                        if (fClean == "entered") { status.Text = "Vídeo em modo Picture-in-Picture."; return; }
                        if (fClean == "exited") { status.Text = "Picture-in-Picture desativado."; return; }
                    }
                    catch { }
                }
                status.Text = "Nenhum vídeo compatível encontrado na página para Picture-in-Picture.";
            }
            else if (clean == "entered")
            {
                status.Text = "Vídeo em modo Picture-in-Picture.";
            }
            else if (clean == "exited")
            {
                status.Text = "Picture-in-Picture desativado.";
            }
            else if (clean.StartsWith("error:"))
            {
                status.Text = "Picture-in-Picture: " + clean[6..].Trim();
            }
        }
        catch (Exception ex)
        {
            status.Text = "Picture-in-Picture: " + ex.Message;
        }
    }

    async Task NavigateTab(BrowserTab tab, string url)
    {
        if (closing || !items.ContainsKey(tab.Page) || !ResourcePolicy.IsHttp(url)) return;
        tab.Url = url; tab.Unloaded = false; tab.PendingSavedZoom = true;
        if (tab.Ready) { tab.View!.CoreWebView2.Resume(); ApplySavedZoom(tab, tab.View, url); tab.View.CoreWebView2.Navigate(url); return; }
        // Uma navegação nova durante a criação atualiza o destino sem criar outro motor.
        if (tab.View is not null) return;
        ClearPage(tab);
        var view = new BrowserView { Dock = DockStyle.Fill, Visible = tab == Current, DefaultBackgroundColor = Color.White };
        tab.View = view; tab.Page.Controls.Add(view); tab.Loading = true;
        try
        {
            var profile = AppPaths.ProfileDirectory;
            environmentTask ??= CoreWebView2Environment.CreateAsync(null, profile);
            var env = await environmentTask;
            var currentOwner = tab.Owner;
            if (currentOwner is null || currentOwner.closing || tab.View != view) return;
            currentOwner.environment = env;
            await view.EnsureCoreWebView2Async(env);
            currentOwner = tab.Owner;
            if (currentOwner is null || currentOwner.closing || tab.View != view) return;
            currentOwner.SetWebTheme(view);
            view.SetPageVisible(tab == currentOwner.Current, true);
            WireTabCoreWebView2(tab, view, env);
            var finalOwner = tab.Owner;
            if (finalOwner is null || finalOwner.closing || tab.View != view) return;
            finalOwner.ApplySavedZoom(tab, view);
            view.CoreWebView2.Navigate(tab.Url!);
            finalOwner.UpdateChrome();
        }
        catch (Exception ex)
        {
            if (environmentTask?.IsFaulted == true) environmentTask = null;
            var failOwner = tab.Owner;
            if (failOwner is not null && !failOwner.closing && tab.View == view && failOwner.items.ContainsKey(tab.Page))
            {
                failOwner.DisposeView(tab); tab.Unloaded = true; tab.Page.Text = "Reabrir aba";
                var retry = new Button { Text = "Tentar abrir novamente", Dock = DockStyle.Top, Height = 50 };
                retry.Click += async (_, _) => { if (tab.Url is { } target && tab.Owner is { } o) await o.NavigateTab(tab, target); };
                tab.Page.Controls.Add(retry);
                MessageBox.Show(failOwner, "Não foi possível iniciar a página. Verifique o WebView2 Runtime.\n\n" + ex.Message, "VOLT");
            }
        }
    }

    static bool IsAllowedNavigationUri(string? uri)
        => !string.IsNullOrEmpty(uri)
           && (ResourcePolicy.IsHttp(uri) || uri.StartsWith("about:blank", StringComparison.OrdinalIgnoreCase));

    void WireTabCoreWebView2(BrowserTab tab, BrowserView view, CoreWebView2Environment env)
    {
        var core = view.CoreWebView2;
        HardenWebViewSettings(core.Settings);
        core.Settings.IsStatusBarEnabled = true;
        core.ContextMenuRequested += (_, ce) =>
        {
            var pipItem = env.CreateContextMenuItem("Picture-in-Picture (Janela flutuante)", null, CoreWebView2ContextMenuItemKind.Command);
            pipItem.CustomItemSelected += (_, _) => { if (tab.Owner is { } owner && !owner.closing) _ = owner.TogglePictureInPicture(); };
            ce.MenuItems.Add(pipItem);
        };
        view.ZoomFactorChanged += (_, _) =>
        {
            var owner = tab.Owner;
            if (owner is null || owner.closing || tab.View != view || tab.ApplyingZoom) return;
            string? activeUrl = ResourcePolicy.IsHttp(core.Source) ? core.Source : tab.Url;
            double savedForSite = owner.GetSavedZoom(activeUrl);
            // Evita que o reset automático do WebView2 para 1.0 durante o carregamento apague o zoom salvo do site.
            if (tab.PendingSavedZoom && Math.Abs(view.ZoomFactor - 1.0) < 0.01 && Math.Abs(savedForSite - 1.0) > 0.01)
            {
                owner.ApplySavedZoom(tab, view, activeUrl);
                return;
            }
            tab.PendingSavedZoom = false;
            tab.LastZoomSiteKey = GetSiteKey(activeUrl);
            owner.SaveSiteZoom(activeUrl, view.ZoomFactor);
            owner.SyncZoomAcrossTabs(activeUrl, view.ZoomFactor, exceptTab: tab);
            if (owner.Current == tab)
            {
                owner.UpdateZoomDisplay();
                if (GetSiteKey(activeUrl) is { } siteHost)
                {
                    int pct = (int)Math.Round(view.ZoomFactor * 100);
                    owner.status.Text = $"Zoom ({siteHost}): {pct}%";
                }
            }
        };
        // Só intercepta domínios da lista, sem trazer todo o tráfego para a UI.
        foreach (var domain in ResourcePolicy.TrackerDomains.Concat(AdBlocker.AdDomains).Distinct(StringComparer.OrdinalIgnoreCase))
            foreach (var scheme in new[] { "https", "http" })
                foreach (var host in new[] { domain, "*." + domain })
                    core.AddWebResourceRequestedFilter(scheme + "://" + host + "/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += (_, e) =>
        {
            var owner = tab.Owner;
            if (owner is null || e.ResourceContext == CoreWebView2WebResourceContext.Document) return;
            bool sitePaused = owner.IsAdBlockPausedFor(tab.Url ?? core.Source);
            bool isAd = owner.browsing.BlockAds && !sitePaused && AdBlocker.IsAdDomain(e.Request.Uri);
            bool isTracker = owner.blockTrackers && ResourcePolicy.IsTracker(e.Request.Uri);
            if (!isAd && !isTracker) return;

            if (e.ResourceContext == CoreWebView2WebResourceContext.Script)
            {
                e.Response = env.CreateWebResourceResponse(new MemoryStream(Array.Empty<byte>()), 200, "OK", "Content-Type: application/javascript; charset=utf-8\r\nCache-Control: no-store");
            }
            else
            {
                e.Response = env.CreateWebResourceResponse(null, 204, "No Content", "Cache-Control: no-store");
            }
            owner.blocked++;
        };
        core.NavigationStarting += (_, e) =>
        {
            if (!IsAllowedNavigationUri(e.Uri)) { e.Cancel = true; tab.Loading = false; return; }
            string? nextKey = GetSiteKey(e.Uri);
            if (nextKey is not null && nextKey != tab.LastZoomSiteKey)
                tab.PendingSavedZoom = true;
            tab.Owner?.ClearFavicon(tab);
            tab.Loading = true; tab.DocumentReady = false; tab.LoadStarted = DateTime.UtcNow;
        };
        core.FrameCreated += (_, e) =>
        {
            var frame = e.Frame; tab.Frames.Add(frame);
            frame.Destroyed += (_, _) => tab.Frames.Remove(frame);
        };
        core.DOMContentLoaded += (_, _) =>
        {
            var owner = tab.Owner;
            if (owner is null || owner.closing) return;
            tab.DocumentReady = true;
            owner.ApplySavedZoom(tab, view, ResourcePolicy.IsHttp(core.Source) ? core.Source : tab.Url);
            _ = owner.UpdateFavicon(tab, view);
            if (owner.browsing.BlockAds && !owner.IsAdBlockPausedFor(tab.Url ?? core.Source))
            {
                string adScript = AdBlocker.BuildPageScript(true, owner.browsing.IgnoreAdblockWarnings);
                if (!string.IsNullOrEmpty(adScript)) _ = core.ExecuteScriptAsync(adScript);
            }
        };
        core.NavigationCompleted += (_, e) =>
        {
            var owner = tab.Owner;
            tab.Loading = false;
            if (owner is null || owner.closing) return;
            if (tab.View == view && e.IsSuccess)
            {
                string effectiveUrl = ResourcePolicy.IsHttp(core.Source) ? core.Source : (tab.Url ?? "");
                owner.RememberAddress(core.Source, core.DocumentTitle);
                owner.ApplySavedZoom(tab, view, effectiveUrl);
                owner.BeginInvoke(new Action(() =>
                {
                    if (owner.closing || tab.View != view) return;
                    if (tab.PendingSavedZoom) owner.ApplySavedZoom(tab, view, effectiveUrl);
                    tab.PendingSavedZoom = false;
                }));
                _ = owner.UpdateFavicon(tab, view);
            }
            else
            {
                tab.PendingSavedZoom = false;
            }
            if (owner.Current == tab && !e.IsSuccess) owner.status.Text = "Não foi possível carregar a página: " + e.WebErrorStatus;
        };
        core.FaviconChanged += async (_, _) => { if (tab.Owner is { } owner) await owner.UpdateFavicon(tab, view); };
        core.SourceChanged += (_, _) =>
        {
            if (ResourcePolicy.IsHttp(core.Source))
            {
                string? nextKey = GetSiteKey(core.Source);
                if (nextKey is not null && nextKey != tab.LastZoomSiteKey)
                    tab.PendingSavedZoom = true;
                tab.Url = core.Source;
                if (tab.Owner is { } zoomOwner && !zoomOwner.closing && tab.View == view)
                    zoomOwner.ApplySavedZoom(tab, view, core.Source);
            }
            if (tab.Owner is { } owner && owner.Current == tab) owner.UpdateChrome();
        };
        core.HistoryChanged += (_, _) => { if (tab.Owner is { } owner && owner.Current == tab) owner.UpdateChrome(); };
        core.DocumentTitleChanged += (_, _) =>
        {
            tab.Title = core.DocumentTitle;
            tab.Page.Text = tab.Title.Length > 24 ? tab.Title[..24] + "…" : tab.Title;
            tab.Page.ToolTipText = tab.Title;
        };
        core.NewWindowRequested += (_, e) =>
        {
            if (tab.Owner is { } owner && !owner.closing) owner.HandleNewWindowRequested(e);
            else e.Handled = true;
        };
        core.WindowCloseRequested += (_, _) =>
        {
            if (tab.Owner is { } owner && !owner.closing && owner.items.ContainsKey(tab.Page))
                owner.CloseTab(tab);
        };
        core.DownloadStarting += (_, e) =>
        {
            tab.Loading = false; tab.Downloads++; core.Resume();
            var operation = e.DownloadOperation; bool finished = false;
            operation.StateChanged += (_, _) =>
            {
                if (tab.View == view && !finished && operation.State != CoreWebView2DownloadState.InProgress)
                { finished = true; tab.Downloads = Math.Max(0, tab.Downloads - 1); }
            };
        };
        core.IsDefaultDownloadDialogOpenChanged += (_, _) =>
        {
            var owner = tab.Owner;
            if (owner is null || owner.closing || tab.View != view) return;
            bool isOpen = core.IsDefaultDownloadDialogOpen;
            owner.downloadDialogOpen = isOpen;
            if (isOpen) owner.outsideDownloadClick?.Start();
            else owner.outsideDownloadClick?.Stop();
        };
        core.ProcessFailed += (_, _) => { if (tab.Owner is { } owner && !owner.closing) owner.status.Text = "Uma página parou de responder. Recarregue a aba."; };
    }

    void HandleNewWindowRequested(CoreWebView2NewWindowRequestedEventArgs e)
    {
        if (closing) { e.Handled = true; return; }
        string? uri = e.Uri;
        bool isBlankOrEmpty = string.IsNullOrWhiteSpace(uri) || uri.StartsWith("about:blank", StringComparison.OrdinalIgnoreCase);
        if (!isBlankOrEmpty && !ResourcePolicy.IsHttp(uri!))
        {
            e.Handled = true;
            return;
        }

        // Popups de login (Google OAuth, Microsoft, etc.) precisam de e.NewWindow + deferral
        // para preservar window.opener, postMessage e window.close().
        bool isPopup = e.WindowFeatures.HasSize
            || e.WindowFeatures.HasPosition
            || !e.WindowFeatures.ShouldDisplayToolbar
            || isBlankOrEmpty;

        if (isPopup) _ = OpenWebPopupAsync(e);
        else _ = OpenNewWindowInTabAsync(e);
    }

    async Task OpenWebPopupAsync(CoreWebView2NewWindowRequestedEventArgs e)
    {
        var deferral = e.GetDeferral();
        e.Handled = true;
        Form? popupForm = null;
        BrowserView? popupView = null;
        try
        {
            var area = Screen.FromControl(this).WorkingArea;
            int width = e.WindowFeatures.HasSize ? (int)Math.Clamp(e.WindowFeatures.Width, 460, Math.Max(460, area.Width - 80)) : 520;
            int height = e.WindowFeatures.HasSize ? (int)Math.Clamp(e.WindowFeatures.Height + 34, 540, Math.Max(540, area.Height - 80)) : 660;

            popupForm = new Form
            {
                Text = "Autenticação — VOLT",
                Icon = Icon,
                ClientSize = new Size(width, height),
                MinimumSize = new Size(380, 420),
                StartPosition = FormStartPosition.Manual,
                BackColor = darkMode ? BrowserTheme.Surface : Color.FromArgb(245, 247, 250),
                ForeColor = darkMode ? BrowserTheme.Text : Color.FromArgb(30, 41, 59),
                Font = new Font("Segoe UI", 9f),
                AutoScaleMode = AutoScaleMode.Dpi
            };
            BrowserTheme.ApplyTitleBar(popupForm, darkMode);

            int targetX = e.WindowFeatures.HasPosition
                ? Math.Clamp((int)e.WindowFeatures.Left, area.Left + 8, Math.Max(area.Left + 8, area.Right - width - 8))
                : Math.Clamp(Left + (Width - width) / 2, area.Left + 8, Math.Max(area.Left + 8, area.Right - width - 8));
            int targetY = e.WindowFeatures.HasPosition
                ? Math.Clamp((int)e.WindowFeatures.Top, area.Top + 8, Math.Max(area.Top + 8, area.Bottom - height - 8))
                : Math.Clamp(Top + (Height - height) / 2, area.Top + 8, Math.Max(area.Top + 8, area.Bottom - height - 8));
            popupForm.Location = new Point(targetX, targetY);

            var urlBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 30,
                Padding = new Padding(10, 4, 10, 4),
                BackColor = darkMode ? BrowserTheme.Background : Color.FromArgb(239, 244, 248)
            };
            var urlLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = darkMode ? Color.FromArgb(165, 180, 200) : Color.FromArgb(71, 85, 105),
                Text = string.IsNullOrWhiteSpace(e.Uri) ? "Carregando…" : e.Uri,
                UseMnemonic = false
            };
            urlBar.Controls.Add(urlLabel);

            popupView = new BrowserView
            {
                Dock = DockStyle.Fill,
                Visible = true,
                DefaultBackgroundColor = Color.White
            };
            popupForm.Controls.Add(popupView);
            popupForm.Controls.Add(urlBar);

            popupForm.FormClosed += (_, _) =>
            {
                if (popupView is { IsDisposed: false } v)
                {
                    try { v.Dispose(); } catch { }
                }
            };

            // Mostra antes de EnsureCoreWebView2Async para o swap chain nativo inicializar visível (sem tela preta).
            popupForm.Show(this);

            var profile = AppPaths.ProfileDirectory;
            environmentTask ??= CoreWebView2Environment.CreateAsync(null, profile);
            var env = await environmentTask;
            if (closing || popupForm.IsDisposed || popupView.IsDisposed) return;
            environment = env;

            await popupView.EnsureCoreWebView2Async(env);
            if (closing || popupForm.IsDisposed || popupView.IsDisposed) return;

            SetWebTheme(popupView);
            popupView.SetPageVisible(true, true);

            var popupCore = popupView.CoreWebView2;
            HardenWebViewSettings(popupCore.Settings);
            popupCore.Settings.IsStatusBarEnabled = true;
            popupCore.NavigationStarting += (_, navArgs) =>
            {
                if (!IsAllowedNavigationUri(navArgs.Uri)) navArgs.Cancel = true;
            };
            popupCore.SourceChanged += (_, _) =>
            {
                if (popupForm.IsDisposed) return;
                string src = popupCore.Source;
                var sec = ResourcePolicy.ConnectionSecurity(src);
                string prefix = sec == ConnectionSecurityKind.Https ? "🔒 " : sec == ConnectionSecurityKind.InsecureHttp ? "⚠ " : "";
                urlLabel.Text = prefix + src;
            };
            popupCore.DocumentTitleChanged += (_, _) =>
            {
                if (!popupForm.IsDisposed && !string.IsNullOrWhiteSpace(popupCore.DocumentTitle))
                    popupForm.Text = popupCore.DocumentTitle + " — VOLT";
            };
            popupCore.WindowCloseRequested += (_, _) =>
            {
                if (!popupForm.IsDisposed) popupForm.Close();
            };
            popupCore.NewWindowRequested += (_, nested) =>
            {
                if (!closing) HandleNewWindowRequested(nested);
                else nested.Handled = true;
            };

            e.NewWindow = popupCore;
        }
        catch
        {
            if (popupForm is { IsDisposed: false }) popupForm.Close();
        }
        finally
        {
            deferral.Complete();
        }
    }

    async Task OpenNewWindowInTabAsync(CoreWebView2NewWindowRequestedEventArgs e)
    {
        var deferral = e.GetDeferral();
        e.Handled = true;
        BrowserTab? tab = null;
        BrowserView? view = null;
        try
        {
            if (closing) return;
            using (var redraw = new ThemeRedraw(this))
            {
                tab = new BrowserTab { Owner = this, Url = ResourcePolicy.IsHttp(e.Uri) ? e.Uri : null, PendingSavedZoom = true };
                tab.Page.Tag = tab;
                tab.Page.Bounds = tabs.DisplayRectangle;
                tab.Page.BackColor = darkMode ? BrowserTheme.Background : Color.FromArgb(240, 243, 248);
                view = new BrowserView { Dock = DockStyle.Fill, Visible = true, DefaultBackgroundColor = Color.White };
                tab.View = view;
                tab.Page.Controls.Add(view);
                items.Add(tab.Page, tab);
                int insert = ResourcePolicy.NewTabIndex(tabs.SelectedIndex, items.Count - 1);
                changingTabs = true;
                try { tabs.TabPages.Insert(insert, tab.Page); tabs.SelectedTab = tab.Page; }
                finally { changingTabs = false; }
                tabs.MarkOpening(tab.Page);
                SelectTab();
                UpdateChrome();
            }

            var profile = AppPaths.ProfileDirectory;
            environmentTask ??= CoreWebView2Environment.CreateAsync(null, profile);
            var env = await environmentTask;
            if (closing || tab.View != view || !items.ContainsKey(tab.Page)) return;
            environment = env;

            await view.EnsureCoreWebView2Async(env);
            if (closing || tab.View != view || !items.ContainsKey(tab.Page)) return;

            SetWebTheme(view);
            view.SetPageVisible(tab == Current, true);
            WireTabCoreWebView2(tab, view, env);
            ApplySavedZoom(tab, view);
            e.NewWindow = view.CoreWebView2;
            ResumePriorityTabs();
            UpdateChrome();
        }
        catch
        {
            if (tab is not null && !closing && items.ContainsKey(tab.Page)) CloseTab(tab);
        }
        finally
        {
            deferral.Complete();
        }
    }

    async void Navigate(string input)
    {
        if (Current is not { } tab || string.IsNullOrWhiteSpace(input)) return;
        string target = input.Trim();
        await NavigateTab(tab, ResourcePolicy.Address(target));
        if (!closing && Current == tab && tab.Ready) tab.View!.Focus();
    }

    bool IsOwnOrWebViewWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        if (hwnd == Handle || GetAncestor(hwnd, 3) == Handle) return true;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == (uint)Environment.ProcessId) return true;
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    void ToggleDownloadsDialog()
    {
        if (Current?.Ready != true) return;
        var core = Current.View!.CoreWebView2;
        if (downloadDialogOpen || core.IsDefaultDownloadDialogOpen)
        {
            CloseDownloadsDialog();
        }
        else
        {
            downloadDialogOpen = true;
            outsideDownloadClick?.Start();
            core.OpenDefaultDownloadDialog();
        }
    }

    void CloseDownloadsDialog()
    {
        downloadDialogOpen = false;
        outsideDownloadClick?.Stop();
        if (closing) return;
        foreach (var tab in items.Values)
        {
            if (!tab.Ready) continue;
            try
            {
                var core = tab.View!.CoreWebView2;
                if (core.IsDefaultDownloadDialogOpen) core.CloseDefaultDownloadDialog();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
        }
    }

    void SelectTab()
    {
        if (closing || movingTabs) return;
        if (downloadDialogOpen) CloseDownloadsDialog();
        var oldTab = previous;
        if (oldTab is not null && oldTab != Current) oldTab.HiddenSince = DateTime.UtcNow;
        previous = Current;
        // Não depender apenas da visibilidade herdada do TabPage:
        // o controlador WebView2 precisa ficar explicitamente oculto.
        foreach (var other in items.Values)
            if (other.View is { } web && other != Current) web.SetPageVisible(false);
        if (Current is { } tab)
        {
            if (tab.View is { } web) web.SetPageVisible(true);
            if (tab.Ready) { tab.View!.CoreWebView2.Resume(); tab.SleepResult = "Em uso"; ApplySavedZoom(tab, tab.View!); }
            else if (tab.Unloaded && tab.Url is { } url) _ = NavigateTab(tab, url);
        }
        UpdateChrome();
    }

    void MoveTab(TabPage page, int slot)
    {
        // Single and group drags share the same transaction: never detach the active page.
        MoveTabGroup(new[]{page},slot);
    }

    void MoveTabGroup(IReadOnlyList<TabPage> pages,int slot)
    {
        if(closing)return;
        var before=tabs.TabPages.Cast<TabPage>().Where(items.ContainsKey).ToList();
        var group=before.Where(pages.Contains).ToArray();
        if(group.Length==0)return;
        var after=TabBlockMove.Move(before,group,slot);
        if(before.SequenceEqual(after))return;
        var selected=tabs.SelectedTab;
        using(var redraw=new ThemeRedraw(this))
        {
            changingTabs=true;movingTabs=true;tabs.SuspendLayout();
            try
            {
                if(selected is not null && group.Contains(selected))
                {
                    // Keep the visible page attached; move its siblings around it.
                    foreach(var page in before.Where(p=>p!=selected))tabs.TabPages.Remove(page);
                    for(int i=0;i<after.Count;i++)if(after[i]!=selected)tabs.TabPages.Insert(i,after[i]);
                }
                else
                {
                    foreach(var page in group)tabs.TabPages.Remove(page);
                    int insert=after.IndexOf(group[0]);
                    foreach(var page in group)tabs.TabPages.Insert(insert++,page);
                }
                if(selected is not null && items.ContainsKey(selected))tabs.SelectedTab=selected;
            }
            finally{movingTabs=false;changingTabs=false;tabs.ResumeLayout(true);}
            SelectTab();ResumePriorityTabs();
        }
    }

    bool StillLoading(BrowserTab tab) => tab.Loading && (!tab.DocumentReady || DateTime.UtcNow - tab.LoadStarted < TimeSpan.FromSeconds(30));
    string Protection(BrowserTab tab) => ResourcePolicy.SleepProtection(tab == Current, tab.Ready, StillLoading(tab), (tab.KeepAwake || HasPositionPriority(tab)), tab.Downloads, tab.Ready && tab.View!.CoreWebView2.IsDocumentPlayingAudio);
    bool CanSleep(BrowserTab tab) => Protection(tab).Length == 0;

    void UnloadTab(BrowserTab tab)
    {
        DisposeView(tab); ClearPage(tab); tab.Unloaded = true; tab.SleepResult = "Liberada; recarrega ao selecionar";
        measured = DateTime.MinValue;
    }

    void ShowTabDiagnostics()
    {
        var details = new List<string>();
        foreach (TabPage page in tabs.TabPages)
        {
            if (!items.TryGetValue(page, out var tab)) continue;
            string reason = Protection(tab);
            string state = tab.Unloaded ? "Liberada" : tab.Ready && tab.View!.CoreWebView2.IsSuspended ? "Suspensa" : reason.Length > 0 ? reason : tab.SleepResult;
            details.Add(tab.Title + "\n" + state + $" • {Math.Max(0, (int)(DateTime.UtcNow - tab.HiddenSince).TotalSeconds)} s desde a última saída da aba");
        }
        using var dialog = new Form
        {
            Text = "Diagnóstico das abas — VOLT 0.6.7",
            Size = new(720, 500),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = darkMode ? BrowserTheme.Surface : SystemColors.Control,
            ForeColor = darkMode ? BrowserTheme.Text : SystemColors.ControlText
        };
        BrowserTheme.ApplyTitleBar(dialog, darkMode);
        dialog.Controls.Add(new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = darkMode ? BrowserTheme.Background : Color.White,
            ForeColor = dialog.ForeColor,
            Text = string.Join("\r\n\r\n", details),
            Font = new("Segoe UI", 11)
        });
        dialog.ShowDialog(this);
    }

    void UnloadBackgroundTabs()
    {
        if (sweeping) return;
        if (MessageBox.Show(this, "Descarregar páginas em segundo plano? Elas serão recarregadas ao voltar. Histórico desta aba, posição de vídeos, formulários e dados não salvos podem ser perdidos. Termine uploads e chamadas antes. Abas com áudio, downloads ou marcadas como ativas serão preservadas.", "Liberar memória", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
        ReleaseEligibleBackgroundTabs(false);
        measured = DateTime.MinValue; UpdateChrome();
    }

    int ReleaseEligibleBackgroundTabs(bool automatic)
    {
        int released = 0;
        foreach (var tab in items.Values.OrderBy(t => t.HiddenSince).ToArray())
        {
            if (!CanSleep(tab) || tab.Busy || tab.Url is null) continue;
            UnloadTab(tab);
            if (automatic) tab.SleepResult = "Liberada automaticamente por pressão de memória";
            released++;
        }
        return released;
    }

    void CloseTabGroup(IReadOnlyList<TabPage> pages)
    {
        var targets=pages.Distinct().Where(items.ContainsKey).Select(p=>items[p]).ToArray();
        if(targets.Length==0)return;
        if(targets.Length==1){CloseTab(targets[0]);return;}
        ClosePages(targets);
    }

    void CloseTab(BrowserTab? target = null)
    {
        var tab = target ?? Current;
        if (tab is null) return;
        ClosePages(new[]{tab});
    }

    void ClosePages(IReadOnlyList<BrowserTab> targets)
    {
        if(closing)return;
        var order=tabs.TabPages.Cast<TabPage>().Where(items.ContainsKey).ToList();
        var next=TabCloseSelection.Next(order,targets.Select(t=>t.Page),tabs.SelectedTab);
        if(next is null){Close();return;}
        using(var redraw=new ThemeRedraw(this))
        {
            changingTabs=true;movingTabs=true;tabs.SuspendLayout();
            try
            {
                // Select the final survivor first. Removing other pages cannot activate intermediates.
                tabs.SelectedTab=next;
                foreach(var target in targets)
                {
                    if(!items.Remove(target.Page))continue;
                    tabs.TabPages.Remove(target.Page);DisposeView(target);ClearFavicon(target);target.Page.Dispose();
                }
            }
            finally{movingTabs=false;changingTabs=false;tabs.ResumeLayout(true);}
            SelectTab();ResumePriorityTabs();
        }
    }

    async Task SuspendTabs(bool now)
    {
        if (sweeping || closing || (!economy && !now && !deepEconomy)) return;
        ResumePriorityTabs();
        sweeping = true;
        try
        {
            foreach (var tab in items.Values.OrderBy(t => t.HiddenSince).ToArray())
            {
                if (closing) break;
                if (!items.ContainsKey(tab.Page) || tab.Busy) continue;
                string protection = Protection(tab);
                if (protection.Length > 0) { tab.SleepResult = protection; continue; }
                var inactive = DateTime.UtcNow - tab.HiddenSince;
                // Liberação forte é opt-in; as proteções são verificadas novamente em cada ciclo.
                if (ResourcePolicy.SleepDue(sleepMinutes,inactive) && deepEconomy && CanSleep(tab)) { UnloadTab(tab); continue; }
                if ((!economy && !now) || (!now && !ResourcePolicy.SleepDue(sleepMinutes,inactive))) continue;
                var view = tab.View!;
                var core = view.CoreWebView2;
                if (core.IsSuspended) { tab.SleepResult = "Suspensa"; continue; }
                tab.Busy = true;
                try
                {
                    view.SetPageVisible(false);
                    // Permitir que o WinForms propague a mudança ao controlador nativo.
                    await Task.Yield();
                    if (closing || tab.View != view || !items.ContainsKey(tab.Page)) continue;
                    if (!CanSleep(tab)) { view.SetPageVisible(tab == Current); continue; }
                    bool accepted = await core.TrySuspendAsync();
                    if (closing || tab.View != view || !items.ContainsKey(tab.Page)) continue;
                    if (!CanSleep(tab) || (!economy && !now))
                    {
                        core.Resume(); view.SetPageVisible(tab == Current); tab.SleepResult = "Retomada por atividade";
                    }
                    else tab.SleepResult = accepted ? "Suspensa" : "Motor recusou suspensão; tente economia forte";
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
                {
                    tab.SleepResult = $"Suspensão falhou (0x{ex.HResult:X8})";
                }
                finally { tab.Busy = false; }
            }
            if (!closing) UpdateChrome();
        }
        finally { sweeping = false; }
    }

    void MeasureMemory()
    {
        if (DateTime.UtcNow - measured < TimeSpan.FromSeconds(15)) return;
        measured = DateTime.UtcNow;
        validMemorySample = false;
        try
        {
            var ids = new HashSet<int> { Environment.ProcessId };
            if (environment is not null) foreach (var info in environment.GetProcessInfos()) ids.Add(info.ProcessId);
            long total = 0; bool partial = false;
            foreach (int id in ids)
            {
                try { using var process = Process.GetProcessById(id); total += process.WorkingSet64; }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { partial = true; }
            }
            measuredBytes = total; validMemorySample = true;
            memory = $" • RAM* ~{total / 1048576:N0} MB" + (partial ? " (parcial)" : "");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { memory = " • RAM indisponível"; }
    }

    void ReleaseMemoryPressure()
    {
        if (closing || sweeping || !automaticMemory || !validMemorySample) return;
        memoryPressure = ResourcePolicy.MemoryPressure(memoryPressure, measuredBytes);
        if (!memoryPressure || DateTime.UtcNow - lastMemoryRelease < TimeSpan.FromSeconds(30)) return;
        // Same eligibility and operation as the manual release command.
        lastMemoryRelease = DateTime.UtcNow;
        int released = ReleaseEligibleBackgroundTabs(true)+(ReleaseHiddenWhatsApp()?1:0);
        validMemorySample = false;
        if (released == 0) return;
        UpdateChrome();
    }

    void UpdateChrome()
    {
        if (closing) return;
        var tab = Current;
        // O timer não deve sobrescrever o endereço enquanto o usuário digita.
        if (!address.Focused) address.Text = tab?.Url ?? "";
        UpdateSecurityBadge(tab?.Url);
        address.PlaceholderText = "Busque o que quiser sem peso, ou digite a sua URL";
        bookmarkButton.Enabled = tab?.Url is { } bookmarkUrl && ResourcePolicy.IsHttp(bookmarkUrl);
        downloadsButton.Enabled = tab?.Ready == true;
        back.Enabled = tab?.Ready == true && tab.View!.CanGoBack;
        forward.Enabled = tab?.Ready == true && tab.View!.CanGoForward;
        int sleeping = items.Values.Count(t => t.Ready && t.View!.CoreWebView2.IsSuspended);
        int unloaded = items.Values.Count(t => t.Unloaded);
        foreach (var item in items.Values)
        {
            string prefix = "";
            item.Page.Text = prefix + (item.Title.Length > 24 ? item.Title[..24] + "…" : item.Title);
            item.Page.ToolTipText = item.Title + "\n" + (item.Unloaded ? "Liberada; recarrega ao voltar" : item.SleepResult);
        }
        MeasureMemory();
        status.Text = $"VOLT 0.6.7 • {items.Count} aba(s) • {sleeping} suspensa(s) • {unloaded} liberada(s) • {blocked} bloqueio(s)" + (deepEconomy ? " • Economia forte" : "") + memory;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if(addressSuggestions?.HandleKey(keyData)==true)return true;
        if (keyData == Keys.Escape && downloadDialogOpen)
        {
            CloseDownloadsDialog();
            return true;
        }
        if (keyData == (Keys.Control | Keys.L)) { address.Focus(); address.SelectAll(); return true; }
        if (keyData == (Keys.Control | Keys.J)) { ToggleDownloadsDialog(); return true; }
        if (keyData == (Keys.Control | Keys.H)) { ShowHistoryDialog(); return true; }
        if (keyData == (Keys.Control | Keys.T)) { _ = AddTab(); return true; }
        if (keyData == (Keys.Control | Keys.W)) { CloseTab(); return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.B)) { ToggleBookmarksBar(); return true; }
        if (keyData == (Keys.Alt | Keys.P)) { _ = TogglePictureInPicture(); return true; }
        if (keyData == (Keys.Control | Keys.Oemplus) || keyData == (Keys.Control | Keys.Add))
        {
            if (Current?.Ready == true)
            {
                SetUserZoom(Current, Current.View!, Current.View!.ZoomFactor + 0.1);
                return true;
            }
        }
        if (keyData == (Keys.Control | Keys.OemMinus) || keyData == (Keys.Control | Keys.Subtract))
        {
            if (Current?.Ready == true)
            {
                SetUserZoom(Current, Current.View!, Current.View!.ZoomFactor - 0.1);
                return true;
            }
        }
        if (keyData == (Keys.Control | Keys.D0) || keyData == (Keys.Control | Keys.NumPad0))
        {
            if (Current?.Ready == true)
            {
                SetUserZoom(Current, Current.View!, 1.0);
                return true;
            }
        }
        if (keyData == Keys.F5 && Current?.Ready == true) { Current.View!.Reload(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
