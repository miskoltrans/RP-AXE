using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using KSP.UI.Screens;
using RPAxe;
using UnityEngine;
using static World;

/// The burn helper. KSP's orbits, markers and save data and the helper are the real code. A ship on rails follows its orbit; a
/// ship in normal time is one part whose forces the test turns into speed, as the physics engine would.
static partial class Suites
{
    const double SunGm = 1.32712440018e20, EarthGm = 3.986004418e14, Au = 1.495978707e11, Day = 86400;

    static double _tick = 0.02, _bodyMass;
    static int _rate;
    static readonly float[] Rates = { 1, 5, 10, 50, 100, 1000, 10000, 100000, 1000000 };
    static readonly List<string> _said = new List<string>();
    static readonly List<int> _stops = new List<int>();
    static bool _power = true, _steer = true, _mj;
    static Vector3 _ahead = Vector3.up;
    static List<AxeSmallDrive> _small = new List<AxeSmallDrive>();
    static readonly Dictionary<string, PartResourceDefinition> _defs = new Dictionary<string, PartResourceDefinition>();

    static bool WarpTick(ref float __result) { __result = (float)_tick; return false; }
    static bool BaseTick(ref float __result) { __result = 0.02f; return false; }
    static bool RateIndex(ref int __result) { __result = _rate; return false; }
    static bool Rate(ref float __result) { __result = Rates[_rate]; return false; }
    static bool SetRate(int rate_index) { _rate = rate_index; _tick = 0.02 * Rates[_rate]; _stops.Add(rate_index); return false; }
    static bool Screen(string message) { _said.Add(message); return false; }
    static bool Definition(string name, ref PartResourceDefinition __result) { _defs.TryGetValue(name, out __result); return false; }
    static bool Power_(ref bool __result) { __result = _power; return false; }
    static bool Steer(ref bool __result) { __result = _steer; return false; }
    static bool Drives(ref List<AxeSmallDrive> __result) { __result = _small; return false; }
    static bool MechJeb(ref bool __result) { __result = _mj; return false; }
    static bool Ahead(ref Vector3 __result) { __result = -_ahead; return false; }       // engines push away from their nozzle's forward
    static bool BodyMass(ref float __result) { __result = (float)_bodyMass; return false; }
    static bool Enabled(ref bool __result) { __result = true; return false; }
    static bool NoGender(string inputString, ref string __result) { __result = inputString; return false; }

    static CelestialBody Planet(string name, double gm, double radius, double soi, CelestialBody parent = null, Orbit o = null)
    {
        var b = Raw<CelestialBody>();
        b.bodyName = b.bodyDisplayName = name; b.gravParameter = gm; b.Radius = radius; b.sphereOfInfluence = soi; b.orbitingBodies = new List<CelestialBody>();
        Set(b, "_position", Vector3d.zero);
        if (parent == null) return b;
        var d = Raw<OrbitDriver>();
        Set(d, "orbit", o); d.celestialBody = b; d.referenceBody = parent; d.updateMode = OrbitDriver.UpdateMode.UPDATE;
        b.orbitDriver = d; parent.orbitingBodies.Add(b); Clock.orbits.Add(d);
        return b;
    }

    static Orbit Course(CelestialBody around, double a, double e, double inc, double lan, double argPe, double m0, double epoch = 0)
    {
        var o = new Orbit(inc, e, a, lan, argPe, m0, epoch, around); o.Init(); o.UpdateFromUT(Clock.time);
        o.StartUT = Clock.time; o.EndUT = double.IsInfinity(o.period) ? 1e12 : Clock.time + o.period; o.activePatch = true; o.patchEndTransition = Orbit.PatchTransitionType.FINAL;
        return o;
    }

    /// The path a marker leads to, worked out on a copy.
    static Orbit After(Orbit path, double ut, Vector3d dv)
    {
        var o = new Orbit(path); Vector3d p = path.getRelativePositionAtUT(ut), v = path.getOrbitalVelocityAtUT(ut);
        o.UpdateFromStateVectors(p, v + AxeBurnMath.FromMarker(p, v, dv), path.referenceBody, ut);
        return o;
    }
    /// Distance between two paths a day after `ut`, in metres.
    static double Apart(Orbit a, Orbit b, double ut) => (a.getRelativePositionAtUT(ut + Day) - b.getRelativePositionAtUT(ut + Day)).magnitude;

    static Part Prefab()
    {
        var p = Raw<Part>(); var m = Raw<ModuleAxeBurnHelper>();
        m.smallLimit = 100; m.exactLimit = 2; m.exactBurns = true; m.moduleValuesInit();
        return p;
    }
    static void moduleValuesInit(this ModuleAxeBurnHelper m) { m.exactTech = m.smallTech = ""; }

    static Part WithModules(Part p, params PartModule[] modules)
    {
        var list = Raw_<PartModuleList>(); Set(list, "modules", modules.ToList()); Set(p, "modules", list); Set(p, "cachedModuleLists", new Dictionary<Type, List<PartModule>>());
        return p;
    }
    static T Raw_<T>() => (T)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(T));

    sealed class Flyer
    {
        internal readonly Vessel V = Raw<Vessel>();
        internal readonly ModuleAxeBurnHelper Switch = Raw<ModuleAxeBurnHelper>();
        internal readonly ModuleEngines Main = Raw<ModuleEngines>();
        internal readonly Part Hull = Raw<Part>();
        internal double Engine;                // kN of the main engine
        internal bool Solid, Background;       // it burns with the throttle closed; it burns in time warp, too
        internal PatchedConicSolver Map;
        internal Orbit O => V.orbit;

        internal Flyer(Orbit o, bool loaded, string name = "Probe")
        {
            V.id = Guid.NewGuid(); V.vesselName = name; V.loaded = loaded; V.packed = !loaded; V.situation = Vessel.Situations.ORBITING;
            V.orbitDriver = Raw<OrbitDriver>(); V.orbitDriver.vessel = V; V.orbitDriver.updateMode = OrbitDriver.UpdateMode.UPDATE; Set(V.orbitDriver, "orbit", o);
            V.flightPlanNode = new ConfigNode("FLIGHTPLAN"); V.ctrlState = Raw_<FlightCtrlState>();
            Switch.moduleValuesInit(); Switch.smallLimit = 100; Switch.exactLimit = 2; Switch.exactBurns = Switch.smallBurns = true;
            Fg.vessels.Add(V);
        }

        // -------------------------------------------------------------- far away: only save data
        internal ProtoVessel Data;
        internal Flyer Stage(int stage, double dry, uint id, params (string name, double amount)[] tanks)
        {
            if (Data == null) { Data = Raw_<ProtoVessel>(); Data.protoPartSnapshots = new List<ProtoPartSnapshot>(); Data.flightPlan = V.flightPlanNode; V.protoVessel = Data; }
            var p = Raw_<ProtoPartSnapshot>();
            p.mass = (float)dry; p.flightID = id; p.inverseStageIndex = stage; p.modules = new List<ProtoPartModuleSnapshot>(); p.resources = new List<ProtoPartResourceSnapshot>();
            foreach ((string name, double amount) in tanks)
            {
                var n = new ConfigNode("RESOURCE"); n.AddValue("name", name); n.AddValue("amount", amount); n.AddValue("maxAmount", amount); n.AddValue("flowState", true);
                p.resources.Add(new ProtoPartResourceSnapshot(n));
            }
            p.partInfo = Raw_<AvailablePart>(); p.partInfo.partPrefab = WithModules(Raw<Part>(), Switch);
            Data.protoPartSnapshots.Add(p);
            return this;
        }
        internal Flyer Helper(bool on, params AxeSmallDrive[] drives)
        {
            var n = new ConfigNode("MODULE"); n.AddValue("name", ModuleAxeBurnHelper.Name); n.AddValue("smallBurns", on); n.AddValue("steers", _steer);
            n.AddValue("thrusters", AxeSmallDrive.Write(drives));
            Data.protoPartSnapshots[0].modules.Add(new ProtoPartModuleSnapshot(n));
            return this;
        }
        internal double Left(int part, string name) => Data.protoPartSnapshots[part].resources.First(r => r.resourceName == name).amount;
        internal Flyer Mark(double ut, Vector3d dv)
        {
            var n = V.flightPlanNode.AddNode("MANEUVER"); n.AddValue("UT", ut.ToString("R")); n.AddValue("dV", dv.x.ToString("R") + "," + dv.y.ToString("R") + "," + dv.z.ToString("R"));
            return this;
        }
        internal int Marks => Map != null ? Map.maneuverNodes.Count : V.flightPlanNode.CountNodes;

        // -------------------------------------------------------------- on screen: one part with an engine, a tank and a map
        internal PartResource Tank;
        internal Flyer Loaded(double dry, string fuel, double amount)
        {
            Hull.mass = (float)dry; Hull.vessel = V; Set(Hull, "_resources", new PartResourceList(Hull)); Set(Hull, "rb", Raw<Rigidbody>()); Hull.physicalSignificance = Part.PhysicalSignificance.FULL;
            Tank = new PartResource(Hull) { info = _defs[fuel], resourceName = fuel, amount = amount, maxAmount = amount, _flowState = true };
            Hull.Resources.dict.Add(fuel.GetHashCode(), Tank);
            Main.thrustTransforms = new List<Transform> { Raw<Transform>() }; Main.thrustTransformMultipliers = new List<float> { 1 }; Main.EngineIgnited = true; Set(Main, "isEnabled", true);
            WithModules(Hull, Switch, Main); Switch.part = Hull; Main.part = Hull;
            V.parts = new List<Part> { Hull }; V.rootPart = Hull; Fg.activeVessel = V; FlightGlobals.ready = true;
            Map = Raw<PatchedConicSolver>(); Map.obtDriver = V.orbitDriver; Map.maneuverNodes = new List<ManeuverNode>(); Map.patches = new List<Orbit> { O, new Orbit(), new Orbit() }; Map.flightPlan = new List<Orbit>();
            Set(Map, "parameters", new PatchedConics.SolverParameters()); Set(Map, "patchLimit", 2); V.patchedConicSolver = Map;
            return this;
        }
        /// KSP itself works out where the marker leads.
        internal ManeuverNode Node(double ut, Vector3d dv)
        {
            var n = new ManeuverNode { UT = ut, DeltaV = dv, solver = Map }; Map.maneuverNodes.Add(n); Map.UpdateFlightPlan();
            return n;
        }

        /// One tick: the clock and the ship on rails, then the engines, then the helper, then what the forces did.
        internal void Step(AxeBurnHelper h)
        {
            Clock.time += _tick; Stub.now += 0.02f;
            foreach (Flyer f in Fleet) f.O.UpdateFromUT(Clock.time);
            double m = 0;
            if (V.loaded)
            {
                m = V.GetTotalMass(); _bodyMass = m;
                Main.finalThrust = (!V.packed || Background) && (Solid || FlightInputHandler.state.mainThrottle > 0) ? (float)Engine : 0;
                V.ctrlState.mainThrottle = FlightInputHandler.state.mainThrottle;
            }
            Fixed.Invoke(h, null);
            if (V.loaded && V.packed && Main.finalThrust > 0) AxeBurnHelper.Kick(V, O, Clock.time, ((Vector3d)_ahead * (Main.finalThrust / m * _tick)).xzy);
            if (!V.loaded || V.packed) return;
            Vector3d a = (Hull.force + (Vector3d)_ahead * Main.finalThrust) / m; Hull.force = Vector3d.zero;
            if (a.magnitude > 0) AxeBurnHelper.Kick(V, O, Clock.time, (a * _tick).xzy);
        }
        internal static readonly List<Flyer> Fleet = new List<Flyer>();
        static readonly MethodInfo Fixed = typeof(AxeBurnHelper).GetMethod("FixedUpdate", Members);
    }

    static AxeBurnHelper Scene(GameScenes scene, params Flyer[] ships)
    {
        HighLogic.LoadedScene = scene; HighLogic.LoadedSceneIsFlight = scene == GameScenes.FLIGHT;
        Flyer.Fleet.Clear(); Flyer.Fleet.AddRange(ships); Fg.vessels.Clear(); foreach (Flyer f in ships) Fg.vessels.Add(f.V);
        Set(Fg, "vesselsLoaded", ships.Where(f => f.V.loaded).Select(f => f.V).ToList());
        Fg.activeVessel = scene == GameScenes.FLIGHT ? ships[0].V : null;
        _said.Clear(); _stops.Clear(); Warp(0); FlightInputHandler.state = Raw_<FlightCtrlState>(); _mj = false; _power = _steer = true; AxeBurnHelper.Principia = false;
        return new AxeBurnHelper();
    }
    /// The other half of a ship that has come apart, or somebody outside.
    static Vessel Other(VesselType type, params PartModule[] with)
    {
        var v = Raw<Vessel>(); var p = Raw<Part>();
        v.id = Guid.NewGuid(); v.vesselName = "Other half"; v.loaded = true; v.vesselType = type; p.vessel = v; v.parts = new List<Part> { WithModules(p, with) };
        return v;
    }
    static List<Vessel> Near_ => (List<Vessel>)Get(Fg, "vesselsLoaded");
    static BaseField Field(string name) { var f = Raw_<BaseField>(); Set(f, "_name", name); return f; }
    static void Warp(int rate) { _rate = rate; _tick = 0.02 * Rates[rate]; }
    static void Until(AxeBurnHelper h, double ut, int most = 2000000) { while (Clock.time < ut && most-- > 0) Flyer.Fleet[0].Step(h); }

    static void Burns()
    {
        MethodInfo Get_(Type t, string p) => t.GetProperty(p, Members).GetGetMethod(true);
        HarmonyMethod B(string name) { var m = Mine(name, typeof(Suites)); m.priority = Priority.First; return m; }
        H.Patch(Get_(typeof(TimeWarp), "fixedDeltaTime"), B("WarpTick")); H.Patch(Get_(typeof(Time), "fixedDeltaTime"), B("BaseTick"));
        H.Patch(Get_(typeof(TimeWarp), "CurrentRateIndex"), B("RateIndex")); H.Patch(Get_(typeof(TimeWarp), "CurrentRate"), B("Rate"));
        H.Patch(typeof(TimeWarp).GetMethod("SetRate", new[] { typeof(int), typeof(bool), typeof(bool) }), B("SetRate"));
        H.Patch(typeof(TimeWarp).GetMethod("CancelAutoWarp", Members), B("Off"));
        H.Patch(typeof(ScreenMessages).GetMethod("PostScreenMessage", new[] { typeof(string), typeof(float), typeof(ScreenMessageStyle) }), B("Screen"));
        H.Patch(typeof(PartResourceLibrary).GetMethod("GetDefinition", new[] { typeof(string) }), B("Definition"));
        H.Patch(typeof(AxeBurnHelper).GetMethod("CanSteer", Members), B("Steer")); H.Patch(typeof(AxeBurnHelper).GetMethod("DrivesOf", Members), B("Drives"));
        H.Patch(typeof(AxeAvionicsController).GetMethod("MechJebFliesMarker", Members), B("MechJeb")); H.Patch(Get_(typeof(Transform), "forward"), B("Ahead"));
        H.Patch(Get_(typeof(Rigidbody), "mass"), B("BodyMass")); H.Patch(typeof(FloatCurve).GetMethod("Evaluate", new[] { typeof(float) }), B("IspOf"));
        H.Patch(Get_(typeof(Behaviour), "enabled"), B("Enabled"));       // or planets stay at the Sun
        foreach (MethodInfo m in typeof(StringExtensions).GetMethods(Members).Where(m => m.Name == "LocalizeRemoveGender")) H.Patch(m, B("NoGender"));
        MethodInfo power = typeof(AxeBurnHelper).GetMethod("HasPower", Members);
        Set(null, "<Instance>k__BackingField", Raw<PartResourceLibrary>(), typeof(PartResourceLibrary));
        foreach ((string name, float density) in new[] { ("Hydrazine", 0.001004f), ("MMH", 0.00088f), ("NTO", 0.00145f), (EC, 0f) })
        {
            var d = Raw_<PartResourceDefinition>(); Set(d, "_name", name); Set(d, "_id", name.GetHashCode()); Set(d, "_density", density); _defs[name] = d;
        }
        TimeWarp.fetch = Raw<TimeWarp>(); TimeWarp.fetch.warpRates = Rates;
        Clock.orbits = new List<OrbitDriver>(); Clock.inverseRotAngle = 0; Set(Clock, "rotation", QuaternionD.identity); Planetarium.CelestialFrame.PlanetaryFrame(0, 90, 0, ref Planetarium.Zup);
        CelestialBody sun = Planet("Sun", SunGm, 6.957e8, double.PositiveInfinity);
        CelestialBody earth = Planet("Earth", EarthGm, 6.371e6, 9.24e8, sun, Course(sun, Au, 0.0167, 0.001, 10, 100, 1));
        var hydrazine = new AxeSmallDrive { Thrust = 0.02, Isp = 220 }; hydrazine.Mix.Add(new KeyValuePair<string, double>("Hydrazine", 1));
        double before = Errors.Count;

        BurnArithmetic(sun, earth);
        FarAway(sun, earth, hydrazine);
        H.Patch(power, B("Power_"));
        OnScreen(sun, earth, hydrazine);
        Is(Errors.Count == before, "nothing was logged as an error");
    }
    static bool Off() => false;
    static void Call(object o, string method, params object[] with) => (o.GetType().GetMethod(method, Members) ?? throw new Exception("no " + method)).Invoke(o, with);

    static void BurnArithmetic(CelestialBody sun, CelestialBody earth)
    {
        // --- a marker means what KSP says it means
        var r = new System.Random(7); double worst = 0;
        for (int i = 0; i < 200; i++)
        {
            Clock.time = 0;
            var f = new Flyer(Course(earth, 7e6 + r.NextDouble() * 4e7, r.NextDouble() * 0.6, r.NextDouble() * 180, r.NextDouble() * 360, r.NextDouble() * 360, r.NextDouble() * 6), true).Loaded(1, "Hydrazine", 100);
            double ut = f.O.period * (0.02 + 0.9 * r.NextDouble()); var dv = new Vector3d(r.NextDouble() - 0.5, r.NextDouble() - 0.5, r.NextDouble() - 0.5) * 200;
            Vector3d ksp = f.Node(ut, dv).GetBurnVector(f.O), mine = AxeBurnMath.FromMarker(f.O.getRelativePositionAtUT(ut), f.O.getOrbitalVelocityAtUT(ut), dv).xzy;
            worst = Math.Max(worst, (ksp - mine).magnitude);
        }
        Is(worst < 1e-5, "200 markers on 200 orbits: the helper reads them as KSP does, to " + worst.ToString("0.0e0") + " m/s");

        // --- the best way to push
        KeyValuePair<Vector3d, double> N(double x, double y, double z, double kn = 1) => new KeyValuePair<Vector3d, double>(new Vector3d(x, y, z).normalized, kn);
        double Best(out double share, out Vector3d way, params KeyValuePair<Vector3d, double>[] n) => AxeBurnMath.BestPush(n, out way, out share);
        var quads = new List<KeyValuePair<Vector3d, double>>();       // four blocks of four nozzles around a ship, as on Apollo
        for (int i = 0; i < 4; i++) { double c = Math.Cos(i * Math.PI / 2), s = Math.Sin(i * Math.PI / 2); quads.Add(N(0, 1, 0)); quads.Add(N(0, -1, 0)); quads.Add(N(-s, 0, c)); quads.Add(N(s, 0, -c)); }
        double p = Best(out double e, out Vector3d w, quads.ToArray());
        Is(Near(p, 4) && Near(e, 1) && Near(Math.Abs(w.y), 1), "four blocks of four: 4 of 16 nozzles push along the ship, none sideways");
        p = Best(out e, out w, Enumerable.Range(0, 8).Select(i => N(Math.Cos(i * Math.PI / 4), 1, Math.Sin(i * Math.PI / 4))).ToArray());
        Is(Near(p, 4) && Near(e, Math.Sqrt(0.5)), "eight nozzles that all point 45 degrees outwards: half the thrust, 71% of the Isp");
        p = Best(out e, out w, N(1, 0, 0, 5), N(0, 1, 0, 1), N(0, 1, 0, 1)); Is(Near(p, 5) && Near(w.x, 1), "one strong nozzle beats two weak ones");
        p = Best(out e, out w, N(1, 0, 0, 1), N(-1, 0, 0, 1), N(0, 1, 1, 1), N(0, 1, -1, 1)); Is(Near(p, 1) && Near(e, 1), "of two ways that push the same it takes the one that wastes nothing");

        // --- propellant and time
        double fuel = AxeBurnMath.Fuel(50, 2, 220), secs = AxeBurnMath.Seconds(50, 2, 220, 0.1);
        Is(Near(fuel, 2 * (1 - Math.Exp(-50 / (220 * 9.80665))), 1e-9) && Near(AxeBurnMath.Reach(fuel, 2, 220), 50, 1e-9) && secs > 970 && secs < 1000,
           "50 m/s for a 2 t probe: " + AxeBurnMath.Kilograms(fuel) + " of hydrazine, " + AxeBurnMath.Span(secs) + " with 100 N");
        Is(AxeBurnMath.LongestBurn(6.671e6, EarthGm) is double low && low > 230 && low < 280 && AxeBurnMath.LongestBurn(Au, SunGm) > 15 * Day,
           "a small burn may take " + AxeBurnMath.Span(AxeBurnMath.LongestBurn(6.671e6, EarthGm)) + " in low Earth orbit and " + AxeBurnMath.Span(AxeBurnMath.LongestBurn(Au, SunGm)) + " on the way to Mars");

        // --- what goes into the save file comes out again
        var a = new AxeSmallDrive { Thrust = 0.4448, Isp = 221.5 }; a.Mix.Add(new KeyValuePair<string, double>("Hydrazine", 1));
        var b = new AxeSmallDrive { Thrust = 1.76, Isp = 285, Tanks = new HashSet<uint> { 77, 5 } }; b.Mix.Add(new KeyValuePair<string, double>("MMH", 0.38)); b.Mix.Add(new KeyValuePair<string, double>("NTO", 0.62));
        string text = AxeSmallDrive.Write(new[] { a, b }); var node = new ConfigNode("MODULE"); node.AddValue("thrusters", text);
        List<AxeSmallDrive> back = AxeSmallDrive.Read(ConfigNode.Parse(node.ToString()).GetNode("MODULE").GetValue("thrusters"));
        Is(back.Count == 2 && AxeSmallDrive.Write(back) == text && back[0].Tanks == null && back[1].Tanks.SetEquals(new uint[] { 5, 77 }) && AxeSmallDrive.Read(null).Count == 0 && AxeSmallDrive.Read("x;y|1;2;3").Count == 0,
           "the save file keeps the thrusters: " + text);
        Is(new[] { 0.4, 1, 12.34, 99.6, 1234.5 }.Select(AxeBurnMath.Speed).SequenceEqual(new[] { "0.40 m/s", "1.0 m/s", "12.3 m/s", "100 m/s", "1,235 m/s" })
           && new[] { 0.2, 45, 600, 7200, 400000 }.Select(AxeBurnMath.Span).SequenceEqual(new[] { "1 s", "45 s", "10 min", "2 h", "5 days" }), "speeds and times read well");
    }

    static void FarAway(CelestialBody sun, CelestialBody earth, AxeSmallDrive hydrazine)
    {
        Orbit Cruise() => Course(sun, 1.3 * Au, 0.25, 2, 40, 60, 0.4);
        Flyer Probe(Orbit o, params AxeSmallDrive[] d) => new Flyer(o, false).Stage(0, 0.4, 1, ("Hydrazine", 60), (EC, 500)).Stage(3, 0.05, 2, ("Hydrazine", 20)).Helper(true, d.Length > 0 ? d : new[] { hydrazine });
        var dv = new Vector3d(3, -4, 12);      // 13 m/s

        // --- the same burn at every speed of time warp
        foreach (int rate in new[] { 3, 5, 6, 7, 8 })
        {
            Clock.time = 1000; double ut = Clock.time + Math.Max(300 * 0.02 * Rates[rate], 1000) + 3.7;
            Flyer f = Probe(Cruise()).Mark(ut, dv); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); Warp(rate);
            Orbit want = After(f.O, ut, dv); double mass = f.V.GetTotalMass(); Until(h, ut + 5 * _tick);
            double used = (60 + 20 - f.Left(0, "Hydrazine") - f.Left(1, "Hydrazine")) * 1.004, need = AxeBurnMath.Fuel(13, mass, 220) * 1000;
            Is(f.Marks == 0 && Apart(f.O, want, ut) < 100 && Near(used, need, 1e-3) && _said.Count == 1 && _stops.Count == 0,
               "far away at " + Rates[rate].ToString("#,0") + "x: the ship flies 13 m/s, a day later it is " + Apart(f.O, want, ut).ToString("0.0") + " m off the plan, " + used.ToString("0.00") + " kg used");
            if (rate == 3) Is(f.Left(1, "Hydrazine") < 20 && f.Left(0, "Hydrazine") == 60 && _said[0] == "Probe: burn of 13.0 m/s done with 3.2 kg of propellant.", "  out of the tank that drops first; it says \"" + _said[0] + "\"");
        }

        // --- two markers in one tick of 5.5 hours
        {
            Clock.time = 1000; Flyer f = Probe(Cruise()); AxeBurnHelper h = Scene(GameScenes.SPACECENTER, f); double one = 1000 + 20000 * 200.2, two = 1000 + 20000 * 200.7; var second = new Vector3d(0, 5, -2);
            f.Mark(one, dv).Mark(two, second); Orbit want = After(After(f.O, one, dv), two, second); Warp(8); Until(h, two + 5 * _tick);
            Is(f.Marks == 0 && Apart(f.O, want, two) < 200 && _said.Count == 2, "two markers in one tick of 5.5 hours: both flown, " + Apart(f.O, want, two).ToString("0") + " m off after a day");
        }

        // --- the switch is off
        {
            Clock.time = 1000; Flyer f = Probe(Cruise()).Mark(5000, dv); f.Data.protoPartSnapshots[0].modules[0].moduleValues.SetValue("smallBurns", "False");
            Orbit was = new Orbit(f.O); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); Warp(5); Until(h, 9000);
            Is(f.Marks == 1 && Apart(f.O, was, 5000) < 1 && _said.Count == 0 && _stops.Count == 0, "switch off: nothing happens");
        }

        // --- what it can't fly it says, and time warp ends for it, once
        void Cant(string what, Func<Flyer> make, Vector3d d, string words, int rate = 7, Action set = null)
        {
            Clock.time = 1000; Flyer f = make(); double ut = 1000 + 1000 * 0.02 * Rates[rate] + 77; f.Mark(ut, d); Orbit was = new Orbit(f.O); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); set?.Invoke(); Warp(rate);
            int most = 60000; while (_said.Count == 0 && most-- > 0) f.Step(h);
            double left = ut - Clock.time; bool stopped = _rate == 0 && left > 850 && left <= 900.1 && _stops.Zip(_stops.Skip(1), (x, y) => y < x).All(x => x);
            string said = _said.FirstOrDefault() ?? ""; int stops = _stops.Count; Warp(rate); Until(h, ut + 20 * _tick);
            Is(stopped && said.Contains(words) && _said.Count == 1 && _stops.Count == stops && f.Marks == 1 && Apart(f.O, was, ut) < 1 && f.Left(0, "Hydrazine") == 60,
               what + ": time warp is off " + left.ToString("0") + " s before, the marker stays. \"" + said + "\"");
        }
        Cant("a big burn", () => Probe(Cruise()), new Vector3d(0, 0, 850), "burn of 850 m/s in 15 min. That is more than the 100 m/s");
        Cant("a big burn at 100x", () => Probe(Cruise()), new Vector3d(0, 0, 850), "more than the 100 m/s", 4);
        Cant("not enough propellant", () => { Flyer f = Probe(Cruise()); f.Data.protoPartSnapshots[1].resources[0].amount = 0; f.Data.protoPartSnapshots[0].mass = 9.4f; return f; }, new Vector3d(0, 60, 0), "only have propellant for 13.7 m/s");
        Cant("no small thrusters", () => { Flyer f = Probe(Cruise()); f.Data.protoPartSnapshots[0].modules[0].moduleValues.SetValue("thrusters", ""); return f; }, dv, "It has no small thrusters.");
        Cant("an empty battery", () => { Flyer f = Probe(Cruise()); f.Data.protoPartSnapshots[0].resources[1].amount = 1; return f; }, dv, "It has no electricity.");
        Cant("too heavy for its avionics", () => { Flyer f = Probe(Cruise()); f.Data.protoPartSnapshots[0].modules[0].moduleValues.SetValue("steers", "False"); return f; }, dv, "avionics can't steer it");
        Cant("planned before another ship left it", () => { Flyer f = Probe(Cruise()); f.Data.protoPartSnapshots[0].modules[0].moduleValues.AddValue("held", "77;" + (1000 + 1000 * 0.02 * Rates[7] + 77).ToString("R")); return f; }, dv, "You planned it before the ships separated.");
        Cant("too slow in low orbit", () => Probe(Course(earth, 6.671e6, 0.001, 28, 0, 0, 0)), new Vector3d(0, 0, 13), "would need 6 min, too long this close to Earth", 3);

        // --- it hears about each one once, also after a change of scene. After loading an older save it hears about it again
        {
            Clock.time = 1000; Flyer f = Probe(Cruise()).Mark(50000, new Vector3d(0, 0, 850)); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); Warp(6); Until(h, 60000); int first = _said.Count;
            foreach (ConfigNode m in f.V.flightPlanNode.GetNodes("MANEUVER").ToArray()) f.V.flightPlanNode.RemoveNode(m); f.Mark(90000, new Vector3d(0, 0, 850));
            Until(h, 89500); first += _said.Count; h = Scene(GameScenes.SPACECENTER, f); Warp(3); Until(h, 89900); int again = _said.Count, stops = _stops.Count; Clock.time = 80000; h = Scene(GameScenes.SPACECENTER, f); Warp(6); Until(h, 89900);
            Is(first == 3 && again == 0 && stops == 0 && _said.Count == 1, "a letter about each marker comes once: " + first + " for two, " + again + " more in the next scene, " + _said.Count + " after loading an older save");
        }

        // --- the reason goes away: in time, or too late
        foreach (bool late in new[] { false, true })
        {
            Clock.time = 1000; Flyer f = Probe(Cruise()).Mark(50000, dv); f.Data.protoPartSnapshots[0].resources[1].amount = 1; Orbit was = new Orbit(f.O), want = After(f.O, 50000, dv); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); Warp(6);
            Until(h, late ? 50100 : 49500); int said = _said.Count; f.Data.protoPartSnapshots[0].resources[1].amount = 400; Warp(4); Until(h, 60000);
            Is(said == 1 && f.Marks == (late ? 1 : 0) && Apart(f.O, late ? was : want, 50000) < 100, "the battery is empty and full again " + (late ? "after the marker: not flown" : "before the marker: flown"));
        }

        // --- the first of two was not flown, so the second one makes no sense any more
        {
            Clock.time = 1000; Flyer f = Probe(Cruise()).Mark(50000, new Vector3d(0, 0, 850)).Mark(90000, dv); Orbit was = new Orbit(f.O); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); Warp(6); Until(h, 60000); Warp(6);
            int most = 60000; while (_said.Count < 2 && most-- > 0) f.Step(h); double left = 90000 - Clock.time; bool off = _rate == 0; Warp(6); Until(h, 200000);
            Is(off && left > 850 && left <= 900.1 && f.Marks == 2 && Apart(f.O, was, 90000) < 1 && _said.Count == 2 && _said[1].Contains("The burn before it was not flown."), "one that was not flown, and one after it: " + left.ToString("0") + " s before, \"" + _said.Last() + "\"");
        }

        // --- an empty marker, just to look at a place on the path
        {
            Clock.time = 1000; Flyer f = Probe(Cruise()).Mark(3000, Vector3d.zero).Mark(9000, dv); Orbit want = After(f.O, 9000, dv); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); Warp(5); Until(h, 12000);
            Is(f.Marks == 1 && Apart(f.O, want, 9000) < 100 && _said.Count == 1, "an empty marker before it doesn't keep it from flying");
        }

        // --- one ship with broken data
        {
            Clock.time = 1000; Flyer f = Probe(Cruise()).Mark(5000, dv), bad = Probe(Cruise()).Mark(4000, dv), lost = Probe(Cruise()).Mark(4500, dv); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f, bad, lost); bad.Data.protoPartSnapshots = null; bad.V.vesselName = "Bad";
            bad.V.protoVessel = null; bad.V.orbitDriver = lost.V.orbitDriver = null; Flyer.Fleet.Remove(bad); Flyer.Fleet.Remove(lost); int had = Errors.Count; Warp(3); Until(h, 6000); int logged = Errors.Count - had; Errors.RemoveRange(had, logged);
            Is(f.Marks == 0 && logged == 1, "a ship without data and one without a path: " + logged + " line in the log, the third one still flies");
        }

        // --- thrusters that reach only their own tank
        {
            Clock.time = 1000; var own = new AxeSmallDrive { Thrust = 0.02, Isp = 220, Tanks = new HashSet<uint> { 1 } }; own.Mix.AddRange(hydrazine.Mix);
            Flyer f = Probe(Cruise(), own).Mark(5000, dv); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); Warp(5); Until(h, 5100);
            Is(f.Marks == 0 && f.Left(1, "Hydrazine") == 20 && f.Left(0, "Hydrazine") < 58, "thrusters that only reach one tank leave the other one alone");
        }

        // --- a marker from last month
        {
            Clock.time = 40 * Day; Flyer f = Probe(Cruise()).Mark(10 * Day, dv); Orbit was = new Orbit(f.O); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); Warp(5); Until(h, 40 * Day + 5000);
            Is(f.Marks == 1 && Apart(f.O, was, 40 * Day) < 1 && _said.Count == 1 && _said[0].EndsWith("The marker is 30 days old."), "a marker from last month is not flown: \"" + _said.FirstOrDefault() + "\"");
        }

        // --- the tick in which the ship leaves Earth, with the marker just before and just after
        foreach (double shift in new[] { -3000.0, 3000.0 })
        {
            Clock.time = 0; Orbit o = Course(earth, -3e7, 1.25, 20, 30, 40, 0.5); double edge = 0;
            for (double lo = 0, hi = 60 * Day, i = 0; i < 80; i++) { edge = (lo + hi) / 2; if (o.getRelativePositionAtUT(edge).magnitude < earth.sphereOfInfluence) lo = edge; else hi = edge; }
            Flyer f = Probe(o); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); double ut = edge + shift; f.Mark(ut, dv);
            Orbit Leave(Orbit x) { var y = new Orbit(x); y.UpdateFromOrbitAtUT(x, edge, sun); return y; }
            Orbit want = shift < 0 ? After(o, ut, dv) : After(Leave(o), ut, dv);
            double tick = 20000; Clock.time = edge - 7.5 * tick; bool left = false;
            for (int i = 0; i < 12; i++)
            {
                _tick = tick; _rate = 8;
                // KSP changes the body while the ship moves, before the helper looks
                if (!left && Clock.time + tick > edge) { left = true; f.O.UpdateFromOrbitAtUT(f.O, edge, sun); f.V.orbitDriver.frameShift = true; }
                f.Step(h);
            }
            Orbit got = f.O; bool shifts = f.V.orbitDriver.frameShift;
            if (shift < 0) { double lo = ut, hi = edge + Day; for (int i = 0; i < 80; i++) { edge = (lo + hi) / 2; if (want.getRelativePositionAtUT(edge).magnitude < earth.sphereOfInfluence) lo = edge; else hi = edge; } want = Leave(want); }
            Is(got.referenceBody == sun && f.Marks == 0 && Apart(got, want, ut) < 300 && shifts == shift > 0, "a marker 50 minutes " + (shift < 0 ? "before" : "after") + " the ship leaves Earth, all in one tick: flown on the path it belongs to, "
               + (got.referenceBody != sun ? "wrong body" : Apart(got, want, ut).ToString("0") + " m off after a day"));
        }

        // --- and the tick in which it comes to Earth
        {
            Clock.time = 0; Orbit near = Course(earth, -3e7, 1.25, 20, 30, 40, 0.5); Clock.time = 0; double edge = 0;
            for (double lo = -60 * Day, hi = 0, i = 0; i < 80; i++) { edge = (lo + hi) / 2; if (near.getRelativePositionAtUT(edge).magnitude < earth.sphereOfInfluence) hi = edge; else lo = edge; }
            Orbit o = new Orbit(near); o.UpdateFromOrbitAtUT(near, edge, sun); double ut = edge - 3000; Orbit want = After(o, ut, dv);
            double To(double t) => (want.getPositionAtUT(t) - earth.getPositionAtUT(t)).magnitude; double there = 0;
            for (double lo = ut, hi = edge + Day, i = 0; i < 80; i++) { there = (lo + hi) / 2; if (To(there) > earth.sphereOfInfluence) lo = there; else hi = there; }
            var end = new Orbit(want); end.UpdateFromOrbitAtUT(want, there, earth); double tick = 20000; Clock.time = edge - 7.5 * tick; o.UpdateFromUT(Clock.time);
            Flyer f = Probe(o); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); f.Mark(ut, dv); bool over = false;
            for (int i = 0; i < 12; i++)
            {
                _tick = tick; _rate = 8;
                if (!over && Clock.time + tick > edge) { over = true; f.O.UpdateFromOrbitAtUT(f.O, edge, earth); f.V.orbitDriver.frameShift = true; }
                f.Step(h);
            }
            Is(f.O.referenceBody == earth && f.Marks == 0 && Apart(f.O, end, ut) < 300 && !f.V.orbitDriver.frameShift, "a marker 50 minutes before the ship comes to Earth, all in one tick: " + (f.O.referenceBody != earth ? "wrong body" : Apart(f.O, end, ut).ToString("0") + " m off after a day"));
        }

        // --- Principia keeps ships that are far away to itself
        {
            Clock.time = 1000; Flyer f = Probe(Cruise()).Mark(5000, dv); Orbit was = new Orbit(f.O); AxeBurnHelper h = Scene(GameScenes.TRACKSTATION, f); AxeBurnHelper.Principia = true; Warp(5); Until(h, 9000);
            Is(f.Marks == 1 && Apart(f.O, was, 5000) < 1 && _said.Count == 0, "with Principia the helper leaves ships alone that are far away");
        }
    }

    static void OnScreen(CelestialBody sun, CelestialBody earth, AxeSmallDrive hydrazine)
    {
        _small = new List<AxeSmallDrive> { hydrazine };
        Flyer Ship(double thrust = 0, double dry = 0.5) => new Flyer(Course(earth, 4.2164e7, 0.001, 5, 20, 30, 1), true) { Engine = thrust }.Loaded(dry, "Hydrazine", 100);
        double Off_(Flyer f, Orbit want, double ut) => (f.O.getOrbitalVelocityAtUT(ut) - want.getOrbitalVelocityAtUT(ut)).magnitude;
        void Throttle(float x) => FlightInputHandler.state.mainThrottle = x;
        /// A marker of `dv` along the orbit's normal with a bit sideways, and a ship that points along the normal.
        ManeuverNode Point(Flyer f, double ut, double dv, double sideways)
        {
            _ahead = (Vector3)AxeBurnMath.FromMarker(f.O.getRelativePositionAtUT(ut), f.O.getOrbitalVelocityAtUT(ut), new Vector3d(0, 1, 0)).xzy;
            return f.Node(ut, new Vector3d(sideways, dv, 0));
        }
        string Said() => string.Join(" / ", _said.ToArray());

        // --- normal time
        {
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); double ut = 200; Vector3d dv = new Vector3d(1, 2, -2); Orbit want = new Orbit(f.Node(ut, dv).nextPatch);
            double t = 3 * 0.6 / 0.02 / 2, had = f.Tank.amount; Until(h, ut - t - 3); bool early = f.Tank.amount < had; Until(h, ut + 60);
            Is(!early && f.Marks == 0 && Off_(f, want, ut) < 0.02 && _said.Count == 2 && Near((had - f.Tank.amount) * 1.004, AxeBurnMath.Fuel(3, 0.6004, 220) * 1000, 0.01),
               "on screen: 3 m/s from half the burn before the marker, " + Off_(f, want, ut).ToString("0.000") + " m/s off. \"" + Said() + "\"");
        }

        // --- a new marker is at zero, and one that the player still pulls at has to stand still first
        {
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); ManeuverNode n = f.Node(20, Vector3d.zero); Until(h, 15); bool kept = f.Marks == 1; double had = f.Tank.amount;
            while (Clock.time < 40) { n.DeltaV = new Vector3d(0, 0, Clock.time / 10); f.Map.UpdateFlightPlan(); f.Step(h); }
            bool waited = f.Tank.amount == had; Orbit want = new Orbit(n.nextPatch); Until(h, 44); waited &= f.Tank.amount == had; Until(h, 250);
            Is(kept && waited && f.Marks == 0 && Off_(f, want, 20) < 0.02, "a new marker is left alone at 0 m/s, and while the player changes it; it flies 5 s after the last change");
        }

        // --- into time warp in the middle of it
        {
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); Orbit want = new Orbit(f.Node(200, new Vector3d(0, 0, 3)).nextPatch); Until(h, 200); double part = Off_(f, want, 200);
            f.V.packed = true; Warp(5); f.Step(h);
            Is(part > 1 && part < 2 && f.Marks == 0 && Off_(f, want, 200) < 0.02 && Near((100 - f.Tank.amount) * 1.004, AxeBurnMath.Fuel(3, 0.6004, 220) * 1000, 0.02),
               "time warp with " + part.ToString("0.0") + " of 3 m/s to go: the rest happens at once, " + Off_(f, want, 200).ToString("0.000") + " m/s off");
        }
        {
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); double ut = 5e6; Orbit want = new Orbit(f.Node(ut, new Vector3d(0, 0, 3)).nextPatch); f.V.packed = true; Warp(7); Until(h, ut + 5 * _tick);
            Is(f.Marks == 0 && Apart(f.O, want, ut) < 100 && _stops.Count == 0, "time warp past the marker at 100,000x: flown, " + Apart(f.O, want, ut).ToString("0") + " m off after a day");
        }

        // --- another marker, placed in the middle of a burn: KSP works all paths out anew, from the full size of the first
        {
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); ManeuverNode n = f.Node(200, new Vector3d(1, 2, -5.5)); Orbit want = new Orbit(n.nextPatch); Until(h, 210); double part = Off_(f, want, 200);
            ManeuverNode next = f.Node(30000, new Vector3d(0, 0, 7)); double full = n.GetBurnVector(f.O).magnitude; f.Step(h); double shown = n.GetBurnVector(f.O).magnitude; Orbit then = After(want, 30000, new Vector3d(0, 0, 7));
            bool plan = Apart(next.nextPatch, then, 30000) < 2000; Until(h, 600);
            Is(part > 2 && part < 4 && full > 5.9 && Near(shown, part, 0.02) && plan && f.Marks == 1 && Off_(f, want, 200) < 0.02 && _said.Count == 2,
               "the player places another marker with " + part.ToString("0.0") + " of 5.9 m/s to go: KSP says " + full.ToString("0.0") + " again, a tick later " + shown.ToString("0.0") + ", then " + Off_(f, want, 200).ToString("0.000") + " m/s off");
        }

        {
            Clock.time = 0; Flyer f = Ship(1); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.exactBurns = false; ManeuverNode n = Point(f, 300, 60, 0); Orbit want = new Orbit(n.nextPatch); Until(h, 280);
            Throttle(1); while (n.GetBurnVector(f.O).magnitude > 6) f.Step(h); Throttle(0); f.Step(h); f.Node(40000, new Vector3d(0, 0, 7)); double full = n.GetBurnVector(f.O).magnitude; Until(h, 3000);
            Is(full > 59 && f.Marks == 1 && Off_(f, want, 300) < 0.02, "the same after 54 of 60 m/s by hand: KSP says " + full.ToString("0") + " again, the helper flies the 6 m/s, " + Off_(f, want, 300).ToString("0.000") + " m/s off");
        }
        {
            // Long before a marker the ship has changed its path for another reason. KSP plans anew from there, and that is right.
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); ManeuverNode n = f.Node(40000, new Vector3d(0, 0, 3)); Until(h, 5); AxeBurnHelper.Kick(f.V, f.O, 5, f.O.getOrbitalVelocityAtUT(5).normalized * 0.5); f.Node(60000, new Vector3d(0, 1, 0)); Until(h, 10);
            Is(n.DeltaV.z == 3 && n.DeltaV.x == 0 && Near(n.GetBurnVector(f.O).magnitude, 3, 1e-6), "a marker that is still far ahead stays as the player made it");
        }

        // --- saved, or left for another ship, in the middle of a burn. KSP writes the marker at its full size
        foreach (bool leave in new[] { false, true })
        {
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); ManeuverNode n = f.Node(200, new Vector3d(1, 2, -5.5)); Orbit want = new Orbit(n.nextPatch); Until(h, 210); double part = Off_(f, want, 200);
            if (leave) Call(f.Switch, "OnVesselInactive");
            var save = Raw_<ProtoVessel>(); save.vesselRef = f.V; save.flightPlan = new ConfigNode("FLIGHTPLAN"); f.Map.Save(save.flightPlan); Call(h, "OnSaved", new GameEvents.FromToAction<ProtoVessel, ConfigNode>(save, null));
            bool live = leave || (n.DeltaV - new Vector3d(1, 2, -5.5)).magnitude == 0;
            Flyer g = new Flyer(new Orbit(f.O), false).Stage(0, 0.5, 1, ("Hydrazine", f.Tank.amount), (EC, 500)).Helper(true, hydrazine); g.V.flightPlanNode.AddNode(save.flightPlan.GetNode("MANEUVER"));
            h = Scene(GameScenes.SPACECENTER, g); Until(h, 220);
            Is(part > 2 && part < 4 && live && g.Marks == 0 && Off_(g, want, 200) < 0.02 && Near((100 - g.Left(0, "Hydrazine")) * 1.004, AxeBurnMath.Fuel(5.94, 0.6004, 220) * 1000, 0.02),
               (leave ? "left for another ship" : "saved") + " with " + part.ToString("0.0") + " of 5.9 m/s to go: far away it flies just those, " + Off_(g, want, 200).ToString("0.000") + " m/s off");
        }
        foreach (bool exact in new[] { true, false })
        {
            // The player stops a burn by hand and saves.
            Clock.time = 0; Flyer f = Ship(1); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.smallBurns = false; f.Switch.exactBurns = exact; ManeuverNode n = Point(f, 300, 60, 0); Until(h, 280); Throttle(1); Until(h, 295); Throttle(0); Until(h, 297);
            var save = Raw_<ProtoVessel>(); save.vesselRef = f.V; save.flightPlan = new ConfigNode("FLIGHTPLAN"); f.Map.Save(save.flightPlan); Call(h, "OnSaved", new GameEvents.FromToAction<ProtoVessel, ConfigNode>(save, null));
            double left = n.GetBurnVector(f.O).magnitude, saved = KSPUtil.ParseVector3d(save.flightPlan.GetNode("MANEUVER").GetValue("dV")).magnitude;
            Is(left > 30 && left < 40 && Near(saved, exact ? left : 60, 1e-6), "a burn by hand, stopped with " + left.ToString("0") + " of 60 m/s to go, is saved with " + saved.ToString("0") + " when exact burns are " + (exact ? "on" : "off"));
        }
        {
            // A marker that is days away stays as the player made it, even if the ship is a bit off by now.
            Clock.time = 0; Flyer f = Ship(); Scene(GameScenes.FLIGHT, f); f.Node(40000, new Vector3d(0, 0, 3)); AxeBurnHelper.Kick(f.V, f.O, 0, f.O.getOrbitalVelocityAtUT(0).normalized * 0.5);
            var save = Raw_<ProtoVessel>(); save.vesselRef = f.V; save.flightPlan = new ConfigNode("FLIGHTPLAN"); f.Map.Save(save.flightPlan); string was = save.flightPlan.GetNode("MANEUVER").GetValue("dV");
            Call(new AxeBurnHelper(), "OnSaved", new GameEvents.FromToAction<ProtoVessel, ConfigNode>(save, null)); Is(save.flightPlan.GetNode("MANEUVER").GetValue("dV") == was, "a marker that is still far ahead is saved as it is");
        }

        // --- the ship next to the one on screen. It doesn't burn so close to the player, and says so. Once the player is aboard it does
        {
            Clock.time = 0; Flyer f = Ship(), other = new Flyer(Course(earth, 4.2164e7, 0.001, 5, 20, 30, 1), false, "Other"); PatchedConicSolver map = f.Map; f.Map = null; f.V.patchedConicSolver = null; var dv = new Vector3d(0, 3, -5); f.Mark(2000, dv);
            Orbit want = After(f.O, 2000, dv); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f, other); Fg.activeVessel = other.V; Until(h, 1090); int before = _said.Count; Until(h, 1110); string said = Said(); Until(h, 2100); double had = f.Tank.amount;
            f.V.flightPlanNode.ClearNodes(); f.Map = f.V.patchedConicSolver = map; f.Node(2000, dv); Fg.activeVessel = f.V; Until(h, 2600);
            Is(before == 0 && said.Contains("this close to you") && had == 100 && f.Marks == 0 && Off_(f, want, 2000) < 0.03, "a ship next door doesn't burn by itself, 15 minutes before it says so; once the player is aboard it flies, " + Off_(f, want, 2000).ToString("0.000") + " m/s off. \"" + said + "\"");
        }

        // --- two ships out of one. KSP leaves the markers with the half that has the first part
        foreach ((string what, bool undock, bool goes, bool avionics, bool holds) in new[] { ("a lander undocks", true, false, true, true), ("something without avionics undocks", true, false, false, false),
                                                                                             ("a spent stage with avionics drops off", false, false, true, false), ("the player leaves with the upper half", false, true, true, true) })
        {
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); Orbit want = After(new Orbit(f.Node(300, new Vector3d(0, 0, 3)).nextPatch), 5000, new Vector3d(0, 2, 0)); f.Node(5000, new Vector3d(0, 2, 0)); Until(h, 3);
            Vessel half = Other(VesselType.Lander, avionics ? new PartModule[] { Raw<ModuleCommand>() } : new PartModule[0]); Call(h, undock ? "OnUndocked" : "OnDecoupled", f.V, half); if (goes) Call(h, "OnShown", half); string said = Said();
            Until(h, 280); int told = _said.Count; Until(h, 400); double had = f.Tank.amount; bool one = f.Marks == (holds ? 2 : 1) && had == 100 == holds && said.Contains("before the ships separated") == holds && (!holds || told == 2 && Said().Contains("Turn the switch off and on"));
            if (holds) { f.Switch.smallBurns = false; Call(f.Switch, "Switched", Field("smallBurns"), true); f.Step(h); f.Switch.smallBurns = true; Call(f.Switch, "Switched", Field("smallBurns"), false); }
            Until(h, 5600); Is(one && f.Marks == 0 && Off_(f, want, 5000) < 0.03, what + ": " + (holds ? "the other half waits with its two markers, until the player turns the switch off and on" : "the burns are flown as planned") + ", " + Off_(f, want, 5000).ToString("0.000") + " m/s off");
        }

        // --- a kerbal outside
        foreach (bool middle in new[] { false, true })
        {
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); Orbit want = new Orbit(f.Node(300, new Vector3d(1, 2, -5.5)).nextPatch); Until(h, middle ? 310 : 100); Vessel kerbal = Other(VesselType.EVA); Near_.Add(kerbal); f.Step(h); double had = f.Tank.amount;
            Until(h, 500); bool kept = f.Tank.amount == had && f.Marks == 1 && had < 100 == middle; string said = _said.Last(); Near_.Remove(kerbal); Until(h, 900);
            Is(kept && said.Contains("somebody is outside") && f.Marks == 0 && Off_(f, want, 300) < 0.02, (middle ? "somebody goes outside in the middle of a burn: it stops" : "somebody is outside: it doesn't burn") + ", and flies when they are back, " + Off_(f, want, 300).ToString("0.000") + " m/s off. \"" + said + "\"");
        }

        // --- a burn for the main engine: the warning leaves time for it
        foreach ((double kn, double lo, double hi) in new[] { (30.0, 60, 65), (0.2, 330, 360), (0.01, 895, 901) })
        {
            Clock.time = 0; Flyer f = Ship(kn); f.Main.maxThrust = (float)kn; f.Main.thrustPercentage = 100; f.Main.atmosphereCurve = Raw<FloatCurve>(); _isp[f.Main.atmosphereCurve] = 320; AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Node(30000, new Vector3d(0, 0, 200)); f.V.packed = true; Warp(5);
            int most = 200000; while (_said.Count == 0 && most-- > 0) f.Step(h); double left = 30000 - Clock.time;
            Is(left > lo && left < hi && _rate == 0, "200 m/s with " + kn + " kN, " + AxeBurnMath.Span(AxeBurnHelper.MainBurn(f.V, 200)) + " of burning: time warp ends " + AxeBurnMath.Span(left) + " before");
        }

        // --- a solid motor burns with the throttle closed
        {
            Clock.time = 0; Flyer f = Ship(0.001); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Node(200, new Vector3d(0, 0, 3)); f.Solid = true; Until(h, 200); double had = f.Tank.amount; f.Solid = false; Until(h, 500);
            Is(had == 100 && f.Tank.amount < 100 && f.Marks == 0, "a solid motor burns: the helper waits until it is out");
        }

        // --- the switches of two ships that dock
        {
            var parts = new List<Part>(); var v = Raw<Vessel>(); v.loaded = true; v.parts = parts;
            foreach (bool on in new[] { true, false }) { var m = Raw<ModuleAxeBurnHelper>(); m.moduleValuesInit(); m.exactBurns = true; m.smallBurns = on; var p = Raw<Part>(); p.vessel = v; m.part = p; WithModules(p, m); parts.Add(p); Set(m, "fields", new BaseFieldList(m), typeof(PartModule)); }
            ModuleAxeBurnHelper one = parts[0].FindModuleImplementing<ModuleAxeBurnHelper>(), two = parts[1].FindModuleImplementing<ModuleAxeBurnHelper>();
            foreach (ModuleAxeBurnHelper m in new[] { one, two }) m.OnStart(PartModule.StartState.Orbital | PartModule.StartState.Docked); bool docked = one.smallBurns && !two.smallBurns;
            foreach (ModuleAxeBurnHelper m in new[] { one, two }) m.OnStart(PartModule.StartState.PreLaunch); bool launch = one.smallBurns && two.smallBurns; one.smallBurns = false; Call(one, "Switched", Field("smallBurns"), true);
            Is(docked && launch && !two.smallBurns, "two docked ships keep their switches; a launch and a click turn them on the whole ship");
        }

        // --- an electric engine takes days for a burn. Saved long before the marker, the save has what is left
        {
            Clock.time = 0; double pull = 0.0075; Flyer f = Ship(pull * 0.6004); f.Background = true; AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.smallBurns = false; ManeuverNode n = Point(f, 12000, 60, 0); Until(h, 2); f.V.packed = true; Warp(3); Throttle(1); Until(h, 4000); Throttle(0); f.Step(h);
            double left = n.GetBurnVector(f.O).magnitude; var save = Raw_<ProtoVessel>(); save.vesselRef = f.V; save.flightPlan = new ConfigNode("FLIGHTPLAN"); f.Map.Save(save.flightPlan); Call(h, "OnSaved", new GameEvents.FromToAction<ProtoVessel, ConfigNode>(save, null));
            double saved = KSPUtil.ParseVector3d(save.flightPlan.GetNode("MANEUVER").GetValue("dV")).magnitude; f.Node(60000, new Vector3d(0, 1, 0)); f.Step(h);
            Is(left > 28 && left < 40 && Near(saved, left, 1e-6) && Near(n.GetBurnVector(f.O).magnitude, left, 0.05), "an electric engine has done half of 60 m/s, two hours before the marker: saved with " + saved.ToString("0.0") + " m/s to go, and another marker leaves it at " + n.GetBurnVector(f.O).magnitude.ToString("0.0"));
        }

        // --- the same with exact burns only: another marker in the middle of a burn by hand
        {
            Clock.time = 0; Flyer f = Ship(1); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.smallBurns = false; ManeuverNode n = Point(f, 300, 60, 0); Until(h, 280); Throttle(1); while (n.GetBurnVector(f.O).magnitude > 20) f.Step(h); Throttle(0); Until(h, Clock.time + 1);
            f.Node(40000, new Vector3d(0, 0, 7)); double full = n.GetBurnVector(f.O).magnitude; f.Step(h); double left = n.GetBurnVector(f.O).magnitude;
            Is(full > 59 && left > 15 && left < 21, "exact burns only, and another marker after 40 of 60 m/s: KSP says " + full.ToString("0") + " again, a tick later " + left.ToString("0"));
        }

        // --- an empty marker first, here too
        {
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Node(100, Vector3d.zero); Orbit want = new Orbit(f.Node(300, new Vector3d(0, 0, 3)).nextPatch); Until(h, 500);
            Is(f.Marks == 1 && Off_(f, want, 300) < 0.02, "on screen: an empty marker before it doesn't keep it from flying");
        }

        // --- the player takes over with the main engine
        {
            Clock.time = 0; Flyer f = Ship(1); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.exactBurns = false; ManeuverNode n = f.Node(200, new Vector3d(0, 0, 3)); Until(h, 180); double had = f.Tank.amount;
            Throttle(1); Until(h, 180.5); double held = f.Tank.amount; Throttle(0); Until(h, 184); bool waits = f.Tank.amount == held && had - held < 0.01; Until(h, 400);
            Is(had < 100 && waits && f.Marks == 0 && n.GetBurnVector(f.O).magnitude < 0.02, "the main engine starts in the middle: the helper stops, and goes on 5 s after the engine is off");
        }

        // --- a big burn by hand, then the small one that is left
        {
            Clock.time = 0; Flyer f = Ship(1); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.exactBurns = false; ManeuverNode n = Point(f, 300, 200, 0);
            Orbit want = new Orbit(n.nextPatch); Until(h, 245); string told = Said(); Throttle(1); while (n.GetBurnVector(f.O).magnitude > 6) f.Step(h); Throttle(0); Until(h, 2000);
            Is(told.Contains("200 m/s in 60 s") && f.Marks == 0 && Off_(f, want, 300) < 0.02, "200 m/s: it tells the player, who leaves 6 m/s to go, and it flies those. \"" + Said() + "\"");
        }

        // --- the cut alone, on a ship without small thrusters
        foreach (bool principia in new[] { false, true })
        {
            double worst = 0;
            foreach (double pull in new[] { 0.31, 2.7, 9.1, 33.0 })
            {
                Clock.time = 0; Flyer f = Ship(pull * 0.6004); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); AxeBurnHelper.Principia = principia; f.Switch.smallBurns = false; _small = new List<AxeSmallDrive>(); Point(f, 400, 90, 0);
                Until(h, 400 - 45 / pull); Vector3d was = f.O.getOrbitalVelocityAtUT(400); Throttle(1); while (FlightInputHandler.state.mainThrottle > 0 && Clock.time < 900) f.Step(h); Until(h, Clock.time + 5);
                worst = Math.Max(worst, Math.Abs((f.O.getOrbitalVelocityAtUT(400) - was).magnitude - 90) / (pull * 0.02));
            }
            Is(worst <= 0.51, "the engine goes off within " + worst.ToString("0.00") + " of a tick" + (principia ? ", also with Principia" : ""));
        }
        AxeBurnHelper.Principia = false; _small = new List<AxeSmallDrive> { hydrazine };

        // --- exact burns by hand
        foreach (double pull in new[] { 0.5, 5.0, 30.0 })
        {
            Clock.time = 0; Flyer f = Ship(pull * 0.6004); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.smallBurns = false; ManeuverNode n = Point(f, 300, 90, 0.3);
            Orbit want = new Orbit(n.nextPatch); Until(h, 300 - 45 / pull); Throttle(1); int late = 0; while (FlightInputHandler.state.mainThrottle > 0 && late++ < 100000) f.Step(h); double rest = n.GetBurnVector(f.O).magnitude; f.Step(h); Until(h, Clock.time + 60);
            Is(Math.Abs(rest) < 0.32 + pull * 0.02 && f.Marks == 0 && Off_(f, want, 300) < 0.02 && _said.Count == 1, "90 m/s by hand at " + pull + " m/s2: engine off with " + rest.ToString("0.00") + " m/s left, then exact to " + Off_(f, want, 300).ToString("0.000") + ". \"" + Said() + "\"");
        }
        // --- the same with both switches on, and too much for the small thrusters: the player flies, the helper only ends it
        foreach (double pull in new[] { 0.5, 3.6, 30.0 })
        {
            Clock.time = 0; Flyer f = Ship(pull * 0.6004); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.smallBurns = f.Switch.exactBurns = true; ManeuverNode n = Point(f, 1000, 150, 0.3);
            Orbit want = new Orbit(n.nextPatch); double had = f.Tank.amount; Until(h, 1000 - 75 / pull); bool hands = f.Tank.amount == had; Throttle(1); int late = 0; while (FlightInputHandler.state.mainThrottle > 0 && late++ < 100000) f.Step(h);
            double rest = n.GetBurnVector(f.O).magnitude; hands &= f.Tank.amount == had; Until(h, Clock.time + 120);
            Is(hands && rest < 0.32 + pull * 0.02 && f.Marks == 0 && Off_(f, want, 1000) < 0.02 && _said.Count == (75 / pull < 60 ? 2 : 1), "both switches on, 150 m/s by hand at " + pull + " m/s2: engine off with " + rest.ToString("0.00") + " m/s left, then exact to " + Off_(f, want, 1000).ToString("0.000") + ". \"" + Said() + "\"");
        }
        {
            Clock.time = 0; Flyer f = Ship(3); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.smallBurns = false; ManeuverNode n = Point(f, 300, 90, 5);
            double had = f.Tank.amount; Until(h, 291); Throttle(1); Until(h, 360);
            Is(FlightInputHandler.state.mainThrottle == 0 && f.Marks == 1 && f.Tank.amount == had && Near(n.GetBurnVector(f.O).magnitude, 5, 0.03) && Said() == "Engine off, 5.0 m/s left.", "5 m/s sideways are too much for the thrusters' share: \"" + Said() + "\"");
        }
        {
            Clock.time = 0; Flyer f = Ship(3); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.exactBurns = f.Switch.smallBurns = false; Point(f, 300, 90, 0); Until(h, 291); Throttle(1); Until(h, 330);
            Is(FlightInputHandler.state.mainThrottle == 1 && f.Marks == 1 && _said.Count == 0, "both switches off: the player's engine is the player's");
        }
        {
            Clock.time = 0; Flyer f = Ship(3); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.smallBurns = false; Point(f, 300, 90, 0);
            Until(h, 291); Throttle(1); Until(h, 295); _ahead = -_ahead; Until(h, 330);
            Is(FlightInputHandler.state.mainThrottle == 1 && _said.Count == 0, "the player turns the ship around in the middle of a burn: the engine stays on");
        }

        // --- MechJeb ends its burn a little late and takes the marker away
        {
            Clock.time = 0; Flyer f = Ship(6); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); f.Switch.smallBurns = true; ManeuverNode n = Point(f, 300, 90, 0.2);
            Orbit want = new Orbit(n.nextPatch); _mj = true; double had = f.Tank.amount; Until(h, 295.5); bool hands = f.Tank.amount == had && _said.Count == 0; Throttle(1); while (Vector3d.Dot(n.GetBurnVector(f.O), _ahead) > -0.3) f.Step(h);
            double over = Off_(f, want, 300); bool on = FlightInputHandler.state.mainThrottle == 1; Throttle(0); f.Map.maneuverNodes.Clear(); Until(h, Clock.time + 60);
            Is(hands && on && over > 0.3 && Off_(f, want, 300) < 0.02 && _said.Count == 1, "MechJeb flies: hands off until it is done " + over.ToString("0.0") + " m/s too far, then exact to " + Off_(f, want, 300).ToString("0.000"));
        }

        // --- Principia: the marker is the start of the burn, stays as it is, and only normal time counts
        {
            Clock.time = 0; Flyer f = Ship(); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); AxeBurnHelper.Principia = true; ManeuverNode n = f.Node(4000, new Vector3d(0, 0, 3)); double had = f.Tank.amount; f.V.packed = true; Warp(4);
            int most = 100000; while (_rate > 0 && most-- > 0) f.Step(h); double woke = Clock.time; f.V.packed = false; Until(h, 3999.9); bool early = f.Tank.amount < had; Vector3d was = f.O.getOrbitalVelocityAtUT(4000);
            Until(h, 4400); double got = (f.O.getOrbitalVelocityAtUT(4000) - was).magnitude; double end = f.Tank.amount; Until(h, 4600);
            Is(woke > 3980 && woke < 3995 && !early && f.Marks == 1 && Near(got, 3, 0.01) && f.Tank.amount == end && _said.Count == 2, "with Principia: normal time " + (4000 - woke).ToString("0") + " s before, " + got.ToString("0.00") + " of 3 m/s from the marker's time on, once. \"" + Said() + "\"");
        }
        {
            Clock.time = 0; Flyer f = Ship(3); AxeBurnHelper h = Scene(GameScenes.FLIGHT, f); AxeBurnHelper.Principia = true; f.Switch.smallBurns = false; Point(f, 300, 90, 0);
            Until(h, 300); Vector3d was = f.O.getOrbitalVelocityAtUT(300); Throttle(1); Until(h, 360); double got = (f.O.getOrbitalVelocityAtUT(300) - was).magnitude;
            Is(FlightInputHandler.state.mainThrottle == 0 && Near(got, 90, 0.051) && f.Marks == 1, "with Principia a burn by hand ends after " + got.ToString("0.00") + " of 90 m/s");
            AxeBurnHelper.Principia = false;
        }
    }
}
