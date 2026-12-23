using System.Drawing.Drawing2D;
using System.Text.Json;

namespace Volt;

// One small native popup; no WebView, extra browser process or global mouse hook.
sealed class SuggestionItem
{
    public string Title { get; set; } = "";
    public string Target { get; set; } = "";
    public bool IsSearch { get; set; }
    public string? SearchQuery { get; set; }
    public override string ToString() => Title;
}

sealed class AddressSuggestions : IDisposable, IMessageFilter
{
    sealed class SuggestionWindow : Form
    {
        public SuggestionWindow() { FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;Padding=new(6);DoubleBuffered=true; }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p; } }
        protected override void WndProc(ref Message m)
        { if(m.Msg==0x21){m.Result=(IntPtr)3;return;}base.WndProc(ref m); }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);if(Width<1||Height<1)return;
            using var shape=ChromeShape.Rounded(ClientRectangle,10*DeviceDpi/96f);
            var old=Region;Region=new Region(shape);old?.Dispose();
        }
    }

    sealed class SuggestionListBox : ListBox
    {
        public event Action<int>? ItemClicked;

        public SuggestionListBox()
        {
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE
            if (m.Msg == 0x0201) // WM_LBUTTONDOWN: seleciona sem roubar foco do TextBox/Form
            {
                long lp = m.LParam.ToInt64();
                int x = (short)(lp & 0xFFFF);
                int y = (short)((lp >> 16) & 0xFFFF);
                int index = IndexFromPoint(x, y);
                if (index >= 0 && index < Items.Count)
                {
                    SelectedIndex = index;
                    ItemClicked?.Invoke(index);
                }
                return;
            }
            base.WndProc(ref m);
        }
    }

    static readonly HttpClient SuggestClient = new() { Timeout = TimeSpan.FromSeconds(2) };

    readonly Form owner;
    readonly TextBox text;
    readonly Action<string> navigate;
    readonly SuggestionWindow popup=new();
    readonly SuggestionListBox list=new() { Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,DrawMode=DrawMode.OwnerDrawFixed,IntegralHeight=false,TabStop=false,AccessibleName="Sugestões de endereços" };
    readonly System.Windows.Forms.Timer suggestTimer=new() { Interval=140 };
    readonly Dictionary<string,string[]> suggestCache=new(StringComparer.OrdinalIgnoreCase);

    string[] values=[];
    string originalQuery="";
    string pendingRemoteQuery="";
    CancellationTokenSource? remoteCts;
    bool dark,filtered,setting,deleting,disposed,wasFocusedOnMouseDown,selectAllOnMouseUp;

    public AddressSuggestions(Form owner,TextBox text,Action<string> navigate,bool dark)
    {
        this.owner=owner;this.text=text;this.navigate=navigate;
        popup.Controls.Add(list);list.Font=text.Font;list.ItemHeight=(int)Math.Ceiling(36*text.DeviceDpi/96f);
        list.DrawItem+=DrawItem;list.MouseMove+=Hover;list.ItemClicked+=ChooseIndex;
        text.TextChanged+=Changed;text.KeyDown+=TextKeyDown;text.LostFocus+=LostFocus;
        text.MouseDown+=TextMouseDown;text.MouseUp+=TextMouseUp;
        owner.Deactivate+=OwnerChanged;owner.LocationChanged+=OwnerChanged;owner.SizeChanged+=OwnerChanged;
        suggestTimer.Tick+=SuggestTimerTick;
        ApplyTheme(dark);
    }

    public void ApplyTheme(bool value)
    {
        dark=value;popup.BackColor=list.BackColor=dark?Color.FromArgb(35,43,54):Color.White;
        list.ForeColor=dark?Color.FromArgb(229,236,244):Color.FromArgb(37,51,67);list.Invalidate();popup.Invalidate();
    }

    public void SetValues(IEnumerable<string> source)
    {
        values=source.Distinct(StringComparer.OrdinalIgnoreCase).Take(500).ToArray();
        if(popup.Visible)ShowMatches(false);
    }

    void TextMouseDown(object? sender, MouseEventArgs e)
    {
        wasFocusedOnMouseDown = text.Focused && text.SelectionLength == 0;
        selectAllOnMouseUp = !text.Focused;
    }

    void TextMouseUp(object? sender, MouseEventArgs e)
    {
        if (selectAllOnMouseUp && text.Focused && text.SelectionLength == 0 && !wasFocusedOnMouseDown)
        {
            text.SelectAll();
        }
        selectAllOnMouseUp = false;
    }

    void TextKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Back or Keys.Delete)
        {
            deleting = true;
        }
        else if (e.KeyCode == Keys.Space)
        {
            // If there is an active inline completion selection at the end of the text,
            // cancel completion and insert a clean space so typing is never blocked.
            if (text.SelectionLength > 0 && text.SelectionStart + text.SelectionLength == text.Text.Length)
            {
                int caret = text.SelectionStart;
                setting = true;
                try
                {
                    text.Text = text.Text[..caret] + " ";
                    text.SelectionStart = caret + 1;
                    text.SelectionLength = 0;
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                finally { setting = false; }
                ShowMatches(true);
                return;
            }
        }
        else if (e.KeyCode is Keys.Right or Keys.Tab)
        {
            if (text.SelectionLength > 0 && text.SelectionStart + text.SelectionLength == text.Text.Length)
            {
                text.SelectionStart = text.Text.Length;
                text.SelectionLength = 0;
                e.Handled = true;
                e.SuppressKeyPress = true;
                ShowMatches(true);
            }
        }
    }

    void Changed(object? sender,EventArgs e)
    {
        if (setting) return;
        if (text.Focused && text.Modified)
        {
            ShowMatches(true);
        }
        else
        {
            Hide();
        }
    }

    void LostFocus(object? sender,EventArgs e) => Hide();
    void OwnerChanged(object? sender,EventArgs e) => Hide();

    void ShowMatches(bool allowRemoteSuggest)
    {
        if (setting) return;
        int typedLength = text.SelectionLength > 0 ? text.SelectionStart : text.Text.Length;
        string rawTyped = text.Text[..Math.Min(text.Text.Length, typedLength)];
        string query = rawTyped.Trim();
        originalQuery = query;

        if (query.Length == 0)
        {
            suggestTimer.Stop();
            Hide();
            return;
        }

        // Inline autocompletion: only if typing forward at the end, no spaces, and >= 2 chars
        bool canInlineComplete = !deleting && text.Focused && text.SelectionLength == 0 && !rawTyped.Contains(' ') && query.Length >= 2;
        var matches = SiteCatalog.FindCompletions(query, values, 4);

        if (canInlineComplete && matches.Count > 0)
        {
            string cleanQ = SiteCatalog.Normalize(query);
            var prefixMatch = matches.FirstOrDefault(m => SiteCatalog.Normalize(m).StartsWith(cleanQ, StringComparison.OrdinalIgnoreCase));
            if (prefixMatch is not null && prefixMatch.Length > query.Length)
            {
                setting = true;
                try
                {
                    int start = query.Length;
                    string completion = prefixMatch;
                    if (!prefixMatch.StartsWith(query, StringComparison.OrdinalIgnoreCase))
                    {
                        completion = query + prefixMatch[cleanQ.Length..];
                    }
                    text.Text = completion;
                    text.SelectionStart = start;
                    text.SelectionLength = completion.Length - start;
                }
                finally { setting = false; }
            }
        }
        deleting = false;

        RenderSuggestions(query, matches, suggestCache.TryGetValue(query, out var cachedRemote) ? cachedRemote : null);

        if (allowRemoteSuggest && !query.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !query.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (!suggestCache.ContainsKey(query))
            {
                pendingRemoteQuery = query;
                suggestTimer.Stop();
                suggestTimer.Start();
            }
        }
        else
        {
            suggestTimer.Stop();
        }
    }

    async void SuggestTimerTick(object? sender, EventArgs e)
    {
        suggestTimer.Stop();
        string q = pendingRemoteQuery;
        if (disposed || !text.Focused || string.IsNullOrWhiteSpace(q) || q != originalQuery) return;
        if (suggestCache.ContainsKey(q)) return;

        remoteCts?.Cancel();
        remoteCts?.Dispose();
        var cts = new CancellationTokenSource();
        remoteCts = cts;

        try
        {
            string endpoint = $"https://suggestqueries.google.com/complete/search?client=firefox&q={Uri.EscapeDataString(q)}";
            string json = await SuggestClient.GetStringAsync(endpoint, cts.Token);
            if (cts.IsCancellationRequested || disposed) return;

            var remoteList = ParseGoogleSuggestJson(json);
            if (suggestCache.Count > 64) suggestCache.Clear();
            suggestCache[q] = remoteList;

            if (!disposed && text.Focused && originalQuery == q && popup.Visible)
            {
                var localMatches = SiteCatalog.FindCompletions(q, values, 4);
                RenderSuggestions(q, localMatches, remoteList);
            }
        }
        catch
        {
            // Ignore network/timeout/cancellation errors silently
        }
    }

    static string[] ParseGoogleSuggestJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() < 2)
                return [];
            var arr = doc.RootElement[1];
            if (arr.ValueKind != JsonValueKind.Array) return [];
            var results = new List<string>(5);
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } s)
                {
                    results.Add(s);
                    if (results.Count >= 5) break;
                }
            }
            return results.ToArray();
        }
        catch
        {
            return [];
        }
    }

    void RenderSuggestions(string query, List<string> localMatches, string[]? remoteSearches)
    {
        var items = new List<SuggestionItem>
        {
            new()
            {
                Title = $"{query} — Pesquisar no Google",
                Target = "https://www.google.com/search?q=" + Uri.EscapeDataString(query),
                IsSearch = true,
                SearchQuery = query
            }
        };

        var seenTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { query };

        foreach (var m in localMatches)
        {
            if (seenTitles.Add(m))
            {
                items.Add(new SuggestionItem
                {
                    Title = m,
                    Target = ResourcePolicy.Address(m),
                    IsSearch = false
                });
            }
        }

        if (remoteSearches is not null)
        {
            foreach (var s in remoteSearches)
            {
                if (items.Count >= 8) break;
                if (seenTitles.Add(s))
                {
                    items.Add(new SuggestionItem
                    {
                        Title = s,
                        Target = "https://www.google.com/search?q=" + Uri.EscapeDataString(s),
                        IsSearch = true,
                        SearchQuery = s
                    });
                }
            }
        }

        list.BeginUpdate();
        list.Items.Clear();
        foreach (var item in items) list.Items.Add(item);
        list.SelectedIndex = -1;
        list.EndUpdate();

        var anchor = text.Parent?.Parent ?? text;
        var at = anchor.PointToScreen(new Point(0, anchor.Height + 4));
        var area = Screen.FromControl(text).WorkingArea;
        int width = Math.Min(area.Width, Math.Max(280, anchor.Width));
        int height = list.ItemHeight * items.Count + popup.Padding.Vertical;
        at.X = Math.Clamp(at.X, area.Left, Math.Max(area.Left, area.Right - width));
        if (at.Y + height > area.Bottom) at.Y = anchor.PointToScreen(Point.Empty).Y - height - 4;
        var targetBounds = new Rectangle(at.X, Math.Max(area.Top, at.Y), width, height);
        if (popup.Bounds != targetBounds) popup.Bounds = targetBounds;

        if (!popup.Visible) popup.Show(owner);
        if (!filtered) { Application.AddMessageFilter(this); filtered = true; }
    }

    void DrawItem(object? sender,DrawItemEventArgs e)
    {
        if(e.Index<0 || e.Index >= list.Items.Count)return;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        using var bg=new SolidBrush(list.BackColor);
        e.Graphics.FillRectangle(bg,e.Bounds);

        if(selected)
        {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using var shape=ChromeShape.Rounded(Rectangle.Inflate(e.Bounds,-2,-2),7);
            using var brush=new SolidBrush(dark?Color.FromArgb(52,67,84):Color.FromArgb(227,237,247));
            e.Graphics.FillPath(brush,shape);
        }

        if (list.Items[e.Index] is not SuggestionItem item) return;
        var iconBounds = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top, 22, e.Bounds.Height);
        var textBounds = new Rectangle(e.Bounds.Left + 32, e.Bounds.Top, Math.Max(10, e.Bounds.Width - 40), e.Bounds.Height);

        string icon = item.IsSearch ? "🔍" : "🌐";
        Color iconColor = item.IsSearch
            ? (dark ? Color.FromArgb(100, 180, 255) : Color.FromArgb(24, 110, 215))
            : (dark ? Color.FromArgb(140, 165, 195) : Color.FromArgb(100, 125, 155));

        TextRenderer.DrawText(e.Graphics, icon, list.Font, iconBounds, iconColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);

        Color textColor = dark ? Color.FromArgb(229, 236, 244) : Color.FromArgb(37, 51, 67);
        TextRenderer.DrawText(e.Graphics, item.Title, list.Font, textBounds, textColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    void Hover(object? sender,MouseEventArgs e)
    {
        int i=list.IndexFromPoint(e.Location);
        if(i>=0 && i<list.Items.Count) list.SelectedIndex=i;
    }

    void ChooseIndex(int index)
    {
        if (index >= 0 && index < list.Items.Count)
        {
            list.SelectedIndex = index;
            Accept();
        }
    }

    void Accept()
    {
        string target;
        if (list.SelectedItem is SuggestionItem item)
        {
            target = item.Target;
            setting = true;
            try
            {
                string display = item.IsSearch ? (item.SearchQuery ?? originalQuery) : item.Title;
                text.Text = display;
                text.SelectionStart = display.Length;
                text.SelectionLength = 0;
            }
            finally { setting = false; }
        }
        else
        {
            string typed = text.Text.Trim();
            if (string.IsNullOrWhiteSpace(typed)) return;
            target = ResourcePolicy.Address(typed);
        }

        Hide();
        navigate(target);
    }

    public bool HandleKey(Keys key)
    {
        if (text.Focused && key is Keys.Right or Keys.Tab && text.SelectionLength > 0)
        {
            text.SelectionStart = text.Text.Length;
            text.SelectionLength = 0;
            return true;
        }

        if(!popup.Visible || !text.Focused) return false;

        if(key==Keys.Escape)
        {
            Hide();
            return true;
        }
        if(key is Keys.Down or Keys.Up)
        {
            if (list.Items.Count == 0) return false;
            int i=list.SelectedIndex;
            list.SelectedIndex=i<0?(key==Keys.Down?0:list.Items.Count-1):(i+(key==Keys.Down?1:-1)+list.Items.Count)%list.Items.Count;
            if (list.SelectedItem is SuggestionItem item)
            {
                setting = true;
                try
                {
                    string fill = item.IsSearch ? (item.SearchQuery ?? originalQuery) : item.Title;
                    text.Text = fill;
                    text.SelectionStart = fill.Length;
                    text.SelectionLength = 0;
                }
                finally { setting = false; }
            }
            return true;
        }
        if(key==Keys.Enter)
        {
            Accept();
            return true;
        }
        return false;
    }

    public bool PreFilterMessage(ref Message m)
    {
        if(m.Msg is 0x201 or 0x204 or 0x207 or 0xA1)
        {
            var p=Cursor.Position;
            if(!popup.Bounds.Contains(p) && !text.RectangleToScreen(text.ClientRectangle).Contains(p))
                Hide();
        }
        return false;
    }

    public void Hide()
    {
        if(disposed)return;
        suggestTimer.Stop();
        popup.Hide();
        if(filtered){Application.RemoveMessageFilter(this);filtered=false;}
    }

    public void Dispose()
    {
        if(disposed)return;
        Hide();
        disposed=true;
        remoteCts?.Cancel();
        remoteCts?.Dispose();
        suggestTimer.Dispose();
        text.TextChanged-=Changed;
        text.KeyDown-=TextKeyDown;
        text.LostFocus-=LostFocus;
        text.MouseDown-=TextMouseDown;
        text.MouseUp-=TextMouseUp;
        owner.Deactivate-=OwnerChanged;
        owner.LocationChanged-=OwnerChanged;
        owner.SizeChanged-=OwnerChanged;
        popup.Dispose();
    }
}
