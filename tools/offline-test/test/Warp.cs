using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using static World;

/// Time warp up to 6,000,000x: AxeWarpSpeeds writes Real Solar System's speeds into BetterTimeWarp's "Standard Warp". This does it to the
/// BetterTimeWarp that is installed. It fails when a new version names or fills that set in another way, which would bring the slow speeds
/// back without a word. That KSP then uses them is checked in KSP (-axe-autotest-late).
static partial class Suites
{
    static void Warp(string dll)
    {
        Type fix = typeof(RPAxe.AxeHarmony).Assembly.GetType("RPAxe.AxeWarpSpeeds", true);
        MethodInfo apply = AccessTools.Method(fix, "Apply");
        float[] kerbin = (float[])AccessTools.Field(fix, "Kerbin").GetValue(null), wanted = (float[])AccessTools.Field(fix, "RealSize").GetValue(null);
        Is(wanted.SequenceEqual(new[] { 1f, 10f, 100f, 1000f, 10000f, 100000f, 1000000f, 6000000f }), "the speeds are Real Solar System's: " + string.Join(", ", wanted.Select(w => w.ToString("N0"))));
        Is(!(bool)apply.Invoke(null, null), "without BetterTimeWarp nothing happens and nothing breaks");
        if (!File.Exists(dll)) { Is(true, "BetterTimeWarp is not installed, nothing more to check"); return; }

        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string name = new AssemblyName(e.Name).Name + ".dll", data = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(dll), "..", ".."));
            foreach (string at in new[] { Path.GetDirectoryName(dll), Path.Combine(data, "001_ToolbarControl", "Plugins"), Path.Combine(data, "000_ClickThroughBlocker", "Plugins"), Path.Combine(data, "..", "KSP_x64_Data", "Managed") })
                if (File.Exists(Path.Combine(at, name))) return Assembly.LoadFrom(Path.Combine(at, name));
            return null;
        };
        Assembly mod = Assembly.LoadFrom(dll);
        string version = System.Diagnostics.FileVersionInfo.GetVersionInfo(dll).FileVersion;
        Type window = mod.GetType("BetterTimeWarp.BetterTimeWarp", true);
        object standard = AccessTools.Field(window, "StandardWarp").GetValue(null), physics = AccessTools.Field(window, "StandardPhysWarp").GetValue(null);
        FieldInfo rates = AccessTools.Field(standard.GetType(), "Rates");
        float[] shared = (float[])rates.GetValue(standard), slow = (float[])((float[])rates.GetValue(physics)).Clone();
        Is(shared.SequenceEqual(kerbin), "BetterTimeWarp " + version + " still starts with " + string.Join(", ", kerbin.Select(w => w.ToString("N0"))));

        Is((bool)apply.Invoke(null, null) && shared.SequenceEqual(wanted), "afterwards the same array, the one KSP uses, holds ours");
        Is(ReferenceEquals(rates.GetValue(standard), shared) && shared.Length == 8, "it is still the same array of eight, or KSP would not take it");
        Is(((float[])rates.GetValue(physics)).SequenceEqual(slow), "the speeds in the atmosphere stay: " + string.Join(", ", slow));
        int free = (int)AccessTools.Field(standard.GetType(), "ecIndexDisable").GetValue(standard) + 1;
        Is(shared[free] == 100000f, "electricity is free from " + shared[free].ToString("N0") + "x on, as everything of RP-AXE was tested");
        Is(!(bool)apply.Invoke(null, null) && shared.SequenceEqual(wanted), "a second time changes nothing");
        shared[7] = 200000f;
        Is(!(bool)apply.Invoke(null, null) && shared[7] == 200000f, "speeds that somebody else changed stay as they are");
    }
}
