using System.Diagnostics;

namespace LolLeve.Ui;

/// <summary>Janelinha pra colar a chave da API da Riot.</summary>
sealed class KeyDialog : Form
{
    readonly TextBox box = new()
    {
        BackColor = Theme.Input, ForeColor = Theme.GoldLight, BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Consolas", 10f), PlaceholderText = "RGAPI-xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx",
    };

    public string Key => box.Text.Trim();

    public KeyDialog(string status)
    {
        Text = "Chave da API da Riot";
        Icon = Theme.AppIcon;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(480, 250);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;

        var info = new Label
        {
            Text = "1. Clique em \"Abrir site da Riot\" e entre com sua conta do LoL.\n" +
                   "2. Marque \"Não sou um robô\" e clique em REGENERATE API KEY.\n" +
                   "3. Copie a chave (começa com RGAPI-) e cole aqui embaixo.\n\n" +
                   "A chave grátis vale 24 h. Quando vencer, o LolLeve avisa — o que já foi coletado fica salvo.",
            ForeColor = Theme.Text, AutoSize = false,
        };
        info.SetBounds(18, 14, 444, 100);
        var st = new Label { Text = status, ForeColor = Theme.Gold, AutoSize = false, Font = new Font(Font, FontStyle.Bold) };
        st.SetBounds(18, 118, 444, 20);
        box.SetBounds(18, 144, 444, 26);

        var site = new GoldButton { Text = "Abrir site da Riot" };
        site.SetBounds(18, 194, 150, 34);
        site.Click += (_, _) => Process.Start(new ProcessStartInfo("https://developer.riotgames.com/") { UseShellExecute = true });
        var ok = new GoldButton { Text = "Salvar", DialogResult = DialogResult.OK, BackColor = Theme.Gold, ForeColor = Theme.Bg };
        ok.SetBounds(312, 194, 70, 34);
        var cancel = new GoldButton { Text = "Cancelar", DialogResult = DialogResult.Cancel };
        cancel.SetBounds(390, 194, 72, 34);

        Controls.AddRange(new Control[] { info, st, box, site, ok, cancel });
        AcceptButton = ok;
        CancelButton = cancel;
        HandleCreated += (_, _) => Theme.DarkTitleBar(this);
    }
}
