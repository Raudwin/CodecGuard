using System.Globalization;

namespace CodecGuard.Tray;

// The popup and inline editor share one lifetime and outside-click handler.
internal sealed class ValuePicker : Panel, IMessageFilter
{
    internal Surface Source { get; }
    private readonly Dashboard owner;
    private readonly int min, max;
    private readonly Action<int> save;
    private TextBox? input;
    private Surface? apply;

    internal ValuePicker(Dashboard owner, Surface source, int[] presets, int defaultValue,
        int min, int max, int current, string unit, Action<int> save)
    {
        this.owner = owner;
        this.min = min;
        this.max = max;
        this.save = save;
        Source = source;
        BackColor = owner.Colors.Card;
        DoubleBuffered = true;
        AccessibleName = source.AccessibleName;
        Size = new Size(Px(190), Px(14 + (presets.Length + 1) * 35 + 8));
        var origin = SourceOrigin();
        Left = Math.Clamp(origin.X + source.Width - Width, 0, Math.Max(0, owner.ClientSize.Width - Width));
        int bottom = origin.Y + source.Height + Px(4);
        Top = bottom + Height <= owner.ClientSize.Height ? bottom : Math.Max(0, origin.Y - Height - Px(4));

        int selected = Array.IndexOf(presets, current);
        if (selected < 0) selected = presets.Length;
        for (int i = 0; i <= presets.Length; i++)
        {
            bool custom = i == presets.Length;
            int value = custom ? current : presets[i];
            bool chosen = selected == i;
            string label = custom ? "Custom" : $"{value}{unit}";
            string detail = custom ? (chosen ? $"{current}{unit}" : "") : value == defaultValue ? "Default" : "";
            var option = new Surface(owner)
            {
                Bounds = new Rectangle(Px(7), Px(7 + i * 35 + (custom ? 8 : 0)), Px(176), Px(34)),
                TabIndex = i
            };
            option.Bind(label + (chosen ? ", selected" : ""), c =>
            {
                if (chosen || c.Hot) c.Box(0, 0, c.W, c.H, 9, chosen ? c.P.Tint : c.P.Background);
                if (chosen) c.Symbol("\uE73E", 4, 4, 26, 13, c.P.Accent);
                c.Text(label, 34, 0, 70, c.H, 14, chosen ? c.P.Accent : c.P.Ink, chosen);
                c.Text(detail, c.W - 67, 0, 63, c.H, 12, c.P.Muted, center: true);
            }, () =>
            {
                if (custom) Edit(current, unit);
                else
                {
                    owner.ClosePicker();
                    if (!chosen) save(value);
                }
            });
            option.AccessibleDescription = detail;
            Controls.Add(option);
        }
        owner.Controls.Add(this);
        BringToFront();
        Application.AddMessageFilter(this);
        Controls[selected].Focus();
    }

    private int Px(int units) => (int)Math.Round(units * owner.DeviceDpi / 96d);
    private Point SourceOrigin() => owner.PointToClient(Source.PointToScreen(Point.Empty));

    private bool ReadValue(out int number) =>
        int.TryParse(input?.Text, NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
        number >= min && number <= max;

    private void Apply()
    {
        if (!ReadValue(out int value))
        {
            input!.Focus();
            input.SelectAll();
            return;
        }
        owner.ClosePicker();
        save(value);
    }

    private void Edit(int current, string unit)
    {
        SuspendLayout();
        while (Controls.Count > 0) Controls[^1].Dispose();
        var origin = SourceOrigin();
        Bounds = new Rectangle(origin.X + Source.Width - Px(214), origin.Y + Px(4), Px(208), Source.Height - Px(8));
        string range = $"{min}–{max}{unit}";
        var hint = new Surface(owner) { Bounds = new Rectangle(0, 0, Px(87), Height) };
        hint.Bind(range, c =>
        {
            bool valid = ReadValue(out _);
            c.Text(range, 0, 0, c.W, c.H, 13, valid ? c.P.Muted : c.P.Warning, true, true);
        }, null);
        input = new TextBox
        {
            AccessibleName = $"Custom {Source.AccessibleName?.Split(',')[0]}",
            AccessibleDescription = $"Whole number in the range {range}. Enter to apply, Escape to cancel.",
            BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center,
            BackColor = owner.Colors.Background, ForeColor = owner.Colors.Ink,
            Font = owner.Fonts.At("Segoe UI Semibold", Px(15)),
            Text = current.ToString(CultureInfo.InvariantCulture), TabIndex = 0,
            Width = Px(58), Left = Px(94)
        };
        input.Top = (Height - input.PreferredHeight) / 2;
        apply = new Surface(owner) { Bounds = new Rectangle(Px(166), Px(2), Px(38), Height - Px(4)), TabIndex = 1 };
        apply.Bind("Apply", c =>
        {
            bool valid = ReadValue(out _);
            c.Box(0, 0, c.W, c.H, 9, valid ? c.P.Accent : c.P.Background, c.Hot ? c.P.Ink : null);
            c.Symbol("\uE73E", (c.W - 26) / 2, (c.H - 26) / 2, 26, 14, valid ? c.P.Background : c.P.Muted);
        }, Apply);
        input.TextChanged += (_, _) =>
        {
            apply.Enabled = ReadValue(out _);
            Invalidate(true);
        };
        Controls.AddRange([hint, input, apply]);
        ResumeLayout(true);
        Invalidate();
        input.Focus();
        input.SelectAll();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = owner.Colors;
        if (input != null)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var canvas = new Canvas(e.Graphics, ClientSize, DeviceDpi / 96f, owner.Fonts, p, false);
            canvas.Box(87, 2, 72, canvas.H - 4, 8, p.Background, ReadValue(out _) ? p.Accent : p.Warning);
            return;
        }
        using var pen = new Pen(p.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        e.Graphics.DrawLine(pen, Px(11), Height - Px(46), Width - Px(11), Height - Px(46));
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
        if (keyData == Keys.Escape) { owner.ClosePicker(); return true; }
        if (input != null)
        {
            if (keyData == Keys.Enter) { Apply(); return true; }
            if (keyData is Keys.Tab or (Keys.Shift | Keys.Tab))
            {
                if (input.Focused && apply!.Enabled) apply.Focus();
                else input.Focus();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        if (keyData is Keys.Tab or (Keys.Shift | Keys.Tab))
        {
            owner.ClosePicker();
            return true;
        }
        int index = Controls.Cast<Control>().FirstOrDefault(c => c.Focused)?.TabIndex ?? 0;
        int next = keyData switch
        {
            Keys.Up => index - 1, Keys.Down => index + 1,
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
