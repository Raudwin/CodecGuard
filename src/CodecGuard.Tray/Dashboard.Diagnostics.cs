namespace CodecGuard.Tray;

internal sealed partial class Dashboard
{
    private Page diagnosticsOrigin;
    private DiagnosticReport? preview;
    private bool? exportSucceeded;

    private CancellationTokenSource? driverQuery;

    private void ResetPreview()
    {
        driverQuery?.Cancel();
        preview = null;
        exportSucceeded = null;
        if (page != Page.Diagnostics) return;
        if (app.Demo) preview = DiagnosticReport.Capture(app, DriverSnapshot.Simulation);
        else LoadPreview();
    }

    private async void LoadPreview()
    {
        using var request = new CancellationTokenSource();
        driverQuery = request;
        var drivers = await DriverSnapshot.ReadAsync(request.Token);
        if (driverQuery != request) return;
        driverQuery = null;
        if (request.IsCancellationRequested || IsDisposed) return;
        preview = DiagnosticReport.Capture(app, drivers);
        RequestUpdate();
    }

    private void Diagnostics()
    {
        if (width > 740)
        {
            x += (width - 740) / 2;
            width = 740;
        }
        Header("Diagnostics preview", "Back", () => Navigate(diagnosticsOrigin));
        if (preview is not { } report)
        {
            Note("Reading Bluetooth driver versions…");
            return;
        }
        Note("Names, unique IDs and raw logs are excluded. Nothing is uploaded.");
        Columns(() => Command("Refresh preview", () => Navigate(Page.Diagnostics),
                "Replace this preview with a new snapshot of the current session."),
            () => Command("Save as text…", () => SaveDiagnostics(report), "Save exactly the report shown below.", true), 0, 10);
        if (exportSucceeded is bool saved)
            Note(saved ? "Report saved." : "Couldn’t save the report. Choose a writable .txt file.", !saved);

        // Render the exact, frozen export text, including every line of every section.
        foreach (var group in report.Sections)
        {
            string lines = group.Body;
            const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            var font = Fonts.At("Segoe UI", Px(14));
            int height = TextRenderer.MeasureText(lines, font, new Size(Px(width - 32), 0), flags).Height;
            Row(group.ToString(), 47 + (int)Math.Ceiling(height * 96d / DeviceDpi), c =>
            {
                c.Card();
                c.Text(group.Heading, 16, 6, c.W - 32, 24, 15, c.P.Accent, true);
                TextRenderer.DrawText(c.G, lines, font, c.Rect(16, 32, c.W - 32, c.H - 38), c.P.Ink, flags);
            }, gap: 7);
        }
    }

    private void SaveDiagnostics(DiagnosticReport displayed)
    {
        if (displayed != preview) return;
        using var dialog = new SaveFileDialog
        {
            Title = "Save diagnostics report",
            FileName = "CodecGuard-diagnostics.txt",
            DefaultExt = "txt",
            Filter = "Text files (*.txt)|*.txt",
            OverwritePrompt = true,
            AddToRecent = false,
            RestoreDirectory = true
        };
        ExportPreview(() => dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null);
    }

    internal void ExportPreview(Func<string?> choosePath)
    {
        if (preview is not { } report || choosePath() is not { } path || preview != report || IsDisposed) return;
        exportSucceeded = report.TrySave(path);
        RequestUpdate();
    }
}
