using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace RPAxe
{
    /// <summary>
    /// Lets an antenna stand at comms level 11, the one that opens the Laser band (design/Tree/AxeLaserComms.cfg).
    ///
    /// RealAntennas' own table of levels ends at 10. Up to 2.12 an antenna could still go one higher and used the numbers of
    /// level 10. Since 2.13 (2026-11-30) every antenna is cut down to the end of the table when it starts: the slider stops at
    /// 10, the laser cannot be picked, and a craft that flies with it falls back to its best radio band.
    ///
    /// So ModuleRealAntenna.OnStart gets 11 when it asks where the table ends, and nobody else does. A level 11 in the table
    /// itself would open the laser too, but the tracking station reads its own level off the length of the table, and from its
    /// sixth upgrade on it would be one level better than its card says.
    ///
    /// RealAntennas 2.12 and older don't ask there, so nothing changes with them.
    /// </summary>
    [HarmonyPatch]
    internal static class AxeLaserLevel
    {
        internal const int Laser = 11;

        private static bool Prepare() => TargetMethod() != null;

        private static MethodBase TargetMethod()
        {
            Type antenna = AccessTools.TypeByName("RealAntennas.ModuleRealAntenna");
            return antenna == null ? null : AccessTools.DeclaredMethod(antenna, "OnStart");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            Type table = AccessTools.TypeByName("RealAntennas.TechLevelInfo");
            MethodInfo end = table == null ? null : AccessTools.PropertyGetter(table, "MaxTL");
            foreach (CodeInstruction c in code)
            {
                yield return c;
                if (end != null && c.Calls(end)) yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(AxeLaserLevel), nameof(Highest)));
            }
        }

        internal static int Highest(int endOfTable) => Math.Max(endOfTable, Laser);
    }
}
