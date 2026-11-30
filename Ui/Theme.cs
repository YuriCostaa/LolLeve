using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace LolLeve.Ui;

/// <summary>Cores e pecas visuais no estilo do cliente do LoL (azul-escuro + dourado).</summary>
static class Theme
{
    public static readonly Color Bg = Color.FromArgb(1, 10, 19);
    public static readonly Color Card = Color.FromArgb(10, 20, 40);
    public static readonly Color CardHi = Color.FromArgb(16, 30, 55);
    public static readonly Color Border = Color.FromArgb(70, 55, 20);
    public static readonly Color Gold = Color.FromArgb(200, 170, 110);
    public static readonly Color GoldLight = Color.FromArgb(240, 230, 210);
    public static readonly Color Text = Color.FromArgb(160, 155, 140);
    public static readonly Color Muted = Color.FromArgb(91, 90, 86);
    public static readonly Color Blue = Color.FromArgb(10, 200, 185);
    public static readonly Color Green = Color.FromArgb(80, 200, 120);
    public static readonly Color Red = Color.FromArgb(230, 90, 90);
    public static readonly Color Input = Color.FromArgb(20, 32, 52);

    /// <summary>Fonte em pixels (pra desenhar junto com ScaleTransform de DPI).</summary>
    public static Font Px(float px, FontStyle st = FontStyle.Regular) => new("Segoe UI", px, st, GraphicsUnit.Pixel);

    public static string Pct(double v) => (v * 100).ToString("0.0").Replace('.', ',') + "%";

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Prepare(Graphics g, Control c)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = c.DeviceDpi / 96f;
        g.ScaleTransform(s, s);
    }

    public static float Scale(Control c) => c.DeviceDpi / 96f;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Barra de titulo escura (Windows 11).</summary>
    public static void DarkTitleBar(Form f)
    {
        int on = 1;
        DwmSetWindowAttribute(f.Handle, 20, ref on, 4);
        int caption = ColorTranslator.ToWin32(Bg);
        DwmSetWindowAttribute(f.Handle, 35, ref caption, 4);
        int border = ColorTranslator.ToWin32(Border);
        DwmSetWindowAttribute(f.Handle, 34, ref border, 4);
    }

    static Icon? icon;
    public static Icon AppIcon => icon ??= MakeIcon();

    static Icon MakeIcon()
    {
        var bmp = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var bg = new SolidBrush(Card);
            g.FillEllipse(bg, 3, 3, 58, 58);
            using var pen = new Pen(Gold, 5);
            g.DrawEllipse(pen, 5, 5, 54, 54);
            using var f = new Font("Segoe UI", 34, FontStyle.Bold, GraphicsUnit.Pixel);
            using var gold = new SolidBrush(Gold);
            var sz = g.MeasureString("L", f);
            g.DrawString("L", f, gold, (64 - sz.Width) / 2 + 1, (64 - sz.Height) / 2);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}

/// <summary>Painel com fundo azul, borda dourada e titulo.</summary>
sealed class Card : Panel
{
    public string Title { get; set; } = "";

    public Card()
    {
        DoubleBuffered = true;
        BackColor = Theme.Bg;
        Padding = new Padding(14, 34, 14, 12);
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        Theme.Prepare(g, this);
        float s = Theme.Scale(this);
        var r = new RectangleF(0.5f, 0.5f, Width / s - 1.5f, Height / s - 1.5f);
        using var path = Theme.Round(r, 8);
        using var bg = new LinearGradientBrush(r, Theme.CardHi, Theme.Card, 90f);
        g.FillPath(bg, path);
        using var pen = new Pen(Theme.Border, 1);
        g.DrawPath(pen, path);
        using var f = Theme.Px(11, FontStyle.Bold);
        using var gold = new SolidBrush(Theme.Gold);
        g.DrawString(Title.ToUpperInvariant(), f, gold, 14, 11);
    }
}

/// <summary>Chave liga/desliga desenhada a mao.</summary>
sealed class Toggle : Control
{
    bool on;
    public bool Checked { get => on; set { if (on == value) return; on = value; Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); } }
    public event EventHandler? CheckedChanged;

    public Toggle()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g, this);
        float s = Theme.Scale(this), h = Height / s;
        var track = new RectangleF(0, (h - 18) / 2, 34, 18);
        using (var path = Theme.Round(track, 9))
        using (var b = new SolidBrush(on ? Theme.Blue : Theme.Input))
        using (var pen = new Pen(on ? Theme.Blue : Theme.Border))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        float kx = on ? track.Right - 16 : track.X + 2;
        using (var knob = new SolidBrush(on ? Color.White : Theme.Text))
            g.FillEllipse(knob, kx, track.Y + 2, 14, 14);
        using var f = Theme.Px(13);
        using var tb = new SolidBrush(on ? Theme.GoldLight : Theme.Text);
        var sz = g.MeasureString(Text, f);
        g.DrawString(Text, f, tb, 44, (h - sz.Height) / 2);
    }
}

/// <summary>Botao dourado chapado.</summary>
sealed class GoldButton : Button
{
    public GoldButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderColor = Theme.Gold;
        FlatAppearance.BorderSize = 1;
        FlatAppearance.MouseOverBackColor = Color.FromArgb(40, 200, 170, 110);
        FlatAppearance.MouseDownBackColor = Color.FromArgb(80, 200, 170, 110);
        BackColor = Theme.Card;
        ForeColor = Theme.Gold;
        Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        Cursor = Cursors.Hand;
    }
}

/// <summary>Bolinha colorida + texto de status.</summary>
sealed class StatusPill : Control
{
    public Color Dot { get; set; } = Theme.Muted;

    public StatusPill()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    public void Set(string text, Color dot)
    {
        if (Text == text && Dot == dot) return;
        Text = text; Dot = dot; Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Prepare(g, this);
        float s = Theme.Scale(this), w = Width / s, h = Height / s;
        var r = new RectangleF(0.5f, 0.5f, w - 1, h - 1);
        using (var path = Theme.Round(r, h / 2 - 1))
        using (var b = new SolidBrush(Theme.Card))
        using (var pen = new Pen(Theme.Border))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        using (var glow = new SolidBrush(Color.FromArgb(60, Dot))) g.FillEllipse(glow, 9, h / 2 - 8, 16, 16);
        using (var dot = new SolidBrush(Dot)) g.FillEllipse(dot, 13, h / 2 - 4, 8, 8);
        using var f = Theme.Px(12, FontStyle.Bold);
        using var tb = new SolidBrush(Theme.GoldLight);
        var sz = g.MeasureString(Text, f);
        g.DrawString(Text, f, tb, 30, (h - sz.Height) / 2);
    }
}
