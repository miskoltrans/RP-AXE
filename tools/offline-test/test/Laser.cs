using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using static World;

/// The laser needs an antenna at comms level 11, one above RealAntennas' own table. Since 2.13 RealAntennas cuts every antenna down to
/// the end of that table in ModuleRealAntenna.OnStart; AxeLaserLevel answers that one question with 11. This reads the code of the
/// RealAntennas that is installed and applies the patch to it. It fails when a new version asks in another way, which would switch the
/// laser off without a word. What the player gets is checked in KSP (-axe-autotest-late).
static partial class Suites
{
    static void Laser(string dll)
    {
        if (!File.Exists(dll)) { Is(true, "RealAntennas is not installed, nothing to check"); return; }
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string name = new AssemblyName(e.Name).Name + ".dll", data = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(dll), "..", ".."));
            string near = Path.Combine(Path.GetDirectoryName(dll), name), core = Path.Combine(data, "..", "KSP_x64_Data", "Managed", name);
            return File.Exists(near) ? Assembly.LoadFrom(near) : File.Exists(core) ? Assembly.LoadFrom(core) : null;
        };
        Assembly mod = Assembly.LoadFrom(dll);
        Version version = new Version(System.Diagnostics.FileVersionInfo.GetVersionInfo(dll).FileVersion);      // its assembly version says 2.6 since years
        Type antenna = mod.GetType("RealAntennas.ModuleRealAntenna", true), table = mod.GetType("RealAntennas.TechLevelInfo", true);
        Type fix = typeof(RPAxe.AxeHarmony).Assembly.GetType("RPAxe.AxeLaserLevel", true);
        MethodInfo start = AccessTools.DeclaredMethod(antenna, "OnStart"), end = AccessTools.PropertyGetter(table, "MaxTL"), ours = AccessTools.Method(fix, "Highest");

        List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(start);
        int asks = before.Count(c => c.Calls(end)), wanted = version >= new Version(2, 13) ? 1 : 0;
        Is(asks == wanted, "RealAntennas " + version + " asks " + asks + " time(s) where the levels end when an antenna starts, expected " + wanted);
        List<CodeInstruction> after = ((IEnumerable)AccessTools.Method(fix, "Transpiler").Invoke(null, new object[] { before })).Cast<CodeInstruction>().ToList();
        Is(after.Count == before.Count + asks, "the patch adds " + (after.Count - before.Count) + " instruction(s) and takes nothing away");
        for (int i = 0; i < after.Count; i++) if (after[i].Calls(end)) Is(i + 1 < after.Count && after[i + 1].Calls(ours), "the answer goes through AxeLaserLevel.Highest");
        Is((int)ours.Invoke(null, new object[] { 10 }) == 11 && (int)ours.Invoke(null, new object[] { 12 }) == 12, "a table that ends at 10 gives 11, a longer one stays as it is");
        Is(H.CreateClassProcessor(fix).Patch()?.Count == 1, "AxeLaserLevel fits RealAntennas " + version);
        Is(PatchProcessor.GetCurrentInstructions(start).Count(c => c.Calls(ours)) == asks, "the patched code asks AxeLaserLevel " + asks + " time(s)");
    }
}
