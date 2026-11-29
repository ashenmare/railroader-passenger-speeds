// CarTopSpeed.cs (Revision 1)
// One answer for a car's top speed (Car.maxSpeedMph) when several ashenmare mods have a say in it. Each mod that carries this file gives an
// opinion per car (a speed in mph, or none); the car gets the highest opinion, whatever order the mods loaded in. No mod refers to another.
//
// USE
//   1. Copy this file into your mod. Change only the namespace line.
//   2. Resolve with your other targets:  string missing = CarTopSpeedGame.Resolve();   (null = all found)
//      Patch with your others:           CarTopSpeedGame.Patch(harmony);               (five postfixes under your Harmony id)
//   3. When your mod is on:   CarTopSpeed.Init("my-mod-id", text => log.Warning(text));
//                             CarTopSpeedGame.Join("my-mod-id", mayLower, car => mph or null);
//      When a setting your opinion reads changes:  CarTopSpeedGame.Refresh();
//      When your mod goes off or unloads:          CarTopSpeed.Withdraw("my-mod-id");  then  CarTopSpeedGame.Leave("my-mod-id");
//      After a world loads:                        CarTopSpeedGame.WorldLoaded();
//      CarTopSpeedGame names game types: reach it only through NoInlining helpers called inside a try. CarTopSpeed names none.
//   4. An opinion reads only the car's kind, the car's condition and your own settings, allocates nothing and is quick: it runs whenever a
//      car's condition changes. CarTopSpeed.Band(car.Condition) is the condition's class, 1 to 7, the same edges for every mod.
//
// THE RULE (the same in every copy of one revision; it never reads the car's current top speed to decide)
//   - A locomotive is never touched.
//   - The game's own roll for a car is remembered the first time any copy sees the car (in the patch on Car.FinishSetup, right after the game
//     rolls it), and kept for as long as the car lives.
//   - No opinions registered at all: the car has its roll.
//   - A tender standing behind its steam locomotive has the locomotive's top speed.
//   - Any other car: the highest opinion. If no mod has an opinion for the car, its roll. If none of the mods with an opinion for it may lower
//     a car (mayLower), the roll when the roll is higher.
//   - It is worked out again when the car is built, when its condition changes, when its train is put together, when a mod joins, leaves or
//     says its settings changed, and after a world loads. A mod that changes a locomotive's top speed some other way calls Refresh.
//   - Every computer works it out; the host's value is the one the physics and the Auto Engineer use. A steam locomotive's own top is rolled
//     per computer by the game, so a tender's is too.
//
// THE SHARED CONTRACT (frozen: every copy of this file, of any revision, keeps it exactly)
//   - AppDomain.CurrentDomain.GetData("ashenmare.cartopspeed.v1") is a Dictionary<string, object> with ordinal keys. The first copy that
//     needs it creates it, holding lock (AppDomain.CurrentDomain), and fills every key below before it stores it. Main thread only after that.
//   - "lock" object. "opinions" List<object[]>: one per registered mod, [0] id string, [1] Func<object, float> (the car in, mph out, NaN for no
//     opinion), [2] bool (boxed): may lower a car below its roll. A later revision may append elements. "gen" int[1]: counts every change of
//     the opinions (a join, a leave, a refresh). "cars" ConditionalWeakTable<object, float[]>: one float[8] per car seen, [0] the game's roll,
//     [1] the top last applied (NaN before the first), [2] the condition and [3] the gen it was applied at, [4] the locomotive's top a tender
//     was given (NaN when not following one), [5] the Revision of the code that applied it, [6] and [7] spare (NaN).
//     "apply" object[2]: [0] int (boxed) the Revision of [1], [1] Action<object> (a car in): the code that applies THE RULE, or null.
//   - The newest revision's code applies: a copy puts its own in "apply" only when the cell is empty or holds a lower Revision, every copy's
//     patches call whatever is in the cell, and a copy that leaves empties the cell if it holds its own.
//   - Plain BCL types only cross between copies. Readers ignore keys they don't know. A copy that finds something under the key it can't read
//     (not that Dictionary, or one of the five keys missing or mistyped) leaves it as it is and works on a slot of its own: that mod alone.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
#if !CARTOP_NOGAME
using System.Reflection;
using HarmonyLib;
using Model;
using Model.Physics;
#endif

namespace PassengerSpeeds
{
    // The game-free half: the slot, the registry and the condition classes. Safe to name from a lifecycle method.
    internal static class CarTopSpeed
    {
        internal const int Revision = 1;
        internal const string SlotKey = "ashenmare.cartopspeed.v1";
        internal const float NoOpinion = float.NaN;
        internal const int RecordLength = 8, MaxFailures = 3;

        internal static string LogId = "car-top-speed";
        private static Action<string> _warn;
        private static Dictionary<string, object> _slot;

        // A car's condition (0 to 1) as a class, 1 to 7: above 90% 7, above 85% 6, above 80% 5, above 60% 4, above 40% 3, above 20% 2, else 1.
        // Exactly on an edge is the lower class. Float against float: the game keeps the condition as a float.
        internal static int Band(float condition) =>
            condition > 0.9f ? 7 : condition > 0.85f ? 6 : condition > 0.8f ? 5 : condition > 0.6f ? 4 : condition > 0.4f ? 3 : condition > 0.2f ? 2 : 1;

        internal static void Init(string logId, Action<string> warn) { LogId = logId; _warn = warn; }
        internal static void Warn(string text) { try { _warn?.Invoke(text); } catch (Exception) { } }

        // ---- the slot ----

        internal static Dictionary<string, object> Slot()
        {
            Dictionary<string, object> s = _slot;
            if (s != null) return s;
            AppDomain d = AppDomain.CurrentDomain;
            lock (d)
            {
                object held = d.GetData(SlotKey);
                s = held as Dictionary<string, object>;
                if (held == null) { s = NewSlot(); d.SetData(SlotKey, s); }
                else if (s == null || !Valid(s)) s = NewSlot();   // something this copy can't read is there: it is left alone, and this mod works on a slot of its own
            }
            _slot = s;
            return s;
        }

        private static Dictionary<string, object> NewSlot() => new Dictionary<string, object>(StringComparer.Ordinal)
        {
            { "lock", new object() },
            { "opinions", new List<object[]>() },
            { "gen", new int[1] },
            { "cars", new ConditionalWeakTable<object, float[]>() },
            { "apply", new object[2] { 0, null } },
        };

        private static bool Valid(Dictionary<string, object> s) =>
            s.TryGetValue("lock", out object a) && a != null && s.TryGetValue("opinions", out object b) && b is List<object[]>
            && s.TryGetValue("gen", out object c) && c is int[] g && g.Length >= 1 && s.TryGetValue("cars", out object e) && e is ConditionalWeakTable<object, float[]>
            && s.TryGetValue("apply", out object f) && f is object[] cell && cell.Length >= 2;

        internal static List<object[]> Opinions() => (List<object[]>)Slot()["opinions"];
        internal static int[] Gen() => (int[])Slot()["gen"];
        internal static ConditionalWeakTable<object, float[]> Cars() => (ConditionalWeakTable<object, float[]>)Slot()["cars"];
        internal static object[] ApplyCell() => (object[])Slot()["apply"];

        // ---- the registry ----

        // Registers (or replaces) a mod's opinion. The caller applies it to the cars (CarTopSpeedGame.Join does both).
        internal static void Register(string id, bool mayLower, Func<object, float> opinion)
        {
            Dictionary<string, object> s = Slot();
            lock (s["lock"])
            {
                List<object[]> ops = (List<object[]>)s["opinions"];
                object[] entry = new object[] { id, opinion, mayLower };
                int at = IndexOf(ops, id);
                if (at >= 0) ops[at] = entry; else ops.Add(entry);
                ((int[])s["gen"])[0]++;
            }
        }

        // Takes a mod's opinion out. True when it was there. The caller applies the change to the cars (CarTopSpeedGame.Leave does both).
        internal static bool Withdraw(string id)
        {
            Dictionary<string, object> s = Slot();
            lock (s["lock"])
            {
                List<object[]> ops = (List<object[]>)s["opinions"];
                int at = IndexOf(ops, id);
                if (at < 0) return false;
                ops.RemoveAt(at);
                ((int[])s["gen"])[0]++;
                return true;
            }
        }

        internal static bool Registered(string id)
        {
            Dictionary<string, object> s = Slot();
            lock (s["lock"]) return IndexOf((List<object[]>)s["opinions"], id) >= 0;
        }

        // An opinion's inputs changed (a setting): every car is worked out again at its next look.
        internal static void Touch()
        {
            Dictionary<string, object> s = Slot();
            lock (s["lock"]) ((int[])s["gen"])[0]++;
        }

        private static int IndexOf(List<object[]> ops, string id)
        {
            for (int i = 0; i < ops.Count; i++)
            {
                object[] e = ops[i];
                if (e != null && e.Length >= 3 && e[0] is string s && string.Equals(s, id, StringComparison.Ordinal)) return i;
            }
            return -1;
        }
    }

#if !CARTOP_NOGAME
    // The game half: the five patches and the rule. It names game types, so a mod reaches it only through NoInlining helpers called inside a try.
    // GAME: Car.FinishSetup() rolls maxSpeedMph (a public float, Random.Range(75, 85)) for every car that is not a locomotive (the locomotive
    //   classes' FinishSetup never calls it). Car.UpdateMaterialsForCondition() is what the condition property's observer calls on every
    //   computer after it stores the new condition. Car.ApplyConditionDelta(float) and Car.SetCondition(float) store one directly.
    //   IntegrationSet.SortElements() runs when a set is made and when cars or another set join it (the constructor, AddCar, Union): the
    //   moment a tender first stands next to its locomotive. Car.TryGetAdjacentCar(LogicalEnd, out Car), Car.EndToLogical(End),
    //   Car.Condition, Car.CarType (IsLocomotive, IsTender), Car.set, IntegrationSet.Cars, TrainController.Shared and its Cars.
    internal static class CarTopSpeedGame
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        private static MethodInfo _setup, _materials, _delta, _condition, _sort;
        private static readonly Action<object> Mine = Apply;
        private static readonly object MyRevision = CarTopSpeed.Revision, NoRevision = 0;
        private static object[] _cell;
        private static List<object[]> _opinions;
        private static int[] _gen;
        private static ConditionalWeakTable<object, float[]> _cars;
        private static int _failures;
        private static bool _down;

        // Finds the five methods and checks each can carry a patch. Null when all is well, else what is missing.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Resolve()
        {
            _setup = _materials = _delta = _condition = _sort = null;
            MethodInfo setup = typeof(Car).GetMethod("FinishSetup", Any, null, Type.EmptyTypes, null);
            MethodInfo materials = typeof(Car).GetMethod("UpdateMaterialsForCondition", Any, null, Type.EmptyTypes, null);
            MethodInfo delta = typeof(Car).GetMethod("ApplyConditionDelta", Any, null, new[] { typeof(float) }, null);
            MethodInfo condition = typeof(Car).GetMethod("SetCondition", Any, null, new[] { typeof(float) }, null);
            MethodInfo sort = typeof(IntegrationSet).GetMethod("SortElements", Any, null, Type.EmptyTypes, null);
            string bad;
            if ((bad = Shape(setup, "Car.FinishSetup()")) != null) return bad;
            if ((bad = Shape(materials, "Car.UpdateMaterialsForCondition()")) != null) return bad;
            if ((bad = Shape(delta, "Car.ApplyConditionDelta(float)")) != null) return bad;
            if ((bad = Shape(condition, "Car.SetCondition(float)")) != null) return bad;
            if ((bad = Shape(sort, "IntegrationSet.SortElements()")) != null) return bad;
            FieldInfo top = typeof(Car).GetField("maxSpeedMph", Any);
            if (top == null || top.IsStatic || top.FieldType != typeof(float)) return "Car.maxSpeedMph";
            _setup = setup; _materials = materials; _delta = delta; _condition = condition; _sort = sort;
            return null;
        }

        // An instance method returning nothing, with a body mono can't inline into its callers (under 21 bytes of IL, or AggressiveInlining, might never see a patch).
        private static string Shape(MethodInfo m, string name)
        {
            if (m == null || m.IsStatic || m.ReturnType != typeof(void)) return name;
            MethodBody body = m.GetMethodBody();
            byte[] il = body == null ? null : body.GetILAsByteArray();
            if (il == null) return "the body of " + name;
            if ((m.GetMethodImplementationFlags() & MethodImplAttributes.AggressiveInlining) != 0 || il.Length < 21) return name + " is small enough to be inlined into its callers";
            return null;
        }

        // The five postfixes, under the mod's own Harmony id. A throw leaves the earlier ones on: the caller takes every patch off.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony harmony)
        {
            if (_setup == null || _materials == null || _delta == null || _condition == null || _sort == null) throw new InvalidOperationException("the car top speed targets weren't resolved");
            Bind();
            _failures = 0; _down = false;
            Type me = typeof(CarTopSpeedGame);
            harmony.Patch(_setup, postfix: new HarmonyMethod(me, nameof(CarPostfix)));
            harmony.Patch(_materials, postfix: new HarmonyMethod(me, nameof(CarPostfix)));
            harmony.Patch(_delta, postfix: new HarmonyMethod(me, nameof(CarPostfix)));
            harmony.Patch(_condition, postfix: new HarmonyMethod(me, nameof(CarPostfix)));
            harmony.Patch(_sort, postfix: new HarmonyMethod(me, nameof(SetPostfix)));
        }

        private static void Bind()
        {
            _cell = CarTopSpeed.ApplyCell(); _opinions = CarTopSpeed.Opinions(); _gen = CarTopSpeed.Gen(); _cars = CarTopSpeed.Cars();
        }

        // ---- the patches ----

        // Car.FinishSetup, UpdateMaterialsForCondition, ApplyConditionDelta, SetCondition: this car is worked out again.
        internal static void CarPostfix(Car __instance)
        {
            if (_down) return;
            try { Run(__instance); }
            catch (Exception) { Failed(); }
        }

        // IntegrationSet.SortElements: a set was made or grew. Its tenders are worked out again (one may now stand behind its locomotive).
        internal static void SetPostfix(IntegrationSet __instance)
        {
            if (_down) return;
            try
            {
                IReadOnlyList<Car> cars = __instance.Cars;
                for (int i = 0; i < cars.Count; i++)
                {
                    Car car = cars[i];
                    if ((object)car != null && car.CarType.IsTender) Run(car);
                }
            }
            catch (Exception) { Failed(); }
        }

        // Calls the newest revision's code: what the cell holds, or this copy's when the cell is empty or older.
        private static void Run(Car car)
        {
            object[] cell = _cell;
            Action<object> apply = cell[1] as Action<object>;
            if (apply == null || !(cell[0] is int) || (int)cell[0] < CarTopSpeed.Revision) { cell[0] = MyRevision; cell[1] = apply = Mine; }
            apply(car);
        }

        private static void Failed()
        {
            if (++_failures < CarTopSpeed.MaxFailures || _down) return;
            _down = true;
            CarTopSpeed.Warn("the car top speeds failed three times; they stay as they are until the next world");
        }

        // ---- the rule ----

        // THE RULE for one car. Reads only the shared slot, the car and its neighbors: never a mod's own state (the mod whose copy this is may be off).
        internal static void Apply(object o)
        {
            Car car = o as Car;
            if ((object)car == null || car is BaseLocomotive) return;
            CarType type = car.CarType;
            if (type.IsLocomotive) return;
            if (_cars == null) Bind();
            float[] rec;
            if (!_cars.TryGetValue(car, out rec))
            {
                rec = new float[CarTopSpeed.RecordLength];
                for (int i = 1; i < rec.Length; i++) rec[i] = float.NaN;
                rec[0] = car.maxSpeedMph;
                _cars.Add(car, rec);
            }
            float condition = car.Condition, was = car.maxSpeedMph;
            int gen = _gen[0];
            List<object[]> ops = _opinions;
            int n = ops.Count;
            Car engine = n > 0 && type.IsTender ? EngineOf(car) : null;
            float engineTop = (object)engine != null ? engine.maxSpeedMph : float.NaN;
            // nothing it depends on changed since the last time (another copy's patch on the same call, usually)
            if (rec[1] == was && rec[2] == condition && rec[3] == gen && (rec[4] == engineTop || (float.IsNaN(rec[4]) && float.IsNaN(engineTop)))) return;
            float top;
            if (n == 0) top = rec[0];
            else if ((object)engine != null && engineTop > 0f) top = engineTop;
            else
            {
                float best = float.NaN;
                bool lower = false;
                for (int i = 0; i < n; i++)
                {
                    object[] e = ops[i];
                    float v;
                    try { v = ((Func<object, float>)e[1])(car); }
                    catch (Exception) { v = float.NaN; }
                    if (!(v > 0f) || float.IsInfinity(v)) continue;   // NaN: no opinion
                    if (!(best >= v)) best = v;
                    if (e[2] is bool b && b) lower = true;
                }
                top = float.IsNaN(best) ? rec[0] : lower || best > rec[0] ? best : rec[0];
            }
            rec[1] = top; rec[2] = condition; rec[3] = gen; rec[4] = engineTop; rec[5] = CarTopSpeed.Revision;
            if (was == top) return;
            car.maxSpeedMph = top;
            if (DebugLog.On) DebugLog.Event(CarTopSpeed.LogId, "cartop", "car", car.id, "type", type.ToString(), "condition", condition, "from", was, "to", top, "roll", rec[0]);
        }

        // The steam locomotive a tender stands behind: the car at the tender's front that is a steam locomotive with this tender at its rear
        // (the game's own two tests: Car.GetDeletionDependencies from the tender, SteamLocomotive.TryGetTender from the locomotive). Null when none.
        private static Car EngineOf(Car tender)
        {
            if (tender.set == null) return null;
            if (!tender.TryGetAdjacentCar(tender.EndToLogical(Car.End.F), out Car front)) return null;
            SteamLocomotive engine = front as SteamLocomotive;
            if ((object)engine == null) return null;
            if (!engine.TryGetAdjacentCar(engine.EndToLogical(Car.End.R), out Car back) || !ReferenceEquals(back, tender)) return null;
            return engine;
        }

        // ---- for the mod ----

        // The mod is on: its opinion counts from now, and every car in the world is worked out again.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Join(string id, bool mayLower, Func<Car, float?> opinion)
        {
            CarTopSpeed.Register(id, mayLower, o =>
            {
                Car car = o as Car;
                if ((object)car == null) return float.NaN;
                float? v = opinion(car);
                return v.HasValue ? v.Value : float.NaN;
            });
            ApplyAll();
        }

        // The mod is off or unloading: its opinion is gone and every car is worked out again. The cell is emptied if it holds this copy's code.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Leave(string id)
        {
            CarTopSpeed.Withdraw(id);
            Bind();
            ApplyAll();
            if (ReferenceEquals(_cell[1], Mine)) { _cell[0] = NoRevision; _cell[1] = null; }
        }

        // A setting an opinion reads changed.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Refresh() { CarTopSpeed.Touch(); ApplyAll(); }

        // A world has loaded: the stand-down starts over and every car is worked out (cheap: a car nothing changed for returns at once).
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WorldLoaded() { _failures = 0; _down = false; ApplyAll(); }

        // Every car in the world. A rare walk (a join, a leave, a settings save, a world load), so it may allocate. Returns the cars seen.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int ApplyAll()
        {
            if (_cell == null) Bind();
            TrainController tc = TrainController.Shared;
            if (tc == null) return 0;
            int seen = 0;
            foreach (Car car in tc.Cars)
            {
                seen++;
                try { Run(car); } catch (Exception) { }
            }
            if (DebugLog.On) DebugLog.Event(CarTopSpeed.LogId, "cartop-all", "cars", seen, "opinions", _opinions.Count);
            return seen;
        }
    }
#endif
}
