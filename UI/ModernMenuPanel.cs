using System.Drawing.Drawing2D;

namespace Volt;

sealed partial class BrowserWindow
{
    static GraphicsPath CreateRoundedRectPath(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    sealed class ChromeMenuTileBtn : Control
    {
        static readonly Font IconFont = new("Segoe UI Emoji", 11.5f);
        internal string IconGlyph { get; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Dark { get; set; }
        bool hovered;

        public ChromeMenuTileBtn(string iconGlyph, string text)
        {
            IconGlyph = iconGlyph;
            Text = text;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 8.5f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? BackColor);

            Color bg = hovered
                ? (Dark ? Color.FromArgb(56, 61, 70) : Color.FromArgb(232, 240, 250))
                : (Dark ? Color.FromArgb(41, 44, 50) : Color.White);
            Color border = Dark ? Color.FromArgb(62, 67, 76) : Color.FromArgb(218, 224, 232);
            Color fg = Dark ? Color.FromArgb(232, 234, 237) : Color.FromArgb(31, 41, 55);

            using var path = CreateRoundedRectPath(new RectangleF(1, 1, Width - 2, Height - 2), 10);
            using var brush = new SolidBrush(bg);
            g.FillPath(brush, path);
            using var pen = new Pen(border, 1);
            g.DrawPath(pen, path);

            TextRenderer.DrawText(g, IconGlyph, IconFont, new Rectangle(0, 5, Width, 22), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(4, 26, Width - 8, Height - 28), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    sealed class ChromeMenuRow : Control
    {
        static readonly Font IconFontRegular = new("Segoe UI Symbol", 9.5f, FontStyle.Regular);
        static readonly Font IconFontBold = new("Segoe UI Symbol", 9.5f, FontStyle.Bold);
        static readonly Font ArrowFont = new("Segoe UI", 11f, FontStyle.Bold);
        static readonly Font ShortcutFont = new("Segoe UI", 8.25f);

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal string IconGlyph { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal string ShortcutText { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool HasSubmenu { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool IsToggle { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Checked { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Dark { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool SubmenuActive { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Action<ChromeMenuRow>? OnHoverOpenSubmenu { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Action? OnHoverCloseSubmenu { get; set; }
        bool hovered;

        public ChromeMenuRow(string iconGlyph, string text, string shortcut = "", bool hasSubmenu = false, bool isToggle = false, bool isChecked = false)
        {
            IconGlyph = iconGlyph;
            Text = text;
            ShortcutText = shortcut;
            HasSubmenu = hasSubmenu;
            IsToggle = isToggle;
            Checked = isChecked;
            Height = 30;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hovered = true;
            Invalidate();
            if (HasSubmenu) OnHoverOpenSubmenu?.Invoke(this);
            else OnHoverCloseSubmenu?.Invoke();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? BackColor);

            bool active = hovered || SubmenuActive;
            if (active)
            {
                Color hoverBg = Dark ? Color.FromArgb(58, 63, 72) : Color.FromArgb(232, 240, 250);
                using var path = CreateRoundedRectPath(new RectangleF(4, 1, Width - 8, Height - 2), 6);
                using var brush = new SolidBrush(hoverBg);
                g.FillPath(brush, path);
            }

            Color fg = Enabled
                ? (Dark ? Color.FromArgb(232, 234, 237) : Color.FromArgb(31, 41, 55))
                : (Dark ? Color.FromArgb(110, 118, 130) : Color.FromArgb(156, 163, 175));
            Color muted = Dark ? Color.FromArgb(154, 160, 166) : Color.FromArgb(107, 114, 128);

            string leftGlyph = IsToggle ? (Checked ? "✓" : "") : IconGlyph;
            Color glyphColor = IsToggle && Checked
                ? (Dark ? Color.FromArgb(56, 189, 248) : Color.FromArgb(2, 132, 199))
                : muted;

            var iconFont = IsToggle ? IconFontBold : IconFontRegular;
            TextRenderer.DrawText(g, leftGlyph, iconFont, new Rectangle(10, 0, 22, Height), glyphColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            int rightReserve = HasSubmenu ? 26 : (!string.IsNullOrEmpty(ShortcutText) ? 80 : 10);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(36, 0, Math.Max(40, Width - 36 - rightReserve), Height), fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (HasSubmenu)
            {
                TextRenderer.DrawText(g, "›", ArrowFont, new Rectangle(Width - 24, -1, 18, Height), muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            else if (!string.IsNullOrEmpty(ShortcutText))
            {
                TextRenderer.DrawText(g, ShortcutText, ShortcutFont, new Rectangle(Width - 84, 0, 72, Height), muted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }

    sealed class ChromeMenuCard : Panel
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Dark { get; set; }

        public ChromeMenuCard()
        {
            DoubleBuffered = true;
            Padding = new Padding(0, 3, 0, 3);
            Margin = new Padding(0, 0, 0, 6);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? BackColor);

            Color bg = Dark ? Color.FromArgb(41, 44, 50) : Color.White;
            Color border = Dark ? Color.FromArgb(56, 60, 68) : Color.FromArgb(226, 232, 240);

            using var path = CreateRoundedRectPath(new RectangleF(0, 0, Width - 1, Height - 1), 10);
            using var brush = new SolidBrush(bg);
            g.FillPath(brush, path);
            using var pen = new Pen(border, 1);
            g.DrawPath(pen, path);
        }
    }

    sealed class ModernPillButton : Control
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsActive { get; set; }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Dark { get; set; }

        bool hovered;

        public ModernPillButton(string text)
        {
            Padding = new Padding(7, 1, 7, 1);
            Margin = new Padding(2, 2, 2, 2);
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 8.5f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            Text = text;
            Size = GetPreferredSize(Size.Empty);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            var textSize = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return new Size(Math.Max(26, textSize.Width + Padding.Horizontal + 6), 26);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (Dock == DockStyle.None) Size = GetPreferredSize(Size.Empty);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? BackColor);

            Color bg = IsActive
                ? (Dark ? Color.FromArgb(14, 165, 233) : Color.FromArgb(2, 132, 199))
                : hovered
                    ? (Dark ? Color.FromArgb(68, 74, 86) : Color.FromArgb(220, 230, 242))
                    : (Dark ? Color.FromArgb(54, 59, 68) : Color.FromArgb(235, 240, 246));

            Color textCol = IsActive
                ? Color.White
                : (Dark ? Color.FromArgb(220, 226, 235) : Color.FromArgb(51, 65, 85));

            using var path = CreateRoundedRectPath(new RectangleF(0, 0, Width - 1, Height - 1), 5);
            using var brush = new SolidBrush(bg);
            g.FillPath(brush, path);

            if (!IsActive)
            {
                using var border = new Pen(Dark ? Color.FromArgb(70, 77, 88) : Color.FromArgb(210, 220, 232), 1);
                g.DrawPath(border, path);
            }

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, textCol,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    sealed class ModernMenuPopupWindow : Form
    {
        public ModernMenuPopupWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Padding = Padding.Empty;
            DoubleBuffered = true;
        }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return p;
            }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }
            base.WndProc(ref m);
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width < 1 || Height < 1) return;
            using var shape = CreateRoundedRectPath(new RectangleF(0, 0, Width, Height), 10 * DeviceDpi / 96f);
            var old = Region;
            Region = new Region(shape);
            old?.Dispose();
        }
    }

    sealed class MenuMessageFilter(Func<Point, bool> isOutside, Action close) : IMessageFilter
    {
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg == 0x100 && (Keys)(int)m.WParam == Keys.Escape)
            {
                close();
                return true;
            }
            if (m.Msg is 0x201 or 0x204 or 0x207 or 0xA1)
            {
                if (isOutside(Cursor.Position))
                    close();
            }
            return false;
        }
    }

    sealed class ModernMenuScrollContainer : Panel
    {
        public ModernMenuScrollContainer()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }

    ModernMenuPopupWindow? modernToolsPopup;
    ModernMenuPopupWindow? modernSubPopup;
    MenuMessageFilter? menuMessageFilter;
    bool menuFilterInstalled;
    Panel? modernMenuPanel;
    Panel? modernSubPanel;
    Label? modernZoomLabel;

    readonly List<(ModernPillButton Btn, int Minutes)> modernTimePills = new();
    readonly List<(ModernPillButton Btn, int Count)> modernPriorityPills = new();
    readonly List<(ModernPillButton Btn, string Mode)> modernThemePills = new();
    ModernPillButton? modernCustomPriorityPill;

    ChromeMenuRow? rowEconomyToggle;
    ChromeMenuRow? rowPinToggle;
    ChromeMenuRow? rowDeepToggle;
    ChromeMenuRow? rowAutoMemToggle;
    ChromeMenuRow? rowBlockersToggle;
    ChromeMenuRow? rowBookmarksToggle;
    ChromeMenuRow? rowRestoreTabsToggle;
    ChromeMenuRow? activeSubmenuRow;

    readonly System.Windows.Forms.Timer submenuHoverTimer = new() { Interval = 110 };
    Action? pendingSubmenuAction;
    Point submenuAnchorPoint;
    readonly Dictionary<string, Panel> cachedSubmenus = new();
    OutsidePanelClick? outsideMenuClick;

    void InitializeModernToolsMenu(Button menuButton)
    {
        modernToolsPopup = new ModernMenuPopupWindow();
        modernSubPopup = new ModernMenuPopupWindow();

        bool IsOutsideAllMenus(Point pt)
        {
            bool inMain = modernToolsPopup != null && modernToolsPopup.Visible && modernToolsPopup.Bounds.Contains(pt);
            bool inSub = modernSubPopup != null && modernSubPopup.Visible && modernSubPopup.Bounds.Contains(pt);
            return !inMain && !inSub;
        }

        bool IsOutsideMenuAndButton(Point pt) =>
            IsOutsideAllMenus(pt) && !menuButton.RectangleToScreen(menuButton.ClientRectangle).Contains(pt);

        outsideMenuClick = new OutsidePanelClick(this, IsOutsideMenuAndButton, CloseAllMenus);
        menuMessageFilter = new MenuMessageFilter(IsOutsideMenuAndButton, CloseAllMenus);

        Deactivate += (_, _) =>
        {
            if (modernToolsPopup == null || !modernToolsPopup.Visible) return;
            BeginInvoke(new Action(() =>
            {
                if (closing || IsDisposed) return;
                var active = Form.ActiveForm;
                if (active == this || active == modernToolsPopup || active == modernSubPopup) return;
                CloseAllMenus();
            }));
        };
        LocationChanged += (_, _) => CloseAllMenus();
        SizeChanged += (_, _) => CloseAllMenus();

        modernToolsPopup.Disposed += (_, _) =>
        {
            if (menuFilterInstalled && menuMessageFilter != null)
            {
                Application.RemoveMessageFilter(menuMessageFilter);
                menuFilterInstalled = false;
            }
            outsideMenuClick?.Dispose();
            submenuHoverTimer.Dispose();
            modernSubPopup?.Dispose();
            foreach (var p in cachedSubmenus.Values) p.Dispose();
            cachedSubmenus.Clear();
        };

        submenuHoverTimer.Tick += (_, _) =>
        {
            submenuHoverTimer.Stop();
            var action = pendingSubmenuAction;
            pendingSubmenuAction = null;
            if (modernSubPopup != null && modernSubPopup.Visible && modernSubPopup.Bounds.Contains(Cursor.Position))
            {
                return;
            }
            action?.Invoke();
        };

        int menuWidth = (int)(328 * DeviceDpi / 96f);
        int innerWidth = menuWidth - (int)(20 * DeviceDpi / 96f);

        var root = new ModernMenuScrollContainer
        {
            Width = menuWidth,
            AutoScroll = false,
            Padding = new Padding(10, 8, 10, 8)
        };
        modernMenuPanel = root;

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            Width = innerWidth,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        // --- TOP QUICK ACTION TILES ---
        var tilesTable = new TableLayoutPanel
        {
            Width = innerWidth,
            Height = 54,
            RowCount = 1,
            ColumnCount = 2,
            Margin = new Padding(0, 0, 0, 6),
            Padding = Padding.Empty
        };
        tilesTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        tilesTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        var tileNewTab = new ChromeMenuTileBtn("🗔", "Nova guia") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 4, 0) };
        tileNewTab.Click += async (_, _) => { CloseAllMenus(); await AddTab(); };

        var tileNewWin = new ChromeMenuTileBtn("❏", "Nova janela") { Dock = DockStyle.Fill, Margin = new Padding(4, 0, 0, 0) };
        tileNewWin.Click += (_, _) =>
        {
            CloseAllMenus();
            var win = new BrowserWindow();
            BrowserAppContext.TrackWindow(win);
            win.Show();
        };

        tilesTable.Controls.Add(tileNewTab, 0, 0);
        tilesTable.Controls.Add(tileNewWin, 1, 0);
        flow.Controls.Add(tilesTable);

        // --- SECTION: SEU VOLT ---
        flow.Controls.Add(CreateSectionHeader("Seu VOLT", innerWidth));

        var mainCard = new ChromeMenuCard { Width = innerWidth };
        var mainStack = CreateCardStack(innerWidth);

        var rowEconomy = CreateSubmenuRow("⚡", "Economia e desempenho", innerWidth, () => GetCachedSubmenu("economy", BuildEconomySubmenu));
        var rowPasswords = CreateSubmenuRow("🔑", "Senhas e importação", innerWidth, () => GetCachedSubmenu("passwords", BuildPasswordsSubmenu));
        var rowHistory = CreateSubmenuRow("🕒", "Histórico", innerWidth, BuildHistorySubmenu);
        var rowDownloads = CreateActionRow("⬇", "Downloads", "Ctrl+J", innerWidth, () =>
        {
            CloseAllMenus();
            ToggleDownloadsDialog();
        });
        var rowAppearance = CreateSubmenuRow("★", "Favoritos e aparência", innerWidth, () => GetCachedSubmenu("appearance", BuildAppearanceSubmenu));
        var rowPrivacy = CreateSubmenuRow("🛡", "Privacidade e segurança", innerWidth, BuildPrivacySubmenu);

        mainStack.Controls.AddRange(new Control[] { rowEconomy, rowPasswords, rowHistory, rowDownloads, rowAppearance, rowPrivacy });
        mainCard.Controls.Add(mainStack);
        flow.Controls.Add(mainCard);

        // --- SECTION: FERRAMENTAS E AÇÕES ---
        flow.Controls.Add(CreateSectionHeader("Ferramentas e ações", innerWidth));

        // Zoom card
        var zoomCard = new ChromeMenuCard { Width = innerWidth, Padding = new Padding(0, 2, 0, 2) };
        var zoomRow = new TableLayoutPanel
        {
            Width = innerWidth - 2,
            Height = 36,
            RowCount = 1,
            ColumnCount = 6,
            Margin = Padding.Empty,
            Padding = new Padding(6, 0, 6, 0)
        };
        zoomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        zoomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        zoomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48));
        zoomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        zoomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 10));
        zoomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));

        var zoomTitle = new Label
        {
            Text = "🔍  Zoom",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9f),
            Padding = new Padding(6, 0, 0, 0),
            UseMnemonic = false
        };
        var btnZoomOut = new ModernPillButton("−") { Dock = DockStyle.Fill, Margin = new Padding(1, 4, 1, 4) };
        modernZoomLabel = new Label
        {
            Text = "100%",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseMnemonic = false
        };
        var btnZoomIn = new ModernPillButton("+") { Dock = DockStyle.Fill, Margin = new Padding(1, 4, 1, 4) };
        var zoomSep = new Label { Text = "|", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
        var btnFullscreen = new ModernPillButton("⛶") { Dock = DockStyle.Fill, Margin = new Padding(1, 4, 1, 4) };

        void AdjustZoom(double delta)
        {
            if (Current?.Ready != true || Current.View is not { } view) return;
            double next = delta == 0 ? 1.0 : view.ZoomFactor + delta;
            SetUserZoom(Current, view, next);
        }

        btnZoomOut.Click += (_, _) => AdjustZoom(-0.1);
        btnZoomIn.Click += (_, _) => AdjustZoom(0.1);
        modernZoomLabel.Click += (_, _) => AdjustZoom(0);
        btnFullscreen.Click += (_, _) => { CloseAllMenus(); ToggleMaximize(); };

        zoomRow.Controls.Add(zoomTitle, 0, 0);
        zoomRow.Controls.Add(btnZoomOut, 1, 0);
        zoomRow.Controls.Add(modernZoomLabel, 2, 0);
        zoomRow.Controls.Add(btnZoomIn, 3, 0);
        zoomRow.Controls.Add(zoomSep, 4, 0);
        zoomRow.Controls.Add(btnFullscreen, 5, 0);
        zoomCard.Controls.Add(zoomRow);
        flow.Controls.Add(zoomCard);

        // Actions card
        var actionsCard = new ChromeMenuCard { Width = innerWidth };
        var actionsStack = CreateCardStack(innerWidth);

        var rowPrint = CreateActionRow("🖨", "Imprimir", "Ctrl+P", innerWidth, () =>
        {
            CloseAllMenus();
            if (Current?.Ready == true) Current.View!.CoreWebView2.ShowPrintUI();
        });
        var rowPip = CreateActionRow("🎬", "Picture-in-Picture", "Alt+P", innerWidth, async () =>
        {
            CloseAllMenus();
            await TogglePictureInPicture();
        });
        var rowMoreTools = CreateSubmenuRow("🛠", "Mais ferramentas", innerWidth, () => GetCachedSubmenu("moreTools", BuildMoreToolsSubmenu));

        actionsStack.Controls.AddRange(new Control[] { rowPrint, rowPip, rowMoreTools });
        actionsCard.Controls.Add(actionsStack);
        flow.Controls.Add(actionsCard);

        // --- FOOTER CARD ---
        var footerCard = new ChromeMenuCard { Width = innerWidth, Margin = Padding.Empty };
        var footerStack = CreateCardStack(innerWidth);
        var rowHelp = CreateSubmenuRow("ℹ", "Ajuda e atualizações", innerWidth, () => GetCachedSubmenu("help", BuildHelpSubmenu));
        var rowExit = CreateActionRow("🚪", "Sair", "", innerWidth, () =>
        {
            CloseAllMenus();
            Close();
        });
        footerStack.Controls.AddRange(new Control[] { rowHelp, rowExit });
        footerCard.Controls.Add(footerStack);
        flow.Controls.Add(footerCard);

        root.Controls.Add(flow);
        flow.PerformLayout();
        int flowH = flow.GetPreferredSize(new Size(innerWidth, 0)).Height;
        int maxHeight = Screen.FromControl(this).WorkingArea.Height - 24;
        if (flowH + root.Padding.Vertical + 4 > maxHeight)
        {
            root.AutoScroll = true;
            root.Height = maxHeight;
        }
        else
        {
            root.AutoScroll = false;
            root.Height = flowH + root.Padding.Vertical + 4;
        }

        modernToolsPopup.ClientSize = root.Size;
        root.Dock = DockStyle.Fill;
        modernToolsPopup.Controls.Add(root);

        menuButton.Click += (_, _) => ShowModernToolsMenu(menuButton);
        ApplyModernMenuTheme(darkMode);
    }

    static Label CreateSectionHeader(string text, int width)
    {
        return new Label
        {
            Text = text,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Width = width,
            Height = 22,
            UseMnemonic = false,
            Margin = new Padding(4, 2, 0, 4)
        };
    }

    static FlowLayoutPanel CreateCardStack(int width)
    {
        return new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Width = width - 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
    }

    ChromeMenuRow CreateSubmenuRow(string icon, string text, int width, Func<Panel> buildSubmenu)
    {
        var row = new ChromeMenuRow(icon, text, hasSubmenu: true) { Width = width - 2 };
        row.OnHoverOpenSubmenu = r => ScheduleSubmenu(r, buildSubmenu);
        row.Click += (_, _) =>
        {
            submenuHoverTimer.Stop();
            pendingSubmenuAction = null;
            if (activeSubmenuRow == row && modernSubPopup != null && modernSubPopup.Visible)
            {
                submenuAnchorPoint = Cursor.Position;
                return;
            }
            OpenSubmenuForRow(row, buildSubmenu);
        };
        return row;
    }

    ChromeMenuRow CreateActionRow(string icon, string text, string shortcut, int width, Action onClick)
    {
        var row = new ChromeMenuRow(icon, text, shortcut) { Width = width - 2 };
        row.OnHoverCloseSubmenu = () => ScheduleCloseSubmenu();
        row.Click += (_, _) => onClick();
        return row;
    }

    bool IsMovingTowardSubmenu(Point current)
    {
        if (modernSubPopup == null || !modernSubPopup.Visible || modernToolsPopup == null) return false;
        var sub = modernSubPopup.Bounds;
        bool onLeft = sub.Right <= modernToolsPopup.Left + 4;
        int edgeX = onLeft ? sub.Right : sub.Left;

        // Only treat as aiming toward submenu when cursor moved horizontally closer to the submenu edge
        if (onLeft ? current.X >= submenuAnchorPoint.X : current.X <= submenuAnchorPoint.X)
            return false;

        var a = submenuAnchorPoint;
        var b = new Point(edgeX, sub.Top - 16);
        var c = new Point(edgeX, sub.Bottom + 16);
        return PointInTriangle(current, a, b, c);
    }

    static bool PointInTriangle(Point p, Point a, Point b, Point c)
    {
        static long Cross(Point u, Point v, Point w) =>
            (long)(u.X - w.X) * (v.Y - w.Y) - (long)(v.X - w.X) * (u.Y - w.Y);

        long d1 = Cross(p, a, b);
        long d2 = Cross(p, b, c);
        long d3 = Cross(p, c, a);
        bool hasNeg = d1 < 0 || d2 < 0 || d3 < 0;
        bool hasPos = d1 > 0 || d2 > 0 || d3 > 0;
        return !(hasNeg && hasPos);
    }

    void ScheduleSubmenu(ChromeMenuRow row, Func<Panel> builder)
    {
        submenuHoverTimer.Stop();
        if (activeSubmenuRow == row && modernSubPopup != null && modernSubPopup.Visible)
        {
            pendingSubmenuAction = null;
            submenuAnchorPoint = Cursor.Position;
            return;
        }

        var cursor = Cursor.Position;
        bool aiming = IsMovingTowardSubmenu(cursor);
        if (!aiming) submenuAnchorPoint = cursor;

        submenuHoverTimer.Interval = aiming ? 320 : 110;
        pendingSubmenuAction = () => OpenSubmenuForRow(row, builder);
        submenuHoverTimer.Start();
    }

    void ScheduleCloseSubmenu()
    {
        submenuHoverTimer.Stop();
        if (modernSubPopup == null || !modernSubPopup.Visible)
        {
            pendingSubmenuAction = null;
            return;
        }

        var cursor = Cursor.Position;
        bool aiming = IsMovingTowardSubmenu(cursor);
        submenuHoverTimer.Interval = aiming ? 320 : 160;
        pendingSubmenuAction = () =>
        {
            if (modernSubPopup != null && modernSubPopup.Visible && !modernSubPopup.Bounds.Contains(Cursor.Position))
            {
                HideSubmenu();
            }
        };
        submenuHoverTimer.Start();
    }

    void OpenSubmenuForRow(ChromeMenuRow row, Func<Panel> builder)
    {
        if (modernSubPopup == null || modernToolsPopup == null || !modernToolsPopup.Visible) return;

        if (activeSubmenuRow != null && activeSubmenuRow != row)
        {
            activeSubmenuRow.SubmenuActive = false;
            activeSubmenuRow.Invalidate();
        }
        activeSubmenuRow = row;
        activeSubmenuRow.SubmenuActive = true;
        activeSubmenuRow.Invalidate();
        submenuAnchorPoint = Cursor.Position;

        var previousSubPanel = modernSubPanel;
        var content = builder();
        modernSubPanel = content;
        UpdateModernMenuValues();
        ApplyThemeToControlTree(content, darkMode);

        modernSubPopup.Controls.Clear();
        if (previousSubPanel != null && previousSubPanel != content && !cachedSubmenus.ContainsValue(previousSubPanel))
        {
            previousSubPanel.Dispose();
        }

        modernSubPopup.ClientSize = content.Size;
        content.Dock = DockStyle.Fill;
        modernSubPopup.Controls.Add(content);

        var rowScreen = row.PointToScreen(Point.Empty);
        var mainBounds = modernToolsPopup.Bounds;
        var area = Screen.FromControl(this).WorkingArea;

        // Open flush to the left of the main menu (like Chrome when menu is on right edge), fallback to right
        int x = mainBounds.Left - content.Width;
        if (x < area.Left + 4)
        {
            x = Math.Min(area.Right - content.Width - 4, mainBounds.Right);
        }
        int y = Math.Clamp(rowScreen.Y - 6, area.Top + 6, Math.Max(area.Top + 6, area.Bottom - content.Height - 6));

        modernSubPopup.Location = new Point(x, y);
        if (!modernSubPopup.Visible) modernSubPopup.Show(this);
    }

    void HideSubmenu()
    {
        submenuHoverTimer.Stop();
        pendingSubmenuAction = null;
        if (activeSubmenuRow != null)
        {
            activeSubmenuRow.SubmenuActive = false;
            activeSubmenuRow.Invalidate();
            activeSubmenuRow = null;
        }
        modernSubPopup?.Hide();
    }

    void CloseAllMenus()
    {
        submenuHoverTimer.Stop();
        outsideMenuClick?.Stop();
        if (menuFilterInstalled && menuMessageFilter != null)
        {
            Application.RemoveMessageFilter(menuMessageFilter);
            menuFilterInstalled = false;
        }
        HideSubmenu();
        modernToolsPopup?.Hide();
    }

    Panel CreateSubmenuContainer(int width)
    {
        return new Panel
        {
            Width = width,
            Padding = new Padding(8, 8, 8, 8),
            BackColor = darkMode ? Color.FromArgb(41, 44, 50) : Color.White
        };
    }

    static Panel CreateSubmenuDivider(int width, bool dark)
    {
        return new Panel
        {
            Width = width,
            Height = 1,
            Tag = "divider",
            BackColor = dark ? Color.FromArgb(58, 63, 72) : Color.FromArgb(226, 232, 240),
            Margin = new Padding(6, 5, 6, 5)
        };
    }

    Panel GetCachedSubmenu(string key, Func<Panel> builder)
    {
        if (!cachedSubmenus.TryGetValue(key, out var panel) || panel.IsDisposed)
        {
            panel = builder();
            cachedSubmenus[key] = panel;
        }
        return panel;
    }

    // ================= SUBMENU 1: ECONOMIA & DESEMPENHO =================
    Panel BuildEconomySubmenu()
    {
        int w = (int)(352 * DeviceDpi / 96f);
        int inner = w - 16;
        var panel = CreateSubmenuContainer(w);
        var stack = CreateCardStack(w - 14);

        rowEconomyToggle = new ChromeMenuRow("", "Ativar modo de economia (suspender)", isToggle: true, isChecked: economy) { Width = inner };
        rowEconomyToggle.Click += (_, _) =>
        {
            economy = !economy;
            rowEconomyToggle.Checked = economy;
            rowEconomyToggle.Invalidate();
            if (!economy)
            {
                foreach (var tab in items.Values)
                    if (tab.Ready) tab.View!.CoreWebView2.Resume();
            }
            UpdateChrome();
        };
        stack.Controls.Add(rowEconomyToggle);

        var timeLbl = new Label { Text = "Tempo de inatividade:", Font = new Font("Segoe UI", 8.25f), AutoSize = true, Margin = new Padding(10, 4, 0, 2), UseMnemonic = false };
        stack.Controls.Add(timeLbl);

        var timeFlow = new FlowLayoutPanel { Width = inner - 16, MaximumSize = new Size(inner - 16, 0), AutoSize = true, WrapContents = true, Margin = new Padding(10, 0, 0, 4) };
        modernTimePills.Clear();
        foreach (var (mins, label) in new[] { (1, "1m"), (3, "3m"), (5, "5m"), (15, "15m"), (30, "30m"), (60, "1h"), (0, "Nunca") })
        {
            var pill = new ModernPillButton(label) { IsActive = mins == sleepMinutes };
            int m = mins;
            pill.Click += (_, _) => { SetSleepMinutes(m); UpdateModernMenuValues(); };
            timeFlow.Controls.Add(pill);
            modernTimePills.Add((pill, mins));
        }
        stack.Controls.Add(timeFlow);

        var prioLbl = new Label { Text = "Prioridade (manter sempre ativas):", Font = new Font("Segoe UI", 8.25f), AutoSize = true, Margin = new Padding(10, 4, 0, 2), UseMnemonic = false };
        stack.Controls.Add(prioLbl);

        var prioFlow = new FlowLayoutPanel { Width = inner - 16, MaximumSize = new Size(inner - 16, 0), AutoSize = true, WrapContents = true, Margin = new Padding(10, 0, 0, 4) };
        modernPriorityPills.Clear();
        foreach (var (count, label) in new[] { (0, "0"), (2, "2"), (3, "3"), (5, "5"), (10, "10") })
        {
            var pill = new ModernPillButton(label) { IsActive = count == browsing.PriorityTabs };
            int c = count;
            pill.Click += (_, _) => { SetPriorityTabs(c); UpdateModernMenuValues(); };
            prioFlow.Controls.Add(pill);
            modernPriorityPills.Add((pill, count));
        }
        modernCustomPriorityPill = new ModernPillButton("Personalizar…");
        modernCustomPriorityPill.Click += (_, _) =>
        {
            CloseAllMenus();
            ShowCustomPriorityDialog();
        };
        prioFlow.Controls.Add(modernCustomPriorityPill);
        stack.Controls.Add(prioFlow);

        rowPinToggle = new ChromeMenuRow("", "Manter esta aba atual ativa", isToggle: true, isChecked: Current?.KeepAwake == true) { Width = inner };
        rowPinToggle.Click += (_, _) =>
        {
            if (Current is { } tab)
            {
                tab.KeepAwake = !tab.KeepAwake;
                rowPinToggle.Checked = tab.KeepAwake;
                rowPinToggle.Invalidate();
            }
        };
        stack.Controls.Add(rowPinToggle);

        rowDeepToggle = new ChromeMenuRow("", "Economia forte (descartar páginas)", isToggle: true, isChecked: deepEconomy) { Width = inner };
        rowDeepToggle.Click += (_, _) =>
        {
            if (!deepEconomy && MessageBox.Show(this,
                "Ativar economia forte? Abas elegíveis serão descartadas depois do prazo configurado, economizando ainda mais memória.",
                "Economia forte", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                return;
            deepEconomy = !deepEconomy;
            rowDeepToggle.Checked = deepEconomy;
            rowDeepToggle.Invalidate();
            UpdateChrome();
        };
        stack.Controls.Add(rowDeepToggle);

        rowAutoMemToggle = new ChromeMenuRow("", "Liberar memória acima de 1,2 GB", isToggle: true, isChecked: automaticMemory) { Width = inner };
        rowAutoMemToggle.Click += (_, _) =>
        {
            automaticMemory = !automaticMemory;
            memoryPressure = false;
            rowAutoMemToggle.Checked = automaticMemory;
            rowAutoMemToggle.Invalidate();
        };
        stack.Controls.Add(rowAutoMemToggle);

        stack.Controls.Add(CreateSubmenuDivider(inner - 12, darkMode));

        var actSuspend = new ChromeMenuRow("💤", "Suspender abas inativas") { Width = inner };
        actSuspend.Click += async (_, _) => { CloseAllMenus(); await SuspendTabs(true); };
        var actUnload = new ChromeMenuRow("🧹", "Liberar abas em 2º plano") { Width = inner };
        actUnload.Click += (_, _) => { CloseAllMenus(); UnloadBackgroundTabs(); };
        var actDiag = new ChromeMenuRow("📊", "Diagnóstico de abas e consumo") { Width = inner };
        actDiag.Click += (_, _) => { CloseAllMenus(); ShowTabDiagnostics(); };

        stack.Controls.AddRange(new Control[] { actSuspend, actUnload, actDiag });
        panel.Controls.Add(stack);
        stack.PerformLayout();
        panel.Height = stack.GetPreferredSize(new Size(w - 14, 0)).Height + panel.Padding.Vertical + 6;
        return panel;
    }

    // ================= SUBMENU 2: SENHAS & IMPORTAÇÃO =================
    Panel BuildPasswordsSubmenu()
    {
        int w = (int)(280 * DeviceDpi / 96f);
        int inner = w - 16;
        var panel = CreateSubmenuContainer(w);
        var stack = CreateCardStack(w - 14);

        var rPass = new ChromeMenuRow("🔑", "Gerenciador de senhas…") { Width = inner };
        rPass.Click += (_, _) => { CloseAllMenus(); ShowPasswords(); };

        var rImport = new ChromeMenuRow("📥", "Importar de outros navegadores…") { Width = inner };
        rImport.Click += (_, _) => { CloseAllMenus(); ShowBrowserImportDialog(); };

        stack.Controls.AddRange(new Control[] { rPass, rImport });
        panel.Controls.Add(stack);
        stack.PerformLayout();
        panel.Height = stack.GetPreferredSize(new Size(w - 14, 0)).Height + panel.Padding.Vertical + 4;
        return panel;
    }

    // ================= SUBMENU 3: HISTÓRICO =================
    Panel BuildHistorySubmenu()
    {
        int w = (int)(310 * DeviceDpi / 96f);
        int inner = w - 16;
        var panel = CreateSubmenuContainer(w);
        var stack = CreateCardStack(w - 14);

        var rShowAll = new ChromeMenuRow("📜", "Ver todo o histórico…", "Ctrl+H") { Width = inner };
        rShowAll.Click += (_, _) => ShowHistoryDialog();
        stack.Controls.Add(rShowAll);

        var rClear = new ChromeMenuRow("🗑", "Limpar histórico de endereços") { Width = inner };
        rClear.Click += (_, _) =>
        {
            ClearAllHistory();
            CloseAllMenus();
        };
        stack.Controls.Add(rClear);

        var recent = browsing.History.Take(8).ToList();
        if (recent.Count > 0)
        {
            stack.Controls.Add(CreateSubmenuDivider(inner - 12, darkMode));
            var hdr = new Label { Text = "Visitados recentemente:", Font = new Font("Segoe UI", 8f, FontStyle.Bold), AutoSize = true, Margin = new Padding(10, 2, 0, 2), UseMnemonic = false };
            stack.Controls.Add(hdr);

            foreach (var url in recent)
            {
                string label = url;
                if (Uri.TryCreate(url, UriKind.Absolute, out var u))
                {
                    label = u.Host + (u.PathAndQuery.Length > 1 ? u.PathAndQuery : "");
                }
                string targetUrl = url;
                var rItem = new ChromeMenuRow("🌐", label) { Width = inner };
                rItem.Click += async (_, _) => { CloseAllMenus(); await AddTab(targetUrl); };
                stack.Controls.Add(rItem);
            }
        }

        panel.Controls.Add(stack);
        stack.PerformLayout();
        panel.Height = stack.GetPreferredSize(new Size(w - 14, 0)).Height + panel.Padding.Vertical + 4;
        return panel;
    }

    // ================= SUBMENU 4: FAVORITOS & APARÊNCIA =================
    Panel BuildAppearanceSubmenu()
    {
        int w = (int)(308 * DeviceDpi / 96f);
        int inner = w - 16;
        var panel = CreateSubmenuContainer(w);
        var stack = CreateCardStack(w - 14);

        var rAddFav = new ChromeMenuRow("⭐", "Adicionar página aos favoritos") { Width = inner };
        rAddFav.Click += (_, _) => { CloseAllMenus(); AddBookmark(); };
        stack.Controls.Add(rAddFav);

        rowBookmarksToggle = new ChromeMenuRow("", "Mostrar barra de favoritos", "Ctrl+Shift+B", isToggle: true, isChecked: browsing.ShowBookmarksBar) { Width = inner };
        rowBookmarksToggle.Click += (_, _) =>
        {
            ToggleBookmarksBar();
            rowBookmarksToggle.Checked = browsing.ShowBookmarksBar;
            rowBookmarksToggle.Invalidate();
        };
        stack.Controls.Add(rowBookmarksToggle);

        rowRestoreTabsToggle = new ChromeMenuRow("", "Restaurar abas ao iniciar", isToggle: true, isChecked: browsing.RestoreTabsOnStartup) { Width = inner };
        rowRestoreTabsToggle.Click += (_, _) =>
        {
            browsing.RestoreTabsOnStartup = !browsing.RestoreTabsOnStartup;
            SaveBrowsingPreferences();
            rowRestoreTabsToggle.Checked = browsing.RestoreTabsOnStartup;
            rowRestoreTabsToggle.Invalidate();
            status.Text = browsing.RestoreTabsOnStartup
                ? "As abas abertas serão salvas e restauradas ao reiniciar."
                : "O VOLT iniciará com uma nova guia.";
        };
        stack.Controls.Add(rowRestoreTabsToggle);

        stack.Controls.Add(CreateSubmenuDivider(inner - 12, darkMode));

        var themeLbl = new Label
        {
            Text = "Tema da janela:",
            Font = new Font("Segoe UI", 8.25f),
            AutoSize = true,
            Margin = new Padding(10, 2, 0, 3),
            UseMnemonic = false
        };
        stack.Controls.Add(themeLbl);

        var themeFlow = new FlowLayoutPanel
        {
            Width = inner - 16,
            MaximumSize = new Size(inner - 16, 0),
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(10, 0, 0, 4)
        };
        modernThemePills.Clear();
        foreach (var (mode, label) in new[] { ("system", "Automático"), ("light", "Claro"), ("dark", "Escuro") })
        {
            var pill = new ModernPillButton(label) { IsActive = themeMode == mode };
            string targetMode = mode;
            pill.Click += (_, _) => SetThemeMode(targetMode);
            themeFlow.Controls.Add(pill);
            modernThemePills.Add((pill, mode));
        }
        stack.Controls.Add(themeFlow);

        panel.Controls.Add(stack);
        stack.PerformLayout();
        panel.Height = stack.GetPreferredSize(new Size(w - 14, 0)).Height + panel.Padding.Vertical + 6;
        return panel;
    }

    // ================= SUBMENU 5: PRIVACIDADE & SEGURANÇA =================
    Panel BuildPrivacySubmenu()
    {
        int w = (int)(325 * DeviceDpi / 96f);
        int inner = w - 16;
        var panel = CreateSubmenuContainer(w);
        var stack = CreateCardStack(w - 14);

        var rowAdBlock = new ChromeMenuRow("", "Bloquear anúncios (AdBlock nativo)", isToggle: true, isChecked: browsing.BlockAds) { Width = inner };
        var rowAntiAdblock = new ChromeMenuRow("", "Ignorar avisos \"Desative o AdBlock\"", isToggle: true, isChecked: browsing.IgnoreAdblockWarnings)
        {
            Width = inner,
            Enabled = browsing.BlockAds
        };

        rowAdBlock.Click += (_, _) =>
        {
            browsing.BlockAds = !browsing.BlockAds;
            SaveBrowsingPreferences();
            rowAdBlock.Checked = browsing.BlockAds;
            rowAdBlock.Invalidate();
            rowAntiAdblock.Enabled = browsing.BlockAds;
            rowAntiAdblock.Invalidate();
            status.Text = browsing.BlockAds
                ? "Bloqueador de anúncios nativo ativado. Recarregue a página para aplicar."
                : "Bloqueador de anúncios desativado.";
        };
        stack.Controls.Add(rowAdBlock);

        rowAntiAdblock.Click += (_, _) =>
        {
            browsing.IgnoreAdblockWarnings = !browsing.IgnoreAdblockWarnings;
            SaveBrowsingPreferences();
            rowAntiAdblock.Checked = browsing.IgnoreAdblockWarnings;
            rowAntiAdblock.Invalidate();
            status.Text = browsing.IgnoreAdblockWarnings
                ? "Avisos para desativar o AdBlock serão ignorados automaticamente."
                : "Detecção de avisos anti-AdBlock desativada.";
        };
        stack.Controls.Add(rowAntiAdblock);

        if (GetSiteKey(Current?.Url) is { } currentHost)
        {
            bool pausedHere = browsing.AdBlockWhitelist.Contains(currentHost);
            var rowSitePause = new ChromeMenuRow("", $"Pausar AdBlock em {currentHost}", isToggle: true, isChecked: pausedHere) { Width = inner };
            rowSitePause.Click += (_, _) =>
            {
                if (browsing.AdBlockWhitelist.Contains(currentHost))
                    browsing.AdBlockWhitelist.Remove(currentHost);
                else
                    browsing.AdBlockWhitelist.Add(currentHost);
                SaveBrowsingPreferences();
                bool nowPaused = browsing.AdBlockWhitelist.Contains(currentHost);
                rowSitePause.Checked = nowPaused;
                rowSitePause.Invalidate();
                status.Text = nowPaused
                    ? $"AdBlock pausado em {currentHost}."
                    : $"AdBlock reativado em {currentHost}.";
                if (Current?.Ready == true) Current.View!.Reload();
            };
            stack.Controls.Add(rowSitePause);
        }

        rowBlockersToggle = new ChromeMenuRow("", "Bloquear rastreadores conhecidos", isToggle: true, isChecked: blockTrackers) { Width = inner };
        rowBlockersToggle.Click += (_, _) =>
        {
            blockTrackers = !blockTrackers;
            rowBlockersToggle.Checked = blockTrackers;
            rowBlockersToggle.Invalidate();
            UpdateChrome();
        };
        stack.Controls.Add(rowBlockersToggle);

        var statsLbl = new Label
        {
            Text = $"Anúncios/rastreadores bloqueados na sessão: {blocked}",
            Font = new Font("Segoe UI", 8f),
            AutoSize = true,
            Margin = new Padding(12, 3, 0, 3),
            UseMnemonic = false
        };
        stack.Controls.Add(statsLbl);

        stack.Controls.Add(CreateSubmenuDivider(inner - 12, darkMode));

        var rShowAll = new ChromeMenuRow("📜", "Ver todo o histórico…", "Ctrl+H") { Width = inner };
        rShowAll.Click += (_, _) => ShowHistoryDialog();
        stack.Controls.Add(rShowAll);

        var rClear = new ChromeMenuRow("🗑", "Limpar histórico de endereços") { Width = inner };
        rClear.Click += (_, _) =>
        {
            ClearAllHistory();
            CloseAllMenus();
        };
        stack.Controls.Add(rClear);

        panel.Controls.Add(stack);
        stack.PerformLayout();
        panel.Height = stack.GetPreferredSize(new Size(w - 14, 0)).Height + panel.Padding.Vertical + 4;
        return panel;
    }

    // ================= SUBMENU 6: MAIS FERRAMENTAS =================
    Panel BuildMoreToolsSubmenu()
    {
        int w = (int)(280 * DeviceDpi / 96f);
        int inner = w - 16;
        var panel = CreateSubmenuContainer(w);
        var stack = CreateCardStack(w - 14);

        var rSidebar = new ChromeMenuRow("➕", "Adicionar atalho à barra lateral…") { Width = inner };
        rSidebar.Click += (_, _) => { CloseAllMenus(); ShowAddSidebarItemDialog(); };

        var rShortcuts = new ChromeMenuRow("⌨", "Atalhos do teclado") { Width = inner };
        rShortcuts.Click += (_, _) =>
        {
            CloseAllMenus();
            MessageBox.Show(this,
                "Atalhos do VOLT:\n\n• Ctrl+T: Nova guia\n• Ctrl+L: Focar barra de endereços\n• Ctrl+Enter: Completar com www.*.com\n• Ctrl+Shift+B: Mostrar/ocultar barra de favoritos\n• Alt+P: Picture-in-Picture (vídeo flutuante)\n• Arrastar aba: Destacar em uma nova janela",
                "Atalhos do teclado", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };

        stack.Controls.AddRange(new Control[] { rSidebar, rShortcuts });
        panel.Controls.Add(stack);
        stack.PerformLayout();
        panel.Height = stack.GetPreferredSize(new Size(w - 14, 0)).Height + panel.Padding.Vertical + 4;
        return panel;
    }

    // ================= SUBMENU 7: AJUDA & ATUALIZAÇÕES =================
    Panel BuildHelpSubmenu()
    {
        int w = (int)(290 * DeviceDpi / 96f);
        int inner = w - 16;
        var panel = CreateSubmenuContainer(w);
        var stack = CreateCardStack(w - 14);

        var verLbl = new Label
        {
            Text = $"VOLT Browser v{UpdateManager.CurrentVersionString}",
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(12, 4, 0, 4),
            UseMnemonic = false
        };
        stack.Controls.Add(verLbl);

        var rUpdate = new ChromeMenuRow("🔍", "Verificar atualizações agora") { Width = inner };
        rUpdate.Click += async (_, _) =>
        {
            CloseAllMenus();
            await CheckAndPromptUpdateAsync();
        };
        stack.Controls.Add(rUpdate);

        var rAbout = new ChromeMenuRow("ℹ", "Sobre o VOLT e desempenho") { Width = inner };
        rAbout.Click += (_, _) =>
        {
            CloseAllMenus();
            MessageBox.Show(this,
                $"VOLT {UpdateManager.CurrentVersionString} • Otimização e Desempenho\n\n• Economia inteligente: suspende abas ociosas sem perder o estado.\n• Zoom persistente: escala personalizada salva por site.\n• PiP flutuante (Alt+P): assista vídeos enquanto navega.\n• Importação integrada: traga favoritos e histórico de outros navegadores.",
                "Sobre o VOLT");
        };
        stack.Controls.Add(rAbout);

        panel.Controls.Add(stack);
        stack.PerformLayout();
        panel.Height = stack.GetPreferredSize(new Size(w - 14, 0)).Height + panel.Padding.Vertical + 4;
        return panel;
    }

    void SetThemeMode(string mode)
    {
        themeMode = mode is "dark" or "light" or "system" ? mode : "system";
        bool targetDark = ResolveThemeDarkMode(themeMode);
        if (targetDark != darkMode)
        {
            ApplyWindowTheme(targetDark);
        }
        UpdateModernMenuValues();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(themeFile)!);
            File.WriteAllText(themeFile, themeMode);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        status.Text = themeMode switch
        {
            "dark" => "Tema escuro ativado manualmente.",
            "light" => "Tema claro ativado manualmente.",
            _ => "Tema automático ativado (acompanha o Windows)."
        };
    }

    void ApplyWindowTheme(bool isDark)
    {
        darkMode = isDark;
        ApplySidebarLogo(darkMode);
        using (var redraw = new ThemeRedraw(this)) BrowserTheme.Apply(this, darkMode);
        addressSuggestions?.ApplyTheme(darkMode);
        ApplyModernMenuTheme(darkMode);
        UpdateSecurityBadge(Current?.Url);
        UpdateModernMenuValues();
        BeginInvoke(new Action(() =>
        {
            if (closing) return;
            var ready = items.Values.FirstOrDefault(t => t.Ready);
            if (ready is not null) SetWebTheme(ready.View!);
            else if (whatsAppView?.CoreWebView2 is not null) SetWebTheme(whatsAppView);
            else if (customSidebarViews.Values.FirstOrDefault(v => v.CoreWebView2 is not null) is { } sv) SetWebTheme(sv);
        }));
    }

    void ShowCustomPriorityDialog()
    {
        using var dialog = new Form
        {
            Text = "Prioridade das abas ativas",
            ClientSize = new(440, 160),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = darkMode ? BrowserTheme.Surface : SystemColors.Control,
            ForeColor = darkMode ? BrowserTheme.Text : SystemColors.ControlText
        };
        BrowserTheme.ApplyTitleBar(dialog, darkMode);
        var label = new Label
        {
            Text = "Manter as primeiras N abas ativas (da esquerda para a direita):\nElas nunca entrarão em modo de economia.",
            AutoSize = false,
            Bounds = new(16, 16, 408, 44),
            ForeColor = dialog.ForeColor,
            UseMnemonic = false
        };
        var countInput = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 100,
            Value = browsing.PriorityTabs,
            Bounds = new(16, 68, 90, 30),
            BackColor = darkMode ? BrowserTheme.Background : Color.White,
            ForeColor = dialog.ForeColor
        };
        var ok = new Button
        {
            Text = "Salvar",
            DialogResult = DialogResult.OK,
            Bounds = new(320, 110, 100, 32),
            BackColor = darkMode ? Color.FromArgb(45, 58, 73) : SystemColors.ButtonFace,
            ForeColor = dialog.ForeColor,
            UseMnemonic = false
        };
        dialog.Controls.AddRange(new Control[] { label, countInput, ok });
        dialog.AcceptButton = ok;
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            SetPriorityTabs((int)countInput.Value);
        }
    }

    async Task CheckAndPromptUpdateAsync()
    {
        status.Text = "Verificando atualizações do VOLT…";
        try
        {
            var info = await UpdateManager.CheckForUpdatesAsync();
            if (!info.HasUpdate)
            {
                status.Text = $"O VOLT já está atualizado (v{info.CurrentVersion}).";
                MessageBox.Show(this, $"Você já está usando a versão mais recente do VOLT (v{info.CurrentVersion}).", "Atualizações do VOLT", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (string.IsNullOrEmpty(info.DownloadUrl) || string.IsNullOrEmpty(info.ExpectedSha256))
            {
                if (MessageBox.Show(this,
                    $"Nova versão disponível: v{info.LatestVersion}!\n\nEsta release não possui hash SHA-256 publicado para instalação automática segura. Deseja abrir a página oficial do GitHub para baixar manualmente?",
                    "Atualização do VOLT", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes
                    && ResourcePolicy.IsHttp(info.ReleaseUrl))
                {
                    await AddTab(info.ReleaseUrl);
                }
                return;
            }

            if (MessageBox.Show(this,
                $"Nova versão disponível: v{info.LatestVersion}!\n\nDeseja baixar e verificar a integridade (SHA-256) da atualização agora?",
                "Atualização do VOLT", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                status.Text = $"Baixando atualização v{info.LatestVersion}…";
                var progress = new Progress<int>(p => status.Text = $"Baixando atualização v{info.LatestVersion}… {p}%");
                string downloaded = await UpdateManager.DownloadUpdateAsync(info, progress);
                if (MessageBox.Show(this,
                    $"Atualização v{info.LatestVersion} baixada e verificada (SHA-256 válido)! Reiniciar o VOLT agora para aplicar?",
                    "Atualização Pronta", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    UpdateManager.ApplyUpdateAndRestart(downloaded);
                }
            }
        }
        catch (Exception ex)
        {
            status.Text = "Não foi possível verificar atualizações.";
            MessageBox.Show(this, "Erro ao verificar atualizações: " + ex.Message, "Atualizações do VOLT");
        }
    }

    void UpdateZoomDisplay()
    {
        if (modernZoomLabel == null) return;
        double z = Current?.Ready == true && Current.View is { } v ? v.ZoomFactor : 1.0;
        modernZoomLabel.Text = $"{Math.Round(z * 100)}%";
    }

    void UpdateModernMenuValues()
    {
        UpdateZoomDisplay();

        if (rowEconomyToggle != null) { rowEconomyToggle.Checked = economy; rowEconomyToggle.Invalidate(); }
        if (rowPinToggle != null) { rowPinToggle.Checked = Current?.KeepAwake == true; rowPinToggle.Invalidate(); }
        if (rowDeepToggle != null) { rowDeepToggle.Checked = deepEconomy; rowDeepToggle.Invalidate(); }
        if (rowAutoMemToggle != null) { rowAutoMemToggle.Checked = automaticMemory; rowAutoMemToggle.Invalidate(); }
        if (rowBlockersToggle != null) { rowBlockersToggle.Checked = blockTrackers; rowBlockersToggle.Invalidate(); }
        if (rowBookmarksToggle != null) { rowBookmarksToggle.Checked = browsing.ShowBookmarksBar; rowBookmarksToggle.Invalidate(); }
        if (rowRestoreTabsToggle != null) { rowRestoreTabsToggle.Checked = browsing.RestoreTabsOnStartup; rowRestoreTabsToggle.Invalidate(); }

        foreach (var (btn, mode) in modernThemePills)
        {
            btn.IsActive = themeMode == mode;
            btn.Invalidate();
        }

        foreach (var (btn, mins) in modernTimePills)
        {
            btn.IsActive = browsing.SleepMinutes == mins;
            btn.Invalidate();
        }

        bool matchedPriority = false;
        foreach (var (btn, count) in modernPriorityPills)
        {
            btn.IsActive = browsing.PriorityTabs == count;
            if (btn.IsActive) matchedPriority = true;
            btn.Invalidate();
        }

        if (modernCustomPriorityPill != null)
        {
            modernCustomPriorityPill.IsActive = !matchedPriority && browsing.PriorityTabs > 0;
            modernCustomPriorityPill.Text = browsing.PriorityTabs > 0 && !matchedPriority
                ? $"Personalizar ({browsing.PriorityTabs})"
                : "Personalizar…";
            modernCustomPriorityPill.Invalidate();
        }
    }

    void ApplyModernMenuTheme(bool isDark)
    {
        if (modernMenuPanel != null) ApplyThemeToControlTree(modernMenuPanel, isDark);
        if (modernSubPanel != null) ApplyThemeToControlTree(modernSubPanel, isDark);
        foreach (var cached in cachedSubmenus.Values)
        {
            if (!cached.IsDisposed && cached != modernSubPanel)
                ApplyThemeToControlTree(cached, isDark);
        }
    }

    static void ApplyThemeToControlTree(Control root, bool isDark)
    {
        Color bg = isDark ? Color.FromArgb(32, 33, 36) : Color.FromArgb(245, 247, 250);
        Color cardBg = isDark ? Color.FromArgb(41, 44, 50) : Color.White;
        Color textPrimary = isDark ? Color.FromArgb(232, 234, 237) : Color.FromArgb(31, 41, 55);
        Color textSec = isDark ? Color.FromArgb(154, 160, 166) : Color.FromArgb(107, 114, 128);

        if (root is ModernMenuScrollContainer)
        {
            root.BackColor = bg;
            root.ForeColor = textPrimary;
        }
        else if (root is Panel && root.Parent is not ChromeMenuCard)
        {
            // Submenu root panel
            root.BackColor = cardBg;
            root.ForeColor = textPrimary;
        }

        void Walk(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is ChromeMenuCard card)
                {
                    card.Dark = isDark;
                    card.Invalidate();
                }
                else if (c is ChromeMenuTileBtn tile)
                {
                    tile.Dark = isDark;
                    tile.Invalidate();
                }
                else if (c is ChromeMenuRow row)
                {
                    row.Dark = isDark;
                    row.Invalidate();
                }
                else if (c is ModernPillButton pill)
                {
                    pill.Dark = isDark;
                    pill.Invalidate();
                }
                else if (c is Label lbl)
                {
                    lbl.ForeColor = lbl.Font.Bold ? textPrimary : textSec;
                }
                else if (c is Panel div && Equals(div.Tag, "divider"))
                {
                    div.BackColor = isDark ? Color.FromArgb(58, 63, 72) : Color.FromArgb(226, 232, 240);
                }

                if (c.HasChildren) Walk(c);
            }
        }

        Walk(root);
        root.Invalidate(true);
    }

    void ShowModernToolsMenu(Button menuButton)
    {
        if (modernToolsPopup == null || modernMenuPanel == null) return;

        if (modernToolsPopup.Visible)
        {
            CloseAllMenus();
            return;
        }

        HideSubmenu();
        UpdateModernMenuValues();
        ApplyModernMenuTheme(darkMode);

        var buttonScreen = menuButton.PointToScreen(Point.Empty);
        var windowRect = RectangleToScreen(ClientRectangle);
        var menuSize = modernMenuPanel.Size;

        int targetX = buttonScreen.X + menuButton.Width - menuSize.Width;
        int targetY = buttonScreen.Y + menuButton.Height + 2;

        targetX = Math.Clamp(targetX, windowRect.Left + 6, Math.Max(windowRect.Left + 6, windowRect.Right - menuSize.Width - 6));
        if (targetY + menuSize.Height > windowRect.Bottom - 6)
        {
            targetY = Math.Max(windowRect.Top + 6, buttonScreen.Y - menuSize.Height - 2);
        }

        modernToolsPopup.Location = new Point(targetX, targetY);
        modernToolsPopup.Show(this);
        outsideMenuClick?.Start();
        if (!menuFilterInstalled && menuMessageFilter != null)
        {
            Application.AddMessageFilter(menuMessageFilter);
            menuFilterInstalled = true;
        }
    }
}
