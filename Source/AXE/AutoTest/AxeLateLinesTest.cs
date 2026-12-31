using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CommNet;
using KERBALISM;
using UnityEngine;
using Upgradeables;
using File = System.IO.File;

namespace RPAxe.AutoTest
{
    /// <summary>
    /// AutoTest phase for the late lines of the tree (docs/PLAN-LATE-GAME.md, step 1), through the game's own paths:
    ///   Space Center: the nodes are researched and the tracking station gets its last upgrade.
    ///   VAB:          the six tier 13 panels make the power their config says and sit on two nodes, a dish at level 11
    ///                 offers the laser, and the comms upgrades and station cards carry their texts.
    ///   Flight:       at Earth's distance from the Sun the panels open, make no more than they should, and only the large
    ///                 rigid array folds back in. At ten times that distance two equal dishes call home, laser against Ka.
    /// The craft is put into its orbits, it does not fly there.
    ///
    /// Command line only: -axe-autotest-late. Results: [AXE][AutoTest][PLAY], like the gameplay test whose helpers it uses.
    /// </summary>
    internal static partial class AxeGameplayTest
    {
        internal const string LateFlag = "-axe-autotest-late";
        internal static bool LateRequested, LateEditorDone, LateLaunched, LateFlightDone;

        private const string Rigid = "nfs-panel-deploying-advanced-2x20-hub-1", Dish = "RelayAntenna3m";
        private const string Cells = "elec_metamorphicMultijunction", Blankets = "elec_deployableBlanketArray";
        private static readonly string[] Panels =
        {
            "nfs-panel-deploying-blanket-starship-1", "nfs-panel-deploying-blanket-dsg-1", "nfs-panel-deploying-blanket-arm-1",
            Rigid, "nfs-panel-deploying-concentrator-1x4-juno-1", "nfs-panel-deploying-curved-375-1"
        };

        // ------------------------------------------------------------------ Space Center

        internal static IEnumerator RunLateSpaceCenter()
        {
            LateRequested = true;
            float deadline = Time.realtimeSinceStartup + 60f;
            while (ResearchAndDevelopment.Instance == null || CommNetScenario.Instance == null)
            {
                if (Time.realtimeSinceStartup > deadline) { Check(false, "R&D and the radio network load within 60 s"); yield break; }
                yield return null;
            }
            foreach (string p in Panels.Concat(new[] { Dish })) Check(PartLoader.getPartInfoByName(p) != null, "the part exists: " + p);
            Research(Panels.Concat(new[] { Dish }).Select(p => PartLoader.getPartInfoByName(p)?.TechRequired).Where(t => t != null)
                .Concat(new[] { "tel_kaBandDownlink", "tel_opticalDownlink", "tel_deepSpaceLaserNetwork" }).Distinct().ToArray());
            UpgradeableFacility station = UnityEngine.Object.FindObjectsOfType<UpgradeableFacility>().FirstOrDefault(f => f.id == "SpaceCenter/TrackingStation");
            WarpSpeeds("at the Space Center");
            Check(station != null, "the tracking station is there");
            if (station == null) yield break;
            station.SetLevel(station.MaxLevel);
            deadline = Time.realtimeSinceStartup + 20f;
            while (GroundLevel() != 10 && Time.realtimeSinceStartup < deadline) yield return null;
            Check(GroundLevel() == 10, "with its last upgrade (" + station.FacilityLevel + "/" + station.MaxLevel + ") the ground is at comms level " + GroundLevel());
        }

        /// AxeWarpSpeeds. Another set picked in BetterTimeWarp's window counts too, as long as it is fast enough for the outer planets.
        private static void WarpSpeeds(string where)
        {
            float[] speeds = TimeWarp.fetch == null ? new float[1] : TimeWarp.fetch.warpRates;
            Check(speeds[speeds.Length - 1] >= 1000000f, "time warp " + where + ": " + string.Join(", ", speeds.Select(r => r.ToString("N0")).ToArray()) + "x");
        }

        private static int GroundLevel() =>
            (int)(Type.GetType("RealAntennas.RACommNetScenario, RealAntennas")?.GetField("GroundStationTechLevel", Any)?.GetValue(null) ?? -1);

        // ------------------------------------------------------------------ VAB

        internal static IEnumerator RunLateEditor()
        {
            LateEditorDone = true;
            float deadline = Time.realtimeSinceStartup + 90f;
            while (EditorLogic.fetch == null || EditorLogic.fetch.ship == null)
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("the VAB opens"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(3f);
            Check(PartUpgradeManager.Handler.IsUnlocked("commsTL11"), "researching the laser node unlocks its upgrade");
            foreach (string p in Panels)
            {
                string node = PartLoader.getPartInfoByName(p)?.TechRequired;
                Check(node == (p.Contains("blanket") ? Blankets : Cells), p + " sits on " + node);
            }
            for (int level = 1; level <= 11; level++)
            {
                string[] text = Words("commsTL" + level).Split(new[] { "\n\n" }, StringSplitOptions.None);
                Check(text.Length == 3 && text[1].Contains("bit/s"), "comms level " + level + " says what it is good for, in " + text.Length + " paragraphs: " + text[0]);
                if (level > 1) Check(Words("RP0Level" + level + "TrackingStation").Contains("Buy the upgrade"), "the card of station level " + level + " says that you buy it");
            }
            var forSale = new List<string>();                         // AXE grants every upgrade, none may ask to be bought
            foreach (PartUpgradeHandler.Upgrade u in PartUpgradeManager.Handler)
                if ((u.description ?? "").IndexOf("purchase", StringComparison.OrdinalIgnoreCase) >= 0) forSale.Add(u.name);
            Check(forSale.Count == 0, "no upgrade asks to be bought: " + string.Join(", ", forSale.ToArray()));

            string raw = CraftPath("AxeLateRaw.craft"), built = CraftPath("AxeLate.craft");
            File.WriteAllText(raw, LateCraftText());
            EditorLogic.LoadShipFromFile(raw);
            int parts = Panels.Length + 3;
            deadline = Time.realtimeSinceStartup + 40f;
            while (EditorLogic.fetch.ship.parts.Count != parts && Time.realtimeSinceStartup < deadline) yield return null;
            yield return AutoTestUtil.Dwell(3f);
            Check(EditorLogic.fetch.ship.parts.Count == parts, "the test craft loads in the VAB (" + EditorLogic.fetch.ship.parts.Count + " of " + parts + " parts)");
            CheckPower(EditorLogic.fetch.ship.parts, "in the VAB");

            string[] bands = { "Laser", "Ka" };
            List<PartModule> dishes = Dishes(EditorLogic.fetch.ship.parts);
            for (int i = 0; i < dishes.Count && i < 2; i++)
            {
                float top = ((UI_FloatRange)dishes[i].Fields["TechLevel"].uiControlEditor).maxValue;
                Check(Mathf.Approximately(top, 11f), "dish " + (i + 1) + ": the tech level slider goes up to " + top);
                Choose(dishes[i], "TechLevel", 11f);
                string[] offered = ((UI_ChooseOption)dishes[i].Fields["RFBand"].uiControlEditor).options;
                Check(offered.Contains("Laser"), "dish " + (i + 1) + ": level 11 offers " + string.Join(", ", offered));
                Choose(dishes[i], "RFBand", bands[i]);
                Choose(dishes[i], "TxPower", 40f);   // 10 W
                Debug.Log(Tag + "dish " + (i + 1) + ": " + dishes[i]);
            }
            yield return AutoTestUtil.Dwell(1f);
            EditorLogic.fetch.ship.SaveShip().Save(built);
            LateLaunched = true;
            FlightDriver.StartWithNewLaunch(built, "Squad/Flags/default", "LaunchPad", VesselCrewManifest.FromConfigNode(ConfigNode.Load(built)));
        }

        /// <summary>The text of an upgrade as the player reads it.</summary>
        private static string Words(string upgrade) => PartUpgradeManager.Handler.GetUpgrade(upgrade)?.description ?? "";

        /// <summary>Sets a field the way its slider or button does.</summary>
        private static void Choose(PartModule m, string field, object value)
        {
            BaseField f = m.Fields[field];
            object old = f.GetValue(m);
            f.SetValue(value, m);
            f.uiControlEditor.onFieldChanged?.Invoke(f, old);
        }

        private static List<PartModule> Dishes(IEnumerable<Part> parts) =>
            parts.Where(p => p.partInfo.name == Dish).SelectMany(p => p.Modules.Cast<PartModule>()).Where(m => m.moduleName == "ModuleRealAntenna").ToList();

        /// <summary>What an open array makes right now: never more than its config says, and noted in lit from half of it on.</summary>
        private static void CheckLight(Part p, HashSet<string> lit)
        {
            SolarPanelFixer fix = p.FindModuleImplementing<SolarPanelFixer>();
            double now = fix.currentOutput, most = Promised(p);
            Check(now < 1.05 * most, p.partInfo.name + " makes " + now.ToString("0.###") + " kW of " + most.ToString("0.###") + " (" + Get(fix, "exposureState") + " " + Get(fix, "mainOccludingPart") + ")");
            if (now > 0.5 * most) lit.Add(p.partInfo.name);
        }

        /// <summary>The power the part's own config promises, in kW.</summary>
        private static double Promised(Part p)
        {
            foreach (ConfigNode n in p.partInfo.partConfig.GetNodes("MODULE"))
            {
                string v = n.GetValue("name") == "ModuleDeployableSolarPanel" ? n.GetValue("chargeRate") : n.GetValue("name") == "ModuleCurvedSolarPanel" ? n.GetValue("TotalEnergyRate") : null;
                if (v != null) return double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
            }
            return 0.0;
        }

        /// <summary>What Kerbalism pays out for each panel against what the part's config says. The part switch acts in between.</summary>
        private static void CheckPower(IEnumerable<Part> parts, string where)
        {
            foreach (Part p in parts.Where(p => Panels.Contains(p.partInfo.name)))
            {
                SolarPanelFixer fix = p.FindModuleImplementing<SolarPanelFixer>();
                double want = Promised(p), have = fix == null ? -1.0 : fix.nominalRate;
                Check(want > 0.0 && Math.Abs(have - want) < 0.001 * want, where + ": " + p.partInfo.name + " makes " + have.ToString("0.###") + " kW, its config says " + want.ToString("0.###"));
                float mass = p.partInfo.partPrefab.mass;
                Check(Mathf.Abs(p.mass - mass) < 0.02f * mass + 1e-5f, where + ": it weighs " + (p.mass * 1000f).ToString("0.##") + " kg of " + (mass * 1000f).ToString("0.##"));
            }
        }

        /// <summary>An avionics core with the panels and two equal dishes around it.</summary>
        private static string LateCraftText()
        {
            const float y = 15f;
            var sb = new StringBuilder();
            sb.AppendLine("ship = AXE late lines test\nversion = 1.12.5\ndescription = Generated by AxeLateLinesTest\ntype = VAB\nsize = 4,4,4");
            sb.AppendLine("persistentId = 1\nrot = 0,0,0,1\nmissionFlag = Squad/Flags/default\nvesselType = Probe");
            const string core = "proceduralAvionics_4294000000";
            string[] ids = Panels.Concat(new[] { Dish, Dish }).Select((p, i) => p + "_" + (4294000002u + 2u * (uint)i)).ToArray();
            PartText(sb, core, new Vector3(0, y, 0), Quaternion.identity, Vector3.zero, 0, ids.Select(i => "link = " + i).ToArray(),
                     module: "\t\tname = ProceduralShapeCylinder\n\t\tisEnabled = True\n\t\tlength = 2\n\t\tdiameter = 2");
            for (int i = 0; i < ids.Length; i++)
            {
                Quaternion around = Quaternion.Euler(0f, 360f * i / ids.Length, 0f);
                // a panel's mounting face looks along +X, a dish stands on its -Y face
                Quaternion q = i < Panels.Length ? around * Quaternion.Euler(0f, 180f, 0f) : around * Quaternion.Euler(0f, 0f, -90f);
                Vector3 at = around * new Vector3(1f, 0f, 0f);
                PartText(sb, ids[i], new Vector3(0, y, 0) + at, q, at, 0, new[] { "srfN = srfAttach," + core }, 1);
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ Flight

        internal static IEnumerator RunLateFlight()
        {
            LateFlightDone = true;
            // Arrays this large lie on the pad, and that is not what is being tested.
            CheatOptions.NoCrashDamage = CheatOptions.UnbreakableJoints = CheatOptions.IgnoreMaxTemperature = CheatOptions.InfiniteElectricity = true;
            float deadline = Time.realtimeSinceStartup + 180f;
            while (!(FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed))
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("the craft is ready on the pad"); yield break; }
                yield return null;
            }
            Vessel v = FlightGlobals.ActiveVessel;
            Check(v.Parts.Count == Panels.Length + 3, "the craft is on the pad with " + v.Parts.Count + " parts");
            WarpSpeeds("in flight");

            // --- the panels, as far from the Sun as Earth is
            yield return SunOrbit(v, 1.0);
            if (v.packed) { Finish("the craft reaches its orbit around the Sun"); yield break; }
            CheckPower(v.Parts, "in flight");
            List<ModuleDeployableSolarPanel> flat = v.FindPartModulesImplementing<ModuleDeployableSolarPanel>();
            foreach (ModuleDeployableSolarPanel p in flat) p.Extend();
            deadline = Time.realtimeSinceStartup + 150f;
            while (flat.Any(p => p.deployState != ModuleDeployablePart.DeployState.EXTENDED) && Time.realtimeSinceStartup < deadline) yield return null;
            Check(flat.Count == 5 && flat.All(p => p.deployState == ModuleDeployablePart.DeployState.EXTENDED), "all " + flat.Count + " flat panels open");
            yield return Ticks(8f);
            // The small concentrator sits in the shade of the large rigid array on this craft, so it is asked again
            // once that one is folded. No array may be left without light in both looks.
            var lit = new HashSet<string>();
            foreach (Part p in flat.Select(m => m.part)) CheckLight(p, lit);
            Picture("open");
            yield return AutoTestUtil.Dwell(1f);
            foreach (ModuleDeployableSolarPanel p in flat)
                Check(p.Events["Retract"].active == (p.part.partInfo.name == Rigid), p.part.partInfo.name + (p.Events["Retract"].active ? " can" : " cannot") + " fold back in");
            ModuleDeployableSolarPanel hub = flat.First(p => p.part.partInfo.name == Rigid);
            hub.Retract();
            deadline = Time.realtimeSinceStartup + 150f;
            while (hub.deployState != ModuleDeployablePart.DeployState.RETRACTED && Time.realtimeSinceStartup < deadline) yield return null;
            Check(hub.deployState == ModuleDeployablePart.DeployState.RETRACTED, "the large rigid array folds back in (" + hub.deployState + ")");
            Picture("folded");
            yield return Ticks(8f);
            foreach (Part p in flat.Select(m => m.part)) if (p.partInfo.name != Rigid) CheckLight(p, lit);
            foreach (Part p in flat.Select(m => m.part)) Check(lit.Contains(p.partInfo.name), p.partInfo.name + " makes at least half its power in the sun");

            // --- the laser, ten times as far out
            yield return SunOrbit(v, 10.0);
            yield return Ticks(10f);   // the links of the old place go first
            List<PartModule> dishes = Dishes(v.Parts);
            foreach (PartModule d in dishes) Debug.Log(Tag + "in flight: " + d + " -> " + Get(d, "sAntennaTarget"));
            double laser = 0.0, ka = 0.0;
            deadline = Time.realtimeSinceStartup + 60f;
            while ((laser = Downlink(v, "Laser")) <= 0.0 && Time.realtimeSinceStartup < deadline) yield return null;
            Check(laser > 0.0, "the laser reaches Earth from " + Distance(v).ToString("0.0") + " times Earth's distance from the Sun: " + (laser / 1000.0).ToString("0.#") + " kbit/s");
            LogLinks(v);
            // the best dish carries the link, so the laser has to go before Ka shows what it can do
            if (dishes.Count > 0) dishes[0].GetType().GetMethod("PermanentShutdownAction", Any).Invoke(dishes[0], new object[] { null });
            deadline = Time.realtimeSinceStartup + 60f;
            while ((ka = Downlink(v, "Ka")) <= 0.0 && Time.realtimeSinceStartup < deadline) yield return null;
            LogLinks(v);
            Check(ka > 0.0 && Math.Abs(laser / ka - 10.0) < 0.5, "the same dish on Ka sends " + (ka / 1000.0).ToString("0.#") + " kbit/s, the laser " + (ka > 0.0 ? laser / ka : 0.0).ToString("0.#") + " times as much");
            Finish();
        }

        /// <summary>A circle around the Sun, this many times as wide as Earth's orbit, a quarter turn ahead of Earth.</summary>
        private static IEnumerator SunOrbit(Vessel v, double times)
        {
            CelestialBody sun = Planetarium.fetch.Sun, home = FlightGlobals.GetHomeBody();
            Vector3d r = home.orbit.getRelativePositionAtUT(Planetarium.GetUniversalTime());
            FlightGlobals.fetch.SetShipOrbit(sun.flightGlobalsIndex, 0.0, times * home.orbit.semiMajorAxis, 0.0, 0.0, Math.Atan2(r.y, r.x) + Math.PI / 2.0, 0.0, 0.0);
            yield return Ticks(1f);
            float deadline = Time.realtimeSinceStartup + 60f;
            while ((v.packed || v.mainBody != sun) && Time.realtimeSinceStartup < deadline) yield return null;
            Refill(v);
            yield return Ticks(3f);
            Debug.Log(Tag + "around " + v.mainBody.name + ", " + Distance(v).ToString("0.00") + " times Earth's distance from the Sun");
        }

        private static void Picture(string name)
        {
            FlightCamera.fetch.SetDistance(110f);
            ScreenCapture.CaptureScreenshot(CraftPath("late-" + name + ".png"));
        }

        private static double Distance(Vessel v) => (v.GetWorldPos3D() - Planetarium.fetch.Sun.position).magnitude / FlightGlobals.GetHomeBody().orbit.semiMajorAxis;

        /// <summary>The best rate from the craft straight to a ground station on this band, in bit/s. 0 = no such link.</summary>
        private static double Downlink(Vessel v, string band) =>
            Links(v).Where(l => l.band == band).Select(l => l.rate).DefaultIfEmpty(0.0).Max();

        private static void LogLinks(Vessel v)
        {
            foreach (var l in Links(v)) Debug.Log(Tag + "   link to " + l.station + ": " + l.band + ", " + (l.rate / 1000.0).ToString("0.#") + " kbit/s");
        }

        private static List<(string station, string band, double rate)> Links(Vessel v)
        {
            var list = new List<(string, string, double)>();
            CommNode craft = v.Connection?.Comm;
            if (craft == null) return list;
            foreach (KeyValuePair<CommNode, CommLink> kv in craft)
            {
                if (!kv.Key.isHome) continue;
                bool down = kv.Value.a == craft;
                object tx = Get(kv.Value, down ? "FwdAntennaTx" : "RevAntennaTx"), rate = Get(kv.Value, down ? "FwdDataRate" : "RevDataRate");
                if (tx != null && rate != null) list.Add((kv.Key.displayName, (string)Get(Get(tx, "RFBand"), "name"), (double)rate));
            }
            return list;
        }
    }

    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class AxeLateLinesTestEditor : MonoBehaviour
    {
        private void Start()
        {
            if (AxeGameplayTest.LateRequested && !AxeGameplayTest.LateEditorDone && !AxeGameplayTest.StationsRequested) StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return AutoTestUtil.Guard(AxeGameplayTest.RunLateEditor(), AxeGameplayTest.Failed);
            if (AxeGameplayTest.LateLaunched || !AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class AxeLateLinesTestFlight : MonoBehaviour
    {
        private void Start()
        {
            if (AxeGameplayTest.LateLaunched && !AxeGameplayTest.LateFlightDone) StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return AutoTestUtil.Guard(AxeGameplayTest.RunLateFlight(), AxeGameplayTest.Failed);
            if (AxeGameplayTest.StationsRequested && AxeGameplayTest.LaunchStation()) yield break;
            if (!AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }
}
