using System;

namespace PassengerSpeeds
{
    // The Passenger Speeds decisions, game-free (tests/LogicCheck.cs compiles this file alone).
    internal static class Logic
    {
        // settings.json keys, defaults and ranges (wide ranges, today's values as the defaults).
        internal const string EnabledKey = "enabled", ThresholdKey = "thresholdPercent";
        internal const bool DefaultEnabled = true;
        internal const int DefaultThreshold = 85, MinThreshold = 1, MaxThreshold = 100, MaxMph = 120;
        // The game's own freight figure per class (TrackConditionModel.GetMaxSpeedMphForClass: 10, 25, 40, 60, 80). A passenger speed is never set
        // below it: a passenger train is never slower than freight on a class. Index = class 1..5.
        internal static readonly int[] FreightMph = { 0, 10, 25, 40, 60, 80 };

        // Index = track class 1..5 (index 0 is not used). The defaults are the FRA passenger limits (49 CFR 213.9) per class.
        internal static readonly int[] DefaultMph = { 0, 15, 30, 60, 80, 90 };

        // The key of a class's passenger speed: class1Mph .. class5Mph.
        internal static string MphKey(int trackClass) => "class" + trackClass + "Mph";

        internal static int ClampThreshold(int percent) => percent < MinThreshold ? MinThreshold : percent > MaxThreshold ? MaxThreshold : percent;
        // A class's passenger speed (class 1..5): at most 120 and at least the freight figure for that class (10, 25, 40, 60, 80; the floor is above any lower bound a plain range would have).
        internal static int ClampClassMph(int trackClass, int mph) { int v = mph > MaxMph ? MaxMph : mph; int f = FreightMph[trackClass]; return v < f ? f : v; }

        // The passenger car's top speed (Car.maxSpeedMph, which the game rolls once per car when it is built: Random.Range(75, 85), so 75 to 84). The mod's opinion of a
        // passenger car is its own class speed for the class of the car's condition (CarTopSpeed.Band, 1 to 7; classes 6 and 7 read class 5's), none (NaN) for any other car.
        // The shared channel (CarTopSpeed.cs) takes the highest opinion among the mods installed, and never lets this mod's lower a car below the game's own roll.
        internal static float CarTop(int kind, int band, int[] mph) => kind != Passenger ? float.NaN : mph[band < 1 ? 1 : band > 5 ? 5 : band];

        // The game's own buckets for a segment's posted class (TrackConditionModel.GetMaxSpeedMphForClass: <=1, 2, 3, 4, 5, above 5):
        // 1..5 for the five the mod has a column for, 0 for class 6 and up (left as the game has it).
        internal static int Bucket(int trackClass) => trackClass <= 1 ? 1 : trackClass <= 5 ? trackClass : 0;

        // The speed a passenger train gets on a class: its column, or the game's own figure when the class has no column.
        internal static int Column(int trackClass, int[] mph, int gameMph)
        {
            int b = Bucket(trackClass);
            return b == 0 ? gameMph : mph[b];
        }

        // What one car counts as in a train: Skip (locomotive or tender), Passenger (coach or baggage car) or Other. The flags are the game's own
        // CarType tests (IsLocomotive, IsTender, IsCoach, IsBaggage); a locomotive and a tender are never counted at all.
        internal const int Skip = -1, Other = 0, Passenger = 1;
        internal static int KindOf(bool locomotive, bool tender, bool coach, bool baggage) =>
            locomotive || tender ? Skip : coach || baggage ? Passenger : Other;

        // A passenger train: at least thresholdPercent of its counted cars are passenger cars, in whole numbers (no float edge: 17 of 20
        // is 85% exactly). No counted car at all (a light engine) is freight.
        internal static bool IsPassengerTrain(int passenger, int counted, int thresholdPercent) =>
            counted > 0 && (long)passenger * 100 >= (long)thresholdPercent * counted;

        // The share for the log (rounded down); never decides anything.
        internal static int Percent(int passenger, int counted) => counted <= 0 ? 0 : (int)((long)passenger * 100 / counted);

        // A car's remembered verdict is re-counted when this old (wall-clock ms; the unchecked difference survives the counter wrapping),
        // so a coupling change of any kind shows within a second whatever wrote it.
        internal const int TtlMs = 1000;
        internal static bool Fresh(int nowMs, int stampMs) => unchecked(nowMs - stampMs) < TtlMs && unchecked(nowMs - stampMs) >= 0;

        // The stand-down count forgets a failure this old (wall-clock ms): three failures in a row (each less than ten minutes after the last) stand the mod down, three spread over
        // an evening do not. A clock that went back is not an age.
        internal const int FailureDecayMs = 600000;
        internal static bool Aged(int nowMs, int lastMs) => unchecked(nowMs - lastMs) >= FailureDecayMs;

        // The scopes (which of the game's calls is asking). For the log.
        internal const int ScopePlan = 1, ScopeCar = 2, ScopeTip = 3, ScopeWear = 4;
        // The bit for a limit line: scope 1..4 and class 0..7 (higher classes share 7).
        internal static int LogBit(int scope, int trackClass) => 1 << ((scope - 1) * 8 + (trackClass < 0 ? 0 : trackClass > 7 ? 7 : trackClass));
        internal static string ScopeName(int kind) => kind == ScopePlan ? "plan" : kind == ScopeCar ? "car" : kind == ScopeWear ? "wear" : "tooltip";

        // The debug log proves each feature as it acts. Both tests are asked only while the log is on, and the marks they read move only
        // when a line is written, so a log switched on in mid-session gets every line the first time the feature acts after that.
        // A train's classify line: once under each settings generation, and again when the answer changes.
        internal static bool ClassifyDue(int saidGen, bool saidPax, int gen, bool pax) => saidGen != gen || saidPax != pax;
        // A car's wear line: the first time on a class, then once a minute (wall-clock ms; the unchecked difference survives the counter wrapping), so the log
        // has the speeds of a train at its running speed and not only of the moment it started. The game's clock never runs slower than the wall's
        // (its time multiplier is 1 or more), so this is at most one line per car per game minute.
        internal const int WearLogEveryMs = 60000;
        internal static bool WearLogDue(int bits, int bit, int nowMs, int lastMs) => (bits & bit) == 0 || unchecked(nowMs - lastMs) >= WearLogEveryMs;
    }

    // One consist's verdict as the cars of that consist remember it (every car of a coupled run shares the numbers, each holds its own object).
    internal sealed class Entry
    {
        internal int Stamp, Gen;          // when counted (wall-clock ms) and under which settings generation
        internal bool Pax;                // the verdict
        internal int Counted, Passengers; // the count it came from
        internal int LogBits, LogGen;     // which (scope, class) limit lines were written for this car under this settings generation: a repeat isn't written again
        internal string Id;               // the car's id, for the log (set once, when the car is first seen)
        internal int SaidGen;             // the settings generation its train's classify line was last written under (0: never), and the answer it gave
        internal bool SaidPax;
        internal int WearLogMs;           // when this car's wear line was last written (wall-clock ms)
    }

    // The live switches, game-free so the lifecycle can touch them. Statics survive a mod-set change, so OnModLoad and OnModUnload Reset them.
    internal static class Live
    {
        internal const int MaxFailures = 3;
        // Patched is the master gate of the patch-once rule: false until a load has put the hooks in, set false first thing in OnModUnload and at the start of every
        // load; every patch body in Hooks.cs tests it first, so an unloaded mod's hooks (which stay until the game restarts) do nothing.
        internal static volatile bool Patched;
        internal static bool Enabled = Logic.DefaultEnabled, Down;
        internal static int Threshold = Logic.DefaultThreshold;
        internal static readonly int[] Mph = new int[6];
        internal static int Gen, Failures, LastFailureMs;

        // The scope the game's class-speed function is being asked in: on only between a scope's prefix and its finalizer, only for a passenger train.
        internal static bool Scoped;
        internal static int ScopeKind;
        internal static Entry ScopeEntry;

        static Live() { Reset(); }

        internal static void Reset()
        {
            Patched = false; Enabled = Logic.DefaultEnabled; Down = false; Threshold = Logic.DefaultThreshold; Failures = 0; LastFailureMs = 0;
            Array.Copy(Logic.DefaultMph, Mph, Mph.Length);
            Gen++;
            Scoped = false; ScopeKind = 0; ScopeEntry = null;
        }

        internal static void SetPatched(bool patched) { Patched = patched; }

        // The saved choices (clamped: a hand-edited value outside the range is pulled in). Every cached verdict is dropped by the generation.
        internal static void SetSettings(bool enabled, int threshold, int[] classMph)
        {
            Enabled = enabled;
            Threshold = Logic.ClampThreshold(threshold);
            for (int c = 1; c <= 5; c++) Mph[c] = Logic.ClampClassMph(c, classMph == null || classMph.Length <= c ? Logic.DefaultMph[c] : classMph[c]);
            Gen++;
        }

        // A world loads: the stand-down latch and every remembered verdict reset.
        internal static void ResetWorld() { Down = false; Failures = 0; LastFailureMs = 0; Scoped = false; ScopeEntry = null; Gen++; }

        // A failure inside a hook: three in a row, each less than ten minutes after the last, stand every scope down together, until the next world load. True when this one tripped it.
        // A failure older than ten minutes is forgotten first (Logic.FailureDecayMs), so a rare transient can't add up over a long session.
        internal static bool Failed(int nowMs)
        {
            if (Failures > 0 && Logic.Aged(nowMs, LastFailureMs)) Failures = 0;
            Failures++; LastFailureMs = nowMs;
            Scoped = false; ScopeEntry = null;
            if (Failures < MaxFailures || Down) return false;
            Down = true;
            return true;
        }

        internal static bool Active(bool host) => Patched && Enabled && !Down && host;
        // The car top speed is not a host question (every machine works it out from the car's condition) and not the hooks' stand-down's either.
        internal static bool TopOn => Patched && Enabled;
    }
}
