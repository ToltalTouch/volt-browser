using System.Drawing.Drawing2D;

namespace Volt;

sealed partial class BrowserWindow
{
    enum HistoryPeriodFilter
    {
        Day,
        Week,
        Month,
        All
    }

    void ShowHistoryDialog()
    {
        CloseAllMenus();

        using var dialog = new Form
        {
            Text = "Histórico de navegação — VOLT",
            AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new Size(760, 540),
            MinimumSize = new Size(640, 440),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = darkMode ? BrowserTheme.Surface : Color.FromArgb(248, 250, 252),
            ForeColor = darkMode ? BrowserTheme.Text : Color.FromArgb(30, 41, 59),
            Font = new Font("Segoe UI", 9f),
            Padding = new Padding(18, 14, 18, 14),
            KeyPreview = true
        };
        BrowserTheme.ApplyTitleBar(dialog, darkMode);

        Color cardBg = darkMode ? BrowserTheme.Background : Color.White;
        Color borderCol = darkMode ? Color.FromArgb(56, 63, 74) : Color.FromArgb(215, 223, 232);
        Color mutedCol = darkMode ? Color.FromArgb(148, 163, 184) : Color.FromArgb(100, 116, 139);
        Color accentCol = darkMode ? Color.FromArgb(14, 165, 233) : Color.FromArgb(2, 132, 199);

        // --- TOP HEADER + SEARCH ---
        var topPanel = new Panel { Dock = DockStyle.Top, Height = 78, Margin = Padding.Empty };

        var titleLbl = new Label
        {
            Text = "Histórico de navegação",
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = accentCol,
            AutoSize = true,
            Location = new Point(0, 0),
            UseMnemonic = false
        };

        var countLbl = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = mutedCol,
            AutoSize = true,
            Location = new Point(0, 24),
            UseMnemonic = false
        };

        var searchBox = new TextBox
        {
            PlaceholderText = "Pesquisar no histórico (título ou URL)…",
            Width = 280,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(topPanel.Width - 280, 4),
            BackColor = cardBg,
            ForeColor = dialog.ForeColor,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9.5f)
        };

        // Period filter pills
        var periodFlow = new FlowLayoutPanel
        {
            Location = new Point(0, 44),
            Size = new Size(460, 32),
            Anchor = AnchorStyles.Top | AnchorStyles.Left,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        HistoryPeriodFilter activePeriod = HistoryPeriodFilter.Day;
        var periodPills = new List<(ModernPillButton Btn, HistoryPeriodFilter Filter)>();

        foreach (var (filter, label) in new[]
        {
            (HistoryPeriodFilter.Day, "Hoje (Dia)"),
            (HistoryPeriodFilter.Week, "Semana"),
            (HistoryPeriodFilter.Month, "Mês"),
            (HistoryPeriodFilter.All, "Todo")
        })
        {
            var pill = new ModernPillButton(label)
            {
                Dark = darkMode,
                IsActive = filter == activePeriod,
                Margin = new Padding(0, 0, 6, 0)
            };
            periodPills.Add((pill, filter));
            periodFlow.Controls.Add(pill);
        }

        topPanel.Controls.AddRange(new Control[] { titleLbl, countLbl, searchBox, periodFlow });

        // --- LISTBOX ---
        var listPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(1),
            BackColor = borderCol
        };

        var list = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 46,
            IntegralHeight = false,
            BackColor = cardBg,
            ForeColor = dialog.ForeColor
        };
        listPanel.Controls.Add(list);

        void RenderList()
        {
            string q = searchBox.Text.Trim();
            DateTime nowLocal = DateTime.Now;
            DateTime todayStartUtc = nowLocal.Date.ToUniversalTime();
            DateTime weekStartUtc = DateTime.UtcNow.AddDays(-7);
            DateTime monthStartUtc = DateTime.UtcNow.AddDays(-30);

            var filtered = browsing.DetailedHistory.Where(v =>
            {
                bool inPeriod = activePeriod switch
                {
                    HistoryPeriodFilter.Day => v.VisitedAtUtc >= todayStartUtc,
                    HistoryPeriodFilter.Week => v.VisitedAtUtc >= weekStartUtc,
                    HistoryPeriodFilter.Month => v.VisitedAtUtc >= monthStartUtc,
                    _ => true
                };
                if (!inPeriod) return false;
                if (q.Length == 0) return true;
                return v.Url.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || v.Title.Contains(q, StringComparison.OrdinalIgnoreCase);
            }).ToList();

            list.BeginUpdate();
            list.Items.Clear();
            foreach (var v in filtered) list.Items.Add(v);
            list.EndUpdate();

            countLbl.Text = filtered.Count == 1
                ? "1 item exibido"
                : $"{filtered.Count} itens exibidos";
        }

        foreach (var (pill, filter) in periodPills)
        {
            var targetFilter = filter;
            pill.Click += (_, _) =>
            {
                activePeriod = targetFilter;
                foreach (var (p, f) in periodPills)
                {
                    p.IsActive = f == activePeriod;
                    p.Invalidate();
                }
                RenderList();
            };
        }

        searchBox.TextChanged += (_, _) => RenderList();

        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Color rowBg = selected
                ? (darkMode ? Color.FromArgb(46, 62, 82) : Color.FromArgb(224, 240, 255))
                : cardBg;

            using var bgBrush = new SolidBrush(rowBg);
            e.Graphics.FillRectangle(bgBrush, e.Bounds);

            if (list.Items[e.Index] is not HistoryVisit item) return;

            DateTime localDt = item.VisitedAtUtc.ToLocalTime();
            string dateStr = localDt.Date == DateTime.Today
                ? $"Hoje, {localDt:HH:mm}"
                : localDt.ToString("dd/MM/yyyy HH:mm");

            string displayTitle = !string.IsNullOrWhiteSpace(item.Title)
                ? item.Title
                : (Uri.TryCreate(item.Url, UriKind.Absolute, out var u) ? u.Host : item.Url);

            var dateRect = new Rectangle(e.Bounds.Right - 132, e.Bounds.Top + 6, 120, 20);
            var titleRect = new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + 5, Math.Max(60, e.Bounds.Width - 150), 20);
            var urlRect = new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + 24, Math.Max(60, e.Bounds.Width - 24), 18);

            using var titleFont = new Font("Segoe UI", 9f, FontStyle.Bold);
            using var subFont = new Font("Segoe UI", 8f);
            TextRenderer.DrawText(e.Graphics, displayTitle, titleFont, titleRect, dialog.ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, dateStr, subFont, dateRect, mutedCol,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, item.Url, subFont, urlRect, mutedCol,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            using var sep = new Pen(borderCol, 1);
            e.Graphics.DrawLine(sep, e.Bounds.Left + 10, e.Bounds.Bottom - 1, e.Bounds.Right - 10, e.Bounds.Bottom - 1);
        };

        async void OpenSelected()
        {
            if (list.SelectedItem is not HistoryVisit item) return;
            dialog.Close();
            await AddTab(item.Url);
        }

        list.DoubleClick += (_, _) => OpenSelected();

        // --- BOTTOM BAR: AUTO-DELETE + ACTIONS ---
        var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(0, 10, 0, 0) };

        var autoLbl = new Label
        {
            Text = "Apagar automaticamente:",
            AutoSize = true,
            Location = new Point(0, 16),
            ForeColor = dialog.ForeColor,
            UseMnemonic = false
        };

        var autoCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 22,
            Width = 155,
            Location = new Point(142, 12),
            BackColor = cardBg,
            ForeColor = dialog.ForeColor
        };
        autoCombo.Items.AddRange(new object[]
        {
            "Nunca",
            "A cada 1 semana",
            "A cada 1 mês"
        });
        autoCombo.SelectedIndex = browsing.HistoryAutoDelete switch
        {
            "week" => 1,
            "month" => 2,
            _ => 0
        };
        autoCombo.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= autoCombo.Items.Count) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            Color bg = sel ? accentCol : cardBg;
            Color fg = sel ? Color.White : dialog.ForeColor;
            using var b = new SolidBrush(bg);
            e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, autoCombo.Items[e.Index]?.ToString() ?? "",
                autoCombo.Font, new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, e.Bounds.Width - 10, e.Bounds.Height),
                fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };
        autoCombo.SelectedIndexChanged += (_, _) =>
        {
            browsing.HistoryAutoDelete = autoCombo.SelectedIndex switch
            {
                1 => "week",
                2 => "month",
                _ => "never"
            };
            ApplyHistoryAutoDelete(save: true);
            if (browsing.HistoryAutoDelete == "never") SaveBrowsingPreferences();
            RenderList();
            status.Text = browsing.HistoryAutoDelete switch
            {
                "week" => "Histórico configurado para apagar automaticamente itens com mais de 1 semana.",
                "month" => "Histórico configurado para apagar automaticamente itens com mais de 1 mês.",
                _ => "Limpeza automática de histórico desativada."
            };
        };

        var actionsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        Button MakeDlgBtn(string text, bool primary = false)
        {
            var b = new Button
            {
                Text = text,
                Height = 32,
                AutoSize = true,
                Padding = new Padding(10, 0, 10, 0),
                Cursor = Cursors.Hand,
                FlatStyle = FlatStyle.Flat,
                BackColor = primary ? accentCol : (darkMode ? Color.FromArgb(45, 58, 73) : SystemColors.ButtonFace),
                ForeColor = primary ? Color.White : dialog.ForeColor,
                Margin = new Padding(6, 0, 0, 0),
                UseMnemonic = false
            };
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = borderCol;
            return b;
        }

        var btnClose = MakeDlgBtn("Fechar");
        btnClose.DialogResult = DialogResult.Cancel;

        var btnClearAll = MakeDlgBtn("Limpar tudo");
        btnClearAll.Click += (_, _) =>
        {
            if (MessageBox.Show(dialog, "Apagar todo o histórico de navegação salvo no VOLT?", "Limpar histórico", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                ClearAllHistory();
                RenderList();
            }
        };

        var btnRemove = MakeDlgBtn("Remover");
        btnRemove.Click += (_, _) =>
        {
            if (list.SelectedItem is not HistoryVisit item) return;
            browsing.DetailedHistory.Remove(item);
            SyncHistoryUrlsFromDetailed();
            SaveBrowsingPreferences();
            RefreshAddressSuggestions();
            RenderList();
        };

        var btnOpen = MakeDlgBtn("Abrir guia", primary: true);
        btnOpen.Click += (_, _) => OpenSelected();

        actionsFlow.Controls.AddRange(new Control[] { btnClose, btnOpen, btnRemove, btnClearAll });
        bottomPanel.Controls.AddRange(new Control[] { autoLbl, autoCombo, actionsFlow });

        dialog.Controls.Add(listPanel);
        dialog.Controls.Add(bottomPanel);
        dialog.Controls.Add(topPanel);
        dialog.CancelButton = btnClose;
        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && list.Focused && list.SelectedItem is HistoryVisit)
            {
                e.Handled = true;
                OpenSelected();
            }
        };

        RenderList();
        dialog.ShowDialog(this);
    }
}
