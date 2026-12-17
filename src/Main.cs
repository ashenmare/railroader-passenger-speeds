using System.Collections.Generic;
using System;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Railroader.Modding;
using UI.Builder;
using UI.Extensions;

namespace PassengerSpeeds
{
    // settings.json beside the dll, also edited in game (Preferences > Mods, SettingsSection.cs held by SettingsUi).
    internal sealed class Settings
    {
        // Master switch. Off: every train gets the game's own speeds.
        public bool enabled = Logic.DefaultEnabled;
        // A train is a passenger train when at least this share of its cars (locomotives and tenders not counted) are coaches or baggage cars.
        public int thresholdPercent = Logic.DefaultThreshold;
        // The passenger speed (mph) on each track class.
        public int class1Mph = Logic.DefaultMph[1];
        public int class2Mph = Logic.DefaultMph[2];
        public int class3Mph = Logic.DefaultMph[3];
        public int class4Mph = Logic.DefaultMph[4];
        public int class5Mph = Logic.DefaultMph[5];
        // The shared debug log's switch (DebugLog.cs): one switch for every ashenmare mod, so this is only this mod's copy of it.
        public bool debugLog = false;

        internal int[] Table() => new[] { 0, class1Mph, class2Mph, class3Mph, class4Mph, class5Mph };
    }

    // Railroader 0.6 entry point: five Harmony patches of its own (Hooks.cs), put on once per game process (PatchOnce.cs), a per-car verdict (Consist.cs) and the shared car top speed channel (CarTopSpeed.cs).
    //
    // The class-load rule: Mono loads every class a method names when it compiles that method, before the method's own try runs,
    // so the lifecycle methods name only the BCL, Harmony and the loader's types and this mod's game-free Settings, Logic, Live, Entry and CarTopSpeed.
    // Hooks, CarTopSpeedGame and SettingsUi (the game's types) are reached only through the NoInlining helpers below, each called inside a try.
    // tools/nogame proves it with Railroader.dll unloadable.
    // Railroader.Modding's IModEntryPoint, IWorldLifecycle, IModContext (ModDirectory, Log) and IModLogger, as the other house mods use them
    // (map 2.18: OnModLoad at boot, OnWorldLoad after the restore, unloads in reverse order).
    public sealed class Main : IModEntryPoint, IWorldLifecycle
    {
        internal const string Version = "0.1.7";
        internal const string Id = "passenger-speeds";   // the debug log's name for this mod
        private const string HarmonyId = "ashenmare.passenger-speeds";
        private const string Name = "Passenger Speeds";
        internal static IModLogger Log;
        internal static Settings Settings = new Settings();
        private static Harmony _harmony;
        private static string _settingsPath;
        private static bool _ready;   // the patches are in: the world callbacks may run
        private static bool _saidSettings;   // the debug switch went on inside this settings save and wrote the settings line already

        public void OnModLoad(IModContext context)
        {
            // Assemblies never unload and statics survive a mod-set change: reset everything here. The hooks of an earlier load stay on; the master gate is off until this load is through.
            Live.SetPatched(false);
            Log = context.Log;
            _ready = false;
            Live.Reset();
            string settingsPath = Path.Combine(context.ModDirectory, "settings.json");
            _settingsPath = settingsPath;
            Settings = LoadSettings(settingsPath);
            try { StartDebug(); } catch (Exception) { }
            _harmony = new Harmony(HarmonyId);   // nothing is ever unpatched: the hooks go on once per game process (PatchOnce), a load and an unload only switch them
            string missing;
            try { missing = ResolveGame(); }
            catch (Exception e)
            {
                Log.Warning(Name + " isn't available on this game version (" + PathClean.CleanText(e.ToString(), 4000) + "); it does nothing.");
                return;
            }
            if (missing != null)
            {
                Log.Warning(Name + " isn't available on this game version (not found: " + missing + "); it does nothing.");
                return;
            }
            string held = null;
            try
            {
                if (PatchOnce.Begin(HarmonyId, out held)) { PatchGame(_harmony); PatchOnce.Done(HarmonyId); }   // else already on from an earlier load: this one only switches them on
            }
            catch (Exception e)
            {
                PatchOnce.Failed(HarmonyId);   // nothing is taken off: a hook that did go on is inert behind Live.Patched, and this load leaves it off
                Log.Warning(Name + " isn't available on this game version (the hooks wouldn't go on: "
                            + PathClean.CleanText(e.ToString(), 4000) + "); it does nothing.");
                return;
            }
            if (held != null)
            {
                Log.Warning(Name + " can't start (" + held + "); it does nothing until then.");
                return;
            }
            _ready = true;
            Live.SetPatched(true);
            Live.SetSettings(Settings.enabled, Settings.thresholdPercent, Settings.Table());
            Log.Info(Name + " " + Version + " loaded: " + (Live.Enabled ? "on" : "off") + ", passenger train at " + Live.Threshold + "% (the host's copy acts)");
            try { if (DebugLog.On) LogSettings("load"); } catch (Exception) { }
            CarTopSpeed.Init(Id, Warn);
            if (Live.TopOn) { try { JoinCarTop(); } catch (Exception e) { Warn("couldn't set the car top speeds: " + PathClean.CleanText(e.Message)); } }
            try { StartSettings(_harmony, settingsPath); }
            catch (Exception e)
            {
                StopSettings();
                Log.Warning(Name + ": the settings aren't in Preferences > Mods on this game version (the mod works without them): "
                            + PathClean.CleanText(e.Message));
            }
        }

        // The off state first, so the hooks are inert from here; then the work off. No hook is taken off: they stay on the game's methods, inert, until the game restarts.
        public void OnModUnload()
        {
            Live.SetPatched(false);   // the master gate first
            bool was = _ready;
            Live.Reset();   // off first
            _ready = false;
            if (was) { try { if (DebugLog.On) DebugLog.Event(Id, "unload"); } catch (Exception) { } }   // so a log reads the cars going back against the mod leaving
            try { CarTopSpeed.Withdraw(Id); } catch (Exception) { }
            if (was) { try { LeaveCarTop(); } catch (Exception) { } }   // every car is worked out again without this mod (its car top speed hooks stay, with no opinion behind them)
            try { DebugLog.Forget(Id); } catch (Exception) { }
            StopSettings();
            _harmony = null;   // no hook is taken off
            Log?.Info(Name + " unloaded; its hooks stay until the game restarts");
        }

        // After the save is restored: the latch and every remembered verdict start over.
        public void OnWorldLoad() { if (_ready) { Live.ResetWorld(); try { WorldCarTop(); } catch (Exception) { } } }
        public void OnWorldUnload() { if (_ready) Live.ResetWorld(); }

        internal static void Warn(string m) => Log?.Warning(Name + ": " + m);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ResolveGame() => Hooks.Resolve();
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PatchGame(Harmony harmony) => Hooks.Patch(harmony);
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void JoinCarTop() => Hooks.JoinCarTop();
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LeaveCarTop() => Hooks.LeaveCarTop();
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WorldCarTop() => Hooks.WorldCarTop();
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void LogCarTops() => Hooks.LogCarTops();
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StartSettings(Harmony harmony, string settingsPath) => SettingsUi.Start(harmony, settingsPath);
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void StopSettingsNow() => SettingsUi.Stop();

        private static void StopSettings()
        {
            try { StopSettingsNow(); } catch (Exception) { }
        }

        // After a save in Preferences > Mods: the same read as at load, from the file just written.
        internal static void Applied(JObject saved)
        {
            if (!_ready) return;   // the patches aren't in: the settings are ignored
            _saidSettings = false;
            Settings = saved.ToObject<Settings>() ?? new Settings();
            Live.SetSettings(Settings.enabled, Settings.thresholdPercent, Settings.Table());
            // The row shows the shared debug switch itself (a Mirror field, SettingsUi): the section hands over the live value unless the player changed
            // the row here, so a value that differs from the switch is the player's change. A caller that leaves the key out changes nothing.
            try
            {
                if (!saved.TryGetValue("debugLog", StringComparison.OrdinalIgnoreCase, out _)) Settings.debugLog = DebugLog.On;
                else if (Settings.debugLog != DebugLog.On) DebugLog.Set(Settings.debugLog);
            }
            catch (Exception) { }
            Log?.Info(Name + ": " + (Live.Enabled ? "on" : "off") + ", passenger train at " + Live.Threshold + "%");
            try { if (DebugLog.On && !_saidSettings) LogSettings("settings"); } catch (Exception) { }
            // after the settings line, so a log reads the cars against the figures they were set to. A join replaces this mod's opinion and works every car out again.
            try { if (Live.TopOn) JoinCarTop(); else LeaveCarTop(); } catch (Exception e) { Warn("couldn't set the car top speeds: " + PathClean.CleanText(e.Message)); }
        }

        // The shared debug log (DebugLog.cs). The switch itself is shared; the row in this mod's settings is a copy of it, so at load the
        // copy is made to match, and whenever any mod changes the switch every loaded mod's copy follows.
        private static void StartDebug()
        {
            System.Version v = typeof(Main).Assembly.GetName().Version;
            DebugLog.Init(Id, v == null ? "" : v.Major + "." + v.Minor + "." + v.Build);
            if (Settings.debugLog != DebugLog.On) { Settings.debugLog = DebugLog.On; MirrorDebug(DebugLog.On); }
            DebugLog.OnChanged(Id, on => { Settings.debugLog = on; MirrorDebug(on); if (on) SwitchedOn(); });
        }

        // The debug switch just went on, from any mod's row: the log gets the settings it is to be read against and the car top speeds as they
        // stand, at once. The trains' classify lines and the limits follow by themselves, the next time each acts (their marks only move while the log is on).
        private static void SwitchedOn()
        {
            if (!_ready) return;
            try { if (DebugLog.On) { LogSettings("settings"); _saidSettings = true; } } catch (Exception) { }
            try { if (DebugLog.On && Live.TopOn) LogCarTops(); } catch (Exception) { }
        }

        // Writes the switch into this mod's settings.json when the file's own value differs, keeping every other key. A file that can't be read is left alone.
        private static void MirrorDebug(bool on)
        {
            try
            {
                if (_settingsPath == null || !File.Exists(_settingsPath)) return;
                JObject o = JObject.Parse(File.ReadAllText(_settingsPath));
                if (o.TryGetValue("debugLog", StringComparison.OrdinalIgnoreCase, out JToken t) && t.Type == JTokenType.Boolean && (bool)t == on) return;
                o["debugLog"] = on;
                string tmp = _settingsPath + ".tmp";
                File.WriteAllText(tmp, o.ToString(Formatting.Indented));
                File.Replace(tmp, _settingsPath, null);
            }
            catch (Exception e) { Log?.Warning(Name + ": couldn't update the debug log row in settings.json: " + PathClean.CleanText(e.Message)); }
        }

        // Every setting the decisions depend on, so a log can be read against the numbers it ran on.
        internal static void LogSettings(string name) =>
            DebugLog.Event(Id, name, "enabled", Live.Enabled, "thresholdPercent", Live.Threshold, "class1Mph", Live.Mph[1], "class2Mph", Live.Mph[2],
                "class3Mph", Live.Mph[3], "class4Mph", Live.Mph[4], "class5Mph", Live.Mph[5]);

        // Mono puts the file's whole path, and so the player's account name, into an IO exception's message, and Player.log
        // goes with bug reports: the logs below take it through PathClean.
        private static Settings LoadSettings(string path)
        {
            try
            {
                if (File.Exists(path)) return JsonConvert.DeserializeObject<Settings>(File.ReadAllText(path)) ?? new Settings();
            }
            catch (Exception e) { Log?.Warning(Name + ": couldn't read settings.json, using the defaults: " + PathClean.CleanText(e.Message)); return new Settings(); }
            // No file yet: write one with the defaults. Never in the zip, so an update can't overwrite someone's choice;
            // an existing file (even an unreadable one) is never touched.
            Settings d = new Settings();
            try
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(d, Formatting.Indented));
                File.Move(tmp, path);
            }
            catch (Exception e)
            {
                Log?.Warning(Name + ": couldn't write a default settings.json (the defaults apply anyway): " + PathClean.CleanText(e.Message));
                try { File.Delete(path + ".tmp"); } catch (Exception) { }
            }
            return d;
        }
    }

    // Everything typed by SettingsSection.cs (and so by the game's UI) lives here, off Main, behind NoInlining methods called
    // inside a try, so a game update that breaks the section can't take the mod with it (the house pattern).
    internal static class SettingsUi
    {
        private static object _section;   // a SettingsSection

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Start(Harmony harmony, string settingsPath)
        {
            Stop();
            var fields = new List<SettingField>
            {
                SettingField.Bool(Logic.EnabledKey, "Enabled", Logic.DefaultEnabled, true, null),
                SettingField.Int(Logic.ThresholdKey, "Passenger train at (% of cars)", Logic.DefaultThreshold, Logic.MinThreshold, Logic.MaxThreshold, 5, true, null),
                SettingField.Heading("Passenger speed by track class (mph)"),
            };
            for (int c = 1; c <= 5; c++)
                fields.Add(SettingField.Int(Logic.MphKey(c), "Class " + c, Logic.DefaultMph[c], Logic.FreightMph[c], Logic.MaxMph, 5, true, null));
            // Mirror (settings template Revision 11): the row always shows the shared switch as it is now, whatever settings.json says or whether it exists yet,
            // and Save writes the key only when the player changed the row. Without it a stale row saved with another setting switched the log off for every mod.
            fields.Add(SettingField.Bool("debugLog", "Debug log (for bug reports)", false, true, "Writes a file in Documents/Railroader/Logs to send with a bug report.").Mirror(() => DebugLog.On ? 1 : 0));
            _section = new SettingsSection("Passenger Speeds", settingsPath, fields.ToArray(), Main.Applied,
                m => Main.Log?.Warning("Passenger Speeds: " + m),
                "Only the host's copy acts.");
            PreferencesModsTab.Add(harmony, Draw, m => Main.Log?.Warning("Passenger Speeds: " + m));
        }

        private static void Draw(UIPanelBuilder b) => (_section as SettingsSection)?.Build(b, true);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Stop()
        {
            PreferencesModsTab.Remove();
            _section = null;
        }
    }
}
