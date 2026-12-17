using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Game.Mow;
using Game.State;
using HarmonyLib;
using Model;
using Track;

namespace PassengerSpeeds
{
    // Five patches of its own and the shared car top speed channel's five (CarTopSpeed.cs). The leaf is a postfix on the game's one class-speed table; the three scopes say which calls of it belong to a passenger train:
    //  - AutoEngineerPlanner.Search (the lookahead walk; every Auto Engineer plan and route speed zone);
    //  - Car.ApplyCurvatureToModel (the damage and derail limit; without it a train planned at 60 on class 3 would be damaged at 43);
    //  - TrackConditionController.QueryTooltipTrack (the hover tooltip, for the selected car's train).
    // The fifth patch is not a scope: a prefix on TrackConditionController.CalculateWear (the wear of the track under one car) that scales the car's speed by freight / passenger figure of its
    // class, so a passenger train at its passenger speed is worn exactly as freight at the freight speed (both lookup terms); the class table inside CalculateWear stays the game's own, or the class term would be scaled twice.
    // The car's own top speed is the channel's work: this mod gives its opinion of a passenger car (its class speed for the class of the car's condition) and the channel
    // applies the highest opinion among the mods installed whenever the car's condition changes.
    // A scope is a prefix that sets the flag and a finalizer that clears it (a throw can't leave it on for the capacity and sign callers). All
    // ten bind or none do; three failures inside any hook, each less than ten minutes after the last, make one stand-down that drops every scope together (Live.Failed), until the next world.
    // The host only: the planner and the damage check run only there, and a client's tooltip would show a limit nobody enforces.
    //
    // TrackConditionModel.GetMaxSpeedMphForClass(int trackClass) (internal static, in Railroader.dll as Game.Mow.TrackConditionModel): 56 bytes of IL,
    // over mono's 20-byte inline limit, so a patch on it is seen by every caller; the mod refuses a body that could be inlined.
    // AutoEngineerPlanner.Search(Car headCar, ...) private static, called only from UpdateTargets (once for the head car, once for the tail car).
    // Car.ApplyCurvatureToModel(float dt) private instance: min(curve mph, class mph) is the limit above which DamageForSpeed and DerailmentForSpeedOnCurve act.
    // TrackConditionController.QueryTooltipTrack(TrackSegment, float) internal instance, returns (string, string); the track tooltip asks it.
    // TrackConditionController.CalculateWear(float velocityMphAbs, bool isDerailed, float tons, TrackSegment segment, Car car, float dt) private instance on a public class: the speed is used only by the wear lookup (the derailed branch reads no class); GetConditionImpliedClass(TrackSegment) is the public instance call it makes.
    // Car.FinishSetup() is called once from Car.Setup for every car that is not a locomotive; it sets the public float Car.maxSpeedMph (Random.Range(75, 85), 75 to 84; not saved). The channel's other four targets: Car.UpdateMaterialsForCondition, Car.ApplyConditionDelta, Car.SetCondition, IntegrationSet.SortElements. TrainController.Cars is the live list.
    // StateManager.IsHost (Multiplayer.IsHost): the planner and the damage check run only on the host.
    internal static class Hooks
    {
        private static MethodInfo _leaf, _search, _curve, _tip, _wear;
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        // Test seam: the host question (StateManager.IsHost needs a running game in the real one).
        private static Func<bool> _hostProbe;
        internal static void SetProbes(Func<bool> host, Func<int> clock) { _hostProbe = host; Consist.SetClock(clock); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsHost() => _hostProbe != null ? _hostProbe() : StateManager.IsHost;

        // Finds the five methods of its own and the channel's five and checks each can carry a patch. Null when all is well, else what is wrong.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static string Resolve()
        {
            _leaf = _search = _curve = _tip = _wear = null;
            Assembly game = typeof(Car).Assembly;
            Type model = game.GetType("Game.Mow.TrackConditionModel", false);
            Type planner = game.GetType("Model.AI.AutoEngineerPlanner", false);
            Type controller = game.GetType("Game.Mow.TrackConditionController", false);
            if (model == null) return "TrackConditionModel";
            if (planner == null) return "AutoEngineerPlanner";
            if (controller == null) return "TrackConditionController";
            MethodInfo leaf = model.GetMethod("GetMaxSpeedMphForClass", Any, null, new[] { typeof(int) }, null);
            if (leaf == null || !leaf.IsStatic || leaf.ReturnType != typeof(int) || leaf.GetParameters()[0].Name != "trackClass") return "TrackConditionModel.GetMaxSpeedMphForClass(int)";
            string big = TooSmall(leaf, "TrackConditionModel.GetMaxSpeedMphForClass");
            if (big != null) return big;
            MethodInfo search = null; int found = 0;
            foreach (MethodInfo m in planner.GetMethods(Any)) if (m.Name == "Search") { search = m; found++; }
            if (found != 1 || !search.IsStatic) return "AutoEngineerPlanner.Search";
            ParameterInfo[] sp = search.GetParameters();
            if (sp.Length == 0 || sp[0].ParameterType != typeof(Car) || sp[0].Name != "headCar") return "AutoEngineerPlanner.Search(Car headCar, ...)";
            big = TooSmall(search, "AutoEngineerPlanner.Search");
            if (big != null) return big;
            MethodInfo curve = typeof(Car).GetMethod("ApplyCurvatureToModel", Any, null, new[] { typeof(float) }, null);
            if (curve == null || curve.IsStatic || curve.ReturnType != typeof(void)) return "Car.ApplyCurvatureToModel(float)";
            big = TooSmall(curve, "Car.ApplyCurvatureToModel");
            if (big != null) return big;
            MethodInfo tip = controller.GetMethod("QueryTooltipTrack", Any, null, new[] { typeof(TrackSegment), typeof(float) }, null);
            if (tip == null || tip.IsStatic || tip.ReturnType != typeof((string, string))) return "TrackConditionController.QueryTooltipTrack(TrackSegment, float)";
            big = TooSmall(tip, "TrackConditionController.QueryTooltipTrack");
            if (big != null) return big;
            MethodInfo wear = controller.GetMethod("CalculateWear", Any, null, new[] { typeof(float), typeof(bool), typeof(float), typeof(TrackSegment), typeof(Car), typeof(float) }, null);
            if (wear == null || wear.IsStatic || wear.ReturnType != typeof(float) || !WearParams(wear)) return "TrackConditionController.CalculateWear(float, bool, float, TrackSegment, Car, float)";
            big = TooSmall(wear, "TrackConditionController.CalculateWear");
            if (big != null) return big;
            string top = CarTopSpeedGame.Resolve();
            if (top != null) return top;
            _leaf = leaf; _search = search; _curve = curve; _tip = tip; _wear = wear;
            return null;
        }

        // The names Harmony matches the prefix's parameters by: velocityMphAbs (a float, taken by ref), isDerailed, segment, car.
        private static bool WearParams(MethodInfo m)
        {
            ParameterInfo[] p = m.GetParameters();
            return p.Length == 6 && p[0].Name == "velocityMphAbs" && p[1].Name == "isDerailed" && p[3].Name == "segment" && p[4].Name == "car";
        }

        internal static string TooSmall(MethodInfo m, string name)
        {
            MethodBody body = m.GetMethodBody();
            byte[] il = body == null ? null : body.GetILAsByteArray();
            if (il == null) return "the body of " + name;
            bool aggressive = (m.GetMethodImplementationFlags() & MethodImplAttributes.AggressiveInlining) != 0;
            if (MayInline(il.Length, aggressive)) return name + " is small enough to be inlined into its callers (" + il.Length + " bytes of IL)";
            return null;
        }

        // Mono inlines a method under 20 bytes of IL, or one marked AggressiveInlining, so a patch on it might never be seen.
        internal static bool MayInline(int ilBytes, bool aggressive) => aggressive || ilBytes < 21;

        // All ten or none: a throw on a later one leaves the earlier on, and nothing is taken off: Main latches the group as failed, Live.Patched stays false and the hooks that did go on do nothing.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Patch(Harmony harmony)
        {
            if (_leaf == null || _search == null || _curve == null || _tip == null || _wear == null) throw new InvalidOperationException("the targets weren't resolved");
            Type me = typeof(Hooks);
            harmony.Patch(_leaf, postfix: new HarmonyMethod(me, nameof(LeafPostfix)));
            harmony.Patch(_search, prefix: new HarmonyMethod(me, nameof(PlanPrefix)), finalizer: new HarmonyMethod(me, nameof(ScopeFinalizer)));
            harmony.Patch(_curve, prefix: new HarmonyMethod(me, nameof(CarPrefix)), finalizer: new HarmonyMethod(me, nameof(ScopeFinalizer)));
            harmony.Patch(_tip, prefix: new HarmonyMethod(me, nameof(TipPrefix)), finalizer: new HarmonyMethod(me, nameof(ScopeFinalizer)));
            harmony.Patch(_wear, prefix: new HarmonyMethod(me, nameof(WearPrefix)));
            CarTopSpeedGame.Patch(harmony);
        }

        // The leaf. Runs on every call of the game's class-speed function (the planner's every segment, the wear, the signs); outside a scope it is one
        // flag read. Inside one it swaps in the passenger column. Parameter names are the game's own (Harmony matches them).
        internal static void LeafPostfix(int trackClass, ref int __result)
        {
            if (!Live.Patched) return;
            if (!Live.Scoped) return;
            try
            {
                int mph = Logic.Column(trackClass, Live.Mph, __result);
                Entry e = Live.ScopeEntry;
                if (DebugLog.On && e != null)
                {
                    if (e.LogGen != Live.Gen) { e.LogGen = Live.Gen; e.LogBits = 0; }
                    int bit = Logic.LogBit(Live.ScopeKind, trackClass);
                    if ((e.LogBits & bit) == 0)
                    {
                        e.LogBits |= bit;
                        if (DebugLog.On) DebugLog.Event(Main.Id, "limit", "scope", Logic.ScopeName(Live.ScopeKind), "car", e.Id, "class", trackClass, "gameMph", __result, "passengerMph", mph);
                    }
                }
                __result = mph;
            }
            catch (Exception) { Failed(); }
        }

        // The scopes. A prefix: set the flag when this car's train is a passenger train and the mod is live on the host; nothing else changes.
        internal static void PlanPrefix(Car headCar) { if (!Live.Patched) return; Begin(headCar, Logic.ScopePlan); }
        internal static void CarPrefix(Car __instance) { if (!Live.Patched) return; Begin(__instance, Logic.ScopeCar); }
        internal static void TipPrefix() { if (!Live.Patched) return; Begin(null, Logic.ScopeTip); }

        // The wear. A passenger train at its passenger speed is worn as freight at the freight speed: the car's speed is scaled by freight / passenger figure for the
        // segment's condition-implied class (the class the game's own line looks up), so both lookup terms, speed over the class figure and speed over the curve limit, are
        // the freight train's. Nothing else changes: not the class table inside the call, not a derailed car (its wear reads no class), not class 6 and up (no column),
        // not a freight train. The host only, as everything here.
        internal static void WearPrefix(TrackConditionController __instance, ref float velocityMphAbs, bool isDerailed, TrackSegment segment, Car car)
        {
            if (!Live.Patched) return;
            if (isDerailed) return;
            try
            {
                if (car == null || segment == null || !Live.Active(IsHost())) return;
                Entry e = Consist.EntryOf(car); if (e == null || !e.Pax) return;
                int cls = __instance.GetConditionImpliedClass(segment);
                int b = Logic.Bucket(cls);
                if (b == 0) return;
                int pm = Live.Mph[b], fm = Logic.FreightMph[b];
                if (pm <= fm) return;
                float asked = velocityMphAbs;
                velocityMphAbs = velocityMphAbs * fm / pm;
                // The wear line: the car, its speed as the game asked and as the wear lookup now gets it. The first time on a class, then once a minute per car.
                if (DebugLog.On)
                {
                    if (e.LogGen != Live.Gen) { e.LogGen = Live.Gen; e.LogBits = 0; }
                    int bit = Logic.LogBit(Logic.ScopeWear, cls), now = Consist.Now();
                    if (Logic.WearLogDue(e.LogBits, bit, now, e.WearLogMs))
                    {
                        e.LogBits |= bit; e.WearLogMs = now;
                        if (DebugLog.On) DebugLog.Event(Main.Id, "limit", "scope", Logic.ScopeName(Logic.ScopeWear), "car", e.Id, "class", cls, "gameMph", fm, "passengerMph", pm, "mph", asked, "wearMph", velocityMphAbs);
                    }
                }
            }
            catch (Exception) { Failed(); }   // the wear prefix's
        }

        // This mod's opinion of a car's top speed, for the shared channel: a passenger car (the mod's own test: a coach or a baggage car, never a locomotive or tender) gets
        // the class speed for the class of its condition; any other car gets none.
        internal static float? Opinion(Car car)
        {
            CarType t = car.CarType;
            float v = Logic.CarTop(Logic.KindOf(t.IsLocomotive, t.IsTender, t.IsCoach, t.IsBaggage), CarTopSpeed.Band(car.Condition), Live.Mph);
            return float.IsNaN(v) ? (float?)null : v;
        }

        private static readonly Func<Car, float?> OpinionFn = Opinion;

        // The mod is on (or its class speeds changed): its opinion counts, and every car in the world is worked out again. False: the channel may never lower a car for this mod.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void JoinCarTop() => CarTopSpeedGame.Join(Main.Id, false, OpinionFn);
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void LeaveCarTop() => CarTopSpeedGame.Leave(Main.Id);
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void WorldCarTop() => CarTopSpeedGame.WorldLoaded();

        // The car top speeds as they stand, for a debug log switched on in mid-session: the channel writes its cartop line only when a car's top
        // speed changes, and by then every car was set long ago. One line for each car this mod has an opinion of (a coach or a baggage car) and for any other
        // car that is not at the game's own roll (a tender behind its locomotive): the roll the channel remembers, the top speed now, and this mod's class speed
        // for the car's condition (nan: none). A rare walk (the switch going on), so it may allocate. Returns the lines written.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int LogCarTops()
        {
            TrainController tc = TrainController.Shared;
            if (tc == null || !DebugLog.On) return 0;
            ConditionalWeakTable<object, float[]> known = CarTopSpeed.Cars();
            int said = 0;
            foreach (Car car in tc.Cars)
            {
                if ((object)car == null || car is BaseLocomotive) continue;
                CarType t = car.CarType;
                if (t.IsLocomotive) continue;
                float want = Opinion(car) ?? float.NaN;
                float roll = known.TryGetValue(car, out float[] rec) && rec != null && rec.Length > 0 ? rec[0] : float.NaN;
                if (float.IsNaN(want) && (float.IsNaN(roll) || roll == car.maxSpeedMph)) continue;
                if (DebugLog.On) DebugLog.Event(Main.Id, "cartop-now", "car", car.id, "type", t.ToString(), "condition", car.Condition, "roll", roll, "top", car.maxSpeedMph, "classMph", want);
                said++;
            }
            return said;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Car SelectedCar() { TrainController tc = TrainController.Shared; return tc == null ? null : tc.SelectedCar; }

        private static void Begin(Car car, int kind)
        {
            Live.Scoped = false; Live.ScopeEntry = null;
            try
            {
                if (car == null && kind == Logic.ScopeTip) car = SelectedCar();   // fetched here so a throw is caught like the rest
                if (car == null || !Live.Active(IsHost())) return;
                Entry e = Consist.EntryOf(car);
                if (e == null || !e.Pax) return;
                Live.ScopeKind = kind; Live.ScopeEntry = e; Live.Scoped = true;
            }
            catch (Exception) { Failed(); }
        }

        // The finalizer clears the scope whether or not the game's method threw. It takes no exception and returns void, so the game's own exception
        // goes on to the game untouched (Harmony rethrows it).
        internal static void ScopeFinalizer()
        {
            if (!Live.Patched) return;
            Live.Scoped = false; Live.ScopeEntry = null;
        }

        private static void Failed()
        {
            bool tripped = Live.Failed(Consist.Now());
            if (tripped) { try { Main.Warn("hooks failed three times; the game's own speeds apply until the next world"); } catch (Exception) { } }
        }
    }
}
