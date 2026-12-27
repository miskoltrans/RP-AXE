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
    ///             normal time: speed gained, xenon used, power paid. Then a planned burn that has to stop by itself, and a
    ///             direction held by MechJeb. Two and a half times as far out the arrays give a third of the power: the engine
    ///             has to push with that third at every speed. At thirty times the distance the reactor feeds it. In a low orbit
    ///             it flies through Earth's shadow, with a battery that lasts and with one that doesn't.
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

        // of a burn at full power in normal time: what it did, what its electricity cost, and the power there was for it. The last two are out of Kerbalism's books.
        private static double _pushShare, _xenonShare, _paid, _spare, _lowest;
        private static int _dark;

        private static void Books(Vessel v, out double spare, out double paid)
        {
            spare = paid = 0.0;
            foreach (SupplyData.ResourceBrokerRate b in v.KerbalismData().Supply("ElectricCharge").ResourceBrokers)
                if (b.broker.Title == "Electric engine") paid -= b.rate; else spare += b.rate;
        }

        private static string Books(Vessel v) =>
            string.Join(", ", v.KerbalismData().Supply("ElectricCharge").ResourceBrokers.Select(b => b.broker.Title + " " + b.rate.ToString("+0.00;-0.00")).ToArray()) + " kW";

        private static double Capacity(Vessel v) => v.Parts.SelectMany(p => p.Resources).Where(r => r.resourceName == "ElectricCharge").Sum(r => r.maxAmount);

        private static double Sunlight(Vessel v) => v.FindPartModulesImplementing<SolarPanelFixer>().Sum(p => p.currentOutput);

        /// <summary>Burns at this warp rate for a while and compares speed and xenon with the same burn in normal time.</summary>
        private static IEnumerator Measure(Vessel v, float rate, string what, double days = 40.0)
        {
            ModuleEngines e = Thruster(v);
            _pushShare = _xenonShare = _paid = _spare = 0.0;
            int index = System.Array.FindIndex(TimeWarp.fetch.warpRates, r => Mathf.Abs(r - rate) < 0.01f * rate);
            TimeWarp.SetRate(Math.Max(0, index), true);
            float deadline = Time.realtimeSinceStartup + 12f;
            while (Mathf.Abs(TimeWarp.CurrentRate - rate) > 0.01f * rate && Time.realtimeSinceStartup < deadline) yield return null;
            for (int i = 0; i < 15; i++) yield return new WaitForFixedUpdate();
            float got = TimeWarp.CurrentRate;
            double tick = TimeWarp.fixedDeltaTime;
            int n = (int)Math.Max(25.0, Math.Min(got < 50f ? 150.0 : 450.0, days * 86400.0 / tick)), dark = 0, mute = 0;
            float slowest = got;
            State a = Now(v);
            double low = double.MaxValue, most = 0.0;
            float real = Time.realtimeSinceStartup;
            for (int i = 0; i < n; i++)
            {
                yield return new WaitForFixedUpdate();
                double ec = Amount(v, "ElectricCharge");
                low = Math.Min(low, ec); most = Math.Max(most, ec);
                Books(v, out double spare, out double paid);
                _spare += spare / _power / n; _paid += paid / _power / n;
                if (e.finalThrust < 0.01f * _push) dark++;
                if (v.Connection == null || !v.Connection.IsConnectedHome) mute++;
                slowest = Mathf.Min(slowest, TimeWarp.CurrentRate);
            }
            State b = Now(v);
            double dt = b.ut - a.ut;
            _pushShare = (b.energy - a.energy) / (Reckon(v.mainBody.gravParameter, a, dt, _push, _flow) - a.energy);
            _xenonShare = (a.xenon - b.xenon) / (_flow * dt);
            _lowest = low / Capacity(v);
            _dark = dark;
            double off = Vector3d.Angle(v.ReferenceTransform.up, v.obt_velocity);
            Debug.Log(Tag + what + ": " + got.ToString("N0") + "x for " + (dt / 86400.0).ToString("0.00") + " days in " + (Time.realtimeSinceStartup - real).ToString("0") + " s (" + n + " ticks of " + tick.ToString("N0") + " s), +"
                      + Flown(a, b).ToString("0.000") + " m/s = " + Pct(_pushShare) + ", xenon " + ((a.xenon - b.xenon) * 1000.0).ToString("0.000") + " kg = " + Pct(_xenonShare)
                      + ", battery " + low.ToString("N0") + ".." + most.ToString("N0") + " kJ, arrays " + Sunlight(v).ToString("0.00") + " kW" + ", power for " + Pct(_spare) + ", paid " + Pct(_paid) + (CheatOptions.InfiniteElectricity ? ", the game hands out free electricity" : "") + ", without thrust " + dark + " ticks, without a link " + mute + ", throttle " + v.ctrlState.mainThrottle.ToString("0.##") + ", " + off.ToString("0.00") + " deg off, engine: " + e.status + " " + e.statusL2 + " " + e.propellantReqMet.ToString("0") + "%");
            if (slowest < 0.99f * rate) Debug.Log(Tag + "   " + rate.ToString("N0") + "x was asked for, the game gives " + got.ToString("N0") + "x and at some point " + slowest.ToString("N0") + "x");
        }

        private static void CheckBurn(string what) =>
            Check(Math.Abs(_pushShare - 1.0) < 0.03 && Math.Abs(_xenonShare - 1.0) < 0.03 && Math.Abs(_paid - 1.0) < 0.03,
                  what + ": " + Pct(_pushShare) + " of the speed, " + Pct(_xenonShare) + " of the xenon and " + Pct(_paid) + " of the electricity of a burn in normal time");

        internal static void Throttle(Vessel v, float to)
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
            // a player clicks once more when it falls back, so does this
            int holds = 0;
            deadline = Time.realtimeSinceStartup + 5f;
            while (holds < 10 && Time.realtimeSinceStartup < deadline)
            {
                if (v.Autopilot.Mode != mode) { v.Autopilot.SetMode(mode); holds = 0; }
                yield return null;
                holds++;
            }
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
        internal static void Quiet(Vessel v)
        {
            VesselData d = v.KerbalismData();
            d.cfg_ec = d.cfg_supply = d.cfg_signal = d.cfg_storm = d.cfg_malfunction = false;
        }

        /// <summary>A game of its own beside the test's, for the user to try the ship in by hand. Kerbalism's warnings are on in there.</summary>
        internal static void SaveToTry(Vessel v, string name)
        {
            VesselData d = v.KerbalismData();
            d.cfg_ec = d.cfg_supply = d.cfg_signal = d.cfg_storm = d.cfg_malfunction = true;
            string saved = GamePersistence.SaveGame(name, HighLogic.SaveFolder, SaveMode.OVERWRITE);
            Quiet(v);
            Debug.Log(Tag + "a game to try by hand: " + (string.IsNullOrEmpty(saved) ? "NOT saved" : name) + ", " + v.vesselName + ", " + v.situation + " at " + v.mainBody.name);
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
            foreach (PartModule m in p.Modules)
                for (Type t = m.GetType(); t != null; t = t.BaseType)
                {
                    if (t.Name != "BackgroundEngine") continue;       // on engines of RealFuels the module has another name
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

        internal static void Shot(string name, float away = 14f)
        {
            if (FlightCamera.fetch != null) FlightCamera.fetch.SetDistance(away);
            ScreenCapture.CaptureScreenshot(CraftPath("electric-" + (++_shots) + "-" + name + ".png"));
        }

        /// <summary>A picture with a part's menu open, as a player sees it.</summary>
        internal static IEnumerator PartMenu(Part p, string name, float away = 14f)
        {
            UIPartActionController menus = UIPartActionController.Instance;
            if (menus == null || p == null) yield break;
            menus.SpawnPartActionWindow(p);
            yield return AutoTestUtil.Dwell(0.3f);
            UIPartActionWindow w = menus.GetItem(p, false);
            if (w == null) { Debug.Log(Tag + "no menu opened for " + p.partInfo.title); yield break; }
            if (w.togglePinned != null) w.togglePinned.isOn = true;
            // to the right of the ship: MechJeb's and other windows lie over the rest of the screen and would cover it
            ((RectTransform)w.transform).anchoredPosition = new Vector2(0.815f * Screen.width, 0.8f * Screen.height) / KSP.UI.UIMasterController.Instance.uiScale;
            yield return AutoTestUtil.Dwell(0.9f);
            Shot(name, away);
            yield return AutoTestUtil.Dwell(0.5f);
            if (w != null && w.togglePinned != null) w.togglePinned.isOn = false;
            menus.Deselect(false);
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

            // --- the game for the user to try, where all four arrays are more than enough
            List<ModuleDeployableSolarPanel> arrays = v.FindPartModulesImplementing<ModuleDeployableSolarPanel>();
            yield return ProbeToTry(v, arrays);
            if (v.packed) { Finish("the probe reaches its orbit around the Sun"); yield break; }
            v.BackupVessel();
            v.protoVessel.protoPartSnapshots.First(p => p.partName == Live(Dish)).Save(_dish = new ConfigNode("PART"));
            Thruster(v).Activate();

            // --- at Earth's distance from the Sun: first in normal time, that is the yardstick
            yield return Place(v, 1.0);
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
                CheckBurn(rate.ToString("N0") + "x");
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

            // --- what the user is asked to do with this probe
            yield return Segment(AsTheUserWill(v, arrays), "two arrays folded in");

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

        private const double HandTest = 1.6;       // four arrays are more than enough, two are good for five eighths of the push

        /// <summary>The game the user gets: far enough out that folding in two arrays makes a difference, everything full, the engine off.</summary>
        private static IEnumerator ProbeToTry(Vessel v, List<ModuleDeployableSolarPanel> arrays)
        {
            yield return Place(v, HandTest);
            if (v.packed) yield break;
            yield return Turn(arrays, true);
            AlongPath(v);
            yield return Ticks(6f);
            Fill(v, 0.15, 0.0);
            Thruster(v).Shutdown();
            SaveToTry(v, "try-electric");
        }

        private static IEnumerator Turn(IEnumerable<ModuleDeployableSolarPanel> arrays, bool open)
        {
            ModuleDeployablePart.DeployState end = open ? ModuleDeployablePart.DeployState.EXTENDED : ModuleDeployablePart.DeployState.RETRACTED;
            List<ModuleDeployableSolarPanel> all = arrays.ToList();
            foreach (ModuleDeployableSolarPanel p in all) if (open) p.Extend(); else p.Retract();
            float deadline = Time.realtimeSinceStartup + 90f;
            while (all.Any(p => p.deployState != end) && Time.realtimeSinceStartup < deadline) yield return null;
            if (all.Any(p => p.deployState != end)) Check(false, "the arrays " + (open ? "unfold" : "fold in") + ", one says " + all.First(p => p.deployState != end).deployState);
        }

        /// <summary>The steps from the plan's page: burn in time warp, fold in two of the four arrays, burn on, unfold them, burn on.</summary>
        private static IEnumerator AsTheUserWill(Vessel v, List<ModuleDeployableSolarPanel> arrays)
        {
            yield return Place(v, HandTest);
            Throttle(v, 1f);
            yield return Ticks(2f);
            yield return Measure(v, 10000f, "all four arrays");
            double all = _pushShare;
            yield return Settle(v);
            yield return Turn(arrays.Take(2), false);
            Throttle(v, 1f);
            yield return Ticks(4f);
            yield return Measure(v, 10000f, "two of them folded in, the battery still helps");
            yield return Measure(v, 10000f, "two of them folded in");
            double two = _pushShare, power = _spare, low = _lowest;
            // read in time warp: back in normal time the last long tick has left enough in the battery for some minutes at full power
            string says = Thruster(v).status;
            yield return AutoTestUtil.Guard(PartMenu(Thruster(v).part, "two-arrays"), Failed);
            yield return Settle(v);
            yield return Turn(arrays.Take(2), true);
            Throttle(v, 1f);
            yield return Ticks(2f);
            yield return Measure(v, 10000f, "all four again");
            double again = _pushShare;
            yield return Settle(v);
            Check(all > 0.97 && two > 0.5 && two < 0.75 && Math.Abs(two - power) < 0.03 && low > 0.2 && again > 0.97 && says.Contains("power for"), HandTest.ToString("0.0") + " times as far from the Sun, at 10,000x: " + Pct(all) + " of the push with four arrays, "
                  + Pct(two) + " with two of them (\"" + says + "\"), battery never below " + Pct(low) + ", " + Pct(again) + " with all four again");
        }

        /// <summary>
        /// Two and a half times as far out the arrays give about a third of what the engine takes. With the throttle wide open it has to push with that third, at
        /// every speed: without going out, without draining the battery, without wasting xenon, and without the electricity that BetterTimeWarp hands out for free
        /// from its sixth warp step on.
        /// </summary>
        private static IEnumerator FarOut(Vessel v)
        {
            yield return Place(v, 2.5);
            ModuleEngines e = Thruster(v);
            Level(v, 0.2501);                      // what is above the reserve of a quarter it uses up first, at full power
            Throttle(v, 1f);
            yield return Ticks(8f);
            Books(v, out double spare, out double paid);
            double push = e.finalThrust / _push;
            Debug.Log(Tag + "at " + Distance(v).ToString("0.00") + " times Earth's distance: " + Books(v) + "; engine: " + e.status + ", throttle gauge " + Pct(e.currentThrottle) + ", push " + Pct(push));
            Check(push > 0.2 && push < 0.6 && Math.Abs(push - spare / _power) < 0.05 && Math.Abs(paid / _power - push) < 0.03, "with " + Pct(spare / _power) + " of its power the engine pushes with " + Pct(push) + " in normal time and pays for " + Pct(paid / _power));
            Check(e.status.Contains("power for") && Math.Abs(e.currentThrottle - push) < 0.05, "the engine says so (\"" + e.status + "\"), and its throttle gauge shows " + Pct(e.currentThrottle));
            yield return AutoTestUtil.Guard(PartMenu(e.part, "far"), Failed);
            foreach (float rate in TimeWarp.fetch.warpRates.Where(r => r > 50f).ToArray())
            {
                yield return Settle(v);
                Fill(v, 0.15, 0.0);
                Level(v, 0.2501);
                Throttle(v, 1f);
                yield return Ticks(1f);
                yield return Measure(v, rate, "far from the Sun");
                Check(_pushShare > 0.2 && _pushShare < 0.6 && _dark == 0 && _lowest > 0.2 && Math.Abs(_pushShare - _spare) < 0.03 && Math.Abs(_pushShare - _xenonShare) < 0.03 && Math.Abs(_pushShare - _paid) < 0.03,
                      "far from the Sun at " + rate.ToString("N0") + "x: power for " + Pct(_spare) + ", push " + Pct(_pushShare) + ", xenon " + Pct(_xenonShare) + ", paid " + Pct(_paid) + ", battery never below " + Pct(_lowest));
            }
            yield return Settle(v);
            yield return StepUp(v);
        }

        /// <summary>One warp step after the other, as a player goes up, with Kerbalism's warnings on: they stop time warp, and a player would wonder why.</summary>
        private static IEnumerator StepUp(Vessel v)
        {
            ModuleEngines e = Thruster(v);
            Fill(v, 0.15, 0.0);
            Throttle(v, 1f);
            yield return Ticks(2f);
            v.KerbalismData().cfg_ec = true;
            float[] rates = TimeWarp.fetch.warpRates;
            double lowest = 1.0;
            var way = new List<string>();
            int reached = 0;
            for (int i = 1; i < rates.Length && reached == i - 1; i++)
            {
                TimeWarp.SetRate(i, false);
                float until = Time.realtimeSinceStartup + 2.5f;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return new WaitForFixedUpdate();
                    lowest = Math.Min(lowest, Amount(v, "ElectricCharge") / Capacity(v));
                }
                if (TimeWarp.CurrentRateIndex == i) reached = i;
                way.Add(TimeWarp.CurrentRate.ToString("N0") + "x " + Pct(e.finalThrust / _push));
            }
            Debug.Log(Tag + "one warp step after the other: " + string.Join(", ", way.ToArray()) + "; battery never below " + Pct(lowest) + "; " + Books(v));
            Check(reached == rates.Length - 1 && lowest > 0.2 && !e.flameout, "up to " + rates[reached].ToString("N0") + "x step by step, no warning about an empty battery stops the warp; it is never below " + Pct(lowest));
            Quiet(v);
            yield return Settle(v);
        }

        /// <summary>Sets the charge of the bus's battery.</summary>
        private static void Level(Vessel v, double level)
        {
            PartResource battery = v.Parts.First(p => p.partInfo.name == Live(Bus)).Resources["ElectricCharge"];
            battery.amount = level * battery.maxAmount;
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
                foreach (float rate in new[] { 1000f, 100000f, 1000000f, TimeWarp.fetch.warpRates.Max() })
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
        /// A circle 800 km up, a third of it in the dark. Three orbits each: with the battery the bus has, which lasts through the night, and with one that doesn't.
        /// Then the engine has to fade, leave the rest of the ship its share, and go on by itself when the Sun is back.
        /// </summary>
        private static IEnumerator Shadow(Vessel v)
        {
            yield return Settle(v);
            FlightGlobals.fetch.SetShipOrbit(FlightGlobals.GetHomeBodyIndex(), 0.0, FlightGlobals.GetHomeBody().Radius + 8e5, 0.0, 0.0, 0.0, 0.0, 0.0);
            yield return Ticks(1f);
            float deadline = Time.realtimeSinceStartup + 60f;
            while ((v.packed || v.mainBody != FlightGlobals.GetHomeBody()) && Time.realtimeSinceStartup < deadline) yield return null;
            ModuleEngines e = Thruster(v);
            foreach (double size in new[] { _battery, 4000.0 })
            {
                string how = size == _battery ? "battery as built" : "small battery";
                Fill(v, 0.15, size);
                Relight(v);
                AlongPath(v);
                yield return SasHold(v, VesselAutopilot.AutopilotMode.Prograde);
                yield return Ticks(2f);
                Throttle(v, 1f);
                yield return Ticks(1f);
                TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 99f), true);
                yield return Ticks(1f);
                TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 990f), true);
                double capacity = Capacity(v), t = Planetarium.GetUniversalTime(), orbits = 3.0 * v.orbit.period, low = double.MaxValue;
                int faint = 0, all = 0, nights = 0, mornings = 0;
                bool was = true, lit = true, outside = false;
                float slowest = 1000f;
                string dark = "";
                State a = Now(v);
                deadline = Time.realtimeSinceStartup + 60f;
                while (Planetarium.GetUniversalTime() - t < orbits && Time.realtimeSinceStartup < deadline)
                {
                    yield return new WaitForFixedUpdate();
                    all++;
                    double push = e.finalThrust / _push;
                    if (push < 0.01) { faint++; dark = e.status + "; " + Books(v); }
                    bool full = push > 0.97, sun = v.KerbalismData().EnvInSunlight;
                    if (lit && !sun) nights++;
                    if (full && !was) mornings++;
                    if (push < 0.5) was = false; else if (full) was = true;
                    lit = sun;
                    outside |= e.flameout || !e.EngineIgnited;
                    low = Math.Min(low, Amount(v, "ElectricCharge"));
                    slowest = Mathf.Min(slowest, TimeWarp.CurrentRate);
                }
                State b = Now(v);
                double share = Flown(a, b) / (_push / a.mass * (b.ut - a.ut));
                Debug.Log(Tag + "low orbit, " + how + ", " + capacity.ToString("N0") + " kJ: " + TimeWarp.CurrentRate.ToString("N0") + "x (at least " + slowest.ToString("N0") + "x), " + ((b.ut - a.ut) / v.orbit.period).ToString("0.0") + " orbits, " + nights
                          + " nights, " + Pct(share) + " of the push, faint in " + faint + " of " + all + " ticks, back at full power " + mornings + " times, battery down to " + Pct(low / capacity) + ", at the end " + Capacity(v).ToString("N0") + " kJ big");
                if (dark != "") Debug.Log(Tag + "   in the dark: " + dark);
                Check(Math.Abs(Capacity(v) / capacity - 1.0) < 0.02, "the battery is as big at the end as at the start");
                if (size == _battery) Check(faint == 0 && share > 0.97 && nights >= 2, "with a battery that lasts through the night the engine burns on in Earth's shadow: " + Pct(share) + " of the push over " + nights + " nights");
                else Check(!outside && faint > 0 && mornings >= 2 && share > 0.5 && low > 0.12 * capacity, "with a small battery it fades at night and is back every morning by itself: " + Pct(share) + " of the push over " + nights + " nights, battery never below " + Pct(low / capacity));
                yield return Settle(v);
            }
            Fill(v, 0.15, _battery);
        }

        // ------------------------------------------------------------------ the late nuclear engines and their heat

        /// <summary>
        /// The late nuclear engines with the hot radiators their descriptions ask for (design/Parts/AxeHotRadiator.cfg), under the Dawn bus with its battery.
        /// With all panels each has to run, in normal time and at every warp rate, and where it has a generator the ship has to live on that. With one panel
        /// fewer it goes out once time warp gets fast, and with none it goes out anyway. Propellant is for free, this is about the heat.
        /// </summary>
        private static IEnumerator LateEngines()
        {
            yield return AutoTestUtil.Guard(Cooled("RO-fftdustyplasmaffre", 11), Failed);
            yield return AutoTestUtil.Guard(Cooled("fft-nswr-2", 7), Failed);
            yield return AutoTestUtil.Guard(Cooled("fft-ffre-plasma-1", 11), Failed);
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = false;
            yield return AutoTestUtil.Guard(OldRtg("rn_cassini"), Debug.LogException);
            yield return AutoTestUtil.Guard(NuclearShip(), Failed);
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = false;
        }

        private const string Spawned = "AXE late engine";
        private static ConfigNode _dish;                                   // the probe's dish while its radio works: the test switches that off for good

        private static ConfigNode Piece(string part) => ProtoVessel.CreatePartNode(part, ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState));

        /// <summary>Hangs a piece on the outside of the first one.</summary>
        private static void Outside(List<ConfigNode> pieces, ConfigNode n, Vector3 at, Quaternion turned)
        {
            n.SetValue("position", KSPUtil.WriteVector(at));
            n.SetValue("rotation", KSPUtil.WriteQuaternion(turned));
            n.SetValue("srfN", "srfAttach, 0");
            n.SetValue("attm", "1", true);
            pieces.Add(n);
        }

        /// <summary>An engine with this many hot radiators around it.</summary>
        private static List<ConfigNode> Hot(AvailablePart engine, int count)
        {
            var pieces = new List<ConfigNode> { Piece(engine.name) };
            for (int i = 0; i < count; i++)
            {
                Vector3 outward = Quaternion.Euler(0f, 60f * (i % 6) + 30f * (i / 6), 0f) * Vector3.forward;       // a radiator's mounting face looks along -Z
                Outside(pieces, Piece(Info("AXE-hot-radiator").name), outward * 2.6f + Vector3.up * (4f * (i / 6) - 1f), Quaternion.LookRotation(outward, Vector3.up));
            }
            return pieces;
        }

        /// <summary>Puts a part on top of the engine. Returns how high its middle is.</summary>
        private static float Top(List<ConfigNode> pieces, AvailablePart engine, AvailablePart part)
        {
            ConfigNode n = Piece(part.name);
            Vector3 at = engine.partPrefab.FindAttachNode("top").position - part.partPrefab.FindAttachNode("bottom").position;
            n.SetValue("position", KSPUtil.WriteVector(at));
            n.AddValue("attN", "bottom, 0");
            pieces[0].AddValue("attN", "top, " + pieces.Count);
            pieces.Add(n);
            return at.y;
        }

        private static IEnumerator Unfold(List<ModuleDeployableRadiator> folded)
        {
            foreach (ModuleDeployableRadiator r in folded) r.Extend();
            float deadline = Time.realtimeSinceStartup + 60f;
            while (folded.Any(r => r.deployState != ModuleDeployablePart.DeployState.EXTENDED) && Time.realtimeSinceStartup < deadline) yield return null;
        }

        /// <summary>Puts a ship made of these parts next to the one on screen and goes over to it.</summary>
        private static IEnumerator Spawn(List<ConfigNode> pieces, Action<Vessel> tell)
        {
            Vessel from = FlightGlobals.ActiveVessel;
            double t = Planetarium.GetUniversalTime();
            Vector3d at = from.orbit.getRelativePositionAtUT(t), way = from.orbit.getOrbitalVelocityAtUT(t);
            var orbit = new Orbit();
            orbit.UpdateFromStateVectors(at + way.normalized * 1500.0, way, from.mainBody, t);
            Vessel v = HighLogic.CurrentGame.AddVessel(ProtoVessel.CreateVesselNode(Spawned, VesselType.Probe, orbit, 0, pieces.ToArray())).vesselRef;
            float deadline = Time.realtimeSinceStartup + 60f;
            while (!v.loaded && Time.realtimeSinceStartup < deadline) yield return null;
            FlightGlobals.ForceSetActiveVessel(v);
            while ((v.packed || FlightGlobals.ActiveVessel != v) && Time.realtimeSinceStartup < deadline) yield return null;
            if (from.vesselName == Spawned) from.Die();
            yield return Ticks(1f);
            foreach (Part p in v.Parts)
                foreach (PartModule m in p.Modules.Cast<PartModule>().Where(m => m.moduleName == "Reliability").ToList()) p.RemoveModule(m);
            Quiet(v);
            tell(v);
        }

        /// <summary>10,000x is asked for: what does the game give after some seconds?</summary>
        private static IEnumerator Asked(Vessel v, string what)
        {
            TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 9999f), true);
            float until = Time.realtimeSinceStartup + 5f, most = 0f;
            while (Time.realtimeSinceStartup < until) { yield return new WaitForFixedUpdate(); most = Mathf.Max(most, TimeWarp.CurrentRate); }
            Debug.Log(Tag + what + ": 10,000x is asked for, it gets to " + most.ToString("N0") + "x and is at " + TimeWarp.CurrentRate.ToString("N0") + "x after 5 seconds; " + Books(v));
            yield return Settle(v);
        }

        /// <summary>
        /// The ship the user gets to try: the first fission-fragment engine with its radiators, a tank of fission fragments, Saturn's instrument ring for avionics
        /// and battery, a deep-space probe's core that can hold a direction, and the probe's dish. Nothing is for free here: it has to burn in time warp on its own fuel and its own power.
        /// </summary>
        private static IEnumerator NuclearShip()
        {
            const string fuel = "FissionParticles";
            const double litres = 538.0;                                   // what the tank says in the VAB when it is set to fission fragments
            AvailablePart engine = Info("RO-fftdustyplasmaffre"), ring = Info("restock-drone-core-375-1"), tank = Info("fft-fueltank-fission-radial-3"), bus = Info("ca_hera");
            if (engine == null || ring == null || tank == null || bus == null || _dish == null || Info("AXE-hot-radiator") == null) { Debug.Log(Tag + "no nuclear ship to try, a part of it is not in this install"); yield break; }
            CheatOptions.InfinitePropellant = CheatOptions.InfiniteElectricity = false;
            List<ConfigNode> pieces = Hot(engine, 11);
            float up = Top(pieces, engine, ring) + ring.partPrefab.FindAttachNode("top").position.y;

            // the tank as it stands in a save, set to fission fragments and full
            ConfigNode store = Piece(tank.name), held = store.AddNode("MODULE"), contents = store.AddNode("MODULE"), load = store.AddNode("RESOURCE");
            held.AddValue("name", "ModuleFuelTanks"); held.AddValue("isEnabled", true); held.AddValue("type", fuel); held.AddValue("volume", litres);
            contents.AddValue("name", "ModuleB9PartSwitch"); contents.AddValue("isEnabled", true); contents.AddValue("moduleID", "meshSwitchType"); contents.AddValue("currentSubtype", "FissionDust");
            load.AddValue("name", fuel); load.AddValue("amount", litres); load.AddValue("maxAmount", litres); load.AddValue("flowState", true); load.AddValue("isTweakable", true);
            load.AddValue("hideFlow", false); load.AddValue("isVisible", true); load.AddValue("flowMode", "Both");
            Outside(pieces, store, new Vector3(0f, up + 2.5f, 0f), Quaternion.identity);

            // Saturn's ring can steer 3,000 t, but only a Deep-Space Bus knows where prograde is out here
            Outside(pieces, Piece(bus.name), new Vector3(0f, up + 5f - bus.partPrefab.FindAttachNode("bottom").position.y, 0f), Quaternion.identity);
            float high = up + 5.1f + bus.partPrefab.FindAttachNode("top").position.y - bus.partPrefab.FindAttachNode("bottom").position.y;

            // the dish as the probe has it, with the technology it got in the VAB
            ConfigNode dish = _dish.CreateCopy(), fresh = Piece(Live(Dish));
            foreach (string id in new[] { "uid", "mid", "persistentId", "parent" }) dish.SetValue(id, fresh.GetValue(id), true);
            dish.RemoveValues("attN");
            dish.RemoveValues("sym");
            Outside(pieces, dish, new Vector3(0f, high, 0f), Quaternion.identity);

            Vessel v = null;
            yield return Spawn(pieces, x => v = x);
            v.vesselName = NuclearName;
            yield return SunOrbit(v, 1.0);
            yield return FlyNuclear(v);
        }

        private const string NuclearName = "Nuclear ship";

        private static IEnumerator FlyNuclear(Vessel v)
        {
            const string fuel = "FissionParticles";
            const double litres = 538.0;                                   // what the tank says in the VAB when it is set to fission fragments
            AvailablePart engine = Info("RO-fftdustyplasmaffre"), tank = Info("fft-fueltank-fission-radial-3");
            yield return Unfold(v.FindPartModulesImplementing<ModuleDeployableRadiator>());
            AlongPath(v);
            yield return SasHold(v, VesselAutopilot.AutopilotMode.Prograde);
            Part stored = v.Parts.First(p => p.partInfo == tank);
            float heard = Time.realtimeSinceStartup + 30f;
            while ((v.Connection == null || !v.Connection.IsConnectedHome) && Time.realtimeSinceStartup < heard) yield return null;
            Check(v.Parts.Count == 16 && v.Autopilot.Mode == VesselAutopilot.AutopilotMode.Prograde && v.Connection != null && v.Connection.IsConnectedHome && v.IsControllable && stored.Resources.Contains(fuel) && stored.Resources.Count == 1 && Math.Abs(stored.Resources[fuel].maxAmount - litres) < 1.0,
                  "a nuclear ship to try by hand: " + v.Parts.Count + " parts, " + v.GetTotalMass().ToString("N0") + " t, in the tank " + string.Join(", ", stored.Resources.Cast<PartResource>().Select(r => r.amount.ToString("N0") + " of " + r.maxAmount.ToString("N0") + " l " + r.resourceName).ToArray())
                  + ", link home: " + (v.Connection != null && v.Connection.IsConnectedHome) + ", control: " + v.IsControllable);

            // the keys the player gets: 1 folds the radiators in and out, 2 is the engine
            ModuleEngines e = v.Parts.First(p => p.partInfo == engine).FindModuleImplementing<ModuleEngines>();
            List<ModuleDeployableRadiator> panels = v.FindPartModulesImplementing<ModuleDeployableRadiator>();
            foreach (ModuleDeployableRadiator r in panels) r.Actions["ExtendPanelsAction"].actionGroup = KSPActionGroup.Custom01;
            e.Actions["OnAction"].actionGroup = KSPActionGroup.Custom02;
            v.ActionGroups.SetGroup(KSPActionGroup.Custom01, true);                                 // they are out already
            v.ActionGroups.ToggleGroup(KSPActionGroup.Custom02);
            Throttle(v, 1f);
            yield return Ticks(20f);
            double push = e.finalThrust, flow = push / (e.realIsp * G0), full = Capacity(v);
            bool good = push > 0.04;
            var said = new List<string>();
            foreach (float rate in new[] { 1000f, 10000f, 100000f, 1000000f })
            {
                TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 0.99f * rate), true);
                float wait = Time.realtimeSinceStartup + 15f, slowest = rate;
                while (TimeWarp.CurrentRate < 0.99f * rate && Time.realtimeSinceStartup < wait) yield return null;
                for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                double low = 1.0, before = Amount(v, fuel);
                State a = Now(v);
                for (int i = 0; i < 100; i++)
                {
                    yield return new WaitForFixedUpdate();
                    slowest = Mathf.Min(slowest, TimeWarp.CurrentRate);
                    low = Math.Min(low, Amount(v, "ElectricCharge") / full);
                }
                State b = Now(v);
                double used = (before - Amount(v, fuel)) * Density(fuel) / (flow * (b.ut - a.ut)), share = (b.energy - a.energy) / (Reckon(v.mainBody.gravParameter, a, b.ut - a.ut, push, flow) - a.energy);
                said.Add(rate.ToString("N0") + "x +" + Flown(a, b).ToString("0.0") + " m/s in " + ((b.ut - a.ut) / 86400.0).ToString("0.0") + " days = " + Pct(share) + ", fuel " + Pct(used) + ", battery " + Pct(low) + (slowest < 0.99f * rate ? ", ONLY " + slowest.ToString("N0") + "x" : ""));
                good &= slowest > 0.99f * rate && Math.Abs(share - 1.0) < 0.05 && Math.Abs(used - 1.0) < 0.03 && low > 0.5 && e.EngineIgnited;
            }
            Check(good, "it burns in time warp on its own fuel and its own power, " + (push * 1000.0).ToString("0") + " N: " + string.Join("; ", said.ToArray()) + "; nose " + Vector3d.Angle(v.ReferenceTransform.up, v.obt_velocity).ToString("0.0") + " degrees off");
            TimeWarp.SetRate(0, true);
            float slow = Time.realtimeSinceStartup + 20f;
            while ((v.packed || TimeWarp.CurrentRate > 1.01f) && Time.realtimeSinceStartup < slow) yield return null;
            yield return Ticks(3f);
            yield return Views("nuclear-ship", 60f);                                               // still burning, the panels glow
            yield return Settle(v);
            v.ActionGroups.ToggleGroup(KSPActionGroup.Custom02);
            Throttle(v, 0f);                                               // the player opens it
            yield return Ticks(2f);
            double had = Amount(v, "ElectricCharge");
            yield return Ticks(10f);
            double unfolded = (had - Amount(v, "ElectricCharge")) / 10.0;
            IEnumerator Fold(ModuleDeployablePart.DeployState to)
            {
                v.ActionGroups.ToggleGroup(KSPActionGroup.Custom01);
                float latest = Time.realtimeSinceStartup + 60f;
                while (panels.Any(r => r.deployState != to) && Time.realtimeSinceStartup < latest) yield return null;
                yield return Ticks(2f);
            }
            yield return Fold(ModuleDeployablePart.DeployState.RETRACTED);
            bool isIn = panels.All(r => r.deployState == ModuleDeployablePart.DeployState.RETRACTED);
            had = Amount(v, "ElectricCharge");
            yield return Ticks(10f);
            double folded = (had - Amount(v, "ElectricCharge")) / 10.0;
            yield return Fold(ModuleDeployablePart.DeployState.EXTENDED);
            bool isOut = panels.All(r => r.deployState == ModuleDeployablePart.DeployState.EXTENDED);
            Check(!e.EngineIgnited && isIn && isOut && unfolded > 15.0 && folded < 2.0, "key 2 switches the engine off, key 1 folds the radiators in" + (isIn ? "" : " (NOT)") + " and out" + (isOut ? "" : " (NOT)")
                  + ". With the engine off the ship takes " + unfolded.ToString("0.0") + " kW unfolded and " + folded.ToString("0.0") + " kW folded in, its battery holds " + full.ToString("N0") + " kJ");
            foreach (Part p in v.Parts) foreach (PartResource r in p.Resources) r.amount = r.maxAmount;
            AlongPath(v);
            yield return Ticks(2f);
            SaveToTry(v, "try-hot");
        }

        /// <summary>For the record, not judged: the same engine with the generator KSP gave it.</summary>
        private static IEnumerator KspsOwn(ModuleEngines e, ModuleAxeEngineGenerator ours)
        {
            float power = ours.power;
            var node = new ConfigNode("MODULE");
            node.AddValue("name", "ModuleAlternator");
            ConfigNode makes = node.AddNode("RESOURCE");
            makes.AddValue("name", "ElectricCharge");
            makes.AddValue("rate", power);
            PartModule old = e.part.AddModule(node, true);
            old.OnStart(PartModule.StartState.Orbital);
            ours.power = 0f;
            yield return AutoTestUtil.Guard(Asked(e.vessel, "  seen, not judged: with KSP's own generator"), Debug.LogException);
            ours.power = power;
            e.part.RemoveModule(old);
        }

        /// <summary>For the record, not judged: six historical probes have an RTG built in that is one of KSP's own generators too.</summary>
        private static IEnumerator OldRtg(string part)
        {
            AvailablePart info = Info(part);
            if (info == null) yield break;
            Vessel v = null;
            yield return Spawn(new List<ConfigNode> { ProtoVessel.CreatePartNode(info.name, ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState)) }, x => v = x);
            yield return Asked(v, "seen, not judged: " + info.title + ", " + string.Join(" + ", v.Parts[0].Modules.Cast<PartModule>().Select(m => m.moduleName).Where(m => m.Contains("Generator") || m == "ProcessController").ToArray()));
        }

        /// <summary>What the slider for the heat loop in a part's menu does.</summary>
        private static void Loop(PartModule m, int to)
        {
            object now = Get(m, "currentLoopID"), pipes = Get(m, "simulator");
            if (Convert.ToInt32(now) == to) return;
            pipes.GetType().GetMethod("RemoveHeatModuleFromLoop", Any).Invoke(pipes, new[] { now, m });
            m.GetType().GetField("currentLoopID", Any).SetValue(m, to);
            pipes.GetType().GetMethod("AddHeatModuleToLoop", Any).Invoke(pipes, new object[] { to, m });
        }

        private static IEnumerator Cooled(string part, int count)
        {
            AvailablePart info = Info(part), panel = Info("AXE-hot-radiator");
            if (info == null || panel == null) { Check(!AssemblyLoader.loadedAssemblies.Any(a => a.name == "SystemHeat") || info == null, "the hot radiator exists"); Debug.Log(Tag + "late engine: " + part + " or the radiator is not in this install"); yield break; }
            Check(info.description.Contains(count + " High-Temperature"), info.title + " says that it needs " + count + " hot radiators, " + info.partPrefab.mass.ToString("0.#") + " t, on " + info.TechRequired + "; the radiator is on " + panel.TechRequired);
            List<ConfigNode> pieces = Hot(info, count);
            Top(pieces, info, Info(Bus));
            Vessel v = null;
            yield return Spawn(pieces, x => v = x);

            List<ModuleDeployableRadiator> folded = v.FindPartModulesImplementing<ModuleDeployableRadiator>();
            yield return Unfold(folded);
            float deadline;
            ModuleActiveRadiator[] cooling = v.FindPartModulesImplementing<ModuleActiveRadiator>().ToArray();
            foreach (ModuleActiveRadiator r in cooling) if (!r.IsCooling) r.Activate();
            PartModule[] systems = v.Parts.SelectMany(p => p.Modules.Cast<PartModule>()).Where(m => m.moduleName == "ModuleSystemHeat").ToArray();
            PartModule core = systems.First(m => Equals(Get(m, "moduleID"), "engine"));
            PartModule[] panels = systems.Where(m => m.part != core.part).ToArray();
            PartModule heat = core.part.Modules.Cast<PartModule>().First(m => m.moduleName == "ModuleSystemHeatEngine");
            double works = Convert.ToDouble(Get(heat, "systemOutletTemperature")), limit = Convert.ToDouble(Get(heat, "shutdownTemperature")), makes = Convert.ToDouble(Get(heat, "systemPower"));
            ModuleEngines e = v.FindPartModulesImplementing<ModuleEngines>().First();
            Check(panels.Length == count && folded.All(r => r.deployState == ModuleDeployablePart.DeployState.EXTENDED) && cooling.Length == count && cooling.All(r => r.IsCooling) && systems.Length == count + 1,
                  count + " hot radiators are unfolded and switched on, one heat loop for all; " + v.GetTotalMass().ToString("N0") + " t, the engine makes " + (makes / 1000.0).ToString("0") + " MW at " + works.ToString("N0") + " K and goes out at " + limit.ToString("N0") + " K");
            CheatOptions.InfinitePropellant = true;
            var generator = core.part.FindModuleImplementing<ModuleAxeEngineGenerator>();
            double full = Capacity(v), low = 1.0;
            float kw = 0f;
            string held = null;
            object radiator = panels[count - 1].part.Modules.Cast<PartModule>().First(m => m.moduleName == "ModuleSystemHeatRadiator");
            float[] rates = { 10f, 100f, 1000f, 10000f, 100000f, 1000000f };
            foreach (int working in new[] { count, count - 1, 0 })
            {
                CheatOptions.InfiniteElectricity = generator == null || working < count;
                foreach (Part p in v.Parts) foreach (PartResource r in p.Resources) if (r.resourceName == "ElectricCharge") r.amount = r.maxAmount;
                for (int i = 0; i < count; i++) Loop(panels[i], i < working ? 0 : 2);
                foreach (PartModule m in systems)
                {
                    object loop = Get(m, "Loop");
                    loop?.GetType().GetProperty("Temperature", Any)?.SetValue(loop, 4f, null);
                }
                yield return Ticks(0.2f);
                e.Shutdown();
                e.Activate();
                e.independentThrottle = true;
                e.independentThrottlePercentage = 100f;
                double start = Planetarium.GetUniversalTime(), takes = 0.0, warmth = 0.0;
                float push = 0f, warp = 1f;
                string went = null, how = "";
                // normal time, then each rate for some seconds. At 10x until it is warm: the coolant takes minutes for that.
                for (int step = -1; step < rates.Length && went == null; step++)
                {
                    if (step >= 0) { warp = rates[step]; TimeWarp.SetRate(System.Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 0.99f * warp), true); }
                    float until = Time.realtimeSinceStartup + (step < 0 ? 10f : 4f), last = Time.realtimeSinceStartup + 75f;
                    while (went == null && (Time.realtimeSinceStartup < until || step == 0 && warmth < 0.97 * works && Time.realtimeSinceStartup < last))
                    {
                        yield return new WaitForFixedUpdate();
                        push = Mathf.Max(push, e.finalThrust);
                        if (working == count) { low = Math.Min(low, Amount(v, "ElectricCharge") / full); if (generator != null) kw = Mathf.Max(kw, generator.now); }
                        takes = Math.Max(takes, -Convert.ToDouble(Get(radiator, "radiativeFlux")));
                        warmth = Math.Max(warmth, Convert.ToDouble(Get(core, "currentLoopTemperature")));
                        if (!e.EngineIgnited) went = (warp > 1f ? "at " + warp.ToString("N0") + "x" : "in normal time") + ", " + (Planetarium.GetUniversalTime() - start).ToString("N0") + " s after the start";
                    }
                    if (working == count && went == null && step >= 0 && TimeWarp.CurrentRate < 0.99f * warp) held += ", " + TimeWarp.CurrentRate.ToString("N0") + "x instead of " + warp.ToString("N0") + "x";
                    how += (step < 0 ? "1x " : ", " + warp.ToString("N0") + "x ") + Convert.ToDouble(Get(core, "currentLoopTemperature")).ToString("N0") + " K";
                }
                string all = info.title + " with " + working + " hot radiators: ", rest = "; " + push.ToString("0.000") + " kN, up to " + warmth.ToString("N0") + " K" + (working == 0 ? "" : ", one radiator takes " + (takes / 1000.0).ToString("0.0") + " MW") + " (" + how + ")";
                if (working == count)
                {
                    Check(went == null && push > 0f && warmth > 0.97 * works && warmth <= limit, all + (went == null ? "runs from normal time to " + warp.ToString("N0") + "x" : "OFF " + went) + rest);
                    TimeWarp.SetRate(0, true);
                    deadline = Time.realtimeSinceStartup + 20f;
                    while (v.packed && Time.realtimeSinceStartup < deadline) yield return null;
                    yield return Ticks(3f);
                    Check(e.EngineIgnited && e.finalThrust > 0.97f * push, "  back in normal time it still runs: " + e.finalThrust.ToString("0.000") + " kN");
                    if (generator != null) Check(held == null && low > 0.5 && kw > 0.97f * generator.power, "  it makes " + kw.ToString("0") + " kW, and the probe and its radiators live on that: battery never below " + Pct(low) + (held ?? ", nothing holds time warp back"));
                    Shot("hot-" + part, 55f);
                    yield return AutoTestUtil.Dwell(0.6f);
                    if (generator != null) yield return AutoTestUtil.Guard(KspsOwn(e, generator), Debug.LogException);
                }
                else Check(went != null, all + (went == null ? "still runs, that is one too many in the description" : "off " + went) + rest);
                TimeWarp.SetRate(0, true);
                deadline = Time.realtimeSinceStartup + 20f;
                while (v.packed && Time.realtimeSinceStartup < deadline) yield return null;
                yield return Ticks(0.5f);
            }
            e.Shutdown();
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
        internal static bool SmartAss(Vessel v, string mode, Action<string> say)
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
        internal static IEnumerator Steady(Func<double> angle)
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
            if (AxeGameplayTest.ElectricBack || AxeGameplayTest.GoToMoon() || !AutoTestConfig.QuitWhenDone) yield break;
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
            if ((AxeGameplayTest.ElectricAway && !AxeGameplayTest.ElectricCenterDone) || AxeGameplayTest.GoToMoon() || !AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }
}
