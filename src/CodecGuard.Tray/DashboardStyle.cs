using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace CodecGuard.Tray;

internal enum Appearance { System, Light, Dark }
internal enum TextSmoothing { ClearType, Grayscale }

internal static class AppearanceStore
{
    private static readonly string PathName = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "CodecGuard", "appearance.txt");

    // Older builds stored just the theme. A missing second line uses ClearType.
    internal static (Appearance Theme, TextSmoothing Smoothing) Parse(string[] lines)
    {
        var theme = lines.ElementAtOrDefault(0)?.Trim() switch
        {
            "Dark" => Appearance.Dark,
            "Light" => Appearance.Light,
            _ => Appearance.System
        };
        return (theme, lines.ElementAtOrDefault(1)?.Trim() == "Grayscale"
            ? TextSmoothing.Grayscale : TextSmoothing.ClearType);
    }

    public static (Appearance Theme, TextSmoothing Smoothing) Load()
    {
        try { return Parse(File.ReadAllLines(PathName)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return default; }
    }

    public static bool Save(Appearance theme, TextSmoothing smoothing)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
            File.WriteAllLines(PathName, [theme.ToString(), smoothing.ToString()]);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "Could not save appearance", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }
}

internal static class AppMark
{
    // Keep one small process-wide icon for the tray and title bar.
    public static readonly Icon Icon = CreateIcon();

    private static Icon CreateIcon()
    {
        using var bitmap = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new LinearGradientBrush(new Rectangle(0, 0, 64, 64),
                Color.FromArgb(29, 152, 245), Color.FromArgb(61, 58, 206), 60f);
            g.FillPolygon(brush, [new Point(32, 1), new(60, 11), new(59, 36), new(51, 49),
                new(32, 63), new(13, 49), new(5, 36), new(4, 11)]);
            using var pen = new Pen(Color.White, 4) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            int[] heights = [4, 10, 16, 8, 4];
            for (int i = 0; i < heights.Length; i++)
                g.DrawLine(pen, 16 + 8 * i, 30 - heights[i], 16 + 8 * i, 30 + heights[i]);
        }
        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        using var ico = new MemoryStream();
        using var writer = new BinaryWriter(ico);
        writer.Write(new byte[] { 0, 0, 1, 0, 1, 0, 64, 64, 0, 0, 1, 0, 32, 0 });
        writer.Write((int)png.Length);
        writer.Write(22);
        png.WriteTo(ico);
        ico.Position = 0;
        using var icon = new Icon(ico, 64, 64);
        return (Icon)icon.Clone();
    }
}

internal sealed class Palette(bool dark, TextSmoothing smoothing = TextSmoothing.ClearType)
{
    public readonly bool Dark = dark;
    public readonly TextSmoothing Smoothing = smoothing;
    public readonly Color Background = Hex(dark ? 0x202126 : 0xF5F7FB);
    public readonly Color Sidebar = Hex(dark ? 0x191B20 : 0xEDF1F7);
    public readonly Color Card = Hex(dark ? 0x2B2D34 : 0xFFFFFF);
    public readonly Color Border = Hex(dark ? 0x3B3E48 : 0xDFE4ED);
    public readonly Color Ink = Hex(dark ? 0xF5F6FA : 0x182338);
    public readonly Color Muted = Hex(dark ? 0xB4BCCA : 0x55647A);
    public readonly Color Accent = Hex(dark ? 0x90C8FF : 0x125DC3);
    public readonly Color Tint = Hex(dark ? 0x243B5B : 0xDCEAFF);
    public readonly Color Good = Hex(dark ? 0x64DDB7 : 0x087457);
    public readonly Color Warning = Hex(dark ? 0xFFD58D : 0x8B5003);
    public static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

    public static bool IsDark(Appearance mode) => mode == Appearance.Dark ||
        (mode == Appearance.System && Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is 0);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public void SetCaption(IntPtr handle)
    {
        int value = Dark ? 1 : 0;
        DwmSetWindowAttribute(handle, 20, ref value, sizeof(int));
    }

    // Match measurement to the renderer so wrapped help and tooltips don't clip.
    public Size MeasureText(Control owner, string? text, Font font, int width, TextFormatFlags flags)
    {
        if (Smoothing == TextSmoothing.ClearType)
            return TextRenderer.MeasureText(text, font, new Size(width, 0), flags);
        using var graphics = owner.CreateGraphics();
        graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        using var format = StringFormat.GenericTypographic;
        return Size.Ceiling(graphics.MeasureString(text, font, width, format));
    }

    public void DrawText(Graphics g, string? text, Font font, Rectangle rect, Color color, TextFormatFlags flags)
    {
        if (Smoothing == TextSmoothing.ClearType)
        {
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            TextRenderer.DrawText(g, text, font, rect, color, flags);
            return;
        }

        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using var template = StringFormat.GenericTypographic;
        using var format = new StringFormat(template);
        format.FormatFlags &= ~(StringFormatFlags.NoClip | StringFormatFlags.NoWrap);
        if (flags.HasFlag(TextFormatFlags.SingleLine)) format.FormatFlags |= StringFormatFlags.NoWrap;
        if (flags.HasFlag(TextFormatFlags.HorizontalCenter)) format.Alignment = StringAlignment.Center;
        if (flags.HasFlag(TextFormatFlags.VerticalCenter)) format.LineAlignment = StringAlignment.Center;
        if (flags.HasFlag(TextFormatFlags.EndEllipsis)) format.Trimming = StringTrimming.EllipsisCharacter;
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, rect, format);
    }
}

// Logical dimensions are in 96-DPI pixels. Fonts are owned by the open window.
internal sealed class WindowFonts : IDisposable
{
    private readonly Dictionary<(string, int), Font> cache = [];
    public Font At(string family, int pixels)
    {
        if (!cache.TryGetValue((family, pixels), out var font))
            cache[(family, pixels)] = font = new Font(family, pixels, GraphicsUnit.Pixel);
        return font;
    }

    public void Dispose()
    {
        foreach (var font in cache.Values) font.Dispose();
        cache.Clear();
    }
}

internal readonly struct Canvas(Graphics graphics, Size size, float scale, WindowFonts fonts, Palette palette, bool hot)
{
    public readonly Graphics G = graphics;
    public readonly Palette P = palette;
    public readonly bool Hot = hot;
    public readonly int W = (int)Math.Round(size.Width / scale);
    public readonly int H = (int)Math.Round(size.Height / scale);
    public int Px(int units) => (int)Math.Round(units * scale);
    public Rectangle Rect(int x, int y, int w, int h) => new(Px(x), Px(y), Px(w), Px(h));

    public void Text(string text, int x, int y, int width, int height, int fontSize, Color color,
        bool bold = false, bool center = false, string? family = null)
    {
        if (width <= 0) return;
        var font = fonts.At(family ?? (bold ? "Segoe UI Semibold" : "Segoe UI"), Px(fontSize));
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
            (center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left);
        P.DrawText(G, text, font, Rect(x, y, width, height), color, flags);
    }

    public void Symbol(string glyph, int x, int y, int length, int point, Color color) =>
        Text(glyph, x, y, length, length, point, color, center: true, family: "Segoe Fluent Icons");

    public void Box(int x, int y, int w, int h, int r, Color fill, Color? edge = null)
    {
        var rect = Rect(x, y, w, h);
        rect.Width--;
        rect.Height--;
        using var brush = new SolidBrush(fill);
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(rect, new Size(Px(r), Px(r)));
        G.FillPath(brush, path);
        if (edge.HasValue)
        {
            using var pen = new Pen(edge.Value);
            G.DrawPath(pen, path);
        }
    }

    public void Card() => Box(0, 0, W, H, 9, Hot ? P.Tint : P.Card, P.Border);
}

internal interface IStyledWindow
{
    Palette Colors { get; }
    WindowFonts Fonts { get; }
}

internal sealed class Surface : Button
{
    private readonly IStyledWindow owner;
    private Action<Canvas> paint = null!;
    private Action? invoke;
    private bool hot;

    public Surface(IStyledWindow owner)
    {
        this.owner = owner;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        Click += (_, _) => invoke?.Invoke();
    }

    internal void Bind(string label, Action<Canvas> draw, Action? click)
    {
        paint = draw;
        invoke = click;
        AccessibleName = label;
        AccessibleRole = click == null ? AccessibleRole.StaticText : AccessibleRole.PushButton;
        TabStop = click != null;
        SetStyle(ControlStyles.Selectable, TabStop);
        Cursor = TabStop ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? BackColor);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        paint(new Canvas(e.Graphics, ClientSize, DeviceDpi / 96f, owner.Fonts, owner.Colors, hot && TabStop));
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), owner.Colors.Ink, owner.Colors.Card);
    }
}
