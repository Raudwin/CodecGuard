namespace CodecGuard.Tray;

// A dashboard-owned popup lets a second click on the same row toggle it closed.
// The outside-click filter exists only while the picker is open.
internal sealed class ValuePicker : Panel, IMessageFilter
{
    internal Surface Source { get; }
    private readonly int columns;
    private readonly Dashboard owner;

    internal ValuePicker(Dashboard owner, Surface source, int min, int max, int current, string unit, Action<int> save)
    {
        this.owner = owner;
        Source = source;
        BackColor = owner.Colors.Card;
        DoubleBuffered = true;
        AccessibleName = source.AccessibleName;
        int Px(int units) => (int)Math.Round(units * owner.DeviceDpi / 96d);
        columns = Math.Min(max - min + 1, max > 25 ? 6 : 5);
        int rows = (max - min + columns) / columns;
        int step = unit == " min" ? 62 : 54;
        Size = new Size(Px(16 + columns * step), Px(16 + rows * 37));
        var origin = owner.PointToClient(source.PointToScreen(Point.Empty));
        Left = Math.Clamp(origin.X + source.Width - Width, 0, Math.Max(0, owner.ClientSize.Width - Width));
        int bottom = origin.Y + source.Height + Px(4);
        Top = bottom + Height <= owner.ClientSize.Height ? bottom : Math.Max(0, origin.Y - Height - Px(4));

        for (int i = min; i <= max; i++)
        {
            int value = i;
            string label = $"{value}{unit}";
            bool selected = value == current;
            var option = new Surface(owner)
            {
                Bounds = new Rectangle(Px(8 + (i - min) % columns * step), Px(8 + (i - min) / columns * 37),
                    Px(step - 2), Px(35)),
                TabIndex = i - min
            };
            option.Bind(label + (selected ? ", selected" : ""), c =>
            {
                if (selected || c.Hot) c.Box(0, 0, c.W, c.H, 9, selected ? c.P.Tint : c.P.Background);
                c.Text(label, 0, 0, c.W, c.H, 13, selected ? c.P.Accent : c.P.Ink, selected, true);
            }, () =>
            {
                owner.ClosePicker();
                if (!selected) save(value);
            });
            Controls.Add(option);
        }
        owner.Controls.Add(this);
        BringToFront();
        Application.AddMessageFilter(this);
        Controls[current - min].Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var pen = new Pen(owner.Colors.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg is 0x201 or 0x204 or 0x207 or 0xA1 or 0x20A)
        {
            var point = Control.MousePosition;
            if (!ClientRectangle.Contains(PointToClient(point)) &&
                !(m.Msg == 0x201 && Source.ClientRectangle.Contains(Source.PointToClient(point))))
                owner.ClosePicker(false);
        }
        return false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.Escape or Keys.Tab or (Keys.Shift | Keys.Tab))
        {
            owner.ClosePicker();
            return true;
        }
        int index = Controls.Cast<Control>().FirstOrDefault(c => c.Focused)?.TabIndex ?? 0;
        int next = keyData switch
        {
            Keys.Up => index - columns, Keys.Down => index + columns,
            Keys.Left => index - 1, Keys.Right => index + 1,
            Keys.Home => 0, Keys.End => Controls.Count - 1,
            _ => -1
        };
        if (next >= 0 && next < Controls.Count) return Controls[next].Focus();
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Application.RemoveMessageFilter(this);
        base.Dispose(disposing);
    }
}
