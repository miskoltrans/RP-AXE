using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using KERBALISM;
using RealFuels;
using UnityEngine;
using static World;
using Broker = KERBALISM.ResourceBroker;          // KSP has a ResourceBroker too

namespace BackgroundThrust
{
    /// The one method of Background Thrust that RP-AXE changes, as far as it matters here: it looks at every propellant.
    public class BackgroundEngine : PartModule
    {
        public ModuleEngines Engine { get; set; }
        public List<string> Tanks;
        private void UpdateBuffers() { Tanks = Engine.propellants.Select(p => p.name).ToList(); }
    }
}

/// Electric engines live with the power there is. RealFuels' engine, Kerbalism's books and RP-AXE's patches on both are the
/// real code; the sun, the reactor, the crew and the xenon are numbers.
static partial class Suites
{
    const string EC = "ElectricCharge";
    static double _step = 0.02, _xenon = 1e6;
    static readonly HashSet<string> _drawn = new HashSet<string>();
    static bool TickLength(ref float __result) { __result = (float)_step; return false; }
    static bool IspOf(FloatCurve __instance, ref float __result) { __result = _isp.TryGetValue(__instance, out float x) ? x : 0; return false; }
    static readonly Dictionary<FloatCurve, float> _isp = new Dictionary<FloatCurve, float>();
    static bool DrawFrom(int resourceID, double demand, ref double __result)
    {
        bool xenon = resourceID == "XenonGas".GetHashCode();
        _drawn.Add(xenon ? "XenonGas" : resourceID == EC.GetHashCode() ? EC : "" + resourceID);
        __result = xenon ? Math.Min(demand, _xenon) : demand;
        if (xenon) _xenon -= __result;
        return false;
    }
    static bool GoesOut(ModuleEngines __instance) { __instance.flameout = true; __instance.status = "Flame-Out!"; __instance.currentThrottle = 0; return false; }
    static bool IsLit(ModuleEngines __instance) { __instance.flameout = false; __instance.status = "Nominal"; return false; }

    sealed class PowerShip
    {
        internal readonly Vessel V = Raw<Vessel>();
        internal readonly VesselData Vd = Raw<VesselData>();
        internal readonly VesselResources Books = new VesselResources();
        internal readonly List<ModuleEnginesRF> Engines = new List<ModuleEnginesRF>();
        internal readonly PartResource Battery;
        internal Func<double, double, double> Sun = (t, dt) => 0;   // kW of the panels
        internal double Load, Crew, Time, Used, Paid, Made, Hungry, Lowest = 1;
        internal bool Synced = true;
        internal double Straight;                                  // kW of a generator as KSP has it: into the battery, and Kerbalism finds out later
        internal RPAxe.ModuleAxeEngineGenerator Generator;
        readonly Part _part = Raw<Part>();
        readonly List<PartModule> _modules = new List<PartModule>();
        readonly PartResource _reactor;
        Broker _life = Broker.GetOrCreate("scrubber", Broker.BrokerCategory.ECLSS, "scrubber");
        KERBALISM.Process _process;

        PartResource Tank(string name, double amount, double max)
        {
            var def = Raw<PartResourceDefinition>(); Set(def, "_id", name.GetHashCode()); Set(def, "_resourceFlowMode", ResourceFlowMode.ALL_VESSEL);
            var r = new PartResource(_part) { info = def, resourceName = name, amount = amount, maxAmount = max, _flowState = true };
            _part.Resources.dict.Add(name.GetHashCode(), r);
            return r;
        }

        internal PowerShip(double battery, double reactor = 0)
        {
            V.id = Guid.NewGuid(); V.loaded = true; V.parts = new List<Part> { _part }; V.ctrlState = Raw<FlightCtrlState>(); V.ctrlState.mainThrottle = 1;
            _part.vessel = V; Set(_part, "modules", Raw<PartModuleList>()); Set(_part.Modules, "modules", _modules); Set(_part, "_resources", new PartResourceList(_part));
            V.orbitDriver = Raw<OrbitDriver>(); V.orbitDriver.orbit = Raw<Orbit>(); V.orbit.referenceBody = Raw<CelestialBody>(); V.orbit.referenceBody.isStar = true;
            Set(Vd, "supplies", new Dictionary<string, SupplyData>());
            Battery = Tank(EC, battery, battery);
            if (reactor > 0)
            {
                _reactor = Tank("_Reactor", 1, 1); Tank("Uranium", 1e9, 1e9);
                _process = Raw<KERBALISM.Process>(); _process.modifiers = new List<string> { "_Reactor" };
                _process.inputs = new Dictionary<string, double> { ["Uranium"] = 1e-6 }; _process.outputs = new Dictionary<string, double> { [EC] = reactor };
                _process.broker = Broker.GetOrCreate("reactor", Broker.BrokerCategory.Converter, "reactor");
            }
        }

        internal PowerShip Around(double radius, double gm, double altitude)
        {
            Orbit o = V.orbit; o.referenceBody.isStar = false; o.referenceBody.Radius = radius; o.semiMajorAxis = radius + altitude; o.eccentricity = 0;
            o.h = new Vector3d(0, 0, Math.Sqrt(gm * (radius + altitude)));
            return this;
        }

        /// NSTAR: 92 mN, 3100 s, 2.3 kW.
        internal ModuleEnginesRF Engine(double kw = 2.312, float isp = 3100, double ratio = 4498.92)
        {
            var e = Raw<ModuleEnginesRF>();
            e.part = _part; _modules.Add(e);
            e.atmosphereCurve = Raw<FloatCurve>(); _isp[e.atmosphereCurve] = isp;
            e.throttleCurve = Raw<FloatCurve>(); Set(e.throttleCurve, "_maxTime", float.MinValue);
            Propellant P(string n, float r) => new Propellant { name = n, id = n.GetHashCode(), ratio = r, displayName = n, actualTotalAvailable = 1e6, totalResourceCapacity = 1e6 };
            e.propellants = new List<Propellant> { P("XenonGas", 1), P(EC, (float)ratio) };
            foreach (Propellant p in e.propellants) Set(p, "flowMode", ResourceFlowMode.ALL_VESSEL);
            e.mixtureDensityRecip = 1 / 5.894e-6;
            e.maxFuelFlow = (float)(kw / ratio / e.mixtureDensityRecip); e.minFuelFlow = 0.2f * e.maxFuelFlow;
            e.thrustPercentage = 100; e.throttleResponseRate = 31.5f; e.throttleDownMult = 100; e.throttleClamp = 0.005f; e.throttlePressureFedStartupMult = 5;
            e.throttleIgniteLevelMult = e.throttleStartupMult = e.throttleStartedMult = 1;
            e.EngineIgnited = true; e.ignitionThreshold = 0.1f; e.clampPropReceived = false; e.status = "Nominal"; e.flowMult = 1; e.multFlow = 1; Set(e, "ignited", true); Set(e, "calculatedResiduals", 0.008);
            Engines.Add(e);
            return e;
        }

        /// One physics tick of the game: Kerbalism first, then the parts. Returns the thrust of the engines, 1 = all of it.
        internal double Tick(double dt)
        {
            _step = dt; UnityEngine.Stub.now += 0.02f; Time += dt;
            // Kerbalism: what runs at its own pace, then the books
            ResourceInfo ec = Books.GetResource(V, EC);
            if (Load > 0) ec.Consume(Load * dt, Broker.Command);
            var recipes = new List<(ResourceRecipe r, bool crew)>();
            if (Crew > 0) { var r = new ResourceRecipe(_life); r.AddInput(EC, Crew * dt); r.AddOutput("Oxygen", 1, true); Books.AddRecipe(r); recipes.Add((r, true)); }
            if (_process != null && _reactor.amount > 0)
            {
                var r = new ResourceRecipe(_process.broker);
                r.AddInput("Uranium", _process.inputs["Uranium"] * dt); r.AddOutput(EC, _process.outputs[EC] * dt, false); Books.AddRecipe(r);
            }
            if (Generator != null)                                     // what Kerbalism does with everything that has a ResourceUpdate
            {
                var change = new List<KeyValuePair<string, double>>(); Broker who = Broker.GetOrCreate(Generator.ResourceUpdate(null, change));
                foreach (KeyValuePair<string, double> c in change) Books.Produce(V, c.Key, c.Value * dt, who);
            }
            Profile.processes = _process == null ? new List<KERBALISM.Process>() : new List<KERBALISM.Process> { _process };
            if (Synced)
            {
                Books.Sync(V, Vd, dt);
                foreach (var x in recipes.Where(x => x.crew)) Hungry = Math.Max(Hungry, (double)Get(x.r, "left"));
                foreach (var b in Vd.Supply(EC).ResourceBrokers)
                    if (b.broker.Title == "Electric engine") Paid -= b.rate * dt; else if (b.broker == Broker.SolarPanel || b.broker == _process?.broker) Made += b.rate * dt;
                if (ec.Capacity > 0) Lowest = Math.Min(Lowest, ec.Level);
            }
            // the parts
            Battery.amount = Math.Min(Battery.maxAmount, Battery.amount + Straight * dt);
            double sun = Sun(Time, dt);
            if (sun > 0) ec.Produce(sun * dt, Broker.SolarPanel);
            double thrust = 0, full = 0;
            foreach (ModuleEnginesRF e in Engines)
            {
                Propellant p = e.propellants.First(x => x.name == EC);
                p.actualTotalAvailable = Battery.amount; p.totalResourceCapacity = Battery.maxAmount; e.propellants.First(x => x.name == "XenonGas").actualTotalAvailable = _xenon;
                full += e.maxFuelFlow;
                if (!e.EngineIgnited || e.flameout) continue;
                if (!e.PropellantAvailable()) { e.flameout = true; continue; }       // RealFuels puts it out for good
                e.requestedThrottle = V.ctrlState.mainThrottle * 0.01f * e.thrustPercentage;
                e.UpdateThrottle();
                double flow = e.flowMult * e.maxFuelFlow * e.currentThrottle;
                double got = e.RequestPropellant(flow * dt);
                thrust += flow * got;
                Used += flow * got * dt * e.mixtureDensityRecip * p.ratio;
                AfterTick.Invoke(null, new object[] { e });
            }
            return thrust / full;
        }
        static readonly System.Reflection.MethodInfo AfterTick = typeof(RPAxe.AxeHarmony).Assembly.GetType("RPAxe.AxeElectricPowerPatches").GetMethod("AfterTick", Members);

        /// Up through the warp speeds as a player does it. KSP takes a second for each, so the ticks get longer and longer.
        internal void WarpTo(double rate)
        {
            double at = 1;
            foreach (double next in Warps.Where(w => w > 1 && w <= rate))
            {
                for (int i = 1; i <= 50; i++) Tick(0.02 * (at + (next - at) * i / 50));
                at = next;
            }
        }

        /// Holds a warp speed. Returns the mean thrust of the last half.
        internal double Fly(double rate, int ticks)
        {
            double sum = 0, time = 0;
            for (int i = 0; i < ticks; i++) { double x = Tick(0.02 * rate); if (i >= ticks / 2) { sum += x * _step; time += _step; } }
            return sum / time;
        }
        internal void Clear() { Used = Paid = Made = Hungry = 0; Lowest = 1; }
    }

    static readonly double[] Warps = { 1, 100, 1000, 10000, 100000, 1000000, 6000000 };
    static bool Near(double a, double b, double by = 0.01) => Math.Abs(a - b) <= by;
    static string Pc(double x) => (100 * x).ToString("0.#") + "%";

    static void Power()
    {
        Set(null, "Instance", System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(KSP.Localization.Localizer)), typeof(KSP.Localization.Localizer));      // Kerbalism's names ask for it
        H.Patch(typeof(TimeWarp).GetProperty("fixedDeltaTime").GetGetMethod(), Mine("TickLength", typeof(Suites)));
        H.Patch(typeof(FloatCurve).GetMethod("Evaluate", new[] { typeof(float) }), Mine("IspOf", typeof(Suites)));
        H.Patch(typeof(Part).GetMethod("RequestResource", new[] { typeof(int), typeof(double), typeof(ResourceFlowMode) }), Mine("DrawFrom", typeof(Suites)));
        H.Patch(typeof(ModuleEngines).GetMethod("Flameout"), Mine("GoesOut", typeof(Suites)));
        H.Patch(typeof(ModuleEngines).GetMethod("UnFlameout"), Mine("IsLit", typeof(Suites)));

        // --- RealFuels alone: what this is about
        var alone = new PowerShip(2000) { Sun = (t, dt) => 0.908 }; ModuleEnginesRF nstar = alone.Engine();
        nstar.propellants[1].actualTotalAvailable = 10; nstar.propellants[1].totalResourceCapacity = 2000;
        Is(!nstar.PropellantAvailable(), "RealFuels alone: with 0.5% in the battery the engine goes out");

        // --- the patches
        int before = Errors.Count;
        foreach (string t in new[] { "AxeElectricPowerPatches", "AxeElectricNoBuffer" })
            Is(H.CreateClassProcessor(typeof(RPAxe.AxeHarmony).Assembly.GetType("RPAxe." + t, true)).Patch()?.Count > 0, t + " fit RealFuels, KSP and this Kerbalism");

        // --- panels that are too small
        const double Want = 2.312;
        foreach (double w in Warps)
        {
            var s = new PowerShip(2000) { Sun = (t, dt) => 0.908, Load = 0.1 }; ModuleEnginesRF e = s.Engine();
            s.Battery.amount = 520; s.WarpTo(w); s.Clear();
            double x = s.Fly(w, w < 100 ? 40000 : 3000);
            Is(Near(x, 0.808 / Want, 0.012) && !e.flameout && s.Lowest > 0.24, "panels for 35% at " + w.ToString("N0") + "x: pushes with " + Pc(x) + ", battery never below " + Pc(s.Lowest) + ", gauge " + e.status);
            Is(Near(s.Paid / s.Used, 1, 0.01), "  and pays for it: " + Pc(s.Paid / s.Used));
        }

        // --- enough of everything
        foreach (double w in Warps)
        {
            var s = new PowerShip(2000) { Sun = (t, dt) => 5, Load = 0.1, Crew = 0.5 }; ModuleEnginesRF e = s.Engine(); s.Engine();
            s.Engines[1].thrustPercentage = 25;                        // 40% of its power: the lowest throttle is 20%
            s.WarpTo(w); s.Clear(); double x = s.Fly(w, 400);
            Is(Near(x, 0.7, 0.002) && e.status == "Nominal" && s.Lowest > 0.95 && s.Hungry == 0, "two engines and a crew with enough power at " + w.ToString("N0") + "x: " + Pc(x) + " of both, battery full");
        }

        // --- a reactor with a small battery
        foreach (double w in Warps)
        {
            var s = new PowerShip(300, 10) { Load = 0.5, Crew = 0.5 }; ModuleEnginesRF e = s.Engine(5);
            double x = s.Fly(w, 200), first = s.Tick(0.02 * w);
            Is(Near(x, 1, 0.001) && s.Hungry == 0 && s.Lowest > 0.2, "10 kW reactor, 5 kW engine, straight at " + w.ToString("N0") + "x: " + Pc(x));
            var b = new PowerShip(300, 10) { Load = 0.5, Crew = 0.5 }; ModuleEnginesRF big = b.Engine(35);
            double y = b.Fly(w, w < 100 ? 20000 : 1000);
            Is(Near(y, 9 / 35.0, 0.004) && b.Hungry == 0 && b.Lowest > 0.2, "  and a 35 kW engine: " + Pc(y) + ", life support always served, battery never below " + Pc(b.Lowest));
        }

        // --- nights in a low orbit: 58 min sun, 36 min night
        double day = 3500, night = 2160;
        double Lit(double t) => Math.Floor(t / (day + night)) * day + Math.Min(day, t % (day + night));      // seconds of sun up to now
        foreach (bool mean in new[] { false, true })                    // Kerbalism can take the sun of each tick, or the mean of the orbit
            foreach (double w in new double[] { 100, 1000, 10000, 50000, 100000, 1000000 }.Where(w => !mean || w > 6000))
                foreach (double battery in new double[] { 1500, 20000 })
                {
                    var s = new PowerShip(battery) { Load = 0.2, Crew = 0.1 }.Around(6371e3, 3.986e14, 800e3); ModuleEnginesRF e = s.Engine();
                    s.Sun = (t, dt) => 6 * (mean && dt > 120 ? day / (day + night) : (Lit(t + dt) - Lit(t)) / dt);
                    s.WarpTo(w); s.Clear();
                    double x = s.Fly(w, (int)Math.Max(1000, 6 * (day + night) / (0.02 * w)));
                    Is(!e.flameout && s.Hungry < 1e-9 && s.Lowest > 0.1 && Near(s.Paid / s.Used, 1, 0.01) && x > (battery > 9000 || mean ? 0.95 : 0.55), battery.ToString("N0") + " kJ in a low orbit at " + w.ToString("N0") + "x" + (mean ? ", mean sun" : "")
                        + ": pushes with " + Pc(x) + " on average, goes on by itself, crew served, battery never below " + Pc(s.Lowest) + ", paid " + Pc(s.Paid / s.Used));
                }

        // --- flying away from the sun at the highest speed, with a crew
        {
            double au = 1; var s = new PowerShip(1000) { Load = 0.2, Crew = 1.5 }; s.Sun = (t, dt) => 12 / (au * au); s.Engine();
            s.WarpTo(6000000); s.Clear();
            for (int i = 0; i < 200; i++) { au *= 1.004; s.Tick(120000); }       // to 2.2 AU, where the panels still feed the crew
            Is(s.Hungry < 1e-9 && s.Lowest > 0.2, "outward at 6,000,000x, 0.8% less sun every tick: life support always served, battery never below " + Pc(s.Lowest) + ", paid " + Pc(s.Paid / s.Used));
        }

        // --- the sun goes down in the middle of long ticks, crewed
        {
            bool up = true; var s = new PowerShip(1000) { Load = 0.2, Crew = 1.5, Sun = (t, dt) => up ? 8 : 0 }; s.Engine();
            s.Fly(1, 100); s.Clear();
            for (int i = 0; i < 20; i++) { up = true; s.Tick(300); s.Tick(300); up = false; s.Tick(300); }
            Is(s.Hungry < 1e-9, "the sun goes down between two ticks of 5 minutes: the engine takes nothing from the crew (battery down to " + Pc(s.Lowest) + ")");
        }

        // --- up and down through the warp speeds
        {
            var s = new PowerShip(2000) { Sun = (t, dt) => 0.908, Load = 0.1 }; ModuleEnginesRF e = s.Engine(); s.Fly(1, 100); s.Clear();
            int gone = 0; double last = 1;
            foreach (double w in new double[] { 100, 10000, 1000000, 6000000, 1000000, 1000, 1, 100000, 1 })
            {
                for (int i = 1; i <= 50; i++) if (s.Tick(0.02 * (last + (w - last) * i / 50)) < 0.1) gone++;
                for (int i = 0; i < 200; i++) if (s.Tick(0.02 * w) < 0.1) gone++;
                last = w;
            }
            Is(gone <= 12 && !e.flameout && s.Lowest > 0.2 && Near(s.Paid / s.Used, 1, 0.02), "through the warp speeds and back: no push in " + gone + " of 2,250 ticks, battery never below " + Pc(s.Lowest) + ", paid " + Pc(s.Paid / s.Used));
        }

        // --- the reactor goes off, and on again
        {
            var s = new PowerShip(3000, 10) { Load = 0.5, Crew = 0.5 }; ModuleEnginesRF e = s.Engine(5); s.Fly(1000, 200); s.Clear();
            PartResource run = (PartResource)Get(s, "_reactor"); run.amount = 0;
            double off = s.Fly(100, 600); string dark = e.status; run.amount = 1; double on = s.Fly(100, 1000);
            Is(off < 0.05 && dark == "Waiting for power" && Near(on, 1, 0.001) && e.status == "Nominal" && s.Hungry == 0, "reactor off: \"" + dark + "\"; on again: " + Pc(on) + ", nobody touched the engine");
        }

        // --- RealFuels keeps an eye on the xenon only
        {
            var s = new PowerShip(2000) { Sun = (t, dt) => 3 }; ModuleEnginesRF e = s.Engine(); _drawn.Clear(); s.Fly(1, 50);
            Is(_drawn.SetEquals(new[] { "XenonGas" }) && e.propellants.Count == 2, "the engine draws xenon from its tank and nothing from the battery");
            _xenon = 0; s.Tick(0.02); Is(e.flameout && e.propellants.Count == 2, "without xenon it goes out"); _xenon = 1e6;
        }

        // --- the cheat BetterTimeWarp switches on above 100,000x changes nothing
        {
            var s = new PowerShip(2000) { Sun = (t, dt) => 0.908, Load = 0.1 }; s.Engine(); CheatOptions.InfiniteElectricity = true;
            double x = s.Fly(100000, 1000); CheatOptions.InfiniteElectricity = false;
            Is(Near(x, 0.35), "free electricity above 100,000x is not used: " + Pc(x));
            var p = new PowerShip(2000) { Sun = (t, dt) => 0.908, Load = 0.1 }; p.Engine(); CheatOptions.InfinitePropellant = true;
            double y = p.Fly(1000, 100); CheatOptions.InfinitePropellant = false;
            Is(Near(y, 1) && p.Paid == 0 && p.Lowest > 0.95, "the player's own cheat for infinite propellant gives full thrust and takes no electricity: battery never below " + Pc(p.Lowest));
        }

        // --- everybody else
        {
            var s = new PowerShip(2000) { Sun = (t, dt) => 0.1 }; ModuleEnginesRF pump = s.Engine(2.3, 343); _drawn.Clear(); double x = s.Fly(1, 100);
            Is(Near(x, 1) && pump.flowMult == 1 && _drawn.Contains(EC), "an engine with electric pumps is left alone");
            var dead = new PowerShip(2000) { Sun = (t, dt) => 0.1, Synced = false }; ModuleEnginesRF e = dead.Engine(); dead.Fly(1, 60); _drawn.Clear(); dead.Fly(1, 10);
            Is(e.flowMult == 1 && _drawn.Contains(EC), "a ship whose books nobody keeps draws from its battery, not for free");
        }

        // --- Background Thrust
        {
            var s = new PowerShip(2000) { Sun = (t, dt) => 3 }; ModuleEnginesRF e = s.Engine(), pump = s.Engine(2.3, 343);
            var b = Raw<BackgroundThrust.BackgroundEngine>(); b.Engine = e; typeof(BackgroundThrust.BackgroundEngine).GetMethod("UpdateBuffers", Members).Invoke(b, null);
            Is(b.Tanks.SequenceEqual(new[] { "XenonGas" }) && e.propellants.Count == 2, "Background Thrust builds no hidden battery");
            b.Engine = pump; typeof(BackgroundThrust.BackgroundEngine).GetMethod("UpdateBuffers", Members).Invoke(b, null);
            Is(b.Tanks.Count == 2, "  except for engines with electric pumps");
        }

        // --- the generator of an engine that burns for months: KSP's own one, and ours
        {
            Set(null, "EnforceCoherency", true, typeof(Settings));
            H.Patch(typeof(TimeWarp).GetProperty("CurrentRate").GetGetMethod(), Mine("WarpRate", typeof(Suites)));
            H.Patch(typeof(Lib).GetMethod("StopWarp", Members), Mine("EndsWarp", typeof(Suites)));
            foreach (var post in typeof(Message).GetMethods(Members).Where(m => m.Name == "Post")) H.Patch(post, Mine("Says", typeof(Suites)));
            var old = new PowerShip(500) { Straight = 300, Load = 0.5 }; _ended = 0; old.Fly(1000, 200); int slow = _ended; old.Fly(10000, 200);
            Is(slow == 0 && _ended > 100, "a generator as KSP has it: Kerbalism leaves it alone at 1,000x, at 10,000x it ends time warp");
            var burn = Raw<ModuleEnginesRF>(); burn.maxThrust = burn.finalThrust = 0.043f;
            var other = Raw<ModuleEnginesRF>(); other.maxThrust = 4.651f;                      // the second mode of the afterburning one
            var ours = Raw<RPAxe.ModuleAxeEngineGenerator>(); ours.power = 300; Set(ours, "_engines", new List<ModuleEngines> { burn, other });
            foreach (double w in Warps)
            {
                var s = new PowerShip(500) { Generator = ours, Load = 17.5, Crew = 0.5 }; _ended = 0; s.Fly(w, 300);
                Is(_ended == 0 && s.Lowest > 0.99 && s.Hungry == 0 && ours.now == 300, "ours at " + w.ToString("N0") + "x: time warp goes on, 18 kW out of a battery of 500 kJ, which is never below " + Pc(s.Lowest));
            }
            burn.finalThrust = 0.0215f; var half = new PowerShip(500) { Generator = ours, Load = 1 }; half.Tick(0.02); float now = ours.now;
            burn.finalThrust = 0; half.Fly(1, 100); float off = ours.now; double left = half.Battery.amount;
            other.finalThrust = 4.651f; half.Tick(0.02);
            Is(Near(now, 150) && off == 0 && left < 500 && ours.now == 300 && half.Battery.amount > left, "at half the thrust it makes " + now + " kW, nothing when the engine is off, and all of it in the engine's other mode");
        }
        Is(Errors.Count == before, "nothing was logged as an error");
    }

    static int _ended;
    static bool WarpRate(ref float __result) { __result = (float)(_step / 0.02); return false; }
    static bool EndsWarp() { _ended++; return false; }
    static bool Says() => false;
}
