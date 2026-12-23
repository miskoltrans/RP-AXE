using HarmonyLib;
using RealFuels.TechLevels;

namespace RPAxe
{
    /// <summary>
    /// Researching a RealFuels tech level also gives every level below it.
    ///
    /// RealFuels raises a part one level at a time, and <c>TechLevel.CanTL</c> asks only for that level's own tech
    /// node. Two RCS levels sit on nodes a player can skip (2 on gnc_standardRCS, 6 on pc_cryogenicRcsFeed), so a
    /// career with levels 3, 4 and 5 researched was stuck at 1: the step to 2 was refused and there is no way past it.
    ///
    /// A level of its own still opens with its own node, so the optional nodes keep their point: that level earlier.
    /// </summary>
    [HarmonyPatch(typeof(TechLevel), nameof(TechLevel.CanTL))]
    internal static class AxeTechLevelLadder
    {
        [HarmonyPostfix]
        internal static void Postfix(ConfigNode cfg, ConfigNode mod, string type, int level, ref bool __result)
        {
            if (__result || level < 0 || ResearchAndDevelopment.Instance == null) return;
            var tl = new TechLevel();
            if (!tl.Load(cfg, mod, type, level)) return;                       // this part has no such level
            for (int higher = level + 1; tl.Load(cfg, mod, type, higher); higher++)
            {
                if (string.IsNullOrEmpty(tl.TechRequired)
                    || ResearchAndDevelopment.GetTechnologyState(tl.TechRequired) != RDTech.State.Available) continue;
                __result = true;
                return;
            }
        }
    }
}
