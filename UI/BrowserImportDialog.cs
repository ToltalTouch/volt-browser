namespace Volt;

sealed partial class BrowserWindow
{
    void ShowBrowserImportDialog()
    {
        modernToolsPopup?.Hide();

        using var dialog = new Form
        {
            Text = "Importar de outros navegadores",
            AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new Size(520, 450),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = darkMode ? BrowserTheme.Surface : Color.FromArgb(248, 250, 252),
            ForeColor = darkMode ? BrowserTheme.Text : Color.FromArgb(30, 41, 59),
            Font = new Font("Segoe UI", 9f),
            Padding = new Padding(20, 16, 20, 16)
        };
        BrowserTheme.ApplyTitleBar(dialog, darkMode);

        int contentWidth = 480;

        var headerTitle = new Label
        {
            Text = "Importar favoritos, histórico e dados",
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            ForeColor = darkMode ? Color.FromArgb(56, 189, 248) : Color.FromArgb(2, 132, 199),
            AutoSize = true,
            MaximumSize = new Size(contentWidth, 0),
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 4)
        };

        var headerSubtitle = new Label
        {
            Text = "Importe de navegadores instalados no PC ou conecte sua Conta Google via Google Takeout.",
            ForeColor = darkMode ? Color.FromArgb(165, 180, 200) : Color.FromArgb(100, 116, 139),
            AutoSize = true,
            MaximumSize = new Size(contentWidth, 0),
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 14)
        };

        var comboLabel = new Label
        {
            Text = "Origem dos dados:",
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 6)
        };

        var browserCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 24,
            Width = contentWidth,
            Height = 30,
            BackColor = darkMode ? BrowserTheme.Background : Color.White,
            ForeColor = dialog.ForeColor,
            Margin = new Padding(0, 0, 0, 12)
        };
        browserCombo.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= browserCombo.Items.Count) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            Color bg = sel
                ? (darkMode ? Color.FromArgb(14, 165, 233) : Color.FromArgb(2, 132, 199))
                : (darkMode ? BrowserTheme.Background : Color.White);
            Color fg = sel ? Color.White : dialog.ForeColor;
            using var b = new SolidBrush(bg);
            e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, browserCombo.Items[e.Index]?.ToString() ?? "",
                browserCombo.Font, new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, e.Bounds.Width - 10, e.Bounds.Height),
                fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };

        var detected = BrowserImport.GetDetectedBrowsers();
        int defaultSelectIndex = 0;
        int idx = 0;

        foreach (var b in detected)
        {
            browserCombo.Items.Add(new BrowserComboItem(
                b.Name, b.BookmarkPath, b.HistoryPath, b.HasBookmarks, b.HasHistory,
                ImportSourceKind.BrowserProfile));
            if (b.IsAvailable && defaultSelectIndex == 0) defaultSelectIndex = idx;
            idx++;
        }

        browserCombo.Items.Add(new BrowserComboItem(
            "Arquivo HTML de Favoritos (Chrome, Firefox, Edge, Takeout)…", "", "", true, false,
            ImportSourceKind.HtmlBookmarks));
        browserCombo.Items.Add(new BrowserComboItem(
            "Arquivo JSON de Histórico (Google Takeout - History.json)…", "", "", false, true,
            ImportSourceKind.GoogleTakeoutHistory));
        browserCombo.Items.Add(new BrowserComboItem(
            "Arquivo CSV de Senhas…", "", "", false, false,
            ImportSourceKind.CsvPasswords));

        browserCombo.SelectedIndex = defaultSelectIndex;

        var checkBookmarks = new CheckBox
        {
            Text = "Importar Favoritos / Marcadores para a barra de favoritos",
            Checked = true,
            AutoSize = true,
            Cursor = Cursors.Hand,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 6)
        };

        var checkHistory = new CheckBox
        {
            Text = "Importar Histórico de navegação para sugestões da barra de endereços",
            Checked = true,
            AutoSize = true,
            Cursor = Cursors.Hand,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 6)
        };

        var infoLabel = new Label
        {
            Text = "Os dados importados são salvos localmente no seu VOLT e integrados ao autocompletar.",
            Font = new Font("Segoe UI", 8.25f),
            ForeColor = darkMode ? Color.FromArgb(145, 160, 180) : Color.FromArgb(100, 116, 139),
            AutoSize = true,
            MaximumSize = new Size(contentWidth, 0),
            UseMnemonic = false,
            Margin = new Padding(0, 2, 0, 14)
        };

        void SyncOptionCheckboxes()
        {
            if (browserCombo.SelectedItem is not BrowserComboItem sel) return;
            if (sel.Kind == ImportSourceKind.BrowserProfile)
            {
                checkBookmarks.Enabled = sel.HasBookmarks;
                checkBookmarks.Checked = sel.HasBookmarks;
                checkHistory.Enabled = sel.HasHistory;
                checkHistory.Checked = sel.HasHistory;
            }
            else if (sel.Kind == ImportSourceKind.HtmlBookmarks)
            {
                checkBookmarks.Enabled = true;
                checkBookmarks.Checked = true;
                checkHistory.Enabled = false;
                checkHistory.Checked = false;
            }
            else if (sel.Kind == ImportSourceKind.GoogleTakeoutHistory)
            {
                checkBookmarks.Enabled = false;
                checkBookmarks.Checked = false;
                checkHistory.Enabled = true;
                checkHistory.Checked = true;
            }
            else
            {
                checkBookmarks.Enabled = false;
                checkBookmarks.Checked = false;
                checkHistory.Enabled = false;
                checkHistory.Checked = false;
            }
        }

        browserCombo.SelectedIndexChanged += (_, _) => SyncOptionCheckboxes();
        SyncOptionCheckboxes();

        // --- GOOGLE ACCOUNT / TAKEOUT PANEL ---
        var googleBox = new Panel
        {
            Width = contentWidth,
            Height = 78,
            Padding = new Padding(12, 10, 12, 10),
            BackColor = darkMode ? Color.FromArgb(30, 39, 52) : Color.FromArgb(238, 244, 250),
            Margin = new Padding(0, 0, 0, 14)
        };

        var googleTitle = new Label
        {
            Text = "Importar da Conta Google (Google Chrome na nuvem):",
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            ForeColor = dialog.ForeColor,
            Dock = DockStyle.Top,
            Height = 22,
            UseMnemonic = false
        };

        var btnGoogleLogin = new Button
        {
            Text = "🔐 Entrar com Conta Google (Google Takeout)…",
            Dock = DockStyle.Bottom,
            Height = 32,
            Cursor = Cursors.Hand,
            FlatStyle = FlatStyle.Flat,
            BackColor = darkMode ? Color.FromArgb(45, 58, 73) : Color.White,
            ForeColor = dialog.ForeColor,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            UseMnemonic = false
        };
        btnGoogleLogin.FlatAppearance.BorderColor = darkMode ? Color.FromArgb(65, 82, 104) : Color.FromArgb(203, 213, 225);
        btnGoogleLogin.Click += async (_, _) =>
        {
            dialog.Close();
            await AddTab("https://takeout.google.com/settings/takeout/custom/chrome");
            status.Text = "Faça login na sua Conta Google para exportar seus dados do Chrome (Favoritos HTML e Histórico JSON).";
        };

        googleBox.Controls.Add(btnGoogleLogin);
        googleBox.Controls.Add(googleTitle);

        // --- BOTTOM BUTTONS ---
        var buttonsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 38,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        var btnCancel = new Button
        {
            Text = "Cancelar",
            DialogResult = DialogResult.Cancel,
            Height = 34,
            Width = 96,
            Cursor = Cursors.Hand,
            FlatStyle = FlatStyle.Flat,
            BackColor = darkMode ? Color.FromArgb(45, 58, 73) : SystemColors.ButtonFace,
            ForeColor = dialog.ForeColor,
            Margin = new Padding(8, 0, 0, 0),
            UseMnemonic = false
        };

        var btnImport = new Button
        {
            Text = "Importar",
            Height = 34,
            Width = 110,
            Cursor = Cursors.Hand,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(14, 165, 233),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Margin = Padding.Empty,
            UseMnemonic = false
        };
        btnImport.FlatAppearance.BorderSize = 0;

        btnImport.Click += (_, _) =>
        {
            if (browserCombo.SelectedItem is not BrowserComboItem item) return;

            if (item.Kind == ImportSourceKind.CsvPasswords)
            {
                dialog.Close();
                ShowPasswords();
                return;
            }

            List<BrowserImport.ImportedBookmark> bookmarksToImport = new();
            List<string> historyToImport = new();
            string sourceName = item.Name;

            if (item.Kind == ImportSourceKind.HtmlBookmarks)
            {
                using var fileDlg = new OpenFileDialog
                {
                    Title = "Selecionar arquivo HTML de favoritos",
                    Filter = "Arquivos HTML de favoritos (*.html;*.htm)|*.html;*.htm|Todos os arquivos (*.*)|*.*",
                    CheckFileExists = true
                };
                if (fileDlg.ShowDialog(dialog) != DialogResult.OK) return;

                try
                {
                    string html = File.ReadAllText(fileDlg.FileName);
                    bookmarksToImport = BrowserImport.ParseHtmlBookmarks(html);
                    sourceName = Path.GetFileName(fileDlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(dialog, "Erro ao ler o arquivo HTML: " + ex.Message, "Importação de Favoritos", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }
            else if (item.Kind == ImportSourceKind.GoogleTakeoutHistory)
            {
                using var fileDlg = new OpenFileDialog
                {
                    Title = "Selecionar arquivo JSON de histórico (Google Takeout)",
                    Filter = "Arquivos JSON de histórico (*.json)|*.json|Todos os arquivos (*.*)|*.*",
                    CheckFileExists = true
                };
                if (fileDlg.ShowDialog(dialog) != DialogResult.OK) return;

                try
                {
                    string json = File.ReadAllText(fileDlg.FileName);
                    historyToImport = BrowserImport.ParseGoogleTakeoutHistoryJson(json);
                    sourceName = Path.GetFileName(fileDlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(dialog, "Erro ao ler o arquivo JSON: " + ex.Message, "Importação de Histórico", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }
            else
            {
                if (!item.HasBookmarks && !item.HasHistory)
                {
                    MessageBox.Show(dialog, $"Nenhum perfil do {item.Name} foi encontrado no seu usuário do Windows.", "Navegador não encontrado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (!checkBookmarks.Checked && !checkHistory.Checked)
                {
                    MessageBox.Show(dialog, "Selecione pelo menos uma opção (Favoritos ou Histórico) para importar.", "Importação", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (checkBookmarks.Checked && item.HasBookmarks)
                    bookmarksToImport = BrowserImport.ReadChromiumBookmarks(item.BookmarkPath);

                if (checkHistory.Checked && item.HasHistory)
                    historyToImport = BrowserImport.ReadChromiumHistory(item.HistoryPath);
            }

            if (bookmarksToImport.Count == 0 && historyToImport.Count == 0)
            {
                MessageBox.Show(dialog, $"Nenhum favorito ou histórico encontrado para importar de {sourceName}.", "Importação", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int addedBookmarks = 0;
            if (bookmarksToImport.Count > 0)
            {
                var existingBookmarkUrls = new HashSet<string>(bookmarks.Select(b => b.Url), StringComparer.OrdinalIgnoreCase);
                foreach (var b in bookmarksToImport)
                {
                    if (existingBookmarkUrls.Add(b.Url))
                    {
                        bookmarks.Add(new SavedLink(b.Title, b.Url));
                        addedBookmarks++;
                    }
                }
            }

            int addedHistory = 0;
            if (historyToImport.Count > 0)
            {
                var existingHistoryUrls = new HashSet<string>(browsing.History, StringComparer.OrdinalIgnoreCase);
                var importNow = DateTime.UtcNow;
                foreach (var url in historyToImport)
                {
                    if (SafeSuggestion(url) && existingHistoryUrls.Add(url))
                    {
                        browsing.History.Add(url);
                        browsing.DetailedHistory.Add(new HistoryVisit
                        {
                            Url = url,
                            Title = "",
                            VisitedAtUtc = importNow.AddSeconds(-addedHistory)
                        });
                        addedHistory++;
                        if (browsing.History.Count >= 1000) break;
                    }
                }
            }

            if (addedBookmarks > 0)
            {
                SaveBookmarks();
                RenderBookmarks();
            }
            if (addedHistory > 0)
            {
                SaveBrowsingPreferences();
            }
            if (addedBookmarks > 0 || addedHistory > 0)
            {
                RefreshAddressSuggestions();
                status.Text = $"Importado de {sourceName}: {addedBookmarks} favoritos e {addedHistory} itens de histórico.";
            }

            MessageBox.Show(dialog,
                (addedBookmarks > 0 || addedHistory > 0)
                    ? $"Importação concluída com sucesso!\n\n• Favoritos adicionados: {addedBookmarks}\n• Histórico adicionado: {addedHistory}\n• Total de favoritos no VOLT: {bookmarks.Count}"
                    : $"Todos os itens encontrados em {sourceName} já estavam salvos no seu VOLT.",
                "Importação Concluída",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            dialog.Close();
        };

        buttonsPanel.Controls.Add(btnCancel);
        buttonsPanel.Controls.Add(btnImport);

        var stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        stack.Controls.AddRange(new Control[]
        {
            headerTitle,
            headerSubtitle,
            comboLabel,
            browserCombo,
            checkBookmarks,
            checkHistory,
            infoLabel,
            googleBox
        });

        dialog.Controls.Add(stack);
        dialog.Controls.Add(buttonsPanel);
        dialog.AcceptButton = btnImport;
        dialog.CancelButton = btnCancel;

        dialog.ShowDialog(this);
    }

    enum ImportSourceKind
    {
        BrowserProfile,
        HtmlBookmarks,
        GoogleTakeoutHistory,
        CsvPasswords
    }

    record BrowserComboItem(
        string Name,
        string BookmarkPath,
        string HistoryPath,
        bool HasBookmarks,
        bool HasHistory,
        ImportSourceKind Kind)
    {
        public override string ToString()
        {
            if (Kind != ImportSourceKind.BrowserProfile) return Name;
            return (HasBookmarks || HasHistory) ? $"✓ {Name} (Instalado)" : $"✗ {Name} (Não detectado)";
        }
    }
}
