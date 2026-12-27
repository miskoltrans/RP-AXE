using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KERBALISM;
using UnityEngine;
using static World;
using Broker = KERBALISM.ResourceBroker;          // KSP has a ResourceBroker too

/// The space farm and the lunar ice plant (design/Parts/AxeMoonBase.cfg) in Kerbalism's own books, with its own processes. The crew eats,
/// drinks and breathes by the rules of the merged profile. Power, sunlight and the ice in the ground are numbers.
static partial class Suites
{
    static readonly Dictionary<string, PartResourceDefinition> _resources = new Dictionary<string, PartResourceDefinition>();
    static bool Known(string name, ref PartResourceDefinition __result) { _resources.TryGetValue(name, out __result); return false; }
    static double Kg(string resource, double amount) => amount * _resources[resource].density * 1000;

    /// People and machines in one room with its tanks.
    sealed class Colony
    {
        internal readonly Vessel V = Raw<Vessel>();
        internal double Crew, Power = 1e4, Hungry, Time;
        internal double Ice;                                              // litres a second that the drill brings up, and what it takes for that
        internal double DrillPower;
        internal readonly Dictionary<string, double> Took = new Dictionary<string, double>();     // kJ of each machine
        readonly VesselData _vd = Raw<VesselData>();
        readonly VesselResources _books = new VesselResources();
        readonly Part _part = Raw<Part>();
        readonly List<KERBALISM.Process> _machines;
        readonly List<Need> _needs;
        static readonly Broker _people = Broker.GetOrCreate("crew", Broker.BrokerCategory.Kerbal, "crew");
        sealed class Need { internal string In, Out; internal double Amount, Every, Ratio, Since; }

        internal double this[string resource] => _part.Resources.dict[resource.GetHashCode()].amount;
        internal double Of(string machine) => Took.TryGetValue(machine, out double kj) ? kj / Time : 0;       // kW on average

        internal Colony(ConfigNode profile)
        {
            V.id = Guid.NewGuid(); V.loaded = true; V.parts = new List<Part> { _part };
            _part.vessel = V; Set(_part, "modules", Raw<PartModuleList>()); Set(_part.Modules, "modules", new List<PartModule>()); Set(_part, "_resources", new PartResourceList(_part));
            Set(_vd, "supplies", new Dictionary<string, SupplyData>());
            Set(_vd, "dumpValves", new Dictionary<KERBALISM.Process, DumpSpecs.ActiveValve>());
            _machines = profile.GetNodes("Process").Where(n => !(n.GetValue("modifier") ?? "").Contains(",") && n.GetValue("modifier") != "surface").Select(n => new KERBALISM.Process(n)).ToList();
            _needs = profile.GetNodes("Rule").Where(r => new[] { "eating", "drinking", "breathing" }.Contains(r.GetValue("name"))).Select(r => new Need
            {
                In = r.GetValue("input"), Out = r.GetValue("output"), Amount = N(r, "rate"), Every = r.HasValue("interval") ? N(r, "interval") : 0,
                Ratio = (double)_resources[r.GetValue("input")].density / _resources[r.GetValue("output")].density          // Kerbalism's rule when a profile names none
            }).ToList();
            Tank(EC, 5000, 5000);
        }

        internal Colony Tank(string name, double amount, double max)
        {
            _part.Resources.dict[name.GetHashCode()] = new PartResource(_part) { info = _resources[name], resourceName = name, amount = amount, maxAmount = max, _flowState = true };
            return this;
        }

        /// Switches a machine on. Kerbalism keeps its size as an amount of a resource that nobody sees.
        internal Colony Runs(string machine, double size)
        {
            if (!_resources.ContainsKey(machine)) _resources[machine] = Resource(machine, 0);
            return size > 0 ? Tank(machine, size, size) : this;
        }

        internal Colony Vents(string process, int valve) { var a = new DumpSpecs.ActiveValve(_machines.First(m => m.name == process).dump) { ValveIndex = valve }; _vd.dumpValves[_machines.First(m => m.name == process)] = a; return this; }

        internal void Live(double days, double dt)
        {
            for (int i = (int)Math.Max(1, Math.Round(days * 86400 / dt)); i > 0; i--)
            {
                Stub.now += 0.02f; Time += dt;
                _books.GetResource(V, EC).Produce(Power * dt, Broker.SolarPanel);
                if (Ice > 0)
                {
                    var r = new ResourceRecipe(Broker.Harvester);         // what Harvester.ResourceUpdate hands in
                    r.AddInput(EC, DrillPower * dt); r.AddOutput("LunarIce", Ice * dt, false); _books.AddRecipe(r);
                }
                var meals = new List<ResourceRecipe>();
                foreach (Need n in _needs)
                {
                    double times = dt;
                    if (n.Every > 0) { n.Since += dt; times = Math.Floor(n.Since / n.Every); n.Since -= times * n.Every; }
                    if (times <= 0 || Crew <= 0) continue;
                    var r = new ResourceRecipe(_people);
                    r.AddInput(n.In, n.Amount * Crew * times); r.AddOutput(n.Out, n.Amount * Crew * times * n.Ratio, true); _books.AddRecipe(r); meals.Add(r);
                }
                foreach (KERBALISM.Process p in _machines) if (_part.Resources.dict.ContainsKey(p.modifiers[0].GetHashCode())) p.Execute(V, _vd, _books, dt);
                _books.Sync(V, _vd, dt);
                foreach (ResourceRecipe r in meals) Hungry = Math.Max(Hungry, r.left);
                foreach (var b in _vd.Supply(EC).ResourceBrokers)
                    if (b.rate < 0) { Took.TryGetValue(b.broker.Id, out double kj); Took[b.broker.Id] = kj - b.rate * dt; }
            }
        }
    }

    static PartResourceDefinition Resource(string name, double density, ResourceFlowMode flow = ResourceFlowMode.ALL_VESSEL)
    {
        var d = Raw<PartResourceDefinition>();
        Set(d, "_id", name.GetHashCode()); Set(d, "_name", name); Set(d, "_density", (float)density); Set(d, "_resourceFlowMode", flow);
        return d;
    }

    /// Kerbalism's profile as the game has it. A cache from before the farm gets it the way ModuleManager does.
    static ConfigNode BaseProfile(ConfigNode[] merged, ConfigNode[] ours)
    {
        Set(null, "Instance", System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(KSP.Localization.Localizer)), typeof(KSP.Localization.Localizer));
        H.Patch(typeof(Lib).GetMethod("GetDefinition", new[] { typeof(string) }), Mine("Known", typeof(Suites)));
        foreach (ConfigNode d in merged.SelectMany(u => u.GetNodes("RESOURCE_DEFINITION")).Concat(ours.Where(n => n.name.StartsWith("RESOURCE_DEFINITION"))))
            _resources[d.GetValue("name")] = Resource(d.GetValue("name"), N(d, "density"));
        ConfigNode profile = merged.SelectMany(u => u.GetNodes("Profile")).First(p => p.GetValue("name") == "RealismOverhaul");
        if (profile.GetNodes("Process").Any(p => p.GetValue("name") == "space farm")) { Console.WriteLine("     the cache has the farm already"); return profile; }
        Console.WriteLine("     the cache is from before the farm: adding it");
        var made = new ConfigNode("Profile");
        foreach (ConfigNode r in profile.GetNodes("Rule")) made.AddNode(r);
        List<ConfigNode> all = profile.GetNodes("Process").ToList();
        foreach (ConfigNode p in ours.First(n => n.name.StartsWith("@Profile")).GetNodes().Where(n => n.name.StartsWith("Process")))
        {
            ConfigNode copy = p.CreateCopy(); copy.name = "Process";
            if (p.name.Contains(",")) all.Insert(int.Parse(p.name.Split(',')[1]), copy); else all.Add(copy);
        }
        foreach (ConfigNode p in all) made.AddNode(p);
        return made;
    }

    static readonly double[] Fast = { 1000, 10000, 100000, 1000000, 6000000 };

    static void MoonBase(string cache, string file)
    {
        ConfigNode[] merged = ConfigNode.Load(cache).GetNodes("UrlConfig"), ours = ConfigNode.Load(file).GetNodes();
        ConfigNode profile = BaseProfile(merged, ours);
        List<string> order = profile.GetNodes("Process").Select(p => p.GetValue("name")).ToList();
        Is(order.IndexOf("vacuum scrubber") < order.IndexOf("space farm") && order.IndexOf("advanced scrubber") < order.IndexOf("space farm") && order.IndexOf("space farm") < order.IndexOf("Basic Water Recycler") && order.IndexOf("space farm") < order.IndexOf("waste incinerator"),
           "the farm comes after the scrubbers that keep the carbon dioxide, and before the recyclers and the incinerator that would take what it needs");

        // --- each farm with the crew it is sold for, in the room it is copied from
        foreach (ConfigNode copy in ours.Where(n => n.name.StartsWith("+PART[") && n.GetNodes().Any(m => m.GetValue("@resource") == "_SpaceFarm")))
        {
            string source = Bracket(copy.name, copy.name.IndexOf('['));
            ConfigNode room = merged.SelectMany(u => u.GetNodes("PART")).First(p => p.GetValue("name") == source);
            double size = N(copy.GetNodes().First(m => m.GetValue("@resource") == "_SpaceFarm"), "@capacity");
            double scrubber = N(room.GetNodes("MODULE").First(m => m.GetValue("resource") == "_AdvScrubber"), "capacity");
            double air = N(room.GetNodes("MODULE").First(m => m.GetValue("name") == "Habitat"), "volume") * 1000;
            Dictionary<string, double> tanks = room.GetNodes("MODULE").First(m => m.GetValue("name") == "ModuleFuelTanks").GetNodes("TANK").Concat(copy.GetNodes().SelectMany(m => m.GetNodes("TANK")))
                .GroupBy(t => t.GetValue("name")).ToDictionary(g => g.Key, g => N(g.Last(), "maxAmount"));
            Colony New(double crew, double farm, string kind = "_AdvScrubber")
            {
                var c = new Colony(profile) { Crew = crew };
                // food and water for years, so that every case can run long enough; the other tanks are the ones of the room
                foreach (var t in tanks) { double max = t.Key == "Food" || t.Key == "Water" ? 1e5 : t.Value; c.Tank(t.Key, t.Key.StartsWith("Waste") || t.Key == "CarbonDioxide" ? 0 : max, max); }
                return c.Tank("WasteAtmosphere", 0, air).Runs(kind, scrubber).Runs("_SpaceFarm", farm);
            }
            foreach (double w in Fast)
            {
                double dt = 0.02 * w, days = Math.Max(100, 20 * dt / 86400);
                Colony c = New(size, size);
                c.Live(20, dt);                                           // until there is waste to work with
                double food = c["Food"], air0 = c["Oxygen"], water = c["Water"] + c["WasteWater"], from = c.Time; c.Took.Clear();
                c.Live(days, dt);
                double t = (c.Time - from) / 86400, eaten = 5.84928 * size * t, breath = 591.84 * size * t;
                // carbon dioxide that is left over fills its tank and then goes overboard: the scrubber never waits for it
                double grown = 1 + (c["Food"] - food) / eaten, fresh = 1 + (c["Oxygen"] - air0) / breath, lost = (water - c["Water"] - c["WasteWater"]) / size / t, kw = c.Took["space farm"] / (c.Time - from);
                Is(c.Hungry < 1e-9 && grown > 0.97 && grown < 1.03 && fresh > 0.99 && lost < 0.35 && kw < 36.5 * size && c["WasteAtmosphere"] < 0.001 * air,
                   $"{copy.GetValue("@title")}, {size} people, {t:0} days at {w:N0}x: grows {Pc(grown)} of the food and {Pc(fresh)} of the oxygen, {lost:0.00} l of water lost a day for each, {kw:0} kW");
            }
            {
                Colony half = New(size / 2, size); half.Live(200, 2000); half.Took.Clear(); double from = half.Time, food = half["Food"]; half.Live(200, 2000);
                double kw = half.Took["space farm"] / (half.Time - from), grown = 1 + (half["Food"] - food) / (5.84928 * size / 2 * 200);
                Is(Near(grown, 1, 0.03) && Near(kw / 36 / size, 0.5, 0.04), $"  with half the crew it still feeds everybody, {Pc(grown)}, and takes half the power, {kw:0} kW");
                Colony more = New(size + 1, size); more.Live(50, 2000); food = more["Food"]; from = more.Time; more.Live(50, 2000);
                double short_ = (food - more["Food"]) / 5.84928 / 50;
                Is(Near(short_, 1, 0.35), $"  with one more than it is made for, {short_:0.0} of them live from the stores");
                Colony dark = New(size, size); dark.Power = 0.2 * size; dark.Live(30, 2000);
                Is(dark["Food"] < 1e5 - 0.95 * 5.84928 * size * 28, "  without power for the lamps nothing grows");
            }
            {
                // the recyclers and the incinerator of a whole base: they come later and must not starve it
                Colony c = New(size, size).Runs("_WaterRecycler", 10).Runs("_WasteIncinerator", 3); c.Live(20, 2000); double food = c["Food"]; c.Live(200, 2000);
                double grown = 1 + (c["Food"] - food) / (5.84928 * size * 200);
                Colony v = New(size, size, "_VacScrubber"); v.Live(20, 2000); food = v["Food"]; v.Live(200, 2000);
                double simple = 1 + (v["Food"] - food) / (5.84928 * size * 200);
                Is(grown > 0.97 && c.Hungry < 1e-9 && simple > 0.93, $"  next to a water recycler and an incinerator: {Pc(grown)} of the food; with the older vacuum scrubber: {Pc(simple)}");
                Colony lioh = New(size, size, "_Scrubber").Tank("LithiumHydroxide", 1e4, 1e4); lioh.Live(20, 2000); food = lioh["Food"]; lioh.Live(100, 2000);
                double none = 1 + (lioh["Food"] - food) / (5.84928 * size * 100);
                Is(none < 0.05, $"  a LiOH scrubber destroys the carbon dioxide, and nothing grows ({Pc(none)}): that is why the farm starts with the other kind");
                ConfigNode old = room.GetNodes("MODULE").First(m => m.GetValue("resource") == "_algae");
                Colony today = New(size, 0).Runs("_algae", N(old, "capacity")); today.Live(20, 2000); food = today["Food"]; today.Live(100, 2000);
                double little = 1 + (today["Food"] - food) / (5.84928 * size * 100);
                Is(little < 0.12, $"  the greenhouse it is copied from grows {Pc(little)} of the food for the same crew");
            }
        }

        // --- the ice plant
        ConfigNode plant = ours.First(n => n.name.StartsWith("+PART[") && n.GetNodes().Any(m => m.GetValue("@resource") == "LunarIce"));
        ConfigNode drill = plant.GetNodes().First(m => m.GetValue("@resource") == "LunarIce");
        string model = merged.SelectMany(u => u.GetNodes("PART")).First(p => p.GetValue("name") == "kerbalism-large-drill").GetNode("MODEL").GetValue("model");
        string box = plant.GetNodes("MODULE").First(m => m.GetValue("name") == nameof(RPAxe.ModuleAxeSoftDrill)).GetValue("boxes");
        Is(box.Length > 0 && System.Text.Encoding.ASCII.GetString(System.IO.File.ReadAllBytes(Path.Combine(_root, "GameData", model + ".mu"))).Contains((char)box.Length + box), $"the ice plant's drill doesn't lift the base: its model has the box \"{box}\"");
        double Rate(double ice) => N(drill, "@rate") * ice / N(drill, "@abundance_rate");
        double hopper = N(plant.GetNodes("RESOURCE").First(r => r.GetValue("name") == "LunarIce"), "maxAmount");
        int first = int.Parse(plant.GetNodes("MODULE").First(m => m.GetValue("resource") == "_LunarIceFuel").GetValue("valve_i"));
        Colony Plant(double ice, double hydrogen, double oxygen, double water = 0) => new Colony(profile) { Power = 100, Ice = Rate(ice), DrillPower = N(drill, "@ec_rate") }
            .Tank("LunarIce", 0, hopper).Tank("Water", 0, water).Tank("LqdHydrogen", 0, hydrogen).Tank("LqdOxygen", 0, oxygen).Runs("_LunarIceWater", 1).Runs("_LunarIceFuel", 1).Vents("lunar ice fuel", first);
        foreach (double ice in new[] { 0.05, 0.035, 0.02 })
            foreach (double w in Fast)
            {
                double dt = 0.02 * w, days = Math.Max(20, 10 * dt / 86400);
                Colony c = Plant(ice, 1e9, 1e9); c.Live(days, dt);
                double h = Kg("LqdHydrogen", c["LqdHydrogen"]) / c.Time * 86400, o = Kg("LqdOxygen", c["LqdOxygen"]) / c.Time * 86400, fuel = Math.Min(h * 7, h + o), kw = c.Took.Values.Sum() / c.Time;
                Is(Near(fuel / (ice / 0.05), 170, 6) && Near(o / h, 7.94, 0.1) && kw < 100,
                   $"ice plant, {Pc(ice)} ice at {w:N0}x: {h:0.0} kg of hydrogen and {o:0} kg of oxygen a day, {fuel:0} kg of fuel at 6 to 1, {kw:0} kW");
            }
        {
            Colony c = Plant(0.05, 20000, 7000, 175); c.Live(5, 200); double early = c["LqdHydrogen"], water = c["Water"]; c.Live(5, 200);
            Is(Near(water, 100, 1) && early > 0 && Near(c["Water"], 175, 0.01), $"  on the side it fills the water tanks: {water:0} l after five days, 175 of 175 l after ten");
            c.Live(300, 2000);
            Is(Near(c["LqdOxygen"], 7000, 1) && Near(c["LqdHydrogen"], 20000, 1), "  with the oxygen tank full it goes on until the hydrogen tank is full too");
            double kj = c.Took.Values.Sum(), at = c.Time; c.Live(10, 2000);
            Is(c.Took.Values.Sum() - kj < 1, "  and then it stands still and takes no power");
            Colony shut = Plant(0.05, 20000, 7000).Vents("lunar ice fuel", 0); shut.Live(300, 2000);
            Is(Near(shut["LqdOxygen"], 7000, 1) && shut["LqdHydrogen"] < 15000, $"  with the valve on \"nothing\" it stops at the first full tank: {shut["LqdHydrogen"]:N0} of 20,000 l of hydrogen");
            Colony weak = Plant(0.05, 1e9, 1e9); weak.Power = 50; weak.Live(20, 2000);
            double half = Kg("LqdHydrogen", weak["LqdHydrogen"]) / weak.Time * 86400;
            Is(half > 5 && half < 15, $"  with half the power it makes less, {half:0.0} instead of 24.5 kg of hydrogen a day");
            Colony far = Plant(0, 1e9, 1e9); far.Live(20, 2000);
            Is(far["LqdHydrogen"] == 0, "  without ice in the ground it makes nothing");
        }
    }
}
