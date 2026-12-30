namespace CodecGuard.Tray;

// The page moves as a single panel. No native scroll bars or polling timer.
internal sealed class PageScroll(Dashboard owner, Panel page) : Control
{
    private int grab;
    private bool hot;
    internal int Offset => -page.Top;
    internal int Maximum => Math.Max(0, page.Height - Height);
    private int Thumb => Math.Min(Height, Math.Max(Width * 2, Height * Height / Math.Max(1, page.Height)));
    private int ThumbTop => (int)((long)Offset * (Height - Thumb) / Math.Max(1, Maximum));

    internal void MoveTo(int offset)
    {
        page.Top = -Math.Clamp(offset, 0, Maximum);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = owner.Colors;
        e.Graphics.Clear(p.Background);
        if (Maximum == 0) return;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int w = Math.Max(3, hot || Capture ? Width / 2 : Width / 3);
        using var brush = new SolidBrush(hot || Capture ? p.Accent : Color.FromArgb(150, p.Muted));
        e.Graphics.FillRoundedRectangle(brush, new Rectangle((Width - w) / 2, ThumbTop, w, Thumb), new Size(w, w));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (e.Y < ThumbTop || e.Y >= ThumbTop + Thumb)
        {
            MoveTo(Offset + (e.Y < ThumbTop ? -Height : Height));
            Capture = false;
            return;
        }
        grab = e.Y - ThumbTop;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Capture && e.Button == MouseButtons.Left)
            MoveTo((int)((long)(e.Y - grab) * Maximum / Math.Max(1, Height - Thumb)));
    }

    protected override void OnMouseUp(MouseEventArgs e) { Capture = false; Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); }
}
