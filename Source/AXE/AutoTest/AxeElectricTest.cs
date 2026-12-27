using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using KERBALISM;
using UnityEngine;
using Upgradeables;
using File = System.IO.File;

namespace RPAxe.AutoTest
{
    /// <summary>
    /// AutoTest phase for electric engines in time warp (docs/PLAN-LATE-GAME.md, step 3). Needs the mod Background Thrust in
    /// GameData: without it no engine runs in time warp, and the test says so and ends.
    ///   VAB:      the Dawn bus with an NSTAR ion engine, four solar arrays, a dish and a small reactor.
    ///   Flight 1: at Earth's distance from the Sun every warp rate from 100x on is compared with what the same engine does in
    ///             normal time: speed gained, xenon used, power left. Then a planned burn that has to stop by itself, and a
    ///             direction held by MechJeb. Two and a half times as far out the arrays give too little power for the engine.
    ///             At thirty times the distance the reactor feeds it. In a low orbit it flies through Earth's shadow.
    ///             The engine that is built into the Dawn bus has to need electricity like the part.
    ///   Space Center and back, flight 2: nothing is lost, the engine still works, and it goes on without a radio link.
    ///   Flights 3 and 4: with the switch "electric engines push 100 times harder" on, and off again.
    /// The craft is put into its orbits, it does not fly there.
    ///
    /// Command line only: -axe-autotest-electric. Results: [AXE][AutoTest][PLAY], like the gameplay test whose helpers it uses.
    /// </summary>
    internal static partial class AxeGameplayTest
    {
        internal const string ElectricFlag = "-axe-autotest-electric";
        internal static bool ElectricRequested, ElectricEditorDone, ElectricLaunched, ElectricFlightDone, ElectricAway, ElectricCenterDone, ElectricBack, ElectricBackDone;

        private const string Bus = "neo_dawn", Ion = "ionEngine", Array4 = "largeSolarPanel", Pile = "RO-reactor-kilopower", Radiator = "radPanelLg";
        private const string ElectricName = "AXE electric test";
        private const double G0 = 9.80665;
        private static readonly List<string> ElectricParts = new List<string>();

        // what the engine does in normal time: thrust in kN, xenon in t/s, power in kW
        private static double _push, _flow, _power;
        private static Dictionary<string, double> _sizes;
        private static double _battery;
        private static int _shots;

        // ------------------------------------------------------------------ Space Center, VAB

        internal static IEnumerator RunElectricSpaceCenter()
        {
            ElectricRequested = true;
            float deadline = Time.realtimeSinceStartup + 60f;
            while (ResearchAndDevelopment.Instance == null || CommNet.CommNetScenario.Instance == null)
            {
                if (Time.realtimeSinceStartup > deadline) { Check(false, "R&D and the radio network load within 60 s"); yield break; }
                yield return null;
            }
            string[] parts = { Bus, Ion, Array4, Dish, Pile, Radiator };
            foreach (string p in parts) Check(Info(p) != null, "the part exists: " + p);
            Research(parts.Select(p => Info(p)?.TechRequired).Where(t => t != null)
                .Concat(new[] { "tel_xBandDownlink", "tel_kaBandDownlink", "tel_opticalDownlink", Info(Bus)?.partPrefab.FindModuleImplementing<ModuleAxeFixedAvionics>()?.shieldedTech })
                .Where(t => !string.IsNullOrEmpty(t)).Distinct().ToArray());
            UpgradeableFacility station = UnityEngine.Object.FindObjectsOfType<UpgradeableFacility>().FirstOrDefault(f => f.id == "SpaceCenter/TrackingStation");
            if (station != null) station.SetLevel(station.MaxLevel);
            Debug.Log(Tag + "mods: " + string.Join(", ", AssemblyLoader.loadedAssemblies.Where(a => a.name.StartsWith("BackgroundThrust") || a.name == "Kerbalism" || a.name == "RealFuels" || a.name == "MechJeb2" || a.name == "SystemHeat")
                .Select(a => a.name + " " + a.assembly.GetName().Version).ToArray()));
            yield return AutoTestUtil.Dwell(2f);
        }

        internal static IEnumerator RunElectricEditor()
        {
            ElectricEditorDone = true;
            float deadline = Time.realtimeSinceStartup + 90f;
            while (EditorLogic.fetch == null || EditorLogic.fetch.ship == null)
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("the VAB opens"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(3f);
            string raw = CraftPath("AxeElectricRaw.craft"), built = CraftPath("AxeElectric.craft");
            File.WriteAllText(raw, ElectricCraftText());
            EditorLogic.LoadShipFromFile(raw);
            deadline = Time.realtimeSinceStartup + 40f;
            while (EditorLogic.fetch.ship.parts.Count != ElectricParts.Count && Time.realtimeSinceStartup < deadline) yield return null;
            yield return AutoTestUtil.Dwell(3f);
            Check(EditorLogic.fetch.ship.parts.Count == ElectricParts.Count, "the probe loads in the VAB (" + EditorLogic.fetch.ship.parts.Count + " of " + ElectricParts.Count + " parts)");
            foreach (PartModule d in Dishes(EditorLogic.fetch.ship.parts))
            {
                Choose(d, "TechLevel", 10f);
                Choose(d, "RFBand", "X");
                Choose(d, "TxPower", 40f);   // 10 W
                Debug.Log(Tag + "dish: " + d);
            }
            yield return AutoTestUtil.Dwell(1f);
            EditorLogic.fetch.ship.SaveShip().Save(built);
            ElectricLaunched = true;
            FlightDriver.StartWithNewLaunch(built, "Squad/Flags/default", "LaunchPad", VesselCrewManifest.FromConfigNode(ConfigNode.Load(built)));
        }

        /// <summary>The Dawn bus: engine below, two arrays on each side, the dish and the radiators on the other two sides, the reactor on top.</summary>
        private static string ElectricCraftText()
        {
            const float y = 15f;
            var sb = new StringBuilder();
            sb.AppendLine("ship = " + ElectricName + "\nversion = 1.12.5\ndescription = Generated by AxeElectricTest\ntype = VAB\nsize = 9,9,9");
            sb.AppendLine("persistentId = 1\nrot = 0,0,0,1\nmissionFlag = Squad/Flags/default\nvesselType = Probe");
            var items = new List<(string part, Vector3 at, Quaternion rot, bool stack)>();
            items.Add((Ion, new Vector3(0f, -1.09f - 0.2135562f, 0f), Quaternion.identity, true));
            foreach (float side in new[] { 0f, 180f })
                foreach (float up in new[] { -0.7f, 0.7f })
                {
                    Quaternion around = Quaternion.Euler(0f, side, 0f);          // an array's mounting face looks along +X
                    items.Add((Array4, around * new Vector3(0.9f, 0f, 0f) + new Vector3(0f, up, 0f), around * Quaternion.Euler(0f, 180f, 0f), false));
                }
            items.Add((Dish, Quaternion.Euler(0f, 90f, 0f) * new Vector3(0.9f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 0f, -90f), false));
            items.Add((Pile, new Vector3(0f, 1.3f, 0f), Quaternion.identity, false));
            foreach (float up in new[] { -0.75f, -0.25f, 0.25f, 0.75f })         // a radiator's mounting face looks along -Z
                items.Add((Radiator, new Vector3(0f, up, 0.9f), Quaternion.LookRotation(Vector3.forward, Vector3.up), false));
            ElectricParts.Clear();
            ElectricParts.Add(Bus);
            ElectricParts.AddRange(items.Select(i => i.part));
            string root = Live(Bus) + "_4294000000";
            string[] ids = items.Select((p, i) => Live(p.part) + "_" + (4294000002u + 2u * (uint)i)).ToArray();
            PartText(sb, root, new Vector3(0, y, 0), Quaternion.identity, Vector3.zero, 0, ids.Select(i => "link = " + i).Concat(new[] { "attN = bottom," + ids[0] }).ToArray());
            for (int i = 0; i < ids.Length; i++)
                PartText(sb, ids[i], new Vector3(0, y, 0) + items[i].at, items[i].rot, items[i].at, 0,
                         new[] { (items[i].stack ? "attN = top," : "srfN = srfAttach,") + root }, items[i].stack ? 0 : 1);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ measuring

        private sealed class State { public double ut, r, vr, vt, energy, mass, xenon, ec; }

        private static State Now(Vessel v)
        {
            double t = Planetarium.GetUniversalTime();
            Vector3d p = v.orbit.getRelativePositionAtUT(t), w = v.orbit.getOrbitalVelocityAtUT(t);
            double r = p.magnitude, vr = Vector3d.Dot(p, w) / r;
            return new State
            {
                ut = t, r = r, vr = vr, vt = Math.Sqrt(Math.Max(0.0, w.sqrMagnitude - vr * vr)), energy = 0.5 * w.sqrMagnitude - v.mainBody.gravParameter / r,
                mass = v.GetTotalMass(), xenon = Amount(v, "XenonGas") * Density("XenonGas"), ec = Amount(v, "ElectricCharge")
            };
        }

        private static double Density(string resource) => PartResourceLibrary.Instance.GetDefinition(resource).density;

        /// <summary>The orbital energy after burning along the flight path for this long, worked out here from thrust and xenon flow alone.</summary>
        private static double Reckon(double mu, State a, double seconds, double push, double flow)
        {
            int n = (int)Math.Max(400.0, Math.Min(40000.0, seconds / 250.0));
            double h = seconds / n, m = a.mass;
            double[] s = { a.r, 0.0, a.vr, a.vt };
            double[] Slope(double[] q, double mass)
            {
                double r = Math.Sqrt(q[0] * q[0] + q[1] * q[1]), w = Math.Sqrt(q[2] * q[2] + q[3] * q[3]), g = -mu / (r * r * r), f = push / mass / w;
                return new[] { q[2], q[3], g * q[0] + f * q[2], g * q[1] + f * q[3] };
            }
            double[] Step(double[] q, double[] d, double by) => q.Select((x, i) => x + by * d[i]).ToArray();
            for (int i = 0; i < n; i++)
            {
                double half = m - 0.5 * flow * h, end = m - flow * h;
                double[] a1 = Slope(s, m), a2 = Slope(Step(s, a1, h / 2), half), a3 = Slope(Step(s, a2, h / 2), half), a4 = Slope(Step(s, a3, h), end);
                for (int k = 0; k < 4; k++) s[k] += h / 6.0 * (a1[k] + 2.0 * a2[k] + 2.0 * a3[k] + a4[k]);
                m = end;
            }
            return 0.5 * (s[2] * s[2] + s[3] * s[3]) - mu / Math.Sqrt(s[0] * s[0] + s[1] * s[1]);
        }

        private static ModuleEngines Thruster(Vessel v) => v.Parts.First(p => p.partInfo.name == Ion).FindModuleImplementing<ModuleEngines>();

        /// <summary>How long TestFlight thinks this engine has run, in seconds.</summary>
        private static double Worn(Part p)
        {
            PartModule m = p.Modules.Cast<PartModule>().FirstOrDefault(x => x.moduleName == "TestFlightReliability_EngineCycle");
            object t = m == null ? null : Get(m, "engineOperatingTime");
            return t == null ? 0.0 : Convert.ToDouble(t);
        }

        private static double Flown(State a, State b) => (b.energy - a.energy) / Math.Sqrt(a.vr * a.vr + a.vt * a.vt);

        private static string Pct(double x) => (100.0 * x).ToString("0.0") + "%";

        private static double _pushShare, _xenonShare, _sunShare, _there;

        /// <summary>
        /// BetterTimeWarp's standard preset turns on KSP's cheat "infinite electricity" above its fifth warp step, 100,000x here. An engine then burns
        /// without any power source. The test takes that back, except where it is what gets measured.
        /// </summary>
        private static bool _free;

        private static double Sunlight(Vessel v) => v.FindPartModulesImplementing<SolarPanelFixer>().Sum(p => p.currentOutput);

        /// <summary>Burns at this warp rate for a while and compares speed and xenon with the same burn in normal time.</summary>
        private static IEnumerator Measure(Vessel v, float rate, string what, double days = 40.0)
        {
            ModuleEngines e = Thruster(v);
            _pushShare = _xenonShare = _there = 0.0;
            int index = System.Array.FindIndex(TimeWarp.fetch.warpRates, r => Mathf.Abs(r - rate) < 0.01f * rate);
            TimeWarp.SetRate(Math.Max(0, index), true);
            float deadline = Time.realtimeSinceStartup + 12f;
            while (Mathf.Abs(TimeWarp.CurrentRate - rate) > 0.01f * rate && Time.realtimeSinceStartup < deadline) yield return null;
            bool cheat = CheatOptions.InfiniteElectricity;
            if (!_free) CheatOptions.InfiniteElectricity = false;
            for (int i = 0; i < 15; i++) yield return new WaitForFixedUpdate();
            float got = TimeWarp.CurrentRate;
            double tick = TimeWarp.fixedDeltaTime;
            int n = (int)Math.Max(25.0, Math.Min(got < 50f ? 150.0 : 450.0, days * 86400.0 / tick)), dark = 0, mute = 0;
            float slowest = got;
            State a = Now(v);
            double low = double.MaxValue, most = 0.0, first = Amount(v, "ElectricCharge");
            float real = Time.realtimeSinceStartup;
            for (int i = 0; i < n; i++)
            {
                yield return new WaitForFixedUpdate();
                double ec = Amount(v, "ElectricCharge");
                low = Math.Min(low, ec); most = Math.Max(most, ec);
                if (e.finalThrust <= 0f) dark++;
                if (v.Connection == null || !v.Connection.IsConnectedHome) mute++;
                slowest = Mathf.Min(slowest, TimeWarp.CurrentRate);
            }
            State b = Now(v);
            double dt = b.ut - a.ut;
            _pushShare = (b.energy - a.energy) / (Reckon(v.mainBody.gravParameter, a, dt, _push, _flow) - a.energy);
            _xenonShare = (a.xenon - b.xenon) / (_flow * dt);
            _there = _pushShare + (Amount(v, "ElectricCharge") - first) / dt / _power;
            double off = Vector3d.Angle(v.ReferenceTransform.up, v.obt_velocity);
            Debug.Log(Tag + what + ": " + got.ToString("N0") + "x for " + (dt / 86400.0).ToString("0.00") + " days in " + (Time.realtimeSinceStartup - real).ToString("0") + " s (" + n + " ticks of " + tick.ToString("N0") + " s), +"
                      + Flown(a, b).ToString("0.000") + " m/s = " + Pct(_pushShare) + ", xenon " + ((a.xenon - b.xenon) * 1000.0).ToString("0.000") + " kg = " + Pct(_xenonShare)
                      + ", battery " + low.ToString("N0") + ".." + most.ToString("N0") + " kJ, arrays " + Sunlight(v).ToString("0.00") + " kW" + (cheat ? _free ? ", electricity FREE" : ", free electricity taken back" : "") + ", without thrust " + dark + " ticks, without a link " + mute + ", throttle " + v.ctrlState.mainThrottle.ToString("0.##") + ", " + off.ToString("0.00") + " deg off, engine: " + e.status + " " + e.statusL2 + " " + e.propellantReqMet.ToString("0") + "%");
            if (slowest < 0.99f * rate) Debug.Log(Tag + "   " + rate.ToString("N0") + "x was asked for, the game gives " + got.ToString("N0") + "x and at some point " + slowest.ToString("N0") + "x");
        }

        private static void CheckBurn(string what) =>
            Check(Math.Abs(_pushShare - 1.0) < 0.03 && Math.Abs(_xenonShare - 1.0) < 0.03, what + ": " + Pct(_pushShare) + " of the speed and " + Pct(_xenonShare) + " of the xenon of a burn in normal time");

        private static void Throttle(Vessel v, float to)
        {
            FlightInputHandler.state.mainThrottle = to;
            v.ctrlState.mainThrottle = to;
        }

        /// <summary>Back to normal time with the engine off, all tanks as they were.</summary>
        private static IEnumerator Settle(Vessel v)
        {
            Throttle(v, 0f);
            TimeWarp.SetRate(0, true);
            float deadline = Time.realtimeSinceStartup + 20f;
            while ((v.packed || TimeWarp.CurrentRate > 1.01f) && Time.realtimeSinceStartup < deadline) yield return null;
            Throttle(v, 0f);
            yield return Ticks(1f);
        }

        /// <summary>The autopilot on, then the direction, in the order a player does it: on the frame after it goes on, KSP sets it back to "hold attitude".</summary>
        private static IEnumerator SasHold(Vessel v, VesselAutopilot.AutopilotMode mode)
        {
            v.ActionGroups.SetGroup(KSPActionGroup.SAS, true);
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!v.Autopilot.Enabled && Time.realtimeSinceStartup < deadline) yield return null;
            v.Autopilot.SetMode(mode);
            yield return null;
            yield return null;
            if (v.Autopilot.Mode != mode) Check(false, "the autopilot holds " + mode + ", it says " + v.Autopilot.Mode);
        }

        /// <summary>What a player does with an engine that has gone out: shut it down and start it again. The throttle alone doesn't bring it back.</summary>
        private static void Relight(Vessel v)
        {
            Throttle(v, 0f);
            ModuleEngines e = Thruster(v);
            e.Shutdown();
            e.Activate();
        }

        /// <summary>Kerbalism stops time warp with each of its messages (battery low, link lost). In here that would only cut the measuring short.</summary>
        private static void Quiet(Vessel v)
        {
            VesselData d = v.KerbalismData();
            d.cfg_ec = d.cfg_supply = d.cfg_signal = d.cfg_storm = d.cfg_malfunction = false;
        }

        /// <summary>Nose along the flight path, the arrays' long axis across the orbit: then they turn after the Sun all the way round.</summary>
        private static void AlongPath(Vessel v)
        {
            Vector3 ahead = ((Vector3)v.obt_velocity).normalized, across = ((Vector3)(Vector3d)v.orbit.h.xzy).normalized;
            v.SetRotation(Quaternion.LookRotation(Vector3.Cross(across, ahead), ahead));
            foreach (Part p in v.Parts) if (p.Rigidbody != null) p.Rigidbody.angularVelocity = Vector3.zero;
        }

        private static void Fill(Vessel v, double xenonTons, double ec)
        {
            foreach (Part p in v.Parts)
                foreach (PartResource r in p.Resources)
                {
                    if (r.resourceName == "ElectricCharge" && p.partInfo.name == Live(Bus)) { if (ec > 0.0) { r.maxAmount = ec; Remember(p, ec); } r.amount = r.maxAmount; }
                    if (r.resourceName == "XenonGas" && p.partInfo.name == Live(Bus)) r.amount = Math.Min(r.maxAmount, xenonTons / Density("XenonGas"));
                    if (r.resourceName == "EnrichedUranium") r.amount = r.maxAmount;
                    if (r.resourceName == "DepletedFuel") r.amount = 0.0;
                }
        }

        /// <summary>Background Thrust remembers how big the tanks and batteries of a part with an engine are and puts that back. It has to learn the test's size too.</summary>
        private static void Remember(Part p, double ec)
        {
            foreach (PartModule m in p.Modules.Cast<PartModule>().Where(m => m.moduleName.StartsWith("BackgroundEngine")))
                for (Type t = m.GetType(); t != null; t = t.BaseType)
                {
                    var buffers = t.GetField("buffers", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)?.GetValue(m) as IDictionary;
                    if (buffers == null || !buffers.Contains("ElectricCharge")) continue;
                    object b = buffers["ElectricCharge"];
                    b.GetType().GetField("OriginalMaxAmount").SetValue(b, ec);
                }
        }

        /// <summary>How much of everything the ship can hold: time warp must not change that for good.</summary>
        private static Dictionary<string, double> Sizes(Vessel v) =>
            v.Parts.SelectMany(p => p.Resources).GroupBy(r => r.resourceName).ToDictionary(g => g.Key, g => g.Sum(r => r.maxAmount));

        private static void CheckSizes(Vessel v, string when)
        {
            Dictionary<string, double> now = Sizes(v);
            string[] wrong = _sizes.Where(s => s.Key == "XenonGas" || s.Key == "ElectricCharge").Where(s => !now.ContainsKey(s.Key) || Math.Abs(now[s.Key] - s.Value) > 0.001 * s.Value + 0.01)
                .Select(s => s.Key + " " + s.Value.ToString("N1") + " -> " + (now.ContainsKey(s.Key) ? now[s.Key] : 0.0).ToString("N1")).ToArray();
            Check(wrong.Length == 0, when + " tanks and batteries are as big as before" + (wrong.Length > 0 ? ": " + string.Join(", ", wrong) : ""));
        }

        /// <summary>Opens the difficulty settings on RP-AXE's page, takes a picture and closes them again without a change.</summary>
        internal static IEnumerator SettingsPage()
        {
            DifficultyOptionsMenu menu = DifficultyOptionsMenu.Create(HighLogic.CurrentGame.Mode, HighLogic.CurrentGame.Parameters, false, (p, changed) => { });
            yield return AutoTestUtil.Dwell(1f);
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(DifficultyOptionsMenu).GetField("currentSection", hidden).SetValue(menu, "RP-AXE");
            yield return AutoTestUtil.Dwell(1.5f);
            Shot("settings");
            yield return AutoTestUtil.Dwell(1f);
            typeof(DifficultyOptionsMenu).GetMethod("Dismiss", hidden).Invoke(menu, new object[] { false });
            PopupDialog.ClearPopUps();
            yield return AutoTestUtil.Dwell(0.5f);
        }

        private static void Shot(string name)
        {
            if (FlightCamera.fetch != null) FlightCamera.fetch.SetDistance(14f);
            ScreenCapture.CaptureScreenshot(CraftPath("electric-" + (++_shots) + "-" + name + ".png"));
        }

        private static IEnumerator Place(Vessel v, double times)
        {
            yield return Settle(v);
            yield return SunOrbit(v, times);
            Fill(v, 0.15, 0.0);
            Relight(v);
            AlongPath(v);
            yield return SasHold(v, VesselAutopilot.AutopilotMode.Prograde);
            yield return Ticks(3f);
        }

        /// <summary>Power that comes in or goes out right now, in kW, from the battery over some seconds of normal time.</summary>
        private static IEnumerator Balance(Vessel v, float seconds, Action<double> tell)
        {
            Part bus = v.Parts.First(p => p.partInfo.name == Live(Bus));
            bus.Resources["ElectricCharge"].amount = 0.5 * bus.Resources["ElectricCharge"].maxAmount;
            yield return Ticks(0.5f);
            double a = Amount(v, "ElectricCharge"), t = Planetarium.GetUniversalTime();
            yield return Ticks(seconds);
            tell((Amount(v, "ElectricCharge") - a) / (Planetarium.GetUniversalTime() - t));
        }

        // ------------------------------------------------------------------ Flight 1

        internal static IEnumerator RunElectricFlight()
        {
            ElectricFlightDone = true;
            CheatOptions.NoCrashDamage = CheatOptions.UnbreakableJoints = CheatOptions.IgnoreMaxTemperature = true;
            float deadline = Time.realtimeSinceStartup + 180f;
            while (!(FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed))
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("the probe is ready on the pad"); yield break; }
                yield return null;
            }
            Vessel v = FlightGlobals.ActiveVessel;
            Check(v.Parts.Count == ElectricParts.Count, "the probe is on the pad with " + v.Parts.Count + " parts");
            // breakdowns are not this test's business and would make it a lottery
            foreach (Part p in v.Parts)
                foreach (PartModule m in p.Modules.Cast<PartModule>().Where(m => m.moduleName == "Reliability").ToList()) p.RemoveModule(m);
            _sizes = Sizes(v);
            _battery = v.Parts.First(p => p.partInfo.name == Live(Bus)).Resources["ElectricCharge"].maxAmount;
            Quiet(v);
            bool warpMod = AssemblyLoader.loadedAssemblies.Any(a => a.name == "BackgroundThrust");
            Check(warpMod, "Background Thrust is installed");

            // --- at Earth's distance from the Sun: first in normal time, that is the yardstick
            yield return Place(v, 1.0);
            if (v.packed) { Finish("the probe reaches its orbit around the Sun"); yield break; }
            List<ModuleDeployableSolarPanel> arrays = v.FindPartModulesImplementing<ModuleDeployableSolarPanel>();
            foreach (ModuleDeployableSolarPanel p in arrays) p.Extend();
            deadline = Time.realtimeSinceStartup + 90f;
            while (arrays.Any(p => p.deployState != ModuleDeployablePart.DeployState.EXTENDED) && Time.realtimeSinceStartup < deadline) yield return null;
            AlongPath(v);
            yield return Ticks(6f);
            double sun = Sunlight(v), idle = 0.0;
            yield return Balance(v, 4f, x => idle = x);
            Fill(v, 0.15, 0.0);
            Debug.Log(Tag + "the probe: " + (v.GetTotalMass() * 1000.0).ToString("N0") + " kg, " + arrays.Count + " arrays make " + sun.ToString("0.00") + " kW, " + idle.ToString("0.00") + " kW are left for the engine, link home: " + (v.Connection != null && v.Connection.IsConnectedHome) + ", control: " + v.IsControllable);
            ModuleEngines e = Thruster(v);
            Debug.Log(Tag + "engine: " + e.GetType().Name + " on " + e.part.partInfo.title + ", propellants " + string.Join(" + ", e.propellants.Select(p => p.name + " " + p.ratio.ToString("0.##")).ToArray()) + ", clamped " + e.clampPropReceived + ", goes out below " + Get(e, "calculatedResiduals") + " of the battery, restarts by itself above " + Get(e, "autoignitionTemp"));
            e.Activate();
            Throttle(v, 1f);
            yield return Ticks(4f);
            _push = e.finalThrust; _flow = _push / (e.realIsp * G0);
            State one = Now(v);
            yield return Ticks(6f);
            State two = Now(v);
            _power = _flow / Density("XenonGas") * e.propellants.First(p => p.name == "ElectricCharge").ratio / e.propellants.First(p => p.name == "XenonGas").ratio;
            Check(_push > 0.0 && Math.Abs((one.xenon - two.xenon) / (_flow * (two.ut - one.ut)) - 1.0) < 0.03,
                  "in normal time the engine pushes with " + (_push * 1e6).ToString("0.0") + " mN at Isp " + e.realIsp.ToString("0") + " and takes " + _power.ToString("0.00") + " kW");
            if (_push <= 0.0) { Finish("the engine runs"); yield break; }
            if (!warpMod) { yield return Settle(v); Finish(); yield break; }

            // --- every warp rate from 100x on
            AlongPath(v);
            double worn = Worn(e.part), since = Planetarium.GetUniversalTime();
            foreach (float rate in TimeWarp.fetch.warpRates.Where(r => r > 50f).ToArray())
            {
                yield return Measure(v, rate, "Earth's distance");
                if (rate < 100001f) CheckBurn(rate.ToString("N0") + "x");
                if (Mathf.Approximately(rate, 100000f)) { Shot("burning"); yield return AutoTestUtil.Dwell(0.6f); }
                if (Amount(v, "XenonGas") * Density("XenonGas") < 0.06) Fill(v, 0.15, 0.0);
            }
            Debug.Log(Tag + "TestFlight counts " + ((Worn(e.part) - worn) / 86400.0).ToString("0.0") + " days of running for " + ((Planetarium.GetUniversalTime() - since) / 86400.0).ToString("0.0") + " days that have passed");
            yield return Settle(v);
            CheckSizes(v, "after time warp");
            Check(v.Parts.Count == ElectricParts.Count, "the probe is whole after time warp (" + v.Parts.Count + " parts)");

            // --- a planned burn has to stop by itself
            yield return Segment(PlannedBurn(v), "planned burn");

            // --- MechJeb holds the direction instead of SAS
            yield return Segment(MechJebHolds(v), "MechJeb");

            // --- two and a half times as far from the Sun: a sixth of the light
            yield return Segment(FarOut(v), "far from the Sun");

            // --- thirty times as far: only the reactor
            yield return Segment(ReactorFeeds(v), "reactor");

            // --- through Earth's shadow
            yield return Segment(Shadow(v), "shadow");

            // --- the engine that is built into the bus
            yield return Segment(BuiltIn(v), "built-in engine");

            // --- leave the probe while it burns
            yield return Place(v, 1.0);
            Throttle(v, 1f);
            yield return Ticks(2f);
            yield return Measure(v, 10000f, "before leaving", 5.0);
            TimeWarp.SetRate(0, true);
            deadline = Time.realtimeSinceStartup + 20f;
            while (v.packed && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Ticks(1f);
            Debug.Log(Tag + "leaving with the throttle at " + v.ctrlState.mainThrottle + ", the game says: " + FlightGlobals.ClearToSave());
            _left = Now(v);
            _leftOrbit = v.orbit.semiMajorAxis;
            ElectricAway = true;
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            HighLogic.LoadScene(GameScenes.SPACECENTER);
        }

        /// <summary>One part of the flight: when it throws, that counts as a failed check, and the next part flies all the same.</summary>
        private static IEnumerator Segment(IEnumerator test, string name) =>
            AutoTestUtil.Guard(test, e => { Debug.LogException(e); Check(false, name + ": " + e.GetType().Name + " " + e.Message); });

        private static IEnumerator PlannedBurn(Vessel v)
        {
            if (v.patchedConicSolver == null) { Check(false, "the game lets the probe plan burns"); yield break; }
            Fill(v, 0.15, 0.0);
            Relight(v);
            AlongPath(v);
            const double plan = 60.0;
            double burn = plan * v.GetTotalMass() / _push;
            ManeuverNode node = v.patchedConicSolver.AddManeuverNode(Planetarium.GetUniversalTime() + 0.5 * burn);
            node.OnGizmoUpdated(new Vector3d(0.0, 0.0, plan), node.UT);
            yield return Ticks(1f);
            yield return SasHold(v, VesselAutopilot.AutopilotMode.Maneuver);
            Throttle(v, 1f);
            yield return Ticks(1f);
            State before = Now(v);
            TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 99000f), true);
            float real = Time.realtimeSinceStartup;
            float deadline = real + 150f;
            var rates = new List<string>();
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForFixedUpdate();
                string r = TimeWarp.CurrentRate.ToString("N0");
                if (rates.Count == 0 || rates[rates.Count - 1] != r) rates.Add(r);
                if (v.ctrlState.mainThrottle <= 0f && TimeWarp.CurrentRate < 1.01f && Time.realtimeSinceStartup > real + 2f) break;
            }
            yield return Ticks(2f);
            State after = Now(v);
            double left = v.patchedConicSolver.maneuverNodes.Count > 0 ? node.GetBurnVector(v.orbit).magnitude : -1.0;
            Debug.Log(Tag + "planned burn: " + plan + " m/s, " + ((after.ut - before.ut) / 86400.0).ToString("0.0") + " days in " + (Time.realtimeSinceStartup - real).ToString("0") + " s, warp went " + string.Join(" > ", rates.Take(30).ToArray())
                      + ", +" + Flown(before, after).ToString("0.00") + " m/s along the path, " + left.ToString("0.00") + " m/s left on the marker, throttle " + v.ctrlState.mainThrottle);
            Check(v.ctrlState.mainThrottle <= 0f && TimeWarp.CurrentRate < 1.01f && left >= 0.0 && left < 0.01 * plan, "a planned burn of " + plan + " m/s stops by itself, " + left.ToString("0.00") + " m/s off");
            if (v.patchedConicSolver.maneuverNodes.Count > 0) node.RemoveSelf();
            yield return Settle(v);
        }

        /// <summary>
        /// Two and a half times as far out the arrays give about a third of what the engine takes. What it makes of that, from 100x to 100,000x: as it is; with the
        /// throttle set by hand to the power there is; with a throttle that follows the power; and with the free electricity BetterTimeWarp gives.
        /// </summary>
        private static IEnumerator FarOut(Vessel v)
        {
            float[] rates = { 100f, 1000f, 100000f };
            ModuleEngines e = Thruster(v);
            double idle = 0.0;
            yield return Place(v, 2.5);
            yield return Ticks(4f);
            yield return Balance(v, 4f, x => idle = x);
            _sunShare = idle / _power;
            Debug.Log(Tag + "at " + Distance(v).ToString("0.00") + " times Earth's distance " + idle.ToString("0.00") + " kW are left for the engine, " + Pct(_sunShare) + " of what it takes");
            foreach (float rate in rates) yield return Starve(v, rate, "as it is", 1f);

            yield return Settle(v);
            Fill(v, 0.15, 0.0);
            Relight(v);
            Throttle(v, 0.5f);
            yield return Ticks(3f);
            double half = e.finalThrust / _push;
            Throttle(v, 1f);
            yield return Ticks(3f);
            double whole = e.finalThrust / _push, want = 0.85 * _sunShare;
            float set = Mathf.Clamp01((float)(0.5 + 0.5 * (want - half) / (whole - half)));
            Debug.Log(Tag + "half throttle gives " + Pct(half) + " of the push, so " + Pct(set) + " throttle for " + Pct(want));
            bool good = true;
            double there = 0.0;
            foreach (float rate in rates)
            {
                yield return Starve(v, rate, "throttle set by hand", set, 0.5);
                good &= Math.Abs(_pushShare - want) < 0.03 && Math.Abs(_pushShare - _xenonShare) < 0.03;
                there = _there;
            }
            Debug.Log(Tag + "while it burned there was power for " + Pct(there));
            Check(good, "with the throttle set to the power there is the engine burns on and wastes no xenon");

            Follower f = Follow(v);
            good = true;
            foreach (float rate in rates)
            {
                yield return Starve(v, rate, "throttle follows the power", 1f, Follower.Reserve);
                good &= Math.Abs(_pushShare - there) < 0.03 && Math.Abs(_pushShare - _xenonShare) < 0.03;
            }
            Check(good, "a throttle that follows the power gives as much push as there is power for, and wastes no xenon (" + f.Pauses + " pauses)");
            UnityEngine.Object.Destroy(f);

            _free = true;
            yield return Starve(v, 100000f, "as the mod list has it", 1f, 1.0);
            _free = false;
            yield return Settle(v);
        }

        /// <summary>
        /// Only an idea so far, tried in here and not part of the game: the engine never asks for more power than there is. It takes what comes in and what the
        /// battery holds above a fifth, pauses when that is less than its lowest throttle, and goes on by itself.
        /// </summary>
        private sealed class Follower : MonoBehaviour
        {
            internal const double Reserve = 0.2;
            internal Vessel ship;
            internal ModuleEngines engine;
            internal double size, lowest;
            internal int Pauses;
            internal bool Off;
            private double _before = -1.0, _ut;

            private void FixedUpdate()
            {
                double now = Amount(ship, "ElectricCharge"), ut = Planetarium.GetUniversalTime(), dt = ut - _ut;
                if (_before >= 0.0 && dt > 0.0)
                {
                    double used = _power * engine.finalThrust / _push;
                    double share = (used + (now - _before) / dt + (now - Reserve * size) / Math.Max(600.0, 5.0 * dt)) / _power;
                    bool off = share < (Off ? 1.2 : 1.0) * lowest;
                    if (off && !Off) Pauses++;
                    if (!off && engine.flameout) engine.Activate();
                    Off = off;
                    engine.multFlow = off ? 0f : (float)Math.Min(1.0, share);
                }
                _before = now;
                _ut = ut;
            }

            private void OnDestroy()
            {
                if (engine != null) engine.multFlow = 1f;
            }
        }

        private static Follower Follow(Vessel v)
        {
            Follower f = v.gameObject.AddComponent<Follower>();
            f.ship = v;
            f.engine = Thruster(v);
            f.size = v.Parts.First(p => p.partInfo.name == Live(Bus)).Resources["ElectricCharge"].maxAmount;
            f.lowest = 0.21;
            return f;
        }

        /// <summary>The Dawn bus brings its own ion engine. It has to push like the part and take as much electricity.</summary>
        private static IEnumerator BuiltIn(Vessel v)
        {
            yield return Place(v, 1.0);
            ModuleEngines own = v.Parts.First(p => p.partInfo.name == Live(Bus)).FindModuleImplementing<ModuleEngines>();
            if (own == null) { Check(false, "the Dawn bus has an engine"); yield break; }
            Thruster(v).Shutdown();
            double off = 0.0, on = 0.0;
            yield return Balance(v, 4f, x => off = x);
            own.Activate();
            Throttle(v, 1f);
            yield return Ticks(4f);
            yield return Balance(v, 4f, x => on = x);
            double push = own.finalThrust;
            Check(Math.Abs(push / _push - 1.0) < 0.03 && Math.Abs((off - on) / _power - 1.0) < 0.1,
                  "the engine built into the Dawn bus pushes with " + (push * 1e6).ToString("0.0") + " mN at Isp " + own.realIsp.ToString("0") + " and takes " + (off - on).ToString("0.00") + " kW, the part takes " + _power.ToString("0.00"));
            Throttle(v, 0f);
            own.Shutdown();
            Relight(v);
            yield return Ticks(1f);
        }

        private static State _left;
        private static double _leftOrbit;
        private static int _round;          // how often the probe has been left with the switch for strong engines moved: 1 = on, 2 = off again

        /// <summary>Burns with a battery that is almost empty, so that only what the arrays give counts.</summary>
        private static IEnumerator Starve(Vessel v, float rate, string how, float throttle, double level = 0.03)
        {
            yield return Settle(v);
            Fill(v, 0.15, 0.0);
            PartResource battery = v.Parts.First(p => p.partInfo.name == Live(Bus)).Resources["ElectricCharge"];
            battery.amount = level * battery.maxAmount;
            Relight(v);
            yield return Ticks(0.5f);
            Throttle(v, throttle);
            yield return Ticks(1f);
            yield return Measure(v, rate, "far from the Sun, " + how);
            Debug.Log(Tag + "   " + Pct(_sunShare) + " of the power: " + Pct(_pushShare) + " of the push for " + Pct(_xenonShare) + " of the xenon");
        }

        private static IEnumerator MechJebHolds(Vessel v)
        {
            Fill(v, 0.15, 0.0);
            PartModule core = v.Parts.SelectMany(p => p.Modules.Cast<PartModule>()).FirstOrDefault(m => m.moduleName == "MechJebCore");
            object ass = null;
            try
            {
                ass = core?.GetType().GetMethod("GetComputerModule", new[] { typeof(string) })?.Invoke(core, new object[] { "MechJebModuleSmartASS" });
                if (ass != null)
                {
                    v.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
                    FieldInfo target = ass.GetType().GetField("target", Any);
                    target.SetValue(ass, Enum.Parse(target.FieldType, "PROGRADE"));
                    ass.GetType().GetMethod("Engage", Any).Invoke(ass, new object[] { true });
                }
            }
            catch (Exception x) { Debug.Log(Tag + "MechJeb: " + x); }
            if (ass == null) { Check(false, "MechJeb is on board"); yield break; }
            Relight(v);
            AlongPath(v);
            yield return Ticks(1f);
            Throttle(v, 1f);
            yield return Ticks(3f);
            yield return Measure(v, 10000f, "MechJeb holds prograde");
            double off = Vector3d.Angle(v.ReferenceTransform.up, v.obt_velocity);
            Check(off < 1.0 && Math.Abs(_pushShare - 1.0) < 0.03, "MechJeb keeps the probe on course in time warp, " + off.ToString("0.00") + " degrees off, " + Pct(_pushShare) + " of the speed");
            yield return Settle(v);
            try
            {
                FieldInfo target = ass.GetType().GetField("target", Any);
                target.SetValue(ass, Enum.Parse(target.FieldType, "OFF"));
                ass.GetType().GetMethod("Engage", Any).Invoke(ass, new object[] { true });
            }
            catch (Exception x) { Debug.Log(Tag + "MechJeb: " + x); }
            yield return Ticks(1f);
        }

        /// <summary>The small reactor thirty times as far from the Sun as Earth: what each of its power systems gives, and how fast time may go.</summary>
        private static IEnumerator ReactorFeeds(Vessel v)
        {
            yield return Place(v, 30.0);
            Part pile = v.Parts.First(p => p.partInfo.name == Pile);
            var process = pile.FindModuleImplementing<ProcessController>();
            PartModule heat = pile.Modules.Cast<PartModule>().FirstOrDefault(m => m.moduleName == "ModuleSystemHeatFissionReactor");
            foreach (PartModule r in v.Parts.SelectMany(p => p.Modules.Cast<PartModule>()).Where(m => m.moduleName == "ModuleSystemHeatRadiator"))
                r.GetType().GetMethod("Activate", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null)?.Invoke(r, null);
            double none = 0.0, a = 0.0, b = 0.0, both = 0.0;
            yield return Balance(v, 4f, x => none = x);
            if (process != null) process.SetRunning(true);
            yield return Ticks(2f);
            yield return Balance(v, 6f, x => a = x);
            if (heat != null)
            {
                heat.GetType().GetMethod("EnableReactor", Any)?.Invoke(heat, null);
                yield return Ticks(25f);
                yield return Balance(v, 6f, x => both = x);
                Debug.Log(Tag + "reactor: core " + Get(heat, "InternalCoreTemperature") + " K, runs " + Get(heat, "Enabled") + ", throttle " + Get(heat, "CurrentThrottle") + "%");
                if (process != null) process.SetRunning(false);
                yield return Ticks(2f);
                yield return Balance(v, 6f, x => b = x);
            }
            Debug.Log(Tag + pile.partInfo.title + ": alone " + none.ToString("0.00") + " kW, with Kerbalism's process " + (a - none).ToString("+0.00;-0.00") + (heat == null ? "" : ", with SystemHeat's reactor " + (b - none).ToString("+0.00;-0.00") + ", with both " + (both - none).ToString("+0.00;-0.00")));
            Check(process != null && a - none > 1.0 && (heat == null || both - none < 1.2 * Math.Max(a - none, b - none)), "the reactor makes its power once, not twice");
            Check(pile.Modules.Contains("ModuleSystemHeatFissionFuelContainer") && !pile.Modules.Contains("ModuleSystemHeat"), "the reactor can still be refuelled, and nothing of the second system is left; it weighs " + (pile.mass * 1000f).ToString("0") + " kg dry");

            foreach (bool kerbalism in new[] { true, false })
            {
                if (kerbalism ? process == null : heat == null) continue;
                if (process != null) process.SetRunning(kerbalism);
                if (heat != null) heat.GetType().GetMethod(kerbalism ? "DisableReactor" : "EnableReactor", Any)?.Invoke(heat, null);
                string which = kerbalism ? "reactor, Kerbalism's process" : "reactor, SystemHeat";
                Fill(v, 0.15, 0.0);
                Relight(v);
                yield return Ticks(kerbalism ? 2f : 22f);
                Throttle(v, 1f);
                yield return Ticks(2f);
                foreach (float rate in new[] { 1000f, 100000f, 1000000f })
                {
                    yield return Measure(v, rate, which);
                    if (kerbalism) CheckBurn(which + " at " + rate.ToString("N0") + "x");
                }
                if (!kerbalism) Debug.Log(Tag + "SystemHeat after that: core " + Get(heat, "InternalCoreTemperature") + " K, runs " + Get(heat, "Enabled") + ", integrity " + Get(heat, "CoreIntegrity"));
                yield return Settle(v);
            }
            if (process != null) process.SetRunning(false);
            if (heat != null) heat.GetType().GetMethod("DisableReactor", Any)?.Invoke(heat, null);
        }

        /// <summary>
        /// A circle 800 km up, a third of it in the dark. Three orbits each: with the battery the bus has, which lasts through the night; with one that doesn't; and
        /// with that one and a throttle that follows the power. The engine's own setting for restarting (autoignitionTemp 0) was tried on 2026-12-27 and changes nothing.
        /// </summary>
        private static IEnumerator Shadow(Vessel v)
        {
            yield return Settle(v);
            FlightGlobals.fetch.SetShipOrbit(FlightGlobals.GetHomeBodyIndex(), 0.0, FlightGlobals.GetHomeBody().Radius + 8e5, 0.0, 0.0, 0.0, 0.0, 0.0);
            yield return Ticks(1f);
            float deadline = Time.realtimeSinceStartup + 60f;
            while ((v.packed || v.mainBody != FlightGlobals.GetHomeBody()) && Time.realtimeSinceStartup < deadline) yield return null;
            ModuleEngines e = Thruster(v);
            foreach (string how in new[] { "battery as built", "small battery", "small battery, throttle follows the power" })
            {
                Fill(v, 0.15, how == "battery as built" ? _battery : 4000.0);
                Relight(v);
                AlongPath(v);
                yield return SasHold(v, VesselAutopilot.AutopilotMode.Prograde);
                Follower f = how.EndsWith("follows the power") ? Follow(v) : null;
                yield return Ticks(2f);
                Throttle(v, 1f);
                yield return Ticks(1f);
                TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 99f), true);
                yield return Ticks(1f);
                TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 990f), true);
                double t = Planetarium.GetUniversalTime(), orbits = 3.0 * v.orbit.period, low = double.MaxValue;
                int on = 0, all = 0, stops = 0;
                bool was = true;
                float slowest = 1000f;
                State a = Now(v);
                deadline = Time.realtimeSinceStartup + 60f;
                while (Planetarium.GetUniversalTime() - t < orbits && Time.realtimeSinceStartup < deadline)
                {
                    yield return new WaitForFixedUpdate();
                    all++;
                    bool runs = e.finalThrust > 0f;
                    if (runs) on++;
                    if (was && !runs) stops++;
                    was = runs;
                    low = Math.Min(low, Amount(v, "ElectricCharge"));
                    slowest = Mathf.Min(slowest, TimeWarp.CurrentRate);
                }
                State b = Now(v);
                Debug.Log(Tag + "low orbit, " + how + ": " + TimeWarp.CurrentRate.ToString("N0") + "x (at least " + slowest.ToString("N0") + "x), " + ((b.ut - a.ut) / v.orbit.period).ToString("0.0") + " orbits, engine on in " + on + " of " + all + " ticks, stopped "
                          + stops + " times, " + Flown(a, b).ToString("+0.00;-0.00") + " m/s of " + (_push / a.mass * (b.ut - a.ut)).ToString("0.00") + ", battery down to " + low.ToString("N0") + " kJ, runs at the end: " + was + " (" + e.status + " " + e.statusL2 + ")");
                if (how == "battery as built") Check(on == all, "with a battery that lasts through the night the engine burns on in Earth's shadow");
                if (f != null)
                {
                    Check(on > 0.5 * all && low > 100.0 && !e.flameout, "a throttle that follows the power gets the engine through every night");
                    UnityEngine.Object.Destroy(f);
                }
                yield return Settle(v);
            }
            Fill(v, 0.15, _battery);
        }

        // ------------------------------------------------------------------ the late nuclear engines and their heat

        /// <summary>
        /// The late nuclear engines without a radiator: how long until SystemHeat switches them off? Each one hangs in space by itself, with endless propellant
        /// and a throttle of its own. The engine and its magnets have a heat loop each, and as delivered both have the same number, so they are one loop. Three
        /// times: as delivered; with a loop each, cold as space; with a loop each, warm as on the launch pad. Only measured, nothing here passes or fails.
        /// </summary>
        private static IEnumerator LateEngines()
        {
            foreach (string part in new[] { "fft-nswr-2", "RO-fftdustyplasmaffre", "fft-ffre-plasma-1" })
                yield return AutoTestUtil.Guard(Overheat(part), Debug.LogException);
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = false;
        }

        private static IEnumerator Overheat(string part)
        {
            AvailablePart info = Info(part);
            if (info == null) { Debug.Log(Tag + "late engine: " + part + " is not in this install"); yield break; }
            Vessel from = FlightGlobals.ActiveVessel;
            double t = Planetarium.GetUniversalTime();
            Vector3d at = from.orbit.getRelativePositionAtUT(t), way = from.orbit.getOrbitalVelocityAtUT(t);
            var orbit = new Orbit();
            orbit.UpdateFromStateVectors(at + way.normalized * 1500.0, way, from.mainBody, t);
            ConfigNode piece = ProtoVessel.CreatePartNode(info.name, ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState));
            Vessel v = HighLogic.CurrentGame.AddVessel(ProtoVessel.CreateVesselNode("AXE late engine", VesselType.Probe, orbit, 0, new[] { piece })).vesselRef;
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!v.loaded && Time.realtimeSinceStartup < deadline) yield return null;
            FlightGlobals.ForceSetActiveVessel(v);
            while ((v.packed || FlightGlobals.ActiveVessel != v) && Time.realtimeSinceStartup < deadline) yield return null;
            if (from.vesselName == "AXE late engine") from.Die();
            yield return Ticks(1f);
            ModuleEngines e = v.FindPartModulesImplementing<ModuleEngines>().First();
            PartModule[] loops = v.Parts.SelectMany(p => p.Modules.Cast<PartModule>()).Where(m => m.moduleName == "ModuleSystemHeat").ToArray();
            Func<string> warmth = () => string.Join(", ", loops.Select(l => Get(l, "moduleID") + " " + Convert.ToDouble(Get(l, "currentLoopTemperature")).ToString("N0") + " K").ToArray());
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = true;
            foreach (string how in new[] { "as delivered", "a loop each", "a loop each, warm as on the pad" })
            {
                for (int i = 1; i < loops.Length && how != "as delivered" && Convert.ToInt32(Get(loops[i], "currentLoopID")) == Convert.ToInt32(Get(loops[0], "currentLoopID")); i++)
                {
                    object pipes = Get(loops[i], "simulator");      // what the slider in the part's menu does
                    pipes.GetType().GetMethod("RemoveHeatModuleFromLoop", Any).Invoke(pipes, new[] { Get(loops[i], "currentLoopID"), loops[i] });
                    loops[i].GetType().GetField("currentLoopID", Any).SetValue(loops[i], i);
                    pipes.GetType().GetMethod("AddHeatModuleToLoop", Any).Invoke(pipes, new object[] { i, loops[i] });
                }
                foreach (PartModule l in loops)
                {
                    object loop = Get(l, "Loop");
                    loop?.GetType().GetProperty("Temperature", Any)?.SetValue(loop, how.EndsWith("pad") ? 290f : 4f, null);
                }
                yield return Ticks(0.2f);
                string before = warmth();
                e.Shutdown();
                e.Activate();
                e.independentThrottle = true;
                e.independentThrottlePercentage = 100f;
                double start = Planetarium.GetUniversalTime();
                float push = 0f, isp = 0f;
                bool fast = false;
                deadline = Time.realtimeSinceStartup + 110f;
                while (e.EngineIgnited && Time.realtimeSinceStartup < deadline)
                {
                    yield return new WaitForFixedUpdate();
                    if (e.finalThrust > push) { push = e.finalThrust; isp = e.realIsp; }
                    if (fast || Planetarium.GetUniversalTime() - start < 20.0) continue;
                    fast = true;
                    TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 9.9f), true);
                }
                Debug.Log(Tag + "late engine: " + info.title + ", " + how + ", loops " + before + ": " + push.ToString("0.000") + " kN, Isp " + isp.ToString("N0") + ", "
                          + (e.EngineIgnited ? "still runs after " : "off after ") + (Planetarium.GetUniversalTime() - start).ToString("0.0") + " s, loops " + warmth() + ", " + e.status + " " + e.statusL2);
                TimeWarp.SetRate(0, true);
                deadline = Time.realtimeSinceStartup + 10f;
                while (v.packed && Time.realtimeSinceStartup < deadline) yield return null;
                yield return Ticks(0.5f);
            }
        }

        // ------------------------------------------------------------------ an ordinary rocket engine, for the career test

        /// <summary>
        /// Background Thrust changes every engine. An ordinary one, on a ship that was flying long before the mod came, has to burn in time warp as in normal
        /// time: same speed, same fuel, no new ignition, fuel that stays settled.
        /// </summary>
        internal static IEnumerator BurnInWarp(Vessel v, Action<bool, string> check, Action<string> say)
        {
            var e = v.FindPartModulesImplementing<ModuleEngines>().Where(m => m.EngineIgnited).OrderByDescending(m => m.maxThrust).FirstOrDefault();
            if (e == null || !e.moduleName.StartsWith("ModuleEnginesRF")) { check(false, v.vesselName + " has a rocket engine that is switched on"); yield break; }
            Func<int> ignitions = () => Convert.ToInt32(Get(e, "ignitions") ?? -1);
            object fuelState = Get(e, "ullageSet");
            Quiet(v);
            // As a player does it. What the ship's MechJeb was told before the save still holds: Veles 3 is on "kill rotation" and turns back to its old direction
            // as soon as the engine gives it the strength to, in normal time and in time warp.
            v.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
            v.ActionGroups.SetGroup(KSPActionGroup.RCS, true);
            bool pilot = SmartAss(v, "PROGRADE", say);
            if (!pilot) yield return SasHold(v, VesselAutopilot.AutopilotMode.Prograde);
            v.SetRotation(Quaternion.FromToRotation(v.ReferenceTransform.up, v.obt_velocity) * v.transform.rotation);
            foreach (Part p in v.Parts) if (p.Rigidbody != null) p.Rigidbody.angularVelocity = Vector3.zero;
            Func<double> angle = () => Vector3d.Angle(v.ReferenceTransform.up, v.obt_velocity);
            Func<string> nose = () => angle().ToString("0.0") + " degrees off prograde";
            Dictionary<string, double> sizes = Sizes(v);
            say("   " + e.part.partInfo.title + ", " + ignitions() + " ignitions, in control: " + v.IsControllable + ", helper: " + e.part.Modules.Cast<PartModule>().Any(m => m.moduleName.StartsWith("Background")) + ", " + v.obt_speed.ToString("0") + " m/s, " + nose());
            for (int go = 1; go <= 5 && e.finalThrust < 0.5f * e.maxThrust; go++)
            {
                Throttle(v, 0f);
                yield return Ticks(1f);
                e.Shutdown();
                e.Activate();
                fuelState?.GetType().GetMethod("SetUllageStability")?.Invoke(fuelState, new object[] { 1.0 });       // what a player does with a push from the small thrusters
                Throttle(v, 1f);
                yield return Ticks(4f);
                say("   start " + go + ": " + e.finalThrust.ToString("0.00") + " of " + e.maxThrust.ToString("0.00") + " kN, " + e.status + " " + e.statusL2);
            }
            yield return Steady(angle);
            State a = Now(v);
            yield return Ticks(8f);
            State b = Now(v);
            double push = e.finalThrust, flow = push / (e.realIsp * G0), all = (a.mass - b.mass) / (b.ut - a.ut);      // the engine alone; "all" has the small thrusters in it
            if (push <= 0.0 || flow <= 0.0) { check(false, "the engine starts"); yield break; }
            int left = ignitions();
            double fuel = 0.0;
            foreach (Propellant q in e.propellants)
            {
                e.part.GetConnectedResourceTotals(q.id, q.GetFlowMode(), out double amount, out double _);     // only the tanks this engine draws from
                fuel += amount * q.resourceDef.density;
            }
            double burn = 0.25 * fuel / flow;
            say("   normal time: " + push.ToString("0.00") + " kN, Isp " + (push / flow / G0).ToString("0") + " s, " + (flow * 1000.0).ToString("0.00") + " kg/s, with the small thrusters " + (all * 1000.0).ToString("0.00") + ", " + b.mass.ToString("0.00") + " t, " + nose());
            foreach (float rate in new[] { 10f, 100f, 1000f })
            {
                if (pilot && rate == 1000f)          // so far MechJeb held the direction, now the game's own autopilot does
                {
                    TimeWarp.SetRate(0, true);
                    float wait = Time.realtimeSinceStartup + 20f;
                    while ((v.packed || TimeWarp.CurrentRate > 1.01f) && Time.realtimeSinceStartup < wait) yield return null;
                    SmartAss(v, "OFF", say);
                    yield return Ticks(0.5f);
                    yield return SasHold(v, VesselAutopilot.AutopilotMode.Prograde);
                    yield return Steady(angle);
                }
                TimeWarp.SetRate(Math.Max(0, System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 0.99f * rate)), true);
                float deadline = Time.realtimeSinceStartup + 10f;
                while (TimeWarp.CurrentRate < 0.99f * rate && Time.realtimeSinceStartup < deadline) yield return null;
                for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
                a = Now(v);
                int n = (int)Math.Max(15.0, Math.Min(500.0, Math.Min(burn, 500.0) / TimeWarp.fixedDeltaTime)), off = 0;
                for (int i = 0; i < n; i++)
                {
                    yield return new WaitForFixedUpdate();
                    if (e.finalThrust <= 0f) off++;
                }
                b = Now(v);
                double dt = b.ut - a.ut, speed = (b.energy - a.energy) / (Reckon(v.mainBody.gravParameter, a, dt, push, flow) - a.energy), used = (a.mass - b.mass) / (flow * dt);
                say("   " + TimeWarp.CurrentRate.ToString("N0") + "x for " + dt.ToString("0") + " s: +" + Flown(a, b).ToString("0.0") + " m/s = " + Pct(speed) + ", fuel " + Pct(used) + ", without thrust " + off + " of " + n + " ticks, " + Get(e, "propellantStatus") + ", " + (v.ActionGroups[KSPActionGroup.SAS] ? "SAS " + v.Autopilot.Mode : "MechJeb") + ", " + nose());
                check(TimeWarp.CurrentRate > 0.99f * rate && Math.Abs(speed - 1.0) < 0.03 && Math.Abs(used - 1.0) < 0.03, "an ordinary engine burns at " + rate.ToString("N0") + " times speed: " + Pct(speed) + " of the speed, " + Pct(used) + " of the fuel");
            }
            TimeWarp.SetRate(0, true);
            float until = Time.realtimeSinceStartup + 20f;
            while ((v.packed || TimeWarp.CurrentRate > 1.01f) && Time.realtimeSinceStartup < until) yield return null;
            yield return Ticks(2f);
            check(e.finalThrust > 0.9 * push && ignitions() == left, "back in normal time it still burns, on the same ignition: " + e.finalThrust.ToString("0.00") + " kN, " + ignitions() + " of " + left + " ignitions left");
            string[] wrong = Sizes(v).Where(s => !sizes.ContainsKey(s.Key) || Math.Abs(sizes[s.Key] - s.Value) > 0.001 * s.Value + 0.01).Select(s => s.Key).ToArray();
            check(wrong.Length == 0 && !v.packed, "its tanks are as big as before" + (wrong.Length > 0 ? ", not: " + string.Join(", ", wrong) : ""));
            Throttle(v, 0f);
            yield return Ticks(2f);
        }

        /// <summary>Sets MechJeb's Smart A.S.S., as its window does. False if the ship has no MechJeb.</summary>
        private static bool SmartAss(Vessel v, string mode, Action<string> say)
        {
            try
            {
                PartModule any = v.Parts.SelectMany(p => p.Modules.Cast<PartModule>()).FirstOrDefault(m => m.moduleName == "MechJebCore");
                if (any == null) return false;
                object core = any.GetType().Assembly.GetType("MuMech.VesselExtensions").GetMethod("GetMasterMechJeb", Any).Invoke(null, new object[] { v });
                object ass = core.GetType().GetMethod("GetComputerModule", new[] { typeof(string) }).Invoke(core, new object[] { "MechJebModuleSmartASS" });
                FieldInfo target = ass.GetType().GetField("target", Any);
                say("   MechJeb's Smart A.S.S.: " + target.GetValue(ass) + " -> " + mode);
                target.SetValue(ass, Enum.Parse(target.FieldType, mode));
                ass.GetType().GetMethod("Engage", Any).Invoke(ass, new object[] { true });
                return true;
            }
            catch (Exception x) { say("MechJeb: " + x); return false; }
        }

        /// <summary>Waits until the ship points where it should and has stopped turning, half a minute at most.</summary>
        private static IEnumerator Steady(Func<double> angle)
        {
            float deadline = Time.realtimeSinceStartup + 30f, good = 0f;
            while (good < 2f && Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForFixedUpdate();
                good = angle() < 0.5 ? good + Time.fixedDeltaTime : 0f;
            }
        }

        /// <summary>
        /// MechJeb's "execute next node" on an ordinary ship, the way most burns are flown: it warps to the marker, burns in normal time and stops by itself.
        /// Background Thrust changes how engines and time warp work together, and none of this may suffer from it.
        /// </summary>
        internal static IEnumerator MechJebBurns(Vessel v, Action<bool, string> check, Action<string> say)
        {
            const double want = 40.0;
            var user = new object();
            object pilot = null;
            ManeuverNode node = null;
            try
            {
                Type helpers = v.Parts.SelectMany(p => p.Modules.Cast<PartModule>()).First(m => m.moduleName == "MechJebCore").GetType().Assembly.GetType("MuMech.VesselExtensions");
                object core = helpers.GetMethod("GetMasterMechJeb", Any).Invoke(null, new object[] { v });
                pilot = core.GetType().GetMethod("GetComputerModule", new[] { typeof(string) }).Invoke(core, new object[] { "MechJebModuleNodeExecutor" });
                v.ActionGroups.SetGroup(KSPActionGroup.SAS, false);
                v.ActionGroups.SetGroup(KSPActionGroup.RCS, true);
                node = v.patchedConicSolver.AddManeuverNode(Planetarium.GetUniversalTime() + 1500.0);
                node.OnGizmoUpdated(new Vector3d(0.0, 0.0, want), node.UT);
            }
            catch (Exception x) { say("MechJeb: " + x); }
            if (pilot == null || node == null) { check(false, "MechJeb can fly a planned burn"); yield break; }
            yield return Ticks(1f);
            State a = Now(v);
            double left = want, fastest = 1.0, burned = 0.0, warped = 0.0;
            // MechJeb warps to ten minutes before the burn and turns the ship in normal time from there. A heavy ship with small thrusters may need all of them.
            float deadline = Time.realtimeSinceStartup + 690f, tell = 0f;
            try { pilot.GetType().GetMethod("ExecuteOneNode", Any).Invoke(pilot, new[] { user }); }
            catch (Exception x) { say("MechJeb: " + x); }
            while (v.patchedConicSolver.maneuverNodes.Contains(node) && Time.realtimeSinceStartup < deadline)
            {
                Vector3d burn = node.GetBurnVector(v.orbit);
                left = burn.magnitude;
                if (Time.realtimeSinceStartup > tell)
                {
                    tell = Time.realtimeSinceStartup + 15f;
                    say("      " + (Planetarium.GetUniversalTime() - a.ut).ToString("0") + " s: " + Get(pilot, "State") + ", " + TimeWarp.CurrentRate.ToString("0") + "x, " + Vector3d.Angle(v.ReferenceTransform.up, burn).ToString("0.0")
                        + " degrees off the marker, turns " + (v.angularVelocity.magnitude * Mathf.Rad2Deg).ToString("0.00") + " degrees/s, small thrusters " + (v.ActionGroups[KSPActionGroup.RCS] ? "on" : "off") + ", " + left.ToString("0.0") + " m/s left");
                }
                fastest = Math.Max(fastest, TimeWarp.CurrentRate);
                double thrust = v.FindPartModulesImplementing<ModuleEngines>().Sum(m => m.finalThrust);
                if (thrust > 0.0 && v.packed) warped += TimeWarp.fixedDeltaTime;
                if (thrust > 0.0 && !v.packed) burned += TimeWarp.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }
            bool done = !v.patchedConicSolver.maneuverNodes.Contains(node);
            State b = Now(v);
            say("   MechJeb: " + (done ? "finished" : "NOT finished, state " + Get(pilot, "State")) + " after " + (b.ut - a.ut).ToString("0") + " s, fastest " + fastest.ToString("0") + "x, burned " + burned.ToString("0.0") + " s in normal time and "
                + warped.ToString("0.0") + " s in time warp, " + ((a.mass - b.mass) * 1000.0).ToString("0") + " kg, " + left.ToString("0.00") + " of " + want + " m/s left");
            check(done && left < 0.5 && fastest > 4.0 && burned > 1.0, "MechJeb's \"execute next node\" works as before: warps to the marker, burns " + burned.ToString("0") + " s, " + left.ToString("0.00") + " m/s left");
            if (!done) try { pilot.GetType().GetMethod("Abort", Any).Invoke(pilot, null); } catch (Exception x) { say("MechJeb: " + x); }
            Throttle(v, 0f);
            yield return Ticks(1f);
        }

        // ------------------------------------------------------------------ Space Center and back

        internal static IEnumerator RunElectricCenter()
        {
            ElectricCenterDone = true;
            yield return AutoTestUtil.Dwell(5f);
            if (_round == 0)
            {
                TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 9000f), true);
                yield return AutoTestUtil.Dwell(5f);
                TimeWarp.SetRate(0, true);
                yield return AutoTestUtil.Dwell(2f);
            }
            List<ProtoVessel> all = HighLogic.CurrentGame.flightState.protoVessels;
            int at = all.FindIndex(p => p.vesselName == ElectricName);
            if (_round == 0 || at < 0) Check(at >= 0, "the probe is still there after " + ((Planetarium.GetUniversalTime() - _left.ut) / 86400.0).ToString("0.0") + " days at the Space Center");
            if (at < 0) { Finish(); ElectricBackDone = true; yield break; }
            ElectricBack = true;
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            FlightDriver.StartAndFocusVessel("persistent", at);
        }

        internal static IEnumerator RunElectricBack()
        {
            ElectricBackDone = true;
            float deadline = Time.realtimeSinceStartup + 180f;
            while (!(FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed))
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("the probe loads again"); yield break; }
                yield return null;
            }
            Vessel v = FlightGlobals.ActiveVessel;
            if (_round > 0)
            {
                yield return Segment(Switched(v), "switch");
                if (_round == 1) { Leave(2); yield break; }
                yield return AutoTestUtil.Guard(LateEngines(), Debug.LogException);
                Finish();
                yield break;
            }
            State a = Now(v);
            Debug.Log(Tag + "back on the probe: throttle " + v.ctrlState.mainThrottle + ", engine " + Thruster(v).status + ", xenon " + (_left.xenon * 1000.0).ToString("0.00") + " -> " + (a.xenon * 1000.0).ToString("0.00") + " kg, orbit "
                      + (100.0 * (v.orbit.semiMajorAxis / _leftOrbit - 1.0)).ToString("0.0000") + "% wider");
            Check(v.Parts.Count == ElectricParts.Count && v.mainBody == Planetarium.fetch.Sun, "the probe is whole and where it was (" + v.Parts.Count + " parts)");
            Check(Math.Abs(a.xenon - _left.xenon) < 0.02 * _left.xenon + 1e-4, "no xenon is lost while you are away");
            Quiet(v);
            yield return Settle(v);
            CheckSizes(v, "back on the probe");
            ModuleEngines e = Thruster(v);
            Fill(v, 0.15, 0.0);
            AlongPath(v);
            yield return SasHold(v, VesselAutopilot.AutopilotMode.Prograde);
            Throttle(v, 1f);
            yield return Ticks(4f);
            yield return Measure(v, 100000f, "after coming back");
            CheckBurn("after coming back");

            // --- the link is lost in the middle of a burn: behind the Sun that happens on every long flight
            foreach (PartModule d in v.Parts.SelectMany(p => p.Modules.Cast<PartModule>()).Where(m => m.moduleName == "ModuleRealAntenna"))
                d.GetType().GetMethod("PermanentShutdownAction", Any)?.Invoke(d, new object[] { null });
            deadline = Time.realtimeSinceStartup + 15f;
            while (v.Connection != null && v.Connection.IsConnectedHome && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Measure(v, 100000f, "without a link");
            Check(v.Connection == null || !v.Connection.IsConnectedHome, "the link is gone");
            CheckBurn("a burn goes on without a link");
            Shot("back");
            yield return AutoTestUtil.Dwell(1f);
            yield return Settle(v);
            Leave(1);
        }

        /// <summary>To the Space Center and back again, with the switch "electric engines push 100 times harder" moved there.</summary>
        private static void Leave(int round)
        {
            var page = HighLogic.CurrentGame.Parameters.CustomParams<AxeDifficultyParams>();
            if (page == null) { Finish("RP-AXE has its page in the difficulty settings"); return; }
            if (round == 1) Check(!page.strongElectric, "the switch for strong electric engines is off in a new career");
            page.strongElectric = round == 1;
            _round = round;
            _left = Now(FlightGlobals.ActiveVessel);
            ElectricAway = true;
            ElectricCenterDone = ElectricBack = ElectricBackDone = false;
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            HighLogic.LoadScene(GameScenes.SPACECENTER);
        }

        /// <summary>With the switch on the same engine pushes 100 times harder with the same power and wears out 100 times faster. Off again it is what it was.</summary>
        private static IEnumerator Switched(Vessel v)
        {
            double times = _round == 1 ? 100.0 : 1.0;
            string what = _round == 1 ? "switch on" : "switch off again";
            Quiet(v);
            yield return Settle(v);
            ModuleEngines e = Thruster(v), own = v.Parts.First(p => p.partInfo.name == Live(Bus)).FindModuleImplementing<ModuleEngines>();
            Fill(v, 0.15, 0.0);
            AlongPath(v);
            yield return SasHold(v, VesselAutopilot.AutopilotMode.Prograde);
            double off = 0.0, on = 0.0;
            yield return Balance(v, 4f, x => off = x);
            e.Activate();
            Throttle(v, 1f);
            yield return Ticks(4f);
            double worn = Worn(e.part), t = Planetarium.GetUniversalTime();
            yield return Balance(v, 6f, x => on = x);
            double age = (Worn(e.part) - worn) / (Planetarium.GetUniversalTime() - t), push = e.finalThrust, isp = e.realIsp;
            Check(Math.Abs(push / _push / times - 1.0) < 0.03 && Math.Abs(isp / (_push / _flow / G0) - 1.0) < 0.01 && Math.Abs((off - on) / _power - 1.0) < 0.1,
                  what + ": " + (push * 1e6).ToString("N1") + " mN = " + (push / _push).ToString("0.0") + " times as before, Isp " + isp.ToString("0") + ", " + (off - on).ToString("0.00") + " kW, before " + _power.ToString("0.00"));
            Check(Math.Abs(age / times - 1.0) < 0.1, what + ": the engine ages " + age.ToString("0.0") + " s in every second it runs");
            double was = _push, flow = _flow;
            _push *= times; _flow *= times;
            yield return Measure(v, 1000f, what, 1.0);
            CheckBurn(what + ", at 1,000x");
            _push = was; _flow = flow;
            yield return Settle(v);
            if (own != null)
            {
                e.Shutdown();
                own.Activate();
                Throttle(v, 1f);
                yield return Ticks(4f);
                Check(Math.Abs(own.finalThrust / _push / times - 1.0) < 0.03, what + ": the engine in the bus pushes " + (own.finalThrust / _push).ToString("0.0") + " times as before");
                Throttle(v, 0f);
                own.Shutdown();
            }
            yield return Settle(v);
        }
    }

    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class AxeElectricTestEditor : MonoBehaviour
    {
        private void Start()
        {
            if (AxeGameplayTest.ElectricRequested && !AxeGameplayTest.ElectricEditorDone) StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return AutoTestUtil.Guard(AxeGameplayTest.RunElectricEditor(), AxeGameplayTest.Failed);
            if (AxeGameplayTest.ElectricLaunched || !AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }

    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class AxeElectricTestCenter : MonoBehaviour
    {
        private void Start()
        {
            if (AxeGameplayTest.ElectricAway && !AxeGameplayTest.ElectricCenterDone) StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return AutoTestUtil.Guard(AxeGameplayTest.RunElectricCenter(), e => { AxeGameplayTest.Failed(e); AxeGameplayTest.Finish(); });
            if (AxeGameplayTest.ElectricBack || !AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class AxeElectricTestFlight : MonoBehaviour
    {
        private void Start()
        {
            if (AxeGameplayTest.ElectricLaunched && !AxeGameplayTest.ElectricFlightDone) StartCoroutine(Run(AxeGameplayTest.RunElectricFlight()));
            else if (AxeGameplayTest.ElectricBack && !AxeGameplayTest.ElectricBackDone) StartCoroutine(Run(AxeGameplayTest.RunElectricBack()));
        }

        private IEnumerator Run(IEnumerator test)
        {
            yield return AutoTestUtil.Guard(test, e => { AxeGameplayTest.Failed(e); AxeGameplayTest.Finish(); AxeGameplayTest.ElectricAway = false; });
            // on the way to the Space Center: the next driver goes on there
            if ((AxeGameplayTest.ElectricAway && !AxeGameplayTest.ElectricCenterDone) || !AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }
}
