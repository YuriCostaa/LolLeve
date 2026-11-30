using System.Drawing.Drawing2D;
using LolLeve.Data;

namespace LolLeve.Ui;

/// <summary>Desenha a build com icones: campeao, runas, feiticos, itens e habilidades.</summary>
sealed class BuildView : Control
{
    readonly DataDragon dd;
    readonly IconCache icons;
    Build? build;
    string emptyText = "Trave um campeão na seleção — ou escolha um acima — e a build aparece aqui.";

    public BuildView(DataDragon dd, IconCache icons)
    {
        this.dd = dd;
        this.icons = icons;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        icons.Loaded += () => { if (IsHandleCreated) BeginInvoke(new Action(() => Invalidate())); };
    }

    public Build? Build
    {
        get => build;
        set { build = value; Invalidate(); }
    }

    public void ShowMessage(string text)
    {
        build = null;
        emptyText = text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g, this);
        float w = Width / Theme.Scale(this);

        if (build == null)
        {
            using var f = Theme.Px(13);
            using var b = new SolidBrush(Theme.Text);
            var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(emptyText, f, b, new RectangleF(20, 0, w - 40, Height / Theme.Scale(this)), fmt);
            return;
        }

        var bd = build;
        using var fTitle = Theme.Px(22, FontStyle.Bold);
        using var fSub = Theme.Px(13);
        using var fLabel = Theme.Px(11, FontStyle.Bold);
        using var fSmall = Theme.Px(11);
        using var fBig = Theme.Px(24, FontStyle.Bold);
        using var gold = new SolidBrush(Theme.Gold);
        using var light = new SolidBrush(Theme.GoldLight);
        using var text = new SolidBrush(Theme.Text);
        using var green = new SolidBrush(Theme.Green);
        var right = new StringFormat { Alignment = StringAlignment.Far };

        // ---- cabecalho ----
        Icon(g, dd.ChampIcon(bd.Champ), 0, 0, 64, round: true);
        g.DrawString(dd.Champ(bd.Champ), fTitle, light, 76, 2);
        g.DrawString($"{DataDragon.PosName(bd.Pos)}   •   {bd.Games:N0} partidas Challenger/GM", fSub, text, 78, 36);
        using (var wrBrush = new SolidBrush(bd.WinRate >= 0.5 ? Theme.Green : Theme.Red))
            g.DrawString(Theme.Pct(bd.WinRate), fBig, wrBrush, w, 4, right);
        g.DrawString("taxa de vitória", fSmall, text, w, 38, right);

        float y = 84;
        Divider(g, y, w);
        y += 12;

        // ---- runas ----
        Label(g, "RUNAS", bd.Runes, y, w, fLabel, fSmall, gold, text);
        y += 20;
        var perks = bd.Perks;
        if (perks.Length == 9)
        {
            Icon(g, dd.PerkIcon(perks[0]), 0, y, 52, round: true, ring: Theme.Gold);
            float x = 62;
            for (int i = 1; i <= 3; i++) { Icon(g, dd.PerkIcon(perks[i]), x, y + 10, 32, round: true); x += 38; }
            x += 14;
            Icon(g, dd.PerkIcon(bd.SubStyle), x, y + 14, 24, round: true);
            x += 30;
            for (int i = 4; i <= 5; i++) { Icon(g, dd.PerkIcon(perks[i]), x, y + 10, 32, round: true); x += 38; }
            x += 12;
            using var fShard = Theme.Px(11);
            for (int i = 6; i <= 8; i++)
                g.DrawString("◆ " + dd.Perk(perks[i]), fShard, text, x, y + 2 + (i - 6) * 16);
        }
        y += 60;

        // ---- feiticos + iniciais ----
        Label(g, "FEITIÇOS", bd.Spells, y, w / 2 - 10, fLabel, fSmall, gold, text);
        Label(g, "ITENS INICIAIS", bd.Start, y, w, fLabel, fSmall, gold, text, x0: w / 2 + 10);
        y += 20;
        float sx = 0;
        foreach (var id in bd.SpellIds) { Icon(g, dd.SpellIcon(id), sx, y, 40); sx += 46; }
        sx = w / 2 + 10;
        foreach (var grp in bd.StartIds.GroupBy(i => i))
        {
            Icon(g, dd.ItemIcon(grp.Key), sx, y, 40);
            if (grp.Count() > 1) Badge(g, grp.Count().ToString(), sx + 28, y + 28);
            sx += 46;
        }
        y += 50;

        // ---- build principal ----
        Label(g, "BUILD PRINCIPAL", bd.Core, y, w, fLabel, fSmall, gold, text);
        y += 20;
        float bx = 0;
        if (bd.BootsId != 0)
        {
            Icon(g, dd.ItemIcon(bd.BootsId), bx, y, 48);
            g.DrawString("botas", fSmall, text, bx + 6, y + 52);
            bx += 66;
        }
        using var fArrow = Theme.Px(22, FontStyle.Bold);
        var core = bd.CoreIds;
        for (int i = 0; i < core.Length; i++)
        {
            Icon(g, dd.ItemIcon(core[i]), bx, y, 48, ring: Theme.Gold);
            Badge(g, (i + 1).ToString(), bx + 36, y + 36);
            bx += 54;
            if (i < core.Length - 1) { g.DrawString("›", fArrow, gold, bx - 2, y + 8); bx += 20; }
        }
        y += 64;

        // ---- situacionais ----
        if (bd.Situational.Count > 0)
        {
            g.DrawString("SITUACIONAIS", fLabel, gold, 0, y);
            g.DrawString("maior vitória primeiro", fSmall, text, w, y, right);
            y += 20;
            float ix = 0;
            foreach (var p in bd.Situational)
            {
                Icon(g, dd.ItemIcon(int.Parse(p.Key)), ix, y, 40);
                var c = new StringFormat { Alignment = StringAlignment.Center };
                using var wb = new SolidBrush(p.Wr >= 0.5 ? Theme.Green : Theme.Text);
                g.DrawString(Theme.Pct(p.Wr), fSmall, wb, new RectangleF(ix - 6, y + 43, 52, 16), c);
                ix += 52;
            }
            y += 60;
        }

        // ---- habilidades ----
        if (bd.Skills != null)
        {
            Label(g, "HABILIDADES", bd.Skills, y, w, fLabel, fSmall, gold, text);
            y += 20;
            float kx = 0;
            var order = bd.Skills.Key.Split('>', StringSplitOptions.TrimEntries);
            for (int i = 0; i < order.Length; i++)
            {
                Key(g, order[i], kx, y, i == 0);
                kx += 36;
                if (i < order.Length - 1) { g.DrawString("›", fArrow, gold, kx - 4, y - 2); kx += 16; }
            }
            if (bd.First3 != null)
                g.DrawString($"começo: {bd.First3.Key}", fSub, text, kx + 16, y + 6);
        }
    }

    void Label(Graphics g, string title, Pick? pick, float y, float w, Font fLabel, Font fSmall, Brush gold, Brush text, float x0 = 0)
    {
        g.DrawString(title, fLabel, gold, x0, y);
        if (pick != null)
            g.DrawString($"{Theme.Pct(pick.Wr)} em {pick.G:N0} jogos", fSmall, text, w, y, new StringFormat { Alignment = StringAlignment.Far });
    }

    void Icon(Graphics g, string? url, float x, float y, float size, bool round = false, Color? ring = null)
    {
        var r = new RectangleF(x, y, size, size);
        using var path = round ? new GraphicsPath() : Theme.Round(r, 5);
        if (round) path.AddEllipse(r);

        using (var bg = new SolidBrush(Theme.Input)) g.FillPath(bg, path);
        var img = icons.Get(url);
        if (img != null)
        {
            var state = g.Save();
            g.SetClip(path);
            g.DrawImage(img, r);
            g.Restore(state);
        }
        using var pen = new Pen(ring ?? Theme.Border, ring != null ? 2 : 1);
        g.DrawPath(pen, path);
    }

    static void Badge(Graphics g, string t, float x, float y)
    {
        using var bg = new SolidBrush(Theme.Bg);
        using var pen = new Pen(Theme.Gold);
        g.FillEllipse(bg, x, y, 16, 16);
        g.DrawEllipse(pen, x, y, 16, 16);
        using var f = Theme.Px(10, FontStyle.Bold);
        using var b = new SolidBrush(Theme.GoldLight);
        g.DrawString(t, f, b, new RectangleF(x, y + 1, 16, 15), new StringFormat { Alignment = StringAlignment.Center });
    }

    static void Key(Graphics g, string letter, float x, float y, bool first)
    {
        var r = new RectangleF(x, y, 30, 30);
        using var path = Theme.Round(r, 5);
        using var bg = new SolidBrush(first ? Theme.Gold : Theme.Input);
        using var pen = new Pen(Theme.Gold);
        g.FillPath(bg, path);
        g.DrawPath(pen, path);
        using var f = Theme.Px(15, FontStyle.Bold);
        using var b = new SolidBrush(first ? Theme.Bg : Theme.GoldLight);
        g.DrawString(letter, f, b, r, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
    }

    static void Divider(Graphics g, float y, float w)
    {
        using var b = new LinearGradientBrush(new PointF(0, y), new PointF(w, y), Theme.Border, Color.FromArgb(0, Theme.Border));
        g.FillRectangle(b, 0, y, w, 1);
    }
}
