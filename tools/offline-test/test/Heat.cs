using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using static World;

/// The late nuclear engines with the radiators their descriptions ask for (design/Parts/AxeHotRadiator.cfg), in SystemHeat's own
/// simulation at every warp speed. A tick of fast warp is hours long and SystemHeat splits it into 25 steps at most, so an engine
/// that is only just too hot in normal time goes out at once in time warp. SystemHeat is used by reflection: not every install has it.
static partial class Suites
{
    static bool ColdSpace(ref float __result) { __result = 2.7f; return false; }
    static bool HeatFactor(ref double __result) { __result = 0.025; return false; }

    /// What KSP's FloatCurve does: cubic pieces between the keys, flat outside. Keys without tangents only count where they stand.
    static double Curve(ConfigNode curve, double x)
    {
        double[][] keys = curve.GetValues("key").Select(k => k.Split(new[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray()).ToArray();
        if (x <= keys[0][0]) return keys[0][1];
        for (int i = 1; i < keys.Length; i++)
        {
            double[] a = keys[i - 1], b = keys[i];
            if (x > b[0]) continue;
            double w = b[0] - a[0], t = (x - a[0]) / w, m0 = a.Length > 3 ? a[3] * w : b[1] - a[1], m1 = b.Length > 2 ? b[2] * w : b[1] - a[1];
            return (2 * t * t * t - 3 * t * t + 1) * a[1] + (t * t * t - 2 * t * t + t) * m0 + (3 * t * t - 2 * t * t * t) * b[1] + (t * t * t - t * t) * m1;
        }
        return keys[keys.Length - 1][1];
    }

    sealed class HotShip
    {
        readonly object _loop, _core, _panels;       // all panels are alike, and SystemHeat only adds them up: one block of them
        readonly int _count;
        readonly ConfigNode _curve;
        readonly double _power, _outlet, _limit;
        internal bool On = true;
        internal double Hottest;
        static MethodInfo _flux, _simulate;

        internal double Now => Convert.ToDouble(Get(_core, "currentLoopTemperature"));

        internal HotShip(Assembly mod, ConfigNode engine, ConfigNode panel, int panels)
        {
            ConfigNode Module(ConfigNode p, string name, string id) => p.GetNodes("MODULE").First(m => m.GetValue("name") == name && (id == null || m.GetValue("moduleID") == id));
            ConfigNode heat = Module(engine, "ModuleSystemHeatEngine", "engine");
            _power = N(heat, "systemPower"); _outlet = N(heat, "systemOutletTemperature"); _limit = N(heat, "shutdownTemperature");
            _curve = panel.GetNodes().First(m => m.GetNode("temperatureCurve") != null && (m.GetValue("name") ?? m.GetValue("@name")) == "ModuleSystemHeatRadiator").GetNode("temperatureCurve");
            Type loop = mod.GetType("SystemHeat.HeatLoop", true), sim = mod.GetType("SystemHeat.SystemHeatSimulator", true), module = mod.GetType("SystemHeat.ModuleSystemHeat", true);
            _flux = _flux ?? module.GetMethod("AddFlux"); _simulate = _simulate ?? loop.GetMethod("Simulate");
            _loop = Activator.CreateInstance(loop, Activator.CreateInstance(sim), 0);
            object Add(double volume)
            {
                object m = typeof(World).GetMethod("Raw", Members).MakeGenericMethod(module).Invoke(null, null);
                foreach (string d in new[] { "fluxes", "temperatures" }) Set(m, d, new Dictionary<string, float>());
                Set(m, "volume", (float)volume); Set(m, "moduleUsed", true); Set(m, "currentLoopTemperature", 2.7f); Set(m, "coolantName", "default");
                loop.GetMethod("AddHeatModule").Invoke(_loop, new[] { m });
                return m;
            }
            _core = Add(N(Module(engine, "ModuleSystemHeat", "engine"), "volume"));
            _count = panels;
            _panels = Add(0.1 * panels);
        }

        /// Ticks of the game at this warp speed. False once SystemHeat would have switched the engine off.
        internal bool Run(double seconds, double rate)
        {
            double dt = 0.02 * rate;
            for (int i = (int)Math.Max(1, seconds / dt); i > 0 && On; i--)
            {
                _flux.Invoke(_core, new object[] { "engine", (float)_outlet, (float)_power, true });
                _flux.Invoke(_panels, new object[] { "radiator", 0f, (float)(-_count * Curve(_curve, Convert.ToDouble(Get(_panels, "currentLoopTemperature")))), false });
                _simulate.Invoke(_loop, new object[] { (float)dt });
                Hottest = Math.Max(Hottest, Now);
                On = Now <= _limit;
            }
            return On;
        }
    }

    static void Heat(string cache, string file)
    {
        string dll = Path.Combine(_root, "GameData", "SystemHeat", "Plugin", "SystemHeat.dll");
        if (!File.Exists(dll)) { Is(true, "SystemHeat is not in this install: nothing overheats"); return; }
        Assembly mod = Assembly.LoadFrom(dll);
        H.Patch(mod.GetType("SystemHeat.HeatLoop", true).GetMethod("GetEnvironmentTemperature", Members), Mine("ColdSpace", typeof(Suites)));
        H.Patch(typeof(PhysicsGlobals).GetProperty("InternalHeatProductionFactor", Members).GetGetMethod(), Mine("HeatFactor", typeof(Suites)));
        Type settings = mod.GetType("SystemHeat.SystemHeatSettings", true);
        ConfigNode[] parts = ConfigNode.Load(cache).GetNodes("UrlConfig").SelectMany(u => u.GetNodes("PART").Concat(u.GetNodes("SYSTEMHEAT"))).ToArray(), ours = ConfigNode.Load(file).GetNodes();
        ConfigNode rules = parts.First(n => n.name == "SYSTEMHEAT");
        foreach (string s in new[] { "MinSteps", "MaxSteps" }) Set(null, s, int.Parse(rules.GetValue(s)), settings);
        FieldInfo coolants = settings.GetField("CoolantData", Members);
        coolants.SetValue(null, Activator.CreateInstance(coolants.FieldType));
        Set(null, "MaxDeltaTPerStep", float.Parse(rules.GetValue("MaxDeltaTPerStep"), CultureInfo.InvariantCulture), settings);

        ConfigNode hot = ours.First(n => n.name.StartsWith("+PART[foldingRadLarge]")), old = parts.First(p => p.GetValue("name") == "foldingRadLarge");
        ConfigNode law = hot.GetNodes().SelectMany(m => m.GetNodes("temperatureCurve")).First(), was = old.GetNodes("MODULE").SelectMany(m => m.GetNodes("temperatureCurve")).First();
        Is(new[] { 300.0, 500 }.All(t => Math.Abs(Curve(law, t) / Curve(was, t) - 1) < 0.02), $"cold the new panel is no better than the old one: {Curve(law, 500):N0} kW at 500 K");
        Is(Enumerable.Range(6, 9).Select(i => i * 100.0 - 50).All(t => Math.Abs(Curve(law, t) / (Curve(law, 1000) * Math.Pow(t / 1000, 4)) - 1) < 0.02), $"above that it follows the fourth power of the temperature: {Curve(law, 1350) / 1000:0} MW at 1,350 K");

        foreach (ConfigNode patch in ours.Where(n => n.name.StartsWith("@PART[") && (n.GetValue("@description") ?? n.GetValue("@description ^") ?? "").Contains("High-Temperature")))
        {
            string name = Bracket(patch.name, patch.name.IndexOf('[')), text = patch.GetValue("@description") ?? patch.GetValue("@description ^");
            ConfigNode engine = parts.First(p => p.GetValue("name") == name);
            int count = int.Parse(Regex.Match(text, @"(\d+) High-Temperature").Groups[1].Value), many = int.Parse(Regex.Match(text, @"over (\d+) of the older").Groups[1].Value);
            double[] rates = { 10, 100, 1000, 10000, 100000, 1000000, 6000000 };
            (string when, double at) Fly(ConfigNode panel, int n)
            {
                var s = new HotShip(mod, engine, panel, n);
                if (!s.Run(600, 1)) return ("in normal time", s.Hottest);
                foreach (double r in rates) if (!s.Run(100 * 0.02 * r, r)) return ($"at {r:N0}x", s.Hottest);
                return (null, s.Hottest);
            }
            var good = Fly(hot, count); var less = Fly(hot, count - 1); var none = Fly(hot, 0);
            Is(good.when == null, $"{name}: {count} hot panels hold it at {good.at:N0} K, from the first minute to 6,000,000x");
            Is(less.when != null, $"  with {count - 1} it goes out {less.when}, and without any {none.when}");
            int need = Enumerable.Range(many, 100).First(n => Fly(old, n).when == null);
            Is(need > many && need < many + 100 && Fly(old, many).when != null, $"  of the old ones it takes {need}, the text says over {many}");
        }
    }
}
