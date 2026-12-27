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
    /// AutoTest phase for the space stations (docs/PLAN-LATE-GAME.md, step 2), through the game's own paths:
    ///   Space Center: the station nodes are researched, and the parts that moved sit on the nodes they moved to.
    ///   VAB:          one tower of every lab, room and core: racks, empty racks, storage, air, water, rooms, steering.
    ///                 Then a small station: VA capsule, TKS, Kristall's lab, Mir's core, Spektr's cone, a greenhouse, the 9 m
    ///                 lab, an outside platform and a radio telescope.
    ///   Flight:       six scientists live in it for two days far above Earth. The air stays good, 14 experiments run at once,
    ///                 the crystals grow at the promised rate and stay a sample, the quail eat for one more crew member.
    /// The craft is put into its orbit, it does not fly there.
    ///
    /// Command line only: -axe-autotest-stations, also together with -axe-autotest-late. Results: [AXE][AutoTest][PLAY].
    /// </summary>
    internal static partial class AxeGameplayTest
    {
        internal const string StationsFlag = "-axe-autotest-stations";
        internal static bool StationsRequested, StationsEditorDone, StationsLaunched, StationsFlightDone;

        private const string Lab = "Laboratory Experiments", Crystals = "Semiconductor Crystals", Quail = "Quail Life Cycle";

        /// <summary>Every part that runs lab experiments, with the racks it has once Lab-Upgrade1 is researched.</summary>
        private static readonly Dictionary<string, int> Racks = new Dictionary<string, int>
        {
            { "ROC-ApolloMissionModule4", 2 }, { "Large_Crewed_Lab", 4 }, { "sspx-science-1875-1", 2 }, { "sspx-lab-375-1", 6 }, { "sspx-lab-5-1", 10 },
            { "sspx-lab-pallet-1", 2 }, { "sspx-lab-pallet-2", 2 }, { "SXTISSHabISK30", 4 }, { "L25mSci", 2 }, { "aquila_crew_s1p5_2", 2 },
            { "aquila_lab_s1p5_1", 2 }, { "aquila_lab_s1p5_2", 2 }, { "aquila_lab_s1_1", 2 }, { "acamar_science_processor_s2_1", 2 }
        };

        /// <summary>The rooms of Mir, its modules and the TKS that have seats.</summary>
        private static readonly string[] Rooms =
        {
            "eridani_crew_s2_1", "eridani_crew_s2_s1p5_1", "eridani_crew_s1p5_1", "eridani_node_adapter_s1p5_s0p5_1", "ro_TKS_crew_s1p5_2",
            "acamar_crew_s2_1", "acamar_science_processor_s2_1", "ro_kvant-2_crew_s1p5_2", "aquila_lab_s1_1", "aquila_crew_s1_3", "aquila_crew_s1p5_2",
            "aquila_crew_s1_1", "aquila_node_s0p5_2", "ro_spektr_crew_s1p5_2", "aquila_lab_s1p5_1", "ro_priroda_crew_s1p5_2", "aquila_lab_s1p5_2"
        };

        /// <summary>The ones without seats, and the room they have now in m3.</summary>
        private static readonly Dictionary<string, double> Shells = new Dictionary<string, double>
        {
            { "acamar_adapter_s2_s0p5_1", 7.9 }, { "aquila_adapter_s2_s0p5_1", 7.9 }, { "aquila_adapter_s2_s1p5_1", 11.3 },
            { "ro_kvant-2_adapter_s2_s0p5_1", 7.9 }, { "ro_kvant-2_adapter_s2_s1p5_1", 11.3 }, { "ro_spektr_adapter_s2_s0p5_1", 7.9 },
            { "ro_spektr_adapter_s2_s1p5_1", 11.3 }, { "ro_priroda_adapter_s2_s0p5_1", 7.9 }, { "ro_priroda_adapter_s2_s1p5_1", 11.3 },
            { "ro_TKS_adapter_s2_s0p5_1", 7.9 }, { "ro_TKS_adapter_s2_s1p5_1", 11.3 }
        };

        /// <summary>What each core can steer, in tonnes.</summary>
        private static readonly Dictionary<string, float> Steering = new Dictionary<string, float>
        {
            { "sspx-core-125-1", 35 }, { "sspx-core-1875-1", 45 }, { "sspx-core-25-1", 60 }, { "sspx-core-375-1", 160 }, { "sspx-core-5-1", 300 },
            { "eridani_crew_s1p5_1", 130 }, { "SXTISSHabISK30", 90 }, { "aquila_control_s2_1", 40 }
        };

        /// <summary>Parts whose node is gone, and the node they went to.</summary>
        private static readonly Dictionary<string, string> Moved = new Dictionary<string, string>
        {
            { "sspx-dome-cupola-5-1", "life_largeStationModule" }, { "sspx-dome-5-1", "life_largeStationModule" }, { "sspx-dome-greenhouse-5-1", "life_aquacultureModule" },
            { "sspx-tube-25-1", "life_modularHabitat" }, { "sspx-airlock-25-1", "life_modularHabitat" }, { "sspx-attach-25-1", "life_modularHabitat" },
            { "sspx-core-25-1", "life_modularHabitat" }, { "sspx-cargo-25-1", "life_habitatModuleCatalog" }, { "truss-spinal-01", "str_modularTrussSystem" },
            { "truss-circular-01", "str_modularTrussSystem" }, { "rana_truss_srf_1", "str_modularTrussSystem" }, { "SXTMTVGirder", "str_modularTrussSystem" },
            { "APAS89-95", "gnc_stationBerthing" }, { "dockingPort2", "gnc_stationBerthing" }, { "MK2VApod", "int_tksFerry" }
        };

        // top to bottom
        private static readonly string[] Station =
        {
            "AntennaRadioLab", "MK2VApod", "aquila_control_s2_1", "ro_TKS_crew_s1p5_2", "aquila_crew_s1p5_2", "eridani_crew_s1p5_1", "eridani_crew_s2_1",
            "aquila_structural_cone_s1p5_1", "sspx-greenhouse-25-1", "sspx-lab-5-1", "sspx-lab-pallet-1"
        };

        /// <summary>
        /// Ten that work this far out, for the ten racks of the 9 m lab. Each needs something another part brings: Spektr's cone is
        /// the particle detector, the platform the telescope, the greenhouse the plants, the radio telescope the radio.
        /// </summary>
        private static readonly string[] Ten = { "Platan", "Tanpopo", "HaloSat", "CALET", "AMS-02", "BTN-Neutron", "PWM-4", "ADVASC", "CXBN-2", "MAXI" };
        private const int Crew = 6, Days = 2;

        private static string StationCraft => CraftPath("AxeStation.craft");
        private static bool _stationReady;

        internal static void Failed(Exception e) => Check(false, "the test itself stopped: " + e);

        /// <summary>KSP turns _ into . in part names, craft files included.</summary>
        private static string Live(string part) => part.Replace('_', '.');
        private static AvailablePart Info(string part) => PartLoader.getPartInfoByName(Live(part));
        private static IEnumerable<Part> Named(IEnumerable<Part> parts, string part) => parts.Where(p => p.partInfo.name == Live(part));
        private static Configure Menu(Part p, string title) => p.FindModulesImplementing<Configure>().FirstOrDefault(c => c.title == title);
        private static double Amount(Part p, string resource) => p.Resources.Contains(resource) ? p.Resources[resource].amount : 0.0;
        private static double Amount(Vessel v, string resource) => v.Parts.Sum(p => Amount(p, resource));

        // ------------------------------------------------------------------ Space Center

        internal static void RunStationsSpaceCenter()
        {
            StationsRequested = true;
            string[] all = Racks.Keys.Concat(Rooms).Concat(Shells.Keys).Concat(Steering.Keys).Concat(Moved.Keys).Concat(Station).Distinct().ToArray();
            string[] missing = all.Where(p => Info(p) == null).ToArray();
            Check(missing.Length == 0, "all " + all.Length + " station parts exist" + (missing.Length > 0 ? ", except " + string.Join(", ", missing) : ""));
            foreach (var m in Moved) Check(Info(m.Key)?.TechRequired == m.Value, m.Key + " sits on " + Info(m.Key)?.TechRequired);
            Research(all.Where(p => Info(p) != null).Select(p => Info(p).TechRequired)
                .Concat(new[] { "life_openLoopECLSS", "life_stationHabitation", "life_convertedStageStation", "int_kvant2Module", "int_kristallModule", "int_spektrModule", "life_externalStowage" }).Distinct().ToArray());
        }

        // ------------------------------------------------------------------ VAB

        internal static IEnumerator RunStationsEditor()
        {
            StationsEditorDone = true;
            float deadline = Time.realtimeSinceStartup + 90f;
            while (EditorLogic.fetch == null || EditorLogic.fetch.ship == null)
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("the VAB opens"); yield break; }
                yield return null;
            }
            yield return AutoTestUtil.Dwell(3f);

            string[] tower = Racks.Keys.Concat(Rooms).Concat(Shells.Keys).Concat(Steering.Keys).Distinct().ToArray();
            yield return LoadTower("AxeStationTower.craft", tower);
            List<Part> parts = EditorLogic.fetch.ship.parts;
            Check(parts.Count == tower.Length, "the tower of every station part loads in the VAB (" + parts.Count + " of " + tower.Length + ")");

            foreach (var r in Racks)
            {
                Part p = Named(parts, r.Key).FirstOrDefault();
                Configure menu = p == null ? null : Menu(p, Lab);
                if (menu == null) { Check(false, r.Key + " has the lab menu"); continue; }
                bool outside = r.Key.StartsWith("sspx-lab-pallet"), platform = !menu.GetUnlockedSetups().Any(s => s.name == Crystals);
                Check(menu.slots == r.Value && menu.selected.Count == r.Value && menu.selected.All(s => s.StartsWith("None")),
                      p.partInfo.title + ": " + menu.slots + " racks, all empty at first (" + string.Join(", ", menu.selected.ToArray()) + ")");
                Check(outside == platform, "  " + (platform ? "takes outside experiments only, " : "takes the crystals too, ") + menu.GetUnlockedSetups().Count(s => !s.name.StartsWith("None")) + " to choose from");
                if (outside) continue;
                HardDrive d = p.FindModuleImplementing<HardDrive>();
                Check(d != null && d.effectiveSampleCapacity >= 10 && d.effectiveSampleCapacity < 100, "  stores " + (d == null ? 0 : d.effectiveSampleCapacity) + " samples");
            }
            foreach (string r in Rooms)
            {
                Part p = Named(parts, r).FirstOrDefault();
                if (p == null) continue;
                List<string> on = p.FindModulesImplementing<ProcessController>().Where(c => c.isEnabled).Select(c => c.resource).ToList();
                Habitat h = p.FindModuleImplementing<Habitat>();
                PartModule tanks = p.Modules["ModuleFuelTanks"];
                object room = tanks == null ? null : Get(tanks, "AvailableVolume");
                Check(on.Contains("_PressureControl") && on.Any(c => c.EndsWith("Scrubber")) && Amount(p, "Nitrogen") >= 2000.0 && h != null && h.volume > 1.0 && (room == null || Convert.ToDouble(room) >= 0.0),
                      p.partInfo.title + " keeps a crew alive: " + string.Join(", ", on.ToArray()) + ", nitrogen " + Amount(p, "Nitrogen").ToString("0") + ", room " + (h == null ? 0 : h.volume).ToString("0.#") + " m3, tank space left " + room);
            }
            Part core = Named(parts, "eridani_crew_s2_1").First(), tks = Named(parts, "ro_TKS_crew_s1p5_2").First();
            Check(core.FindModulesImplementing<ProcessController>().Any(c => c.resource == "_WaterRecycler" && c.isEnabled) && core.FindModulesImplementing<Comfort>().Any(c => c.bonus == "exercise"), "Mir's core recycles water and has a treadmill");
            Check(Amount(tks, "Oxygen") > 129000.0 && Amount(tks, "Water") > 79.0 && Amount(tks, "Food") > 129.0, "the TKS launches full: oxygen " + Amount(tks, "Oxygen").ToString("0") + ", water " + Amount(tks, "Water").ToString("0") + ", food " + Amount(tks, "Food").ToString("0"));
            foreach (var s in Shells)
            {
                Habitat h = Named(parts, s.Key).FirstOrDefault()?.FindModuleImplementing<Habitat>();
                Check(h != null && Math.Abs(h.volume - s.Value) < 0.05 && h.surface > 20.0, s.Key + " is a room of " + (h == null ? 0 : h.volume).ToString("0.#") + " m3");
            }
            foreach (var s in Steering)
            {
                ModuleAxeFixedAvionics a = Named(parts, s.Key).FirstOrDefault()?.FindModuleImplementing<ModuleAxeFixedAvionics>();
                Check(a != null && Mathf.Approximately(a.capacityTons, s.Value), s.Key + " steers " + (a == null ? 0 : a.capacityTons) + " t");
            }

            // --- the station that flies: every rack of its labs in use
            yield return LoadTower("AxeStationRaw.craft", Station);
            parts = EditorLogic.fetch.ship.parts;
            Check(parts.Count == Station.Length, "the station loads in the VAB (" + parts.Count + " of " + Station.Length + " parts)");
            Part big = Named(parts, "sspx-lab-5-1").First(), kristall = Named(parts, "aquila_crew_s1p5_2").First(), pallet = Named(parts, "sspx-lab-pallet-1").First();
            // always the same mass to start from: RealFuels answers with its own minus the one it is given
            float bare = kristall.partInfo.partPrefab.mass, empty = kristall.GetModuleMass(bare);
            Fill(kristall, Crystals, Quail);
            yield return AutoTestUtil.Dwell(1f);
            Check(Math.Abs(kristall.GetModuleMass(bare) - empty - 3.5f) < 0.2f, "crystals and quail add " + (kristall.GetModuleMass(bare) - empty).ToString("0.##") + " t to Kristall's lab");
            Fill(pallet, "NICER", "ASTERIA");
            string[] locked = Ten.Where(t => !Menu(big, Lab).GetUnlockedSetups().Any(s => s.name == t)).ToArray();
            Check(locked.Length == 0, "the ten experiments for the 9 m lab are unlocked" + (locked.Length > 0 ? ", except " + string.Join(", ", locked) : ""));
            Fill(big, Ten);
            yield return AutoTestUtil.Dwell(2f);
            EditorLogic.fetch.ship.SaveShip().Save(StationCraft);
            _stationReady = true;
            Debug.Log(Tag + "station saved, " + EditorLogic.fetch.ship.GetTotalMass().ToString("0.0") + " t");
        }

        /// <summary>The experiment modules behind one entry of a part's lab menu.</summary>
        private static IEnumerable<Experiment> Experiments(Part p, string setup)
        {
            var all = (List<ConfigureSetup>)Get(Menu(p, Lab), "setups");
            List<string> ids = all.Where(s => s.name == setup).SelectMany(s => s.modules).Select(m => m.id_value).ToList();
            return p.FindModulesImplementing<Experiment>().Where(e => ids.Contains(e.experiment_id));
        }

        private static void Fill(Part p, params string[] setups)
        {
            Configure menu = Menu(p, Lab);
            for (int i = 0; i < setups.Length && i < menu.selected.Count; i++) menu.selected[i] = setups[i];
            menu.DoConfigure();
            int on = setups.Count(s => Experiments(p, s).Any() && Experiments(p, s).All(e => e.isEnabled));
            Check(setups.Length == menu.slots && on == setups.Length, p.partInfo.title + ": " + on + " of " + menu.slots + " racks in use: " + string.Join(", ", setups));
        }

        /// <summary>Stacks these parts top to bottom, node to node, and opens that in the VAB.</summary>
        private static IEnumerator LoadTower(string file, string[] names)
        {
            var sb = new StringBuilder();
            sb.AppendLine("ship = AXE station test\nversion = 1.12.5\ndescription = Generated by AxeStationsTest\ntype = VAB\nsize = 9,99,9");
            sb.AppendLine("persistentId = 1\nrot = 0,0,0,1\nmissionFlag = Squad/Flags/default\nvesselType = Station");
            string[] ids = names.Select((p, i) => Live(p) + "_" + (4294000000u + 2u * (uint)i)).ToArray();
            Part[] prefabs = names.Select(p => Info(p).partPrefab).ToArray();
            float At(Part p, string node) => p.FindAttachNode(node)?.position.y ?? 0f;
            float y = 15f + prefabs.Sum(p => At(p, "top") - At(p, "bottom")), above = 0f;
            for (int i = 0; i < names.Length; i++)
            {
                if (i > 0) y += At(prefabs[i - 1], "bottom") - At(prefabs[i], "top");
                var links = new List<string>();
                if (i + 1 < names.Length) { links.Add("link = " + ids[i + 1]); links.Add("attN = bottom," + ids[i + 1]); }
                if (i > 0) links.Add("attN = top," + ids[i - 1]);
                PartText(sb, ids[i], new Vector3(0, y, 0), Quaternion.identity, i == 0 ? Vector3.zero : new Vector3(0, y - above, 0), 0, links.ToArray());
                above = y;
            }
            File.WriteAllText(CraftPath(file), sb.ToString());
            EditorLogic.LoadShipFromFile(CraftPath(file));
            float deadline = Time.realtimeSinceStartup + 90f;
            while (EditorLogic.fetch.ship.parts.Count != names.Length && Time.realtimeSinceStartup < deadline) yield return null;
            yield return AutoTestUtil.Dwell(4f);
        }

        /// <summary>False if the VAB has not built one: then there is nothing to fly and the test ends here.</summary>
        internal static bool LaunchStation()
        {
            if (!_stationReady) { Finish("a station to launch"); return false; }
            StationsLaunched = true;
            FlightDriver.StartWithNewLaunch(StationCraft, "Squad/Flags/default", "LaunchPad", VesselCrewManifest.FromConfigNode(ConfigNode.Load(StationCraft)));
            return true;
        }

        // ------------------------------------------------------------------ Flight

        internal static IEnumerator RunStationsFlight()
        {
            StationsFlightDone = true;
            CheatOptions.NoCrashDamage = CheatOptions.UnbreakableJoints = CheatOptions.IgnoreMaxTemperature = true;
            float deadline = Time.realtimeSinceStartup + 180f;
            while (!(FlightGlobals.ready && FlightGlobals.ActiveVessel != null && !FlightGlobals.ActiveVessel.packed && AxeAvionicsController.Instance != null))
            {
                if (Time.realtimeSinceStartup > deadline) { Finish("the station is ready on the pad"); yield break; }
                yield return null;
            }
            Vessel v = FlightGlobals.ActiveVessel;
            // breakdowns are not this test's business and would make it a lottery
            foreach (Part p in v.Parts)
                foreach (PartModule m in p.Modules.Cast<PartModule>().Where(m => m.moduleName == "Reliability").ToList()) p.RemoveModule(m);

            // --- six scientists of level 5, as many as the seats of the rooms take
            // (without kerbal experience everybody counts as level 5; a level set by hand is lost on the way to orbit,
            // because KSP works levels out anew from the flight log whenever the situation changes)
            HighLogic.CurrentGame.Parameters.CustomParams<GameParameters.AdvancedParams>().EnableKerbalExperience = false;
            int aboard = 0;
            foreach (Part p in v.Parts)
                while (aboard < Crew && p.CrewCapacity > p.protoModuleCrew.Count)
                {
                    ProtoCrewMember k = HighLogic.CurrentGame.CrewRoster.GetNewKerbal(ProtoCrewMember.KerbalType.Crew);
                    KerbalRoster.SetExperienceTrait(k, "Scientist");
                    k.UpdateExperience();
                    k.rosterStatus = ProtoCrewMember.RosterStatus.Assigned;
                    p.AddCrewmember(k);
                    aboard++;
                }
            v.SpawnCrew();
            Vessel.CrewWasModified(v);
            Check(v.GetCrewCount() == Crew && v.GetVesselCrew().All(k => k.trait == "Scientist" && k.experienceLevel == 5), v.GetCrewCount() + " scientists are on board, levels " + string.Join(", ", v.GetVesselCrew().Select(k => k.experienceLevel.ToString()).ToArray()));

            // --- where all fourteen work: above 35,786 km (AMS-02, MAXI), inside the magnetic field (BTN-Neutron), beyond the outer belt
            FlightGlobals.fetch.SetShipOrbit(FlightGlobals.GetHomeBodyIndex(), 0.0, FlightGlobals.GetHomeBody().Radius + 4.5e7, 0.0, 0.0, 0.0, 0.0, 0.0);
            yield return Ticks(1f);
            deadline = Time.realtimeSinceStartup + 60f;
            while ((v.packed || v.situation != Vessel.Situations.ORBITING) && Time.realtimeSinceStartup < deadline) yield return null;
            Charge(v);
            yield return Ticks(6f);
            VesselData vd = v.KerbalismData();
            double mass = v.GetTotalMass();
            Check(v.situation == Vessel.Situations.ORBITING && AxeAvionicsController.Instance.Level == AxeControlLockerUtils.LockLevel.Unlocked, "Mir's core steers the whole station, " + mass.ToString("0") + " t (" + AxeAvionicsController.Instance.Level + ")");
            Debug.Log(Tag + "habitat: " + vd.Volume.ToString("0") + " m3, " + vd.Surface.ToString("0") + " m2, living space " + vd.LivingSpace.ToString("0.00") + ", pressure " + vd.Pressure.ToString("0.000") + ", exercise " + vd.Comforts.exercise);

            // --- all fourteen experiments at once, with room for all their data: a real station sends it home, this one has no dish
            foreach (Drive d in Drive.GetDrives(v, true)) d.dataCapacity = -1.0;
            List<Experiment> running = v.FindPartModulesImplementing<Experiment>().Where(e => e.isEnabled && e.experiment_id != "crewReport" && !e.experiment_id.StartsWith("RP0")).ToList();
            foreach (Experiment e in running) if (!e.Running) e.Toggle();
            yield return Ticks(6f);
            Debug.Log(Tag + "levels: " + string.Join(", ", v.GetVesselCrew().Select(k => k.trait + " " + k.experienceLevel).ToArray()) + "; magnetic field " + vd.EnvMagnetosphere + ", belts " + (vd.EnvInnerBelt || vd.EnvOuterBelt));
            foreach (Experiment e in running) Debug.Log(Tag + "   " + e.experiment_id + ": " + e.State + ", " + e.Status + (e.issue.Length > 0 ? " (" + e.issue + ")" : "") + " on " + e.part.partInfo.title);
            Check(running.Count == Ten.Length + 4 && running.All(e => e.Running && e.issue.Length == 0), running.Count(e => e.Running && e.issue.Length == 0) + " of " + running.Count + " experiments run at once");

            // --- two days of that
            string[] stores = { "Food", "Water", "Oxygen", "Nitrogen", "WasteAtmosphere", "CarbonDioxide" };
            Dictionary<string, double> before = stores.ToDictionary(s => s, s => Amount(v, s));
            double grown = Grown(v, Crystals).size, from = Planetarium.GetUniversalTime();
            int rate = Array.FindIndex(TimeWarp.fetch.warpRates, r => r >= 999f);
            TimeWarp.SetRate(rate, true);
            deadline = Time.realtimeSinceStartup + 420f;
            while (Planetarium.GetUniversalTime() - from < Days * 86400.0 && Time.realtimeSinceStartup < deadline)
            {
                Charge(v);
                yield return new WaitForFixedUpdate();
            }
            float reached = TimeWarp.CurrentRate;
            TimeWarp.SetRate(0, true);
            yield return Ticks(3f);
            double days = (Planetarium.GetUniversalTime() - from) / 86400.0;
            Debug.Log(Tag + days.ToString("0.00") + " days at " + reached.ToString("0") + "x: " + string.Join(", ", stores.Select(s => s + " " + before[s].ToString("0.#") + " -> " + Amount(v, s).ToString("0.#")).ToArray()));
            Check(days > Days - 0.1, days.ToString("0.0") + " days have passed");
            Check(v.GetCrewCount() == Crew && vd.Poisoning < 0.005 && vd.Pressure > 0.95, "all " + v.GetCrewCount() + " breathe: carbon dioxide " + (vd.Poisoning * 100.0).ToString("0.000") + "%, pressure " + (vd.Pressure * 100.0).ToString("0.0") + "%");
            Check(before["Nitrogen"] > Amount(v, "Nitrogen") && Amount(v, "Oxygen") > 0.98 * before["Oxygen"], "nitrogen makes up for the leaks, and the greenhouse keeps the oxygen up");
            foreach (Experiment e in running) if (e.issue.Length > 0) Debug.Log(Tag + "   after that " + e.experiment_id + ": " + e.Status + " (" + e.issue + ")");

            (double size, double mass, bool there) sample = Grown(v, Crystals);
            double want = 10000.0 / 7864560.0 / 2.0 * days * 86400.0;
            Check(sample.there && Math.Abs(sample.size - grown - want) < 0.05 * want, "the crystals grew by " + (sample.size - grown).ToString("0.0") + " of " + want.ToString("0.0") + " MB, " + (sample.mass * 1000.0).ToString("0.00") + " kg of sample");
            double food = before["Food"] - Amount(v, "Food"), one = 5.84928 * days;
            Check(Math.Abs(food / one - Crew - 1) < 0.35, "food for " + (food / one).ToString("0.00") + " people: the quail eat like one more");

            // --- the laboratory leaves the crystals alone
            foreach (Drive d in Drive.GetDrives(v, true)) foreach (Sample s in d.samples.Values) s.analyze = true;
            List<Laboratory> labs = v.FindPartModulesImplementing<Laboratory>();
            foreach (Laboratory l in labs) l.running = true;
            double left = Grown(v, Crystals).size;
            yield return Ticks(5f);
            var onBoard = Drive.GetDrives(v, true).SelectMany(d => d.samples.Values).Select(s => s.subjectData.ExpInfo.ExperimentId).ToList();
            bool busy = Laboratory.TryGetAnalysisETA(v, out Sample next, out double _);
            Check(labs.Count > 0 && Grown(v, Crystals).size >= left && (!busy || next.subjectData.ExpInfo.ExperimentId != "kerbalism_SemiconductorCrystals"),
                  "the laboratory leaves the crystals alone, next for it: " + (busy ? next.subjectData.ExpInfo.ExperimentId : "nothing") + " (samples on board: " + string.Join(", ", onBoard.ToArray()) + ")");
            FlightCamera.fetch.SetDistance(70f);
            ScreenCapture.CaptureScreenshot(CraftPath("late-station.png"));
            yield return AutoTestUtil.Dwell(1f);
            Finish();
        }

        private static (double size, double mass, bool there) Grown(Vessel v, string setup)
        {
            string id = "kerbalism_" + setup.Replace(" ", "");
            List<Sample> all = Drive.GetDrives(v, true).SelectMany(d => d.samples.Values).Where(s => s.subjectData.ExpInfo.ExperimentId == id).ToList();
            return (all.Sum(s => s.size), all.Sum(s => s.mass), all.Count > 0);
        }

        /// <summary>Full batteries: this test is not about power.</summary>
        private static void Charge(Vessel v)
        {
            foreach (Part p in v.Parts)
                if (p.Resources.Contains("ElectricCharge")) p.Resources["ElectricCharge"].amount = p.Resources["ElectricCharge"].maxAmount;
        }
    }

    [KSPAddon(KSPAddon.Startup.EditorAny, false)]
    public class AxeStationsTestEditor : MonoBehaviour
    {
        private void Start()
        {
            if (AxeGameplayTest.StationsRequested && !AxeGameplayTest.StationsEditorDone) StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return AutoTestUtil.Guard(AxeGameplayTest.RunStationsEditor(), AxeGameplayTest.Failed);
            // together with the late lines: those build and fly next, and hand over to the station when they are done
            if (AxeGameplayTest.LateRequested) yield return AutoTestUtil.Guard(AxeGameplayTest.RunLateEditor(), AxeGameplayTest.Failed);
            if (AxeGameplayTest.LateLaunched || AxeGameplayTest.LaunchStation() || !AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class AxeStationsTestFlight : MonoBehaviour
    {
        private void Start()
        {
            if (AxeGameplayTest.StationsLaunched && !AxeGameplayTest.StationsFlightDone) StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return AutoTestUtil.Guard(AxeGameplayTest.RunStationsFlight(), e => { AxeGameplayTest.Failed(e); AxeGameplayTest.Finish(); });
            if (!AutoTestConfig.QuitWhenDone) yield break;
            yield return AutoTestUtil.Dwell(AutoTestConfig.QuitDelaySeconds);
            AutoTestUtil.HardQuit();
        }
    }
}
