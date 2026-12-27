using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KERBALISM;
using UnityEngine;
using File = System.IO.File;

namespace RPAxe.AutoTest
{
    /// <summary>
    /// AutoTest phase for the Moon base (docs/PLAN-LATE-GAME.md, step 5; design/Parts/AxeMoonBase.cfg):
    ///   VAB:          all three farms, what is in them and what their menus say. Then a small base: a farm for two, a station core,
    ///                 the ice plant and two reactors.
    ///   Flight 1:     at the Moon's equator the plant has nothing to dig. At a pole it makes water and fuel, and the farm feeds the crew of
    ///                 two, at 1,000x, 10,000x and 100,000x.
    ///   Space Center and back, flight 2: the base went on working while nobody looked.
    /// The craft is put on the Moon with KSP's own "set position", it does not fly there. Tanks for the fuel are added by the test, so that
    /// boil-off is not in the numbers.
    ///
    /// Command line only: -axe-autotest-moon. Together with other tests it comes last. Results: [AXE][AutoTest][PLAY].
    /// </summary>
    internal static partial class AxeGameplayTest
    {
        internal const string MoonFlag = "-axe-autotest-moon";
        internal static bool MoonRequested, MoonTurn, MoonEditorDone, MoonLaunched, MoonFlightDone, MoonAway, MoonCenterDone, MoonBack, MoonBackDone;

        private const string MoonName = "AXE Moon base test", MoonFarm = "AXE-farm-4m", MoonCore = "sspx-core-5-1", MoonPlant = "AXE-lunar-ice-plant", MoonPile = "RO-reactor-RAPIDL";
        private static readonly Dictionary<string, int> Farms = new Dictionary<string, int> { { "AXE-farm-dome", 4 }, { MoonFarm, 2 }, { "AXE-farm-9m", 8 } };
        private const int MoonParts = 5, MoonCrew = 2;
        private static Dictionary<string, double> _stored;
        private static double _storedAt, _ice;

        /// <summary>Is it the Moon base's turn now? Then the VAB opens for it.</summary>
        internal static bool GoToMoon()
        {
            if (!MoonRequested || MoonEditorDone) return false;
            MoonTurn = true;
            EditorDriver.StartEditor(EditorFacility.VAB);
            return true;
        }

        private static CelestialBody TheMoon => FlightGlobals.Bodies.First(b => b.name == "Moon");

        // ------------------------------------------------------------------ Space Center, VAB

        internal static void RunMoonSpaceCenter()
        {
            MoonRequested = true;
            string[] parts = Farms.Keys.Concat(new[] { MoonCore, MoonPlant, MoonPile }).ToArray();
            foreach (string p in parts) Check(Info(p) != null, "the part exists: " + p);
            foreach (string f in Farms.Keys) Check(Info(f)?.TechRequired == "life_spaceFarming", f + " sits on " + Info(f)?.TechRequired);
            Check(Info(MoonPlant)?.TechRequired == "res_lunarIceFuel", MoonPlant + " sits on " + Info(MoonPlant)?.TechRequired);
            Research(parts.Where(p => Info(p) != null).Select(p => Info(p).TechRequired).Concat(new[] { "life_openLoopECLSS", "life_stationHabitation", "life_convertedStageStation" }).Distinct().ToArray());
        }

        private static string Running(Part p) =>
            string.Join(", ", p.FindModulesImplementing<ProcessController>().Where(c => c.isEnabled).Select(c => c.title + (c.IsRunning() ? "" : " (off)")).ToArray());

        internal static IEnumerator RunMoonEditor()
        {
            MoonEditorDone = true;
            float deadline = Time.realtimeSinceStartup + 90f;
            while (EditorLogic.fetch == null || EditorLogic.fetch.ship == null)
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("the VAB opens"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(3f);
            string[] tower = { "AXE-farm-dome", MoonFarm, "AXE-farm-9m", MoonCore };
            yield return LoadTower("AxeFarmTower.craft", tower);
            List<Part> parts = EditorLogic.fetch.ship.parts;
            Check(parts.Count == tower.Length, "all farms load in the VAB (" + parts.Count + " of " + tower.Length + ")");
            foreach (var f in Farms)
            {
                Part p = Named(parts, f.Key).FirstOrDefault();
                if (p == null) { Check(false, f.Key + " is in the VAB"); continue; }
                ProcessController farm = p.FindModulesImplementing<ProcessController>().FirstOrDefault(c => c.resource == "_SpaceFarm");
                string scrubber = string.Join(", ", Menu(p, "Scrubber").selected.ToArray());
                PartModule tanks = p.Modules["ModuleFuelTanks"];
                double room = Convert.ToDouble(Get(tanks, "AvailableVolume") ?? 0.0);
                string[] holds = { "Food", "Water", "Oxygen", "WasteWater", "Waste", "CarbonDioxide", "Nitrogen" };
                Check(farm != null && farm.capacity == f.Value && farm.IsRunning() && !p.FindModulesImplementing<ProcessController>().Any(c => c.resource == "_algae"), p.partInfo.title + ": \"" + farm?.title + "\" is switched on, no other greenhouse is left in it");
                Check(scrubber == "Advanced Vacuum Scrubber" && p.CrewCapacity >= 2 && room >= 0.0 && holds.All(h => p.Resources.Contains(h)),
                      "  scrubber: " + scrubber + ", " + p.CrewCapacity + " seats, " + (p.mass + p.GetModuleMass(p.mass)).ToString("0.0") + " t, tank space left " + room.ToString("0") + " l, holds " + string.Join(", ", holds.Select(h => h + " " + Amount(p, h).ToString("0") + "/" + (p.Resources.Contains(h) ? p.Resources[h].maxAmount : 0).ToString("0")).ToArray()));
                foreach (AvailablePart.ModuleInfo i in p.partInfo.moduleInfos.Where(i => i.info != null && i.info.Contains("all the"))) Debug.Log(Tag + "  the parts list says: " + System.Text.RegularExpressions.Regex.Replace(i.moduleDisplayName + ": " + i.info, "<[^>]+>|\\s+", " "));
            }

            // --- the base that flies
            string raw = CraftPath("AxeMoonRaw.craft"), built = CraftPath("AxeMoon.craft");
            File.WriteAllText(raw, MoonCraftText());
            EditorLogic.LoadShipFromFile(raw);
            deadline = Time.realtimeSinceStartup + 40f;
            while (EditorLogic.fetch.ship.parts.Count != MoonParts && Time.realtimeSinceStartup < deadline) yield return null;
            yield return AutoTestUtil.Dwell(3f);
            parts = EditorLogic.fetch.ship.parts;
            Check(parts.Count == MoonParts, "the base loads in the VAB (" + parts.Count + " of " + MoonParts + " parts)");
            if (parts.Count != MoonParts) { Finish("a base to launch"); yield break; }
            EditorLogic.fetch.ship.SaveShip().Save(built);
            MoonLaunched = true;
            FlightDriver.StartWithNewLaunch(built, "Squad/Flags/default", "LaunchPad", VesselCrewManifest.FromConfigNode(ConfigNode.Load(built)));
        }

        /// <summary>The core on the ground, the farm on top of it, the ice plant on one side and the reactors on two others.</summary>
        private static string MoonCraftText()
        {
            const float y = 15f, side = 4.5f;
            var sb = new StringBuilder();
            sb.AppendLine("ship = " + MoonName + "\nversion = 1.12.5\ndescription = Generated by AxeMoonBaseTest\ntype = VAB\nsize = 9,9,9");
            sb.AppendLine("persistentId = 1\nrot = 0,0,0,1\nmissionFlag = Squad/Flags/default\nvesselType = Base");
            float Node(string part, string node) => Info(part).partPrefab.FindAttachNode(node)?.position.y ?? 0f;
            Vector3 left = Quaternion.Euler(0f, 90f, 0f) * Vector3.right, right = Quaternion.Euler(0f, -90f, 0f) * Vector3.right;
            var items = new List<(string part, Vector3 at, Quaternion rot, bool stack)>
            {
                (MoonFarm, new Vector3(0f, Node(MoonCore, "top") - Node(MoonFarm, "bottom"), 0f), Quaternion.identity, true),
                (MoonPlant, new Vector3(side, -0.6f, 0f), Quaternion.Euler(0f, 180f, 0f), false),                                     // its mounting face looks along +X
                (MoonPile, left * (side + 1.7f), Quaternion.FromToRotation(Vector3.up, left), false),                                 // and a reactor's along -Y
                (MoonPile, right * (side + 1.7f), Quaternion.FromToRotation(Vector3.up, right), false)
            };
            string root = Live(MoonCore) + "_4294000000";
            string[] ids = items.Select((p, i) => Live(p.part) + "_" + (4294000002u + 2u * (uint)i)).ToArray();
            PartText(sb, root, new Vector3(0, y, 0), Quaternion.identity, Vector3.zero, 0, ids.Select(i => "link = " + i).Concat(new[] { "attN = top," + ids[0] }).ToArray());
            for (int i = 0; i < ids.Length; i++)
                PartText(sb, ids[i], new Vector3(0, y, 0) + items[i].at, items[i].rot, items[i].at, 0, new[] { (items[i].stack ? "attN = bottom," : "srfN = srfAttach,") + root }, items[i].stack ? 0 : 1);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ on the Moon

        private static float Abundance(double lat, double lon) =>
            ResourceMap.Instance.GetAbundance(new AbundanceRequest { ResourceType = HarvestTypes.Planetary, ResourceName = "LunarIce", BodyId = TheMoon.flightGlobalsIndex, Latitude = lat, Longitude = lon, Altitude = 0, CheckForLock = false });

        /// <summary>Degrees off level, from the terrain 6 m around the place.</summary>
        private static double Slope(CelestialBody b, double lat, double lon)
        {
            Vector3d up = b.GetRelSurfaceNVector(lat, lon), a = Vector3d.Cross(up, Math.Abs(up.y) > 0.9 ? Vector3d.right : Vector3d.up).normalized, c = Vector3d.Cross(up, a);
            double Height(Vector3d way, double m) => b.pqsController.GetSurfaceHeight((up + way * (m / b.Radius)).normalized);
            double x = (Height(a, 6) - Height(a, -6)) / 12.0, y = (Height(c, 6) - Height(c, -6)) / 12.0;
            return Math.Atan(Math.Sqrt(x * x + y * y)) * 180.0 / Math.PI;
        }

        private static IEnumerator Land(Vessel v, double lat, double lon)
        {
            FlightGlobals.fetch.SetVesselPosition(TheMoon.flightGlobalsIndex, lat, lon, 6.0, 0.0, 0.0, false, true, 0.1);
            float deadline = Time.realtimeSinceStartup + 120f;
            yield return Ticks(2f);
            while ((v.packed || v.mainBody != TheMoon || v.situation != Vessel.Situations.LANDED || v.srfSpeed > 0.05) && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Ticks(3f);
            Check(v.LandedOrSplashed && v.mainBody == TheMoon && v.Parts.Count == MoonParts, "the base stands on the Moon at " + v.latitude.ToString("0.00") + ", " + v.longitude.ToString("0.00") + " (" + ScienceUtil.GetExperimentBiome(v.mainBody, v.latitude, v.longitude) + "), "
                  + Vector3.Angle(v.ReferenceTransform.up, v.upAxis).ToString("0.0") + " degrees off upright");
        }

        /// <summary>The crew's radiation and nerves are not this test's business, and a solar storm would make it a lottery.</summary>
        private static void KeepWell(Vessel v)
        {
            foreach (ProtoCrewMember k in v.GetVesselCrew())
                foreach (string r in new[] { "radiation", "stress" }) DB.Kerbal(k.name).Rule(r).problem = 0.0;
        }

        private static readonly string[] MoonStores = { "Food", "Water", "WasteWater", "Oxygen", "CarbonDioxide", "Waste", "Nitrogen", "LunarIce", "LqdHydrogen", "LqdOxygen", "ElectricCharge" };

        private static string Stock(Vessel v) => string.Join(", ", MoonStores.Select(s => s + " " + Amount(v, s).ToString("0.#")).ToArray());

        /// <summary>Lets some days pass and compares what the base made with what it promises.</summary>
        private static IEnumerator LetPass(Vessel v, float rate, double days, string what, bool judge = true)
        {
            VesselData vd = v.KerbalismData();
            Dictionary<string, double> a = MoonStores.ToDictionary(s => s, s => Amount(v, s));
            double from = Planetarium.GetUniversalTime();
            float fastest = 0f, deadline = Time.realtimeSinceStartup + 150f;
            TimeWarp.SetRate(Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 0.99f * rate), true);
            while (Planetarium.GetUniversalTime() - from < days * 86400.0 && Time.realtimeSinceStartup < deadline)
            {
                KeepWell(v);
                fastest = Mathf.Max(fastest, TimeWarp.CurrentRate);
                yield return new WaitForFixedUpdate();
            }
            string power = string.Join(", ", vd.Supply("ElectricCharge").ResourceBrokers.OrderByDescending(b => b.rate).Select(b => b.broker.Title + " " + b.rate.ToString("+0.0;-0.0")).ToArray());
            TimeWarp.SetRate(0, true);
            deadline = Time.realtimeSinceStartup + 30f;
            while (v.packed && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Ticks(1f);
            double t = (Planetarium.GetUniversalTime() - from) / 86400.0;
            Debug.Log(Tag + what + ", " + t.ToString("0.0") + " days at up to " + fastest.ToString("N0") + "x: " + Stock(v));
            Debug.Log(Tag + "   power in kW: " + power + "; carbon dioxide in the air " + (vd.Poisoning * 100.0).ToString("0.000") + "%, pressure " + (vd.Pressure * 100.0).ToString("0") + "%");
            if (judge) Judge(v, a, t, what + " at " + rate.ToString("N0") + "x", fastest > 0.99f * rate && t > 0.95 * days);
        }

        private static void Judge(Vessel v, Dictionary<string, double> a, double t, string what, bool time)
        {
            double Kg(string s) => (Amount(v, s) - (a.ContainsKey(s) ? a[s] : 0.0)) * Density(s) * 1000.0;
            double h = Kg("LqdHydrogen") / t, o = Kg("LqdOxygen") / t, share = Math.Min(1.0, _ice / 0.05), eaten = 5.84928 * MoonCrew * t, meal = 1.94976 * MoonCrew;
            double food = Amount(v, "Food") - a["Food"], air = (Amount(v, "Oxygen") - a["Oxygen"]) / (591.84 * MoonCrew * t);
            bool roomFor = Amount(v, "Water") > a["Water"] + 1.0;                  // while the tanks fill, a tenth of a full plant's ice goes there
            Check(time && h < 1.04 * 24.6 * share && h > 0.96 * 24.6 * (share - (roomFor ? 0.095 : 0.0)) && Math.Abs(o / h - 7.94) < 0.1,
                  what + ": " + h.ToString("0.0") + " kg of hydrogen and " + o.ToString("0") + " kg of oxygen a day, " + Math.Min(7.0 * h, h + o).ToString("0") + " kg of fuel at 6 to 1; " + (24.6 * share).ToString("0.0") + " kg of hydrogen are right for " + (_ice * 100.0).ToString("0.0") + "% ice");
            Check(v.GetCrewCount() == MoonCrew && food > -0.03 * eaten - 1.1 * meal && air > -0.02, what + ": the farm grows " + Pct(1.0 + food / eaten) + " of the food of " + v.GetCrewCount() + " people, their oxygen changes by " + Pct(air) + " of what they breathe");
        }

        private static ProcessController[] Piles(Vessel v) => Named(v.Parts, MoonPile).Select(p => p.FindModuleImplementing<ProcessController>()).ToArray();

        internal static IEnumerator RunMoonFlight()
        {
            MoonFlightDone = true;
            CheatOptions.NoCrashDamage = CheatOptions.UnbreakableJoints = CheatOptions.IgnoreMaxTemperature = true;
            float deadline = Time.realtimeSinceStartup + 180f;
            while (!(FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed))
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("the base is ready on the pad"); yield break; }
                yield return null;
            }
            Vessel v = FlightGlobals.ActiveVessel;
            foreach (Part p in v.Parts)
                foreach (PartModule m in p.Modules.Cast<PartModule>().Where(m => m.moduleName == "Reliability").ToList()) p.RemoveModule(m);
            Quiet(v);

            // two scientists: an engineer would dig faster than the plant promises
            Part farm = Named(v.Parts, MoonFarm).First(), core = Named(v.Parts, MoonCore).First(), plant = Named(v.Parts, MoonPlant).First();
            for (int i = 0; i < MoonCrew; i++)
            {
                ProtoCrewMember k = HighLogic.CurrentGame.CrewRoster.GetNewKerbal(ProtoCrewMember.KerbalType.Crew);
                KerbalRoster.SetExperienceTrait(k, "Scientist");
                k.rosterStatus = ProtoCrewMember.RosterStatus.Assigned;
                farm.AddCrewmember(k);
            }
            v.SpawnCrew();
            Vessel.CrewWasModified(v);
            core.Resources.Add("LqdHydrogen", 0.0, 500000.0, true, true, false, true, PartResource.FlowMode.Both);
            core.Resources.Add("LqdOxygen", 0.0, 100000.0, true, true, false, true, PartResource.FlowMode.Both);
            // half full: then the stores show what the farm makes and what it doesn't
            foreach (Part p in v.Parts)
                foreach (PartResource r in p.Resources)
                    if (r.resourceName == "Food" || r.resourceName == "Oxygen" || r.resourceName == "Water") r.amount = 0.5 * r.maxAmount;
                    else if (r.resourceName == "ElectricCharge") r.amount = r.maxAmount;
            foreach (ProcessController c in Piles(v)) c.SetRunning(true);
            Check(v.GetCrewCount() == MoonCrew && Piles(v).All(c => c.IsRunning()), v.GetCrewCount() + " people are aboard and both reactors run; the farm: " + Running(farm) + "; the core: " + Running(core) + "; the plant: " + Running(plant));

            Harvester dig = plant.FindModuleImplementing<Harvester>();
            ModuleAnimationGroup legs = plant.FindModuleImplementing<ModuleAnimationGroup>();
            Check(dig != null && legs != null && plant.FindModulesImplementing<Harvester>().Count == 1, "the plant has one drill, for " + dig?.resource);
            Check(!dig.deployed, "it is folded for the launch");

            // --- the equator: no ice there
            yield return Land(v, 0.7, 23.5);
            legs.DeployModule();
            deadline = Time.realtimeSinceStartup + 40f;
            while (!dig.deployed && Time.realtimeSinceStartup < deadline) yield return null;
            Check(dig.deployed, "the plant unfolds on the ground");
            if (!dig.running) dig.Toggle();
            yield return Ticks(2f);
            Check(dig.running && dig.issue.Length > 0 && Abundance(v.latitude, v.longitude) == 0f, "at the equator it says: " + dig.issue);
            yield return LetPass(v, 10000f, 2.0, "equator", false);
            Check(Amount(v, "LunarIce") == 0.0 && Amount(v, "LqdHydrogen") == 0.0, "and it makes nothing there");

            // --- a pole: a level place with much ice, as a player with a map of it would choose
            double bestLat = 0.0, bestLon = 0.0, best = 0.0, least = 1.0, most = 0.0;
            int looked = 0, inside = 0;
            CelestialBody moon = TheMoon;
            foreach (double south in new[] { -1.0, 1.0 })
                for (double lat = 89.8; lat > 80.0; lat -= 0.4)
                    for (double lon = -180.0; lon < 180.0; lon += 15.0)
                    {
                        looked++;
                        string biome = ScienceUtil.GetExperimentBiome(moon, south * lat, lon);
                        double ice = Abundance(south * lat, lon);
                        bool pole = biome == "South Pole" || biome == "North Pole";
                        if (pole) { inside++; least = Math.Min(least, ice); most = Math.Max(most, ice); }
                        else if (ice > 0.0) { Check(false, "there is ice at " + (south * lat).ToString("0.0") + ", " + lon + " in " + biome); yield break; }
                        if (!pole || ice <= best || Slope(moon, south * lat, lon) > 4.0) continue;
                        best = ice; bestLat = south * lat; bestLon = lon;
                    }
            Check(best > 0.01 && least > 0.005 && most < 0.08, "ice at the poles: " + inside + " of " + looked + " places are in the two polar biomes, all with ice, " + (100.0 * least).ToString("0.0") + " to " + (100.0 * most).ToString("0.0") + "%; the best level one has " + (100.0 * best).ToString("0.0") + "%");
            if (best <= 0.0) { Finish(); yield break; }
            legs.RetractModule();
            yield return Ticks(8f);
            yield return Land(v, bestLat, bestLon);
            legs.DeployModule();
            deadline = Time.realtimeSinceStartup + 40f;
            while (!dig.deployed && Time.realtimeSinceStartup < deadline) yield return null;
            if (!dig.running) dig.Toggle();
            yield return Ticks(2f);
            _ice = Abundance(v.latitude, v.longitude);
            Check(dig.deployed && dig.running && dig.issue.Length == 0 && _ice > 0.01, "at the pole the plant digs: " + (_ice * 100.0).ToString("0.0") + "% ice" + (dig.issue.Length > 0 ? ", but it says: " + dig.issue : ""));
            FlightCamera.fetch.SetDistance(32f);
            ScreenCapture.CaptureScreenshot(CraftPath("moon-base.png"));
            yield return AutoTestUtil.Dwell(1f);
            yield return AutoTestUtil.Guard(PartMenu(farm, "moon-farm", 32f), Failed);
            yield return AutoTestUtil.Guard(PartMenu(plant, "moon-plant", 32f), Failed);

            yield return LetPass(v, 10000f, 3.0, "first days", false);               // until there is waste for the farm to work with
            yield return LetPass(v, 1000f, 0.5, "pole");
            yield return LetPass(v, 10000f, 5.0, "pole");
            yield return LetPass(v, 100000f, 40.0, "pole");
            KerbalismCheck(v);

            SaveToTry(v, "try-moon");

            // --- away: the base goes on by itself
            _stored = MoonStores.ToDictionary(s => s, s => Amount(v, s));
            _storedAt = Planetarium.GetUniversalTime();
            MoonAway = true;
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            HighLogic.LoadScene(GameScenes.SPACECENTER);
        }

        private static void KerbalismCheck(Vessel v)
        {
            VesselData vd = v.KerbalismData();
            Check(v.GetCrewCount() == MoonCrew && vd.Poisoning < 0.005 && vd.Pressure > 0.9 && v.Parts.Count == MoonParts, "everybody is well: carbon dioxide " + (vd.Poisoning * 100.0).ToString("0.000") + "%, pressure " + (vd.Pressure * 100.0).ToString("0") + "%, " + v.Parts.Count + " parts");
        }

        internal static IEnumerator RunMoonCenter()
        {
            MoonCenterDone = true;
            yield return AutoTestUtil.Dwell(5f);
            double from = Planetarium.GetUniversalTime();
            TimeWarp.SetRate(Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 99000f), true);
            float deadline = Time.realtimeSinceStartup + 60f;
            while (Planetarium.GetUniversalTime() - from < 20.0 * 86400.0 && Time.realtimeSinceStartup < deadline)
            {
                foreach (ProtoVessel p in HighLogic.CurrentGame.flightState.protoVessels.Where(p => p.vesselName == MoonName))
                    foreach (ProtoCrewMember k in p.GetVesselCrew())
                        foreach (string r in new[] { "radiation", "stress" }) DB.Kerbal(k.name).Rule(r).problem = 0.0;
                yield return new WaitForFixedUpdate();
            }
            TimeWarp.SetRate(0, true);
            yield return AutoTestUtil.Dwell(3f);
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            int at = HighLogic.CurrentGame.flightState.protoVessels.FindIndex(p => p.vesselName == MoonName);
            Check(at >= 0, "the base is still there after " + ((Planetarium.GetUniversalTime() - from) / 86400.0).ToString("0.0") + " days at the Space Center");
            if (at < 0) { Finish(); yield break; }
            MoonBack = true;
            FlightDriver.StartAndFocusVessel("persistent", at);
        }

        internal static IEnumerator RunMoonBack()
        {
            MoonBackDone = true;
            float deadline = Time.realtimeSinceStartup + 180f;
            while (!(FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed))
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("the base loads again"); yield break; }
                yield return null;
            }
            yield return Ticks(3f);
            Vessel v = FlightGlobals.ActiveVessel;
            double t = (Planetarium.GetUniversalTime() - _storedAt) / 86400.0;
            Debug.Log(Tag + "back at the base after " + t.ToString("0.0") + " days: " + Stock(v));
            Judge(v, _stored, t, "while nobody looked", true);
            KerbalismCheck(v);
            Harvester dig = Named(v.Parts, MoonPlant).First().FindModuleImplementing<Harvester>();
            Check(dig.deployed && dig.running && dig.issue.Length == 0 && Piles(v).All(c => c.IsRunning()), "the plant is unfolded and digs, both reactors run");
            Quiet(v);
            yield return LetPass(v, 10000f, 3.0, "after coming back");
            Finish();
        }
    }

    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class AxeMoonTestEditor : MonoBehaviour
    {
        private void Start()
        {
            if (AxeGameplayTest.MoonTurn && !AxeGameplayTest.MoonEditorDone) StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return AutoTestUtil.Guard(AxeGameplayTest.RunMoonEditor(), e => { AxeGameplayTest.Failed(e); AxeGameplayTest.Finish(); });
            if (AxeGameplayTest.MoonLaunched || !AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }

    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class AxeMoonTestCenter : MonoBehaviour
    {
        private void Start()
        {
            if (AxeGameplayTest.MoonAway && !AxeGameplayTest.MoonCenterDone) StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return AutoTestUtil.Guard(AxeGameplayTest.RunMoonCenter(), e => { AxeGameplayTest.Failed(e); AxeGameplayTest.Finish(); });
            if (AxeGameplayTest.MoonBack || !AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class AxeMoonTestFlight : MonoBehaviour
    {
        private void Start()
        {
            if (AxeGameplayTest.MoonLaunched && !AxeGameplayTest.MoonFlightDone) StartCoroutine(Run(AxeGameplayTest.RunMoonFlight()));
            else if (AxeGameplayTest.MoonBack && !AxeGameplayTest.MoonBackDone) StartCoroutine(Run(AxeGameplayTest.RunMoonBack()));
        }

        private IEnumerator Run(IEnumerator test)
        {
            yield return AutoTestUtil.Guard(test, e => { AxeGameplayTest.Failed(e); AxeGameplayTest.Finish(); AxeGameplayTest.MoonAway = false; });
            // on the way to the Space Center: the next driver goes on there
            if ((AxeGameplayTest.MoonAway && !AxeGameplayTest.MoonCenterDone) || !AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }
}
