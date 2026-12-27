using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using RealFuels;
using RealFuels.Tanks;
using static World;

/// Liquid hydrogen and oxygen on a ship that you fly, and on the same ship while you are away: RealFuels' own boil-off code, first as it is
/// and then with AxeBoiloffWhileAway. The tanks are the two of the Moon base test in KSP, wrapped in 50 layers.
static partial class Suites
{
    static PhysicsGlobals _physics;
    static bool ThePhysics(ref PhysicsGlobals __result) { __result = _physics; return false; }

    /// Room for all the gas there is: what RealFuels hands on, in litres of gas.
    static double _gas;
    static bool TakeGas(double demand, ref double __result) { _gas -= demand; __result = demand; return false; }

    sealed class ColdTank
    {
        internal readonly ModuleFuelTanks Tank = Raw<ModuleFuelTanks>();
        readonly Part _part = Raw<Part>();
        readonly FlightIntegrator _fi = Raw<FlightIntegrator>();
        readonly List<(PartResource liquid, double heat)> _in = new List<(PartResource, double)>();        // kJ that boil away one litre
        readonly double _around;
        internal double Heat;                           // kJ that came in through the insulation
        internal double Coldest = double.MaxValue;
        internal double Warmer;                         // kelvin that RealFuels takes the wall to be warmer than the first liquid, in the last tick
        static readonly MethodInfo _wrap = typeof(ModuleFuelTanks).GetMethod("CalculateInsulation", Members);

        internal double Lost(int which = 0) => 1 - _in[which].liquid.amount / _in[which].liquid.maxAmount;
        internal double Left(int which = 0) => _in[which].liquid.amount;
        internal double Boiled => _in.Sum(l => (l.liquid.maxAmount - l.liquid.amount) * l.heat);
        internal double GasRate => ((Dictionary<string, double>)Get(Tank, "boiloffProducts")).Values.Sum();
        internal double TickLength => _fi.timeSinceLastUpdate;

        /// Tons, m2, layers, kelvin around it and of its skin. The tank starts as cold as it stays.
        internal ColdTank(double mass, double area, int layers, double around, double skin, double inside, params (FuelTank lining, double litres, double kgPerLitre, double vsp)[] liquids)
        {
            _around = around;
            _part.temperature = inside; _part.skinTemperature = skin;
            _part.thermalMass = mass * 800; _part.thermalMassReciprocal = 1 / _part.thermalMass;
            _part.partInfo = Bare<AvailablePart>();
            Part prefab = Raw<Part>(); prefab.skinInternalConductionMult = 1; prefab.analyticInternalInsulationFactor = 1; _part.partInfo.partPrefab = prefab;
            _part.analyticInternalInsulationFactor = 1; _part.analyticSkinInsulationFactor = 1;
            _part.vessel = Raw<Vessel>();
            Set(_part, "_resources", new PartResourceList(_part));
            foreach (FieldInfo f in typeof(ModuleFuelTanks).GetFields(Members).Where(f => !f.IsStatic && f.GetValue(Tank) == null && f.FieldType.IsGenericType && f.FieldType.GetConstructor(Type.EmptyTypes) != null))
                f.SetValue(Tank, Activator.CreateInstance(f.FieldType));                    // its lists and dictionaries
            Set(Tank, "part", _part, typeof(PartModule));
            Set(Tank, "totalTankArea", area); Set(Tank, "totalVolume", liquids.Sum(l => l.litres)); Set(Tank, "numberOfMLILayers", layers); Set(Tank, "_flightIntegrator", _fi);
            foreach ((FuelTank lining, double litres, double kgPerLitre, double vsp) in liquids)
            {
                var liquid = new PartResource(_part) { info = Bare<PartResourceDefinition>(), resourceName = lining.name, amount = litres, maxAmount = litres, _flowState = true };
                _part.Resources.dict[lining.name.GetHashCode()] = liquid;
                lining.density = kgPerLitre / 1000; lining.vsp = vsp; lining.totalArea = area * litres / liquids.Sum(l => l.litres);
                lining.boiloffProductResource = Bare<PartResourceDefinition>();
                Set(lining.boiloffProductResource, "_density", 1e-6f); Set(lining.boiloffProductResource, "_name", "Gas of " + lining.name);
                Set(lining, "module", Tank);
                ((List<FuelTank>)Get(Tank, "cryoTanks")).Add(lining);
                _in.Add((liquid, lining.density * vsp));
            }
        }

        static T Bare<T>() => (T)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T));

        /// One tick as KSP does it in time warp and when a ship loads.
        internal ColdTank Tick(double seconds)
        {
            _wrap.Invoke(Tank, null);
            _fi.timeSinceLastUpdate = seconds; _fi.isAnalytical = true;
            double rate = PhysicsGlobals.AnalyticLerpRateInternal * _part.analyticInternalInsulationFactor, skin = Math.Min(1, PhysicsGlobals.AnalyticLerpRateSkin * seconds);
            Heat += rate * seconds * (_around - _part.temperature) * _part.thermalMass;
            Tank.SetAnalyticTemperature(_fi, _around, UtilMath.LerpUnclamped(_part.temperature, _around, Math.Min(1, rate * seconds)), UtilMath.LerpUnclamped(_part.skinTemperature, _around, skin));
            _part.temperature = Tank.GetInternalTemperature(out _);
            _part.skinTemperature = Tank.GetSkinTemperature(out _);
            var flux = (List<double>)Get(Tank, "fluxInfo");
            FuelTank first = ((List<FuelTank>)Get(Tank, "cryoTanks"))[0];
            if (flux.Count > 0) Warmer = flux[0] * 1000 / first.totalArea * (first.wallThickness / first.wallConduction + first.insulationThickness / first.insulationConduction + 0.01 / first.resourceConductivity);
            Coldest = Math.Min(Coldest, _in.Min(l => l.liquid.amount));
            return this;
        }

        internal ColdTank Fly(double days, double warp = 100000) { double dt = 0.02 * warp; for (double t = days * 86400; t > 1; t -= dt) Tick(Math.Min(dt, t)); return this; }
        internal ColdTank Away(params double[] days) { foreach (double d in days) Tick(d * 86400).Fly(1, 1000); return this; }                    // a day on board after each absence
    }

    static FuelTank ForHydrogen() => new FuelTank { name = "LqdHydrogen", temperature = 21.82f, wallThickness = 0.0025, wallConduction = 205, insulationThickness = 0.0381, insulationConduction = 0.014, resourceConductivity = 0.072 };
    static FuelTank ForOxygen() => new FuelTank { name = "LqdOxygen", temperature = 94.25f, wallThickness = 0.0025, wallConduction = 16, insulationThickness = 0.01, insulationConduction = 0.02, resourceConductivity = 0.152 };

    static ColdTank Hydrogen(int layers = 50, double around = 253.07, double skin = 253.07, double mass = 0.65923) => new ColdTank(mass, 49.44, layers, around, skin, 22.091, (ForHydrogen(), 31000, 0.07085, 448500));
    static ColdTank Oxygen(int layers = 50, double around = 253.07, double skin = 253.07, double mass = 0.51940) => new ColdTank(mass, 30.61, layers, around, skin, 94.3036, (ForOxygen(), 15100, 1.141, 213000));

    static void Boiloff()
    {
        _physics = Raw<PhysicsGlobals>();
        Set(_physics, "spaceTemperature", 4.0); Set(_physics, "analyticLerpRateInternal", 0.0005); Set(_physics, "analyticLerpRateSkin", 0.002);
        Set(_physics, "conductionFactor", 5.0); Set(_physics, "skinInternalConductionFactor", 0.2); Set(_physics, "thermalConvergenceFactor", 0.63);      // Realism Overhaul's
        H.Patch(typeof(PhysicsGlobals).GetProperty("Instance", Members).GetGetMethod(), Mine("ThePhysics", typeof(Suites)));
        var settings = (RFSettings)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(RFSettings));
        settings.analyticInsulationMultiplier = 1; settings.QvCoefficient = 0.0028466;
        Set(null, "Instance", settings, typeof(RFSettings));

        Set(null, "_kerbalismFound", (bool?)true, typeof(Utilities));
        H.Patch(typeof(Part).GetMethod("RequestResource", new[] { typeof(int), typeof(double), typeof(ResourceFlowMode), typeof(bool) }), Mine("TakeGas", typeof(Suites)));

        var liquids = new[] { ("hydrogen", (Func<int, double, ColdTank>)((layers, mass) => Hydrogen(layers, mass: 0.65923 * mass))), ("oxygen", (layers, mass) => Oxygen(layers, mass: 0.51940 * mass)) };
        string Pct(double x) => (100 * x).ToString("0.0") + "%";
        bool Near(double a, double b, double by) => Math.Abs(a - b) < by * Math.Max(Math.Abs(b), 0.0005);

        // ---- RealFuels as it is
        ColdTank h = Hydrogen(skin: 269.548).Tick(20.02 * 86400), o = Oxygen(skin: 269.047).Tick(20.02 * 86400);
        double hydrogen = h.Lost() * 31000 * 0.07085, oxygen = o.Lost() * 15100 * 1.141;
        Is(Math.Abs(hydrogen - 47) < 3 && Math.Abs(oxygen - 172) < 8, $"RealFuels alone, 20 days away from the Moon base: {hydrogen:0} kg of hydrogen and {oxygen:0} kg of oxygen gone; in KSP it was 44 and 158");
        var flown = new Dictionary<string, double>();
        foreach ((string what, Func<int, double, ColdTank> make) in liquids)
        {
            ColdTank fly = make(50, 1).Fly(90), once = make(50, 1).Away(90), thrice = make(50, 1).Away(30, 30, 30);
            flown[what] = fly.Lost();
            Is(Near(fly.Boiled, fly.Heat, 0.02), $"{what}, 90 days on board: {Pct(fly.Lost())} gone, with as much heat as the insulation lets in ({fly.Boiled / 1000:0} of {fly.Heat / 1000:0} MJ)");
            Is(once.Boiled > 10 * fly.Heat && thrice.Lost() < 0.2 * once.Lost(), $"{what}, RealFuels alone: away for 90 days in one go {Pct(once.Lost())} is gone ({once.Boiled / 1000:0} MJ), away three times 30 days {Pct(thrice.Lost())}. That's the bug: it takes the wall to be {make(50, 1).Tick(90 * 86400).Warmer:0.0} K warmer than the {what} for 90 days, and really it is {fly.Warmer:0.00} K");
        }

        // ---- and with ours
        Is(H.CreateClassProcessor(typeof(RPAxe.AxeHarmony).Assembly.GetType("RPAxe.AxeBoiloffWhileAway", true)).Patch()?.Count > 0, "AxeBoiloffWhileAway fits RealFuels");
        foreach ((string what, Func<int, double, ColdTank> make) in liquids)
        {
            Is(make(50, 1).Fly(90).Lost() == flown[what], $"{what}: on board nothing changes");
            foreach (int layers in new[] { 10, 50, 100 })
                foreach (double mass in new[] { 1.0, 0.2 })                // a balloon tank settles five times faster
                {
                    double[] days = { 2, 20, 90, 365, 3650, 7300 };
                    var pairs = days.Select(d => (fly: make(layers, mass).Fly(d).Lost(), away: make(layers, mass).Tick(d * 86400).Lost())).ToArray();
                    Is(pairs.All(p => Near(p.away, p.fly, 0.03)), $"{what}, {layers} layers{(mass < 1 ? ", thin walls" : "")}: on board / away for " + string.Join(", ", days.Select((d, k) => $"{d} days {Pct(pairs[k].fly)} / {Pct(pairs[k].away)}")));
                }
        }
        ColdTank Sunny() => Hydrogen(skin: 269.548);
        double stay = Sunny().Fly(90).Lost(), leave = Sunny().Tick(90 * 86400).Lost();
        Is(Near(leave, stay, 0.03), $"left while the sun shone on its skin: {Pct(stay)} on board, {Pct(leave)} away");
        ColdTank dry = Hydrogen(10).Tick(20 * 365 * 86400.0);
        Is(dry.Left() == 0 && dry.Coldest == 0, "a tank that runs dry on the way is empty, not less");
        ColdTank bare = Hydrogen(0).Tick(86400), left = Hydrogen(0).Fly(1);
        Is(bare.Lost() <= 1 && Math.Abs(bare.Lost() - left.Lost()) < 0.15, $"without insulation a day costs {Pct(bare.Lost())}, on board {Pct(left.Lost())}");
        ColdTank Both() => new ColdTank(0.9, 60, 50, 253.07, 253.07, 22.091, (ForHydrogen(), 25000, 0.07085, 448500), (ForOxygen(), 9000, 1.141, 213000));
        ColdTank on = Both().Fly(120), off = Both().Tick(120 * 86400);
        Is(Near(off.Lost(), on.Lost(), 0.03) && off.Lost(1) == 0 && on.Lost(1) == 0, $"hydrogen and oxygen in one tank: {Pct(on.Lost())} on board and {Pct(off.Lost())} away of the hydrogen, none of the oxygen, which is far below its boiling point there");
        ColdTank gas = Oxygen(); _gas = 0; gas.Tick(90 * 86400);
        double average = gas.Lost() * 15100 * 1.141 / 1000 / 1e-6 / (90 * 86400);
        Is(Near(-gas.GasRate, average, 0.01), $"Kerbalism hears of the gas at the rate it came, {-gas.GasRate:0.000} l/s on average {average:0.000}");
        Is(gas.TickLength == 90 * 86400, "KSP finds its own tick again");
        ColdTank fresh = Hydrogen().Tick(double.MaxValue);
        Is(fresh.Lost() == 0, "a new ship has nothing to catch up on");
        var clock = Stopwatch.StartNew();
        ColdTank old = Hydrogen(100).Tick(3650 * 86400.0);
        Is(clock.ElapsedMilliseconds < 200, $"ten years are done in {clock.Elapsed.TotalMilliseconds:0} ms for a tank");
    }
}
