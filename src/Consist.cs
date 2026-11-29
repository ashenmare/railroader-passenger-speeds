using System;
using System.Runtime.CompilerServices;
using Model;
using Model.Physics;

namespace PassengerSpeeds
{
    // A car's consist verdict: "is this train a passenger train", remembered per car and re-counted when the settings change, a world loads, or the
    // memory is a second old (Logic.TtlMs). One count walks the coupled run once, without allocating, and stamps every car in it, so a query is
    // one table lookup. Whatever changed the coupling (a couple, a cut, a removed car, a restore) shows within the second.
    // Car.set (IntegrationSet), IntegrationSet.StartIndexForConnected / NextCarConnected(ref int, LogicalEnd, EnumerationCondition, out bool)
    // walk the coupled run without allocating (EnumerateCoupled returns an iterator); Car.CarType and CarType.IsLocomotive / IsTender / IsCoach / IsBaggage.
    internal static class Consist
    {
        private static readonly ConditionalWeakTable<Car, Entry> Table = new ConditionalWeakTable<Car, Entry>();

        // Test seam: the wall clock in ms (the real one when null).
        private static Func<int> _clock;
        internal static void SetClock(Func<int> clock) { _clock = clock; }
        internal static int Now() => _clock != null ? _clock() : Environment.TickCount;

        // The entry for this car's consist, counted now if the one held is stale. Null for no car. Throws only if the game's own walk does.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Entry EntryOf(Car car)
        {
            if (car == null) return null;
            int now = Now();
            if (Table.TryGetValue(car, out Entry e) && e.Gen == Live.Gen && Logic.Fresh(now, e.Stamp)) return e;
            return Recount(car, now);
        }

        private static Entry Slot(Car car)
        {
            if (Table.TryGetValue(car, out Entry e)) return e;
            e = new Entry { Id = car.id };
            Table.Add(car, e);
            return e;
        }

        private static Entry Recount(Car car, int now)
        {
            Entry mine = Slot(car);
            IntegrationSet set = car.set;
            int counted = 0, passengers = 0;
            if (set != null)
            {
                int cap = set.NumberOfCars + 1;
                int i = set.StartIndexForConnected(car, Car.LogicalEnd.A, IntegrationSet.EnumerationCondition.Coupled);
                bool stop = false;
                for (int n = 0; !stop && n < cap; n++)
                {
                    Car c = set.NextCarConnected(ref i, Car.LogicalEnd.A, IntegrationSet.EnumerationCondition.Coupled, out stop);
                    if (c == null) break;
                    CarType t = c.CarType;
                    int k = Logic.KindOf(t.IsLocomotive, t.IsTender, t.IsCoach, t.IsBaggage);
                    if (k == Logic.Skip) continue;
                    counted++;
                    if (k == Logic.Passenger) passengers++;
                }
            }
            bool pax = set != null && Logic.IsPassengerTrain(passengers, counted, Live.Threshold);
            // The classify line: once per train under each settings generation and again when the answer changes. Every car of the train is marked,
            // so the next car asked does not write it again; nothing is marked while the log is off, so a log switched on later gets every train's line within the second.
            bool say = DebugLog.On && Logic.ClassifyDue(mine.SaidGen, mine.SaidPax, Live.Gen, pax);
            Stamp(mine, now, pax, counted, passengers, say);
            if (set != null)
            {
                int cap = set.NumberOfCars + 1;
                int i = set.StartIndexForConnected(car, Car.LogicalEnd.A, IntegrationSet.EnumerationCondition.Coupled);
                bool stop = false;
                for (int n = 0; !stop && n < cap; n++)
                {
                    Car c = set.NextCarConnected(ref i, Car.LogicalEnd.A, IntegrationSet.EnumerationCondition.Coupled, out stop);
                    if (c == null) break;
                    if (!ReferenceEquals(c, car)) Stamp(Slot(c), now, pax, counted, passengers, say);
                }
            }
            if (DebugLog.On && say) DebugLog.Event(Main.Id, "classify", "car", car.id, "cars", counted, "passengerCars", passengers, "percent", Logic.Percent(passengers, counted), "threshold", Live.Threshold, "passenger", pax);
            return mine;
        }

        // said: the train's classify line is being written for this count. A changed answer forgets the car's limit lines, so a train that is a passenger train
        // again has them written again.
        private static void Stamp(Entry e, int now, bool pax, int counted, int passengers, bool said)
        {
            if (e.Pax != pax) e.LogBits = 0;
            e.Stamp = now; e.Gen = Live.Gen; e.Pax = pax; e.Counted = counted; e.Passengers = passengers;
            if (said) { e.SaidGen = Live.Gen; e.SaidPax = pax; }
        }
    }
}
