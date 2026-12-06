using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Threading;
using MacKeyMapper.Core;

namespace MacKeyMapper.UI;

/// <summary>
/// Ícone extra na bandeja com a carga da bateria do Magic Keyboard. Desenha a
/// porcentagem (via Bluetooth) ou um raio de "carregando" (no cabo), e atualiza
/// periodicamente. A leitura do HID roda fora da thread de UI.
/// </summary>
public sealed class BatteryTrayIcon : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly NotifyIcon _icon;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Dispatcher _dispatcher;
    private Icon? _currentIcon;
    private bool _busy;

    /// <summary>Usuário pediu para esconder o ícone (menu do próprio ícone).</summary>
    public event Action? HideRequested;
    /// <summary>Usuário pediu para abrir a configuração.</summary>
    public event Action? OpenRequested;

    public BatteryTrayIcon(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;

        var menu = new ContextMenuStrip();
        var miOpen = new ToolStripMenuItem(Loc.T("tray.open"));
        miOpen.Click += (_, _) => OpenRequested?.Invoke();
        menu.Items.Add(miOpen);
        var miHide = new ToolStripMenuItem(Loc.T("tray.hideIcon"));
        miHide.Click += (_, _) => HideRequested?.Invoke();
        menu.Items.Add(miHide);

        _icon = new NotifyIcon
        {
            Text = Loc.T("tray.batteryTitle"),
            Visible = true,
            Icon = SystemIcons.Application,
            ContextMenuStrip = menu,
        };
        _icon.DoubleClick += (_, _) => OpenRequested?.Invoke();

        _timer = new System.Windows.Forms.Timer { Interval = (int)BatteryReader.PollInterval.TotalMilliseconds }; // cabo entra/sai em ~2 s
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();

        Refresh(); // leitura inicial imediata
    }

    /// <summary>Faz uma nova leitura e atualiza o ícone (não bloqueia a UI).</summary>
    public void Refresh()
    {
        if (_busy) return;
        _busy = true;
        Task.Run(() =>
        {
            BatteryStatus s;
            try { s = BatteryReader.Read(); } catch { s = BatteryStatus.None; }
            try { _dispatcher.BeginInvoke(() => Apply(s)); }
            catch { /* app encerrando */ }
        });
    }

    private BatteryStatus? _last;

    private void Apply(BatteryStatus s)
    {
        _busy = false;
        if (_last == s && _currentIcon != null) return; // nada mudou: não redesenha
        _last = s;
        try
        {
            _icon.Text = Trim(Tooltip(s));
            var newIcon = Render(s);
            _icon.Icon = newIcon;
            if (_currentIcon != null) { var old = _currentIcon.Handle; _currentIcon.Dispose(); DestroyIcon(old); }
            _currentIcon = newIcon;
        }
        catch { /* ignora falhas de desenho */ }
    }

    private static string Tooltip(BatteryStatus s)
    {
        if (!s.Present) return Loc.T("win.battery.none");
        if (s.Percent is int p)
            return !s.Charging ? Loc.T("win.battery.pct", p)
                : p >= 100 ? Loc.T("win.battery.full", p) : Loc.T("win.battery.charging.pct", p);
        return s.Charging ? Loc.T("win.battery.charging") : Loc.T("win.battery.unavailable");
    }

    // NotifyIcon.Text aceita no máximo 63 caracteres.
    private static string Trim(string t) => t.Length <= 63 ? t : t.Substring(0, 63);

    private static Icon Render(BatteryStatus s)
    {
        using var bmp = RenderBitmap(s);
        return Icon.FromHandle(bmp.GetHicon());
    }

    /// <summary>Desenha o ícone (32×32, fundo transparente). Exposto para pré-visualização.</summary>
    public static Bitmap RenderBitmap(BatteryStatus s)
    {
        const int size = 32;
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.Clear(Color.Transparent);

        // Teclado que "enche" da esquerda para a direita conforme a carga; a parte
        // vazia fica escura. Cor por nível (verde/âmbar/vermelho) e raio ao carregar.
        float m = size * 0.08f;
        var body = new RectangleF(m, size * 0.26f, size - 2 * m, size * 0.48f);
        float rad = size * 0.11f;
        using var path = Round(body, rad);

        bool hasPct = s.Percent is int;
        float frac = s.Percent is int p ? Math.Clamp(p / 100f, 0f, 1f) : 1f;
        Color col = LevelColor(s.Percent, s.Charging);
        var grey = Color.FromArgb(70, 70, 76);

        // base/sombra
        using (var baseBr = new SolidBrush(Color.FromArgb(70, 60, 60, 65)))
            g.FillPath(baseBr, path);

        var savedClip = g.Clip;
        g.SetClip(path);
        using (var gb = new SolidBrush(grey))
            g.FillRectangle(gb, body);
        if (hasPct || s.Charging)
            using (var cb = new SolidBrush(col))
                g.FillRectangle(cb, body.X, body.Y, body.Width * frac, body.Height);
        g.SetClip(savedClip, CombineMode.Replace);

        // grade de teclas (vincos sutis)
        DrawKeyGrid(g, body, size);

        // contorno
        using (var pen = new Pen(Color.FromArgb(230, 30, 32, 36), size * 0.035f))
            g.DrawPath(pen, path);

        if (s.Charging) DrawBolt(g, size);
        return bmp;
    }

    private static void DrawKeyGrid(Graphics g, RectangleF body, int size)
    {
        const int cols = 6, rows = 3;
        float pad = size * 0.045f;
        float gx = body.X + pad, gy = body.Y + pad;
        float gw = body.Width - 2 * pad, gh = body.Height - 2 * pad;
        float kw = gw / cols, kh = gh / rows;
        float ks = Math.Min(kw, kh) * 0.72f;
        using var b = new SolidBrush(Color.FromArgb(70, 20, 22, 26));
        for (int ry = 0; ry < rows; ry++)
            for (int cx = 0; cx < cols; cx++)
            {
                var kr = new RectangleF(gx + cx * kw + (kw - ks) / 2, gy + ry * kh + (kh - ks) / 2, ks, ks);
                using var kp = Round(kr, ks * 0.25f);
                g.FillPath(b, kp);
            }
    }

    private static Color LevelColor(int? percent, bool charging)
    {
        if (percent is not int p) return Color.FromArgb(90, 200, 120); // sem % (ex.: carregando no cabo)
        if (p <= 15) return Color.FromArgb(235, 70, 70);   // vermelho
        if (p <= 35) return Color.FromArgb(240, 180, 60);  // âmbar
        return Color.FromArgb(70, 200, 110);               // verde
    }

    private static GraphicsPath Round(RectangleF r, float rad)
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

    private static void DrawBolt(Graphics g, int size)
    {
        float s = size;
        var pts = new[] {
            new PointF(s*0.56f, s*0.20f), new PointF(s*0.34f, s*0.54f), new PointF(s*0.48f, s*0.54f),
            new PointF(s*0.42f, s*0.82f), new PointF(s*0.66f, s*0.46f), new PointF(s*0.52f, s*0.46f),
        };
        using var fill = new SolidBrush(Color.FromArgb(255, 225, 40));
        using var outline = new Pen(Color.FromArgb(235, 20, 20, 20), size * 0.03f);
        g.FillPolygon(fill, pts);
        g.DrawPolygon(outline, pts);
    }

    public void Dispose()
    {
        try { _timer.Stop(); _timer.Dispose(); } catch { }
        try { _icon.Visible = false; _icon.Dispose(); } catch { }
        try { if (_currentIcon != null) { var h = _currentIcon.Handle; _currentIcon.Dispose(); DestroyIcon(h); } } catch { }
    }
}
