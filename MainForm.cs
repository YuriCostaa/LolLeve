using System.Diagnostics;
using LolLeve.Data;
using LolLeve.Lcu;
using LolLeve.Ui;
using Microsoft.Win32;

namespace LolLeve;

public sealed class MainForm : Form
{
    readonly Config cfg = Config.Load();
    readonly DataDragon dd = new();
    readonly StatsStore store = StatsStore.Load();
    readonly LcuClient lcu = new();
    readonly IconCache icons = new();
    readonly RiotApi api;
    readonly ClientWatcher watcher;
    readonly Collector collector;
    readonly CancellationTokenSource cts = new();
    readonly System.Windows.Forms.Timer uiTimer = new() { Interval = 1000 };

    readonly NotifyIcon tray;
    readonly StatusPill pill = new();
    readonly BuildView buildView;
    readonly ComboBox champBox = new();
    readonly ComboBox posBox = new();
    readonly Label lblMatches = new() { AutoSize = false, BackColor = Color.Transparent };
    readonly Label lblMatchesSub = new() { AutoSize = false, BackColor = Color.Transparent };
    readonly Label lblKey = new() { AutoSize = false, BackColor = Color.Transparent };
    readonly Label lblRegions = new() { AutoSize = false, BackColor = Color.Transparent };
    readonly Label lblFooter = new() { AutoSize = false, BackColor = Color.Transparent };

    readonly bool startHidden;
    bool exiting, trayTipShown, champListLoaded;
    Build? shownWatcherBuild;
    string shownWatcherMsg = "";

    static readonly string[] PosKeys = { "", "TOP", "JUNGLE", "MIDDLE", "BOTTOM", "UTILITY" };

    public MainForm(bool startHidden)
    {
        this.startHidden = startHidden;
        api = new RiotApi(() => cfg.ApiKey);
        watcher = new ClientWatcher(lcu, cfg, store, dd);
        collector = new Collector(cfg, store, dd, api);
        buildView = new BuildView(dd, icons);

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "LolLeve";
        Icon = Theme.AppIcon;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);
        ClientSize = new Size(640, 788);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        // ---- cabecalho ----
        var title = new Label { Text = "LolLeve", Font = new Font("Segoe UI", 20f, FontStyle.Bold), ForeColor = Theme.Gold, AutoSize = true, BackColor = Color.Transparent };
        title.Location = new Point(16, 8);
        var subtitle = new Label { Text = "builds do high elo  •  API oficial da Riot", ForeColor = Theme.Muted, AutoSize = true, BackColor = Color.Transparent };
        subtitle.Location = new Point(132, 22);
        pill.SetBounds(380, 14, 244, 30);
        Controls.AddRange(new Control[] { title, subtitle, pill });

        // ---- build ----
        var cardBuild = AddCard("Build", 16, 60, 608, 540);
        StyleCombo(champBox, editable: true);
        champBox.SetBounds(276, 7, 180, 24);
        champBox.SelectionChangeCommitted += (_, _) => ShowManualBuild();
        champBox.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) ShowManualBuild(); };
        StyleCombo(posBox, editable: false);
        posBox.Items.AddRange(new object[] { "Rota mais jogada", "Topo", "Selva", "Meio", "Atirador", "Suporte" });
        posBox.SelectedIndex = 0;
        posBox.SetBounds(464, 7, 130, 24);
        posBox.SelectionChangeCommitted += (_, _) => ShowManualBuild();
        buildView.SetBounds(16, 44, 576, 486);
        cardBuild.Controls.AddRange(new Control[] { champBox, posBox, buildView });

        // ---- automacao ----
        var cardAuto = AddCard("Automação", 16, 608, 296, 152);
        int y = 34;
        void T(string text, bool v, Action<bool> set)
        {
            var t = new Toggle { Text = text, Checked = v };
            t.CheckedChanged += (_, _) => { set(t.Checked); cfg.Save(); };
            t.SetBounds(14, y, 270, 22);
            cardAuto.Controls.Add(t);
            y += 23;
        }
        T("Aceitar partida sozinho", cfg.AutoAccept, v => cfg.AutoAccept = v);
        T("Importar runas", cfg.ImportRunes, v => cfg.ImportRunes = v);
        T("Importar feitiços", cfg.ImportSpells, v => cfg.ImportSpells = v);
        T("Importar build de itens", cfg.ImportItems, v => cfg.ImportItems = v);
        T("Abrir com o Windows (minimizado)", cfg.StartWithWindows, v => { cfg.StartWithWindows = v; ApplyAutostart(); });

        // ---- coleta ----
        var cardData = AddCard("Coleta high elo", 328, 608, 296, 152);
        lblMatches.Font = new Font("Segoe UI", 20f, FontStyle.Bold);
        lblMatches.ForeColor = Theme.GoldLight;
        lblMatches.SetBounds(12, 28, 270, 36);
        lblMatchesSub.ForeColor = Theme.Text;
        lblMatchesSub.SetBounds(14, 64, 270, 18);
        lblKey.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        lblKey.SetBounds(14, 84, 270, 18);
        lblRegions.ForeColor = Theme.Muted;
        lblRegions.Font = new Font("Segoe UI", 8f);
        lblRegions.SetBounds(14, 102, 270, 16);
        var btnKey = new GoldButton { Text = "Chave da API" };
        btnKey.SetBounds(14, 120, 110, 26);
        btnKey.Click += (_, _) => AskKey();
        var regions = new FlowLayoutPanel { BackColor = Color.Transparent, WrapContents = false };
        regions.SetBounds(130, 122, 160, 24);
        foreach (var (platform, label) in Collector.Supported)
        {
            var p = platform;
            var t = new Toggle { Text = label, Checked = cfg.Regions.Contains(p), Width = label.Length > 2 ? 78 : 70, Height = 22, Margin = new Padding(0) };
            t.CheckedChanged += (_, _) => { cfg.Regions.Remove(p); if (t.Checked) cfg.Regions.Add(p); cfg.Save(); };
            regions.Controls.Add(t);
        }
        regions.Visible = false; // regioes ficam no menu da bandeja pra nao poluir; BR+KR+EUW ja e o ideal
        cardData.Controls.AddRange(new Control[] { lblMatches, lblMatchesSub, lblKey, lblRegions, btnKey });

        // ---- rodape ----
        lblFooter.ForeColor = Theme.Muted;
        lblFooter.Font = new Font("Segoe UI", 8.5f);
        lblFooter.SetBounds(16, 766, 520, 18);
        lblFooter.AutoEllipsis = true;
        var logLink = new LinkLabel { Text = "ver log", AutoSize = true, LinkColor = Theme.Gold, ActiveLinkColor = Theme.GoldLight, BackColor = Color.Transparent };
        logLink.Location = new Point(574, 766);
        logLink.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo("notepad.exe", Path.Combine(Config.Dir, "log.txt")));
        Controls.AddRange(new Control[] { lblFooter, logLink });
        ResumeLayout(true);

        // ---- bandeja ----
        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir LolLeve", null, (_, _) => ShowWindow());
        menu.Items.Add("Chave da API...", null, (_, _) => { ShowWindow(); AskKey(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => ExitApp());
        tray = new NotifyIcon { Icon = Theme.AppIcon, Text = "LolLeve", Visible = true, ContextMenuStrip = menu };
        tray.DoubleClick += (_, _) => ShowWindow();

        HandleCreated += (_, _) => Theme.DarkTitleBar(this);
        uiTimer.Tick += (_, _) => RefreshUi();
        Shown += (_, _) => { if (Program.Demo) return; if (startHidden) Hide(); StartWorkers(); };
        FormClosing += OnFormClosing;
        if (Program.Demo) tray.Visible = false; else ApplyAutostart();
    }

    Card AddCard(string title, int x, int y, int w, int h)
    {
        var c = new Card { Title = title };
        c.SetBounds(x, y, w, h);
        Controls.Add(c);
        return c;
    }

    static void StyleCombo(ComboBox c, bool editable)
    {
        c.FlatStyle = FlatStyle.Flat;
        c.BackColor = Theme.Input;
        c.ForeColor = Theme.GoldLight;
        c.DropDownStyle = editable ? ComboBoxStyle.DropDown : ComboBoxStyle.DropDownList;
        if (editable)
        {
            c.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            c.AutoCompleteSource = AutoCompleteSource.ListItems;
        }
        c.MaxDropDownItems = 15;
    }

    void StartWorkers()
    {
        _ = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    await dd.LoadAsync();
                    Log.Write($"Dados do jogo carregados (versão {dd.Version}).");
                    break;
                }
                catch (Exception ex)
                {
                    Log.Write("Sem conexão com a Riot, tentando de novo em 30s: " + ex.Message);
                    try { await Task.Delay(30_000, cts.Token); } catch { break; }
                }
            }
        });
        watcher.Start(cts.Token);
        collector.Start(cts.Token);
        uiTimer.Start();
        RefreshUi();
        if (string.IsNullOrEmpty(cfg.ApiKey))
            Log.Write("Falta a chave da API da Riot: clique em \"Chave da API\".");
    }

    void RefreshUi()
    {
        // status do cliente
        var st = watcher.Status;
        Color dot = st.Contains("fechado") ? Theme.Muted
                  : st.Contains("seleção") || st.Contains("encontrada") ? Theme.Gold
                  : st.Contains("jogo") ? Theme.Blue : Theme.Green;
        pill.Set(st.Replace("Cliente conectado  •  ", "LoL: "), dot);

        // lista de campeoes pra busca
        if (!champListLoaded && dd.Loaded)
        {
            champBox.Items.AddRange(dd.ChampionList().Select(c => (object)new ChampItem(c.Id, c.Name)).ToArray());
            champListLoaded = true;
        }

        // build vinda da selecao de campeoes
        var wb = watcher.LastBuild;
        if (wb != null && !ReferenceEquals(wb, shownWatcherBuild))
        {
            shownWatcherBuild = wb;
            buildView.Build = wb;
        }
        var msg = watcher.Message;
        if (msg != "" && msg != shownWatcherMsg)
        {
            shownWatcherMsg = msg;
            if (wb == null || !ReferenceEquals(wb, buildView.Build)) buildView.ShowMessage(msg);
        }

        // coleta
        var (patch, matches) = store.Summary();
        lblMatches.Text = matches.ToString("N0").Replace(',', '.');
        lblMatchesSub.Text = $"partidas analisadas  •  patch {patch}  (+{collector.Processed} agora)";
        if (string.IsNullOrEmpty(cfg.ApiKey)) { lblKey.Text = "● Falta a chave da API"; lblKey.ForeColor = Theme.Gold; }
        else if (api.KeyRejected) { lblKey.Text = "● Chave vencida — clique em Chave da API"; lblKey.ForeColor = Theme.Red; }
        else { lblKey.Text = "● Chave OK — coletando"; lblKey.ForeColor = Theme.Green; }
        lblRegions.Text = collector.StatusText;

        // rodape = ultima linha do log
        string? last = null;
        while (Log.Pending.TryDequeue(out var line)) last = line;
        if (last != null) lblFooter.Text = last;

        var tip = "LolLeve — " + st;
        tray.Text = tip.Length > 120 ? tip[..120] : tip;
    }

    /// <summary>Modo demonstracao (--screenshot): mostra uma build de exemplo.</summary>
    internal async Task LoadDemo(Func<DataDragon, Build?> make)
    {
        await dd.LoadAsync();
        buildView.Build = make(dd);
        RefreshUi();
        pill.Set("LoL: seleção de campeões", Theme.Gold);
        lblMatches.Text = "12.480";
        lblMatchesSub.Text = "partidas analisadas  •  patch 16.23  (+356 agora)";
        lblKey.Text = "● Chave OK — coletando"; lblKey.ForeColor = Theme.Green;
        lblRegions.Text = "BR: coletando   KR: coletando   EUW: coletando";
        lblFooter.Text = "00:41:12    ✓ Build de itens importada (aparece na loja dentro do jogo)";
    }

    sealed record ChampItem(int Id, string Name) { public override string ToString() => Name; }

    void ShowManualBuild()
    {
        ChampItem? champ = champBox.SelectedItem as ChampItem
            ?? champBox.Items.OfType<ChampItem>().FirstOrDefault(c => c.Name.Equals(champBox.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        if (champ == null) return;
        var pos = PosKeys[Math.Max(0, posBox.SelectedIndex)];
        var b = store.GetBuild(champ.Id, pos);
        if (b != null) buildView.Build = b;
        else buildView.ShowMessage($"Ainda não tenho partidas high elo suficientes de {champ.Name}" +
                                   (pos == "" ? "" : $" ({posBox.Text})") + ".\nDeixe o LolLeve aberto coletando.");
    }

    void AskKey()
    {
        string status = string.IsNullOrEmpty(cfg.ApiKey) ? "Nenhuma chave salva ainda."
                      : api.KeyRejected ? "A chave salva foi recusada pela Riot (vencida ou errada)."
                      : "A chave salva está funcionando.";
        using var dlg = new KeyDialog(status);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Key == "") return;
        if (!dlg.Key.StartsWith("RGAPI-"))
        {
            MessageBox.Show(this, "A chave da Riot começa com RGAPI-. Confira se copiou certo.", "LolLeve", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        cfg.ApiKey = dlg.Key;
        cfg.Save();
        api.ResetKey();
        Log.Write("Chave nova salva (criptografada). Testando com a Riot...");
    }

    void ApplyAutostart()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (run == null) return;
            if (cfg.StartWithWindows) run.SetValue("LolLeve", $"\"{Environment.ProcessPath}\" --tray");
            else run.DeleteValue("LolLeve", throwOnMissingValue: false);
        }
        catch (Exception ex) { Log.Write("Não consegui ajustar a inicialização com o Windows: " + ex.Message); }
    }

    void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!exiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!trayTipShown)
            {
                tray.ShowBalloonTip(3000, "O LolLeve continua rodando",
                    "Ele fica aqui perto do relógio aceitando partidas e coletando builds. Botão direito → Sair pra fechar de vez.", ToolTipIcon.Info);
                trayTipShown = true;
            }
        }
    }

    void ExitApp()
    {
        exiting = true;
        cts.Cancel();
        uiTimer.Stop();
        store.Save();
        cfg.Save();
        tray.Visible = false;
        tray.Dispose();
        lcu.Dispose();
        Application.Exit();
    }
}
