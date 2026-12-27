using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using KERBALISM;
using UnityEngine;

namespace RPAxe
{
    /// <summary>
    /// Some samples only count once they are back on Earth. Kerbalism lets a crewed laboratory turn any sample into data
    /// that is sent home by radio, which would make the furnace on Kristall one more experiment without a flight home.
    /// An experiment says so in its own config: `labAnalysis = false` in the EXPERIMENT_DEFINITION.
    ///
    /// The laboratory asks one method for the next sample on board that is marked for analysis, on screen and in the
    /// background. This one answers in its place and leaves those samples out, so the laboratory goes on with the others.
    ///
    /// Own Harmony instance and own try/catch, for the reason given on <see cref="AxeKerbalismEcPatcher"/>: if a future
    /// Kerbalism renames the method, only this is lost and the log says so.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class AxeSampleComesHome : MonoBehaviour
    {
        private static readonly HashSet<string> HomeOnly = new HashSet<string>();

        private void Start() => Install(GameDatabase.Instance.GetConfigNodes("EXPERIMENT_DEFINITION"));

        internal static bool Install(IEnumerable<ConfigNode> definitions)
        {
            HomeOnly.UnionWith(definitions.Where(d => d.GetValue("labAnalysis") == "false").Select(d => d.GetValue("id")));
            if (HomeOnly.Count == 0) return false;
            try
            {
                MethodInfo target = AccessTools.Method(typeof(Laboratory), "NextAnalyzableSample", new[] { typeof(Vessel) });
                if (target == null) throw new MissingMethodException("Laboratory.NextAnalyzableSample");
                new Harmony("rpaxe.kerbalism.samples").Patch(target, new HarmonyMethod(typeof(AxeSampleComesHome), nameof(Next)));
                Debug.Log("[AXE] Samples a laboratory leaves alone: " + string.Join(", ", HomeOnly.ToArray()));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[AXE] Samples that have to come home can be analysed on board, patch failed: " + e.Message);
                return false;
            }
        }

        private static bool Next(Vessel v, ref Sample __result)
        {
            __result = null;
            foreach (Drive drive in Drive.GetDrives(v, true))
                foreach (Sample sample in drive.samples.Values)
                    if (sample.analyze && !HomeOnly.Contains(sample.subjectData.ExpInfo.ExperimentId))
                    {
                        __result = sample;
                        return false;
                    }
            return false;
        }
    }
}
