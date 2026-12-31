using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace RPAxe
{
    /// <summary>
    /// Time warp up to 6,000,000x, also with BetterTimeWarp.
    ///
    /// Real Solar System sets the speeds a system of real size needs. Since 20.2 (2026) it leaves that to BetterTimeWarp when
    /// that is installed, and our presets install it. BetterTimeWarp's "Standard Warp" is made for Kerbin's system and ends at
    /// 100,000x: nine years to Saturn are 47 minutes in front of the screen instead of one. Sol never set any speeds at all.
    ///
    /// So the numbers of "Standard Warp" become Real Solar System's. Every other set in BetterTimeWarp's window, the ones a
    /// player makes there and the choice between them stay as they are; so does a "Standard Warp" that somebody else changed.
    /// BetterTimeWarp hands out free electricity from the sixth speed on: with these numbers from 100,000x, before from 1,000x.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class AxeWarpSpeeds : MonoBehaviour
    {
        internal static readonly float[] Kerbin = { 1f, 5f, 10f, 50f, 100f, 1000f, 10000f, 100000f };
        internal static readonly float[] RealSize = { 1f, 10f, 100f, 1000f, 10000f, 100000f, 1000000f, 6000000f };

        private void Start()
        {
            try { if (Apply()) Debug.Log("[AXE] time warp: BetterTimeWarp's standard speeds now go up to " + RealSize.Last().ToString("N0") + "x"); }
            catch (Exception e) { Debug.LogError("[AXE] time warp: could not set the speeds: " + e); }
        }

        /// <summary>In place: KSP's TimeWarp and BetterTimeWarp's window share this one array.</summary>
        internal static bool Apply()
        {
            Type mod = AccessTools.TypeByName("BetterTimeWarp.BetterTimeWarp");
            object standard = mod == null ? null : AccessTools.Field(mod, "StandardWarp")?.GetValue(null);
            float[] speeds = standard == null ? null : AccessTools.Field(standard.GetType(), "Rates")?.GetValue(standard) as float[];
            if (speeds == null || !speeds.SequenceEqual(Kerbin)) return false;
            RealSize.CopyTo(speeds, 0);
            return true;
        }
    }
}
