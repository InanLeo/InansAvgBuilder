// Compile with the runtime sources as a managed console test. No Unity process or profile access.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Mode = ConfigMenu.DisplayMode;

internal static class SettingsAudioContracts
{
    private static int checks;

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        checks++;
    }

    public static void Main()
    {
        var dir = Directory.CreateDirectory(Path.Combine("Library/S2QA", Guid.NewGuid().ToString("N")));
        string path = Path.Combine(dir.FullName, "vnconfig.cfg");
        var warnings = new List<string>();
        VN_Configuration Read() => VN_Configuration.Read(path, warnings.Add);
        void Write(string json) => FileManager.PublishSlotFile(path, Encoding.UTF8.GetBytes(json));
        try
        {
            Check(Read().dialogueTextSpeed == .5f && !File.Exists(path), "missing");
            foreach (string empty in new[] { "", "  ", "{}" })
            {
                Write(empty);
                var value = Read();
                Check(value.language == null && value.musicVolume == 1 && value.dialogueAutoReadSpeed == .5f &&
                    value.historyLogscale == 1 && !value.skipUnreadText, "empty/defaults");
            }
            Write("{\"MasterVolume\":0,\"dialogueTextSpeed\":0.3,\"skipUnreadText\":true}");
            var legacy = Read();
            Check(legacy.MasterVolume == 0 && legacy.sfxVolume == 1 && legacy.musicVolume == 1 &&
                legacy.voicesVolume == 1 && legacy.dialogueTextSpeed == .3f && legacy.skipUnreadText, "legacy zero");
            foreach (var language in new[] { "zh-Hans", "en", "zh-Hans" })
            foreach (float level in new[] { 0f, .25f, 1f })
            {
                var settings = new VN_Configuration
                {
                    language = language, MasterVolume = level, musicVolume = level, sfxVolume = level,
                    voicesVolume = level, dialogueAutoReadSpeed = level, historyLogscale = level,
                    display_resolution = "1280x720", display_fullscreen = false
                };
                Write(Newtonsoft.Json.JsonConvert.SerializeObject(settings));
                var value = Read();
                Check(value.language == language && value.MasterVolume == level && value.musicVolume == level &&
                    value.sfxVolume == level && value.voicesVolume == level && value.dialogueAutoReadSpeed == level &&
                    value.historyLogscale == level && value.display_resolution == "1280x720" &&
                    !value.display_fullscreen, "preference round trip");
            }
            Write("{\"language\":\"unsupported\",\"sfxVolume\":-1,\"musicVolume\":2,\"dialogueTextSpeed\":3}");
            var bounded = Read();
            Check(bounded.language == null && bounded.sfxVolume == 0 && bounded.musicVolume == 1 &&
                bounded.dialogueTextSpeed == .7f && warnings.Count == 0, "invalid range");
            Write("{");
            var damaged = Read();
            damaged.Save();
            Check(warnings.Count == 1 && File.ReadAllText(path) == "{" && damaged.MasterVolume == 1, "damaged");

            var actual = new Mode(1920, 1080, true);
            var modes = new List<string> { "1920x1080", "1280x720" };
            foreach (var size in new[] { null, "", "x", "bad", "0x1080", "-1x720", "1280x720x2", "99999999999x1" })
                Check(!Mode.TryParse(size, false, out _), "parse " + size);
            var request = new VN_Configuration { display_resolution = "8000x5000", display_fullscreen = false };
            Check(Mode.Restore(request, modes, actual).Matches(actual), "unsupported display");
            request.display_resolution = "1280x720";
            var result = Mode.Restore(request, modes, actual);
            Check(result.Matches(new Mode(1280, 720, false)) && !result.Matches(new Mode(1280, 720, true)), "window");
            Check(new BankSound { kind = BankKind.Music }.Channel == 1 &&
                new BankSound { kind = BankKind.Ambience }.Channel == 0 &&
                new BankSound { kind = BankKind.Ambience, layer = 1 }.Channel == 2 &&
                new BankSound { kind = BankKind.Voice }.Channel == -1, "bank channels");
            Console.WriteLine($"S2 managed PASS checks={checks}");
        }
        finally
        {
            File.Delete(path);
            dir.Delete();
        }
    }
}
