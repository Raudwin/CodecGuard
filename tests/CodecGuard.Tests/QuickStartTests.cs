using CodecGuard.Core;
using CodecGuard.Tray;
using Appearance = CodecGuard.Tray.Appearance;

internal static class QuickStartTests
{
    internal static void Run(Action<bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("CodecGuardGuide-");
        try { Exercise(folder.FullName, check); }
        finally { folder.Delete(true); }
    }

    private static void Exercise(string directory, Action<bool, string> check)
    {
        string bookmark = Path.Combine(directory, "quick-start.json");
        QuickStart Load() => QuickStart.Open(directory);
        check(Load().Pending && !File.Exists(bookmark), "first run is eligible without writing on startup");
        foreach (var name in new[] { "profiles.json", "appearance.txt", "settings.json" })
        {
            string path = Path.Combine(directory, name);
            File.WriteAllText(path, "{}");
            check(!Load().Pending && File.ReadAllText(path) == "{}", $"existing {name} skips onboarding");
            File.Delete(path);
        }

        using var demo = new MonitorContext(true);
        check(!demo.Guide.Pending, "simulation opens directly on the dashboard");
        demo.SetAppearance(Appearance.Dark);
        Dashboard Open()
        {
            var window = new Dashboard(demo, Load())
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-16000, -16000),
                ShowInTaskbar = false
            };
            window.Show();
            return window;
        }
        using var first = Open();
        Dashboard form = first;
        IEnumerable<Surface> Items() => form.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<Surface>());
        bool Has(string prefix) => Items().Any(c => c.AccessibleName!.StartsWith(prefix));
        void Refresh()
        {
            form.RequestUpdate();
            Application.DoEvents();
        }
        void Click(string prefix)
        {
            Items().First(c => c.TabStop && c.AccessibleName!.StartsWith(prefix)).PerformClick();
            Refresh();
        }
        void Snapshot(string name)
        {
            if (Environment.GetEnvironmentVariable("CODECGUARD_PREVIEWS") is not { Length: > 0 } path) return;
            Directory.CreateDirectory(path);
            using var image = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(image, new Rectangle(0, 0, image.Width, image.Height));
            image.Save(Path.Combine(path, "guide-" + name + ".png"));
        }

        check(Has("Step 1") && Has("Demo 1, Connected") && Has("Demo 2, Connected"), "guide offers both headsets");
        Snapshot("find");
        Click("Demo 2, Connected");
        check(Has("Step 2") && Has("Demo 2, AAC") && Load().Resolve(demo.Devices.Values) == demo.Devices[2],
            "guide shows the selected headset's observed codec");
        check(!File.ReadAllText(bookmark).Contains("Demo 2") && !File.ReadAllText(bookmark).Contains("000000000002"),
            "guide progress omits friendly names and raw addresses");
        Snapshot("codec");
        Click("Continue");
        check(Has("Step 3") && Has("Monitor only, selected"), "guide defaults to monitoring only");
        File.WriteAllText(Path.Combine(directory, "profiles.json"), "{}");
        Snapshot("preference");
        first.Close();
        using var resumed = Open();
        form = resumed;
        check(Has("Step 3") && Has("Demo 2, Connected"), "reopen resumes the same device and step");
        var continueTop = Items().Single(c => c.AccessibleName == "Continue").Top;
        Click("Prefer SBC");
        check(Items().Single(c => c.AccessibleName == "Continue").Top == continueTop &&
            !Items().Any(c => c.AccessibleName!.Contains("switch to speakers")),
            "selecting a codec keeps navigation stable and leaves the warning to confirmation");
        check(demo.Devices[2].Preferred == Codec.Sbc && !demo.Devices[2].RecoveryEnabled &&
            demo.Devices[1].Preferred == Codec.Unknown, "choosing a codec only changes that device's preview");
        Click("Continue");
        check(Has("Step 4") && !Has("Reconnect for") && !demo.Recovering, "finish does not request a retry");
        Snapshot("finish");
        Click("Back");
        Click("Continue");
        Click("Finish");
        check(!Load().Pending && !Has("Step 4") && !File.ReadAllText(bookmark).Contains(ProfileStore.DeviceKey(2)),
            "completion suppresses future prompts and clears the device key");
        Click("Settings");
        Click("Quick start");
        check(Has("Step 1") && demo.Devices[2].Preferred == Codec.Sbc, "Settings replays without resetting profiles");
        Click("Demo 2, Connected");
        demo.ApplyInventory([new(1, "Studio", true)]);
        Refresh();
        check(Has("Step 1") && !Has("Step 2") && Has("Studio, Connected"), "removal never transfers the selection");
        Click("Studio, Connected");
        demo.Devices[1].ClearSession();
        Refresh();
        check(Has("Studio, Codec unknown") && !demo.Recovering, "no codec event never triggers a retry");
        Click("Settings");
        Click("Dashboard");
        Click("Resume quick start");
        check(Has("Step 2"), "navigation can resume an unfinished guide");
        demo.ApplyInventory([]);
        demo.SetAppearance(Appearance.Light, TextSmoothing.Grayscale);
        form.ApplyTheme();
        form.Size = form.MinimumSize;
        Refresh();
        check(Has("Step 1") && Has("Skip") && !form.Colors.Dark, "empty inventory at minimum size supports skipping");
        Snapshot("empty");
        Click("Skip");
        check(!Load().Pending && !demo.Recovering, "skip persists without recovery");
        form.Close();
        using var final = Open();
        form = final;
        check(!Has("Step 1") && !Has("Resume quick start"), "skipped guide stays dismissed on restart");
        File.WriteAllText(bookmark, "{broken");
        check(!Load().Pending && File.ReadAllText(bookmark) == "{broken", "unreadable guide data is preserved");
        File.WriteAllText(bookmark, """{"Version":2,"Step":1}""");
        Load().Go(GuideStep.Done);
        check(File.ReadAllText(bookmark) == """{"Version":2,"Step":1}""", "preserve progress from newer versions");
    }
}
