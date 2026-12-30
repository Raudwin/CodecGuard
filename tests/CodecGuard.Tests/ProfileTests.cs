using CodecGuard.Core;
using CodecGuard.Tray;

internal static class ProfileTests
{
    internal static void Run(Action<bool, string> check)
    {
        var temp = Directory.CreateTempSubdirectory("CodecGuardTests-");
        try
        {
            var path = Path.Combine(temp.FullName, "profiles.json");
            var file = Path.Combine(temp.FullName, "settings.json");
            check(!Preferences.Load(file).ExitOnRecovery, "continuous monitoring by default");
            var settings = new Preferences(true, true, 1, 8, 3, 5);
            settings.Save(file);
            check(Preferences.Load(file) == settings, "settings resume after restart");
            File.WriteAllText(file, """{"Attempts":999,"ExitOnRecovery":true}""");
            check(Preferences.Load(file) == new Preferences(), "invalid preferences use safe defaults");
            var granular = new Preferences(Attempts: 5, GraceSeconds: 11, ReconnectSeconds: 12, CooldownMinutes: 29);
            granular.Save(file);
            check(Preferences.Load(file) == granular && !(granular with { Attempts = 6 }).Valid &&
                !(granular with { GraceSeconds = 1 }).Valid && !(granular with { ReconnectSeconds = 16 }).Valid &&
                !(granular with { CooldownMinutes = 31 }).Valid, "granular options persist within bounded ranges");
            var store = new ProfileStore(path);
            const ulong id = 0x000102030405;
            check(!File.Exists(path) && store.Get(id) == Codec.Unknown, "new device defaults to passive");
            using var original = new DeviceMenu("Studio", id, store);
            original.UpdateDevice("Studio", false);
            Choice(original, Codec.Aac).PerformClick();
            original.ConfirmRecovery = () => false;
            original.ToggleRecovery();
            check(!original.RecoveryEnabled, "declining recovery preserves monitor state");
            original.ConfirmRecovery = () => true;
            original.ToggleRecovery();
            check(original.RecoveryEnabled && store.RecoveryEnabled(id), "confirming recovery opts in only the chosen profile");
            original.ToggleRecovery();
            store.Save(2, Codec.Sbc);
            check(!File.ReadAllText(path).Contains("000102030405"), "no raw address stored");
            var restarted = new ProfileStore(path);
            using var renamed = new DeviceMenu("Travel", id, restarted);
            check(Choice(renamed, Codec.Aac).Checked && restarted.Get(2) == Codec.Sbc,
                "distinct preferences survive restart and rename");
            renamed.UpdateDevice("Travel", true);
            var now = DateTimeOffset.Now.AddSeconds(-4);
            var sample = new Negotiation(id, Codec.Aac, 48000, now);
            renamed.Record(sample);
            renamed.UpdateDevice("Headset & mic", true);
            check(renamed.Text == "Headset && mic · Connected · AAC", "rename preserves live negotiation");
            renamed.UpdateDevice("Travel", false);
            check(renamed.Text == "Travel · Offline" && Choice(renamed, Codec.Aac).Checked,
                "disconnect clears codec but keeps preference");
            renamed.UpdateDevice("Travel", true);
            check(renamed.Text == "Travel · Connected", "reconnect waits for fresh codec");
            renamed.UpdateDevice("Travel", false);
            renamed.Record(sample with { At = now.AddSeconds(1), Codec = Codec.Sbc });
            renamed.UpdateDevice("Travel", true);
            check(renamed.Text!.EndsWith("SBC") && renamed.DropDownItems[0].Text!.StartsWith("Would retry"),
                "early negotiation uses restored preference");
            Choice(renamed, Codec.Unknown).PerformClick();
            var reset = new ProfileStore(path);
            check(reset.Get(id) == Codec.Unknown && reset.Get(2) == Codec.Sbc, "monitor only resets one profile");
            check(!reset.RecoveryEnabled(2), "existing preferences never enable automatic recovery");
            reset.Save(id, Codec.Aac, recover: true);
            var restored = new ProfileStore(path);
            using var auto = new DeviceMenu("Studio", id, restored);
            check(auto.RecoveryEnabled && !restored.RecoveryEnabled(2), "explicit opt-in is saved per device");
            check(!auto.NeedsRetry, "no manual retry for an offline device");
            auto.UpdateDevice("Studio", true);
            check(auto.NeedsRetry && auto.RetryLabel == "Reconnect for AAC",
                "manual retry is available before the first negotiation");
            auto.Record(new(id, Codec.Sbc, 44100, now));
            auto.Choose(Codec.Unknown);
            check(!auto.NeedsRetry, "monitor-only never offers a reconnect");
            auto.Choose(Codec.Aac);
            check(!auto.NeedsRetry, "preference alone does not offer a reconnect");
            auto.ConfirmRecovery = () => true;
            auto.ToggleRecovery();
            check(auto.NeedsRetry, "enabling recovery offers a retry for an existing fallback");
            auto.Record(new(id, Codec.Aac, 48000, now.AddSeconds(1)));
            check(!auto.NeedsRetry, "an already preferred connection hides retry");
            auto.Choose(Codec.Sbc);
            check(!auto.RecoveryEnabled && !new ProfileStore(path).RecoveryEnabled(id), "changing target revokes opt-in");
            reset.Save(id, Codec.Aac, recover: true);
            reset.Save(id, Codec.Unknown);
            check(!new ProfileStore(path).RecoveryEnabled(id), "monitor only revokes opt-in");
            File.WriteAllText(path, "{broken");
            var broken = new ProfileStore(path);
            try { broken.Save(2, Codec.Aac); }
            catch (IOException) { }
            check(!broken.CanSave && broken.Get(2) == Codec.Unknown && File.ReadAllText(path) == "{broken",
                "corrupt file is preserved");
            using var demo = new MonitorContext(demo: true);
            demo.ApplyInventory([new(1, "Twin", true), new(2, "Twin", false)]);
            check(demo.Devices[1].Text!.Contains("…0001") && demo.Devices[2].Text!.Contains("…0002"),
                "identical device names disambiguated");
            demo.ApplyInventory([new(2, "Twin", true)]);
            check(demo.Devices.Count == 1 && demo.Devices[2].Text == "Twin · Connected",
                "unpaired device disappears and remaining label refreshes");
        }
        finally { temp.Delete(true); }
    }

    private static ToolStripMenuItem Choice(DeviceMenu item, Codec mode) =>
        item.DropDownItems.OfType<ToolStripMenuItem>().Single(o => o.Tag is Codec value && value == mode);
}
