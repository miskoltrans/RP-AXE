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
    ///                 the ice plant, two tanks and two reactors.
    ///   Flight 1:     at the Moon's equator the plant has nothing to dig. At a pole it makes water and fuel, and the farm feeds the crew of
    ///                 two, at 1,000x, 10,000x and 100,000x.
    ///   Space Center and back, flight 2: the base went on working while nobody looked.
    /// The craft is put on the Moon with KSP's own "set position", it does not fly there. The fuel goes into two ordinary tanks with
    /// 50 layers of insulation, so boil-off is in the numbers: about a kilogram of hydrogen a day.
    ///
    /// Command line only: -axe-autotest-moon. Together with other tests it comes last. Results: [AXE][AutoTest][PLAY].
    /// </summary>
    internal static partial class AxeGameplayTest
    {
        internal const string MoonFlag = "-axe-autotest-moon";
        internal static bool MoonRequested, MoonTurn, MoonEditorDone, MoonLaunched, MoonFlightDone, MoonAway, MoonCenterDone, MoonBack, MoonBackDone;

        private const string MoonName = "AXE Moon base test", MoonFarm = "AXE-farm-4m", MoonCore = "sspx-core-5-1", MoonPlant = "AXE-lunar-ice-plant", MoonPile = "RO-reactor-RAPIDL", MoonTank = "RO-RFTank-Integral";
        private static readonly Dictionary<string, int> Farms = new Dictionary<string, int> { { "AXE-farm-dome", 4 }, { MoonFarm, 2 }, { "AXE-farm-9m", 8 } };
        private const int MoonParts = 7, MoonCrew = 2, MoonLayers = 50;
        private static readonly string[] MoonWraps = { "th_hermeticBus", "th_netSpacedFilm", "th_extendedMLIWrapping", "th_advancedMLI", "th_bondedBlanketAttachment" };
        private static Dictionary<string, double> _stored;
        private static double _storedAt, _ice, _leaned, _stood;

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
            string[] parts = Farms.Keys.Concat(new[] { MoonCore, MoonPlant, MoonPile, MoonTank }).ToArray();
            foreach (string p in parts) Check(Info(p) != null, "the part exists: " + p);
            foreach (string f in Farms.Keys) Check(Info(f)?.TechRequired == "life_spaceFarming", f + " sits on " + Info(f)?.TechRequired);
            Check(Info(MoonPlant)?.TechRequired == "res_lunarIceFuel", MoonPlant + " sits on " + Info(MoonPlant)?.TechRequired);
            Research(parts.Where(p => Info(p) != null).Select(p => Info(p).TechRequired).Concat(new[] { "life_openLoopECLSS", "life_stationHabitation", "life_convertedStageStation" }).Concat(MoonWraps).Distinct().ToArray());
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
            foreach (string what in new[] { "LqdHydrogen", "LqdOxygen" })
            {
                Part p = Store(parts, what);
                PartModule tank = p?.Modules["ModuleFuelTanks"];
                Check(p != null && Layers(p) == MoonLayers && Convert.ToInt32(Get(tank, "maxMLILayers")) == 100, "the tank for " + what + " holds " + (p == null ? 0.0 : p.Resources[what].maxAmount).ToString("N0") + " l, wrapped in "
                      + (p == null ? 0.0 : Layers(p)) + " of up to " + (tank == null ? "0" : Get(tank, "maxMLILayers")) + " layers, " + (tank == null ? 0.0 : Convert.ToDouble(Get(tank, "totalTankArea"))).ToString("0") + " m2");
            }
            EditorLogic.fetch.ship.SaveShip().Save(built);
            MoonLaunched = true;
            FlightDriver.StartWithNewLaunch(built, "Squad/Flags/default", "LaunchPad", VesselCrewManifest.FromConfigNode(ConfigNode.Load(built)));
        }

        private static Part Store(IEnumerable<Part> parts, string what) => Named(parts, MoonTank).FirstOrDefault(p => p.Resources.Contains(what));

        private static double Layers(Part tank) => Convert.ToDouble(Get(tank.Modules["ModuleFuelTanks"], "_numberOfAddedMLILayers"));

        /// <summary>A round tank for one liquid, empty and well wrapped, as its modules and its resource stand in a craft file.</summary>
        private static string TankText(string what, double across, double tall, double litres)
        {
            const double used = 95.0;
            return FormattableString.Invariant($@"		name = ProceduralPart
		shapeName = Cylinder
	}}
	MODULE
	{{
		name = ProceduralShapeCylinder
		isEnabled = True
		diameter = {across}
		length = {tall}
	}}
	MODULE
	{{
		name = ModuleFuelTanks
		isEnabled = True
		type = Tank-Iso-Al
		utilization = {used}
		volume = {Math.PI / 4.0 * across * across * tall * 10.0 * used:0.####}
		_numberOfAddedMLILayers = {MoonLayers}
	}}
	RESOURCE
	{{
		name = {what}
		amount = 0
		maxAmount = {litres}
		flowState = True
		isTweakable = True
		hideFlow = False
		isVisible = True
		flowMode = Both").Replace("\r\n", "\n");
        }

        /// <summary>The core on the ground, the farm on top of it, and around the core, with their feet on the ground too: the ice plant, two
        /// reactors and the tanks for hydrogen and oxygen.</summary>
        private static string MoonCraftText()
        {
            const float y = 15f, side = 4.5f, ground = -2.4f;                       // the core's own floor is at -2.445
            var sb = new StringBuilder();
            sb.AppendLine("ship = " + MoonName + "\nversion = 1.12.5\ndescription = Generated by AxeMoonBaseTest\ntype = VAB\nsize = 9,9,9");
            sb.AppendLine("persistentId = 1\nrot = 0,0,0,1\nmissionFlag = Squad/Flags/default\nvesselType = Base");
            float Node(string part, string node) => Info(part).partPrefab.FindAttachNode(node)?.position.y ?? 0f;
            Vector3 Around(float angle, float far, float up) => Quaternion.Euler(0f, angle, 0f) * Vector3.right * far + Vector3.up * up;
            var items = new List<(string part, Vector3 at, Quaternion rot, bool stack, string module)>
            {
                (MoonFarm, new Vector3(0f, Node(MoonCore, "top") - Node(MoonFarm, "bottom"), 0f), Quaternion.identity, true, null),
                (MoonPlant, new Vector3(side, -0.6f, 0f), Quaternion.Euler(0f, 180f, 0f), false, null),                               // its mounting face looks along +X
                (MoonPile, Around(90f, 6.9f, ground + 4.75f), Quaternion.identity, false, null),                                      // 8 m tall, 4.75 of them below its middle
                (MoonPile, Around(-90f, 6.9f, ground + 4.75f), Quaternion.identity, false, null),
                (MoonTank, Around(140f, 7f, ground + 1.8f), Quaternion.identity, false, TankText("LqdHydrogen", 3.4, 3.6, 31000.0)),
                (MoonTank, Around(-140f, 7f, ground + 1.5f), Quaternion.identity, false, TankText("LqdOxygen", 2.6, 3.0, 15100.0))
            };
            string root = Live(MoonCore) + "_4294000000";
            string[] ids = items.Select((p, i) => Live(p.part) + "_" + (4294000002u + 2u * (uint)i)).ToArray();
            PartText(sb, root, new Vector3(0, y, 0), Quaternion.identity, Vector3.zero, 0, ids.Select(i => "link = " + i).Concat(new[] { "attN = top," + ids[0] }).ToArray());
            for (int i = 0; i < ids.Length; i++)
                PartText(sb, ids[i], new Vector3(0, y, 0) + items[i].at, items[i].rot, items[i].at, 0, new[] { (items[i].stack ? "attN = bottom," : "srfN = srfAttach,") + root }, items[i].stack ? 0 : 1, items[i].module);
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

        /// <summary>How high the Sun stands there now, in degrees.</summary>
        private static double SunUp(double lat, double lon) => 90.0 - Vector3d.Angle(TheMoon.GetSurfaceNVector(lat, lon), Planetarium.fetch.Sun.position - TheMoon.position);

        /// <summary>Puts the base down upright (a pitch of 90 degrees), from a metre above the ground.</summary>
        private static IEnumerator Land(Vessel v, double lat, double lon)
        {
            Part core = Named(v.Parts, MoonCore).First();
            double feet = Vector3d.Dot(v.CoMD - (Vector3d)core.transform.position, (Vector3d)core.transform.up) + 2.45;     // the centre of mass above the core's floor
            FlightGlobals.fetch.SetVesselPosition(TheMoon.flightGlobalsIndex, lat, lon, feet + 1.0, 90.0, 0.0, false, true, 0.1);
            float deadline = Time.realtimeSinceStartup + 120f;
            yield return Ticks(2f);
            while ((v.packed || v.mainBody != TheMoon || v.situation != Vessel.Situations.LANDED || v.srfSpeed > 0.05) && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Ticks(3f);
            double leans = Vector3.Angle(core.transform.up, v.upAxis);
            Check(v.LandedOrSplashed && v.mainBody == TheMoon && v.Parts.Count == MoonParts && leans < 10.0, "the base stands on the Moon at " + v.latitude.ToString("0.00") + ", " + v.longitude.ToString("0.00") + " (" + ScienceUtil.GetExperimentBiome(v.mainBody, v.latitude, v.longitude) + "), "
                  + leans.ToString("0.0") + " degrees off upright, the Sun is " + SunUp(v.latitude, v.longitude).ToString("0.0") + " degrees up");
        }

        private static double Leans(Vessel v) => Vector3.Angle(Named(v.Parts, MoonCore).First().transform.up, v.upAxis);
        private static double Stands(Vessel v) { Vector3d at = Named(v.Parts, MoonCore).First().transform.position; return (at - TheMoon.position).magnitude - TheMoon.pqsController.GetSurfaceHeight(TheMoon.GetRelSurfaceNVector(TheMoon.GetLatitude(at), TheMoon.GetLongitude(at))); }

        /// <summary>The drill goes 4 m down and the plant hangs 1.8 m above the ground: it must not lift the base.</summary>
        private static void StandsStill(Vessel v, string when)
        {
            Part plant = Named(v.Parts, MoonPlant).First();
            Collider box = plant.GetPartColliders().First(c => c.name == "drill-body");
            double leans = Leans(v), stands = Stands(v);
            Check(v.Parts.Count == MoonParts && v.LandedOrSplashed && Math.Abs(leans - _leaned) < 1.0 && Math.Abs(stands - _stood) < 0.3 && !box.enabled && plant.collider != null && plant.collider.enabled, "with the drill out " + when + " the base stands as before: "
                  + leans.ToString("0.0") + " degrees off upright (" + _leaned.ToString("0.0") + " before), the core's middle " + stands.ToString("0.00") + " m above the ground (" + _stood.ToString("0.00") + "), " + v.Parts.Count + " parts; "
                  + "the drill is " + (box.enabled ? "solid" : "not solid") + ", KSP's own box is " + plant.collider?.name);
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
        private static IEnumerator LetPass(Vessel v, float rate, double days, string what, bool judge = true, double warm = 0.0)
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
            if (judge) Judge(v, a, t, what + " at " + rate.ToString("N0") + "x", fastest > 0.99f * rate && t > 0.95 * days, warm);
        }

        /// <summary>What boils away in a day, in kg, by RealFuels' own sum for a wrapped tank: the heat that comes through the layers.</summary>
        private static double BoilsAway(Vessel v, string what)
        {
            Part p = Store(v.Parts, what);
            double n = Layers(p), area = Convert.ToDouble(Get(p.Modules["ModuleFuelTanks"], "totalTankArea")), hot = p.skinTemperature, cold = what == "LqdHydrogen" ? 21.8 : 94.2, heat = what == "LqdHydrogen" ? 448.5 : 213.0;
            double watts = area * (4.944e-10 * 0.03 * (Math.Pow(hot, 4.67) - Math.Pow(cold, 4.67)) / n + 8.95e-8 * Math.Pow(10.055, 2.63) * (hot + cold) / 2.0 / (n + 1.0) * (hot - cold));
            return Math.Max(0.0, watts * 86.4 / heat);
        }

        /// <param name="warm">After a long absence the tank is a little warmer, and that much more boils away in the first days, in kg of hydrogen a day.</param>
        private static void Judge(Vessel v, Dictionary<string, double> a, double t, string what, bool time, double warm = 0.0)
        {
            double Kg(string s) => (Amount(v, s) - (a.ContainsKey(s) ? a[s] : 0.0)) * Density(s) * 1000.0;
            double h = Kg("LqdHydrogen") / t, o = Kg("LqdOxygen") / t, share = Math.Min(1.0, _ice / 0.05), eaten = 5.84928 * MoonCrew * t, meal = 1.94976 * MoonCrew;
            double food = Amount(v, "Food") - a["Food"], air = (Amount(v, "Oxygen") - a["Oxygen"]) / (591.84 * MoonCrew * t);
            bool roomFor = Amount(v, "Water") > a["Water"] + 1.0;                  // while the tanks fill, a tenth of a full plant's ice goes there
            double gone = BoilsAway(v, "LqdHydrogen"), air2 = BoilsAway(v, "LqdOxygen");
            Check(time && h < 1.04 * 24.6 * share && h > 0.96 * 24.6 * (share - (roomFor ? 0.095 : 0.0)) - 1.5 * gone - warm && Math.Abs((o + air2) / (h + gone) - 7.94) < 0.4 + 0.5 * warm,
                  what + ": " + h.ToString("0.0") + " kg of hydrogen and " + o.ToString("0") + " kg of oxygen a day, " + Math.Min(7.0 * h, h + o).ToString("0") + " kg of fuel at 6 to 1; the plant makes " + (24.6 * share).ToString("0.0") + " kg of hydrogen a day out of " + (_ice * 100.0).ToString("0.0")
                  + "% ice, and about " + gone.ToString("0.0") + " kg of it boil away (" + Layers(Store(v.Parts, "LqdHydrogen")).ToString("0") + " layers, " + Store(v.Parts, "LqdHydrogen").skinTemperature.ToString("0") + " K outside)");
            Check(v.GetCrewCount() == MoonCrew && food > -0.03 * eaten - 1.1 * meal && air > -0.02, what + ": the farm grows " + Pct(1.0 + food / eaten) + " of the food of " + v.GetCrewCount() + " people, their oxygen changes by " + Pct(air) + " of what they breathe");
        }

        /// <summary>The ship from four sides, without windows and buttons.</summary>
        internal static IEnumerator Views(string name, float away)
        {
            GameEvents.onHideUI.Fire();
            for (int i = 0; i < 4; i++)
            {
                FlightCamera.fetch.SetDistance(away);
                FlightCamera.CamPitch = 0.22f;
                FlightCamera.CamHdg = i * Mathf.PI / 2f;
                yield return AutoTestUtil.Dwell(1.5f);
                ScreenCapture.CaptureScreenshot(CraftPath(name + "-" + (i + 1) + ".png"));
                yield return AutoTestUtil.Dwell(0.7f);
            }
            GameEvents.onShowUI.Fire();
            yield return AutoTestUtil.Dwell(0.5f);
        }

        /// <summary>Lets time pass until the Sun is up at the base again: a game to try by hand should not begin in the dark.</summary>
        private static IEnumerator UntilMorning(Vessel v)
        {
            float deadline = Time.realtimeSinceStartup + 90f;
            if (SunUp(v.latitude, v.longitude) < 4.0) TimeWarp.SetRate(Array.FindIndex(TimeWarp.fetch.warpRates, r => r > 99000f), true);
            while (SunUp(v.latitude, v.longitude) < 4.0 && Time.realtimeSinceStartup < deadline) { KeepWell(v); yield return new WaitForFixedUpdate(); }
            TimeWarp.SetRate(0, true);
            while (v.packed && Time.realtimeSinceStartup < deadline + 30f) yield return null;
            yield return Ticks(2f);
            Debug.Log(Tag + "the Sun is " + SunUp(v.latitude, v.longitude).ToString("0.0") + " degrees up at the base: " + Stock(v));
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

            // --- a pole: a level place with much ice, as a player with a map of it would choose, and in daylight
            double bestLat = 0.0, bestLon = 0.0, best = 0.0, least = 1.0, most = 0.0, light = -90.0;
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
                        double sun = SunUp(south * lat, lon);
                        if (!pole || ice < 0.02 || sun <= light || Slope(moon, south * lat, lon) > 4.0) continue;
                        best = ice; bestLat = south * lat; bestLon = lon; light = sun;
                    }
            Check(best > 0.01 && least > 0.005 && most < 0.08, "ice at the poles: " + inside + " of " + looked + " places are in the two polar biomes, all with ice, " + (100.0 * least).ToString("0.0") + " to " + (100.0 * most).ToString("0.0") + "%; a level one with the Sun " + light.ToString("0.0") + " degrees up has " + (100.0 * best).ToString("0.0") + "%");
            if (best <= 0.0) { Finish(); yield break; }
            legs.RetractModule();
            yield return Ticks(8f);
            yield return Land(v, bestLat, bestLon);
            _leaned = Leans(v); _stood = Stands(v);
            legs.DeployModule();
            deadline = Time.realtimeSinceStartup + 40f;
            while (!dig.deployed && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Ticks(12f);                                               // the drill takes 11 seconds to come down
            StandsStill(v, "for the first time");
            if (!dig.running) dig.Toggle();
            yield return Ticks(2f);
            _ice = Abundance(v.latitude, v.longitude);
            Check(dig.deployed && dig.running && dig.issue.Length == 0 && _ice > 0.01, "at the pole the plant digs: " + (_ice * 100.0).ToString("0.0") + "% ice" + (dig.issue.Length > 0 ? ", but it says: " + dig.issue : ""));
            yield return AutoTestUtil.Guard(Views("moon-base", 38f), Failed);
            yield return AutoTestUtil.Guard(PartMenu(farm, "moon-farm", 32f), Failed);
            yield return AutoTestUtil.Guard(PartMenu(plant, "moon-plant", 32f), Failed);

            yield return LetPass(v, 10000f, 3.0, "first days", false);               // until there is waste for the farm to work with
            yield return LetPass(v, 1000f, 0.5, "pole");
            yield return LetPass(v, 10000f, 5.0, "pole");
            yield return LetPass(v, 100000f, 40.0, "pole");
            KerbalismCheck(v);

            StandsStill(v, "after 48 days in time warp");
            yield return UntilMorning(v);
            yield return AutoTestUtil.Guard(Views("moon-base-later", 38f), Failed);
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
            StandsStill(v, "after loading");
            Harvester dig = Named(v.Parts, MoonPlant).First().FindModuleImplementing<Harvester>();
            Check(dig.deployed && dig.running && dig.issue.Length == 0 && Piles(v).All(c => c.IsRunning()), "the plant is unfolded and digs, both reactors run");
            Quiet(v);
            yield return LetPass(v, 10000f, 3.0, "after coming back", true, 5.0);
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
