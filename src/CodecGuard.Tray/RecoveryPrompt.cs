using CodecGuard.Core;

namespace CodecGuard.Tray;

internal sealed class RecoveryPrompt : Form, IStyledWindow
{
    public Palette Colors { get; }
    public WindowFonts Fonts { get; } = new();

    internal RecoveryPrompt(string deviceName, Codec target, Preferences settings, Palette palette)
    {
        Colors = palette;
        Text = "Automatic recovery";
        Icon = AppMark.Icon;
        BackColor = palette.Background;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(452, 319);
        string codec = target.Label();
        string attempts = settings.Attempts == 1 ? "one attempt" : $"up to {settings.Attempts} attempts";

        var message = new Surface(this) { Bounds = new Rectangle(20, 14, 412, 233) };
        string description = CodecCatalog.Experimental && target is not (Codec.Sbc or Codec.Aac)
            ? $"Experimental {codec} target ({attempts}). A reconnect cannot force this codec. Windows may never select it."
            : $"If Windows chooses a different codec, CodecGuard will try to reconnect this device using {codec} ({attempts}). Windows chooses the final codec.";
        const string risk = "Playback may stop or switch to speakers. Microphone checks can miss calls.";
        message.Bind($"Enable automatic recovery for {deviceName}? {description} {risk}", c =>
        {
            c.Box(2, 5, 42, 42, 12, c.P.Tint);
            c.Symbol("\uE7F6", 2, 5, 42, 20, c.P.Accent);
            c.Text("Enable automatic recovery?", 58, 0, c.W - 62, 29, 21, c.P.Ink, true);
            c.Text(deviceName, 58, 28, c.W - 62, 23, 14, c.P.Accent, true);
            void Paragraph(string text, int x, int top, int height, Color color) =>
                TextRenderer.DrawText(c.G, text, Fonts.At("Segoe UI", c.Px(14)),
                    c.Rect(x, top, c.W - x - 12, height), color, TextFormatFlags.WordBreak |
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            Paragraph(description, 4, 59, 71, c.P.Ink);
            c.Box(0, 139, c.W, 62, 10, c.P.Card, c.P.Border);
            c.Symbol("\uE7BA", 10, 154, 32, 18, c.P.Warning);
            Paragraph(risk, 49, 140, 60, c.P.Ink);
            c.Text("Saved for this device only.", 4, 207, c.W - 8, 24, 13, c.P.Muted);
        }, null);
        Controls.Add(message);
        Surface Button(string title, int x, int width, DialogResult result)
        {
            bool primary = result == DialogResult.OK;
            var button = new Surface(this) { Bounds = new Rectangle(x, 259, width, 39), DialogResult = result };
            button.Bind(title, c =>
            {
                if (primary) c.Box(0, 0, c.W, c.H, 10, c.P.Accent, c.Hot ? c.P.Ink : c.P.Accent);
                else c.Card();
                c.Text(title, 0, 0, c.W, c.H, 14, primary ? c.P.Background : c.P.Ink, true, true);
            }, () => DialogResult = result);
            Controls.Add(button);
            return button;
        }
        var cancel = Button("Cancel", 20, 201, DialogResult.Cancel);
        Button("Enable recovery", 231, 201, DialogResult.OK);
        CancelButton = cancel;
        ActiveControl = cancel;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Colors.SetCaption(Handle);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Fonts.Dispose();
        base.Dispose(disposing);
    }
}
