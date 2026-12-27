using System.Linq;
using UnityEngine;

namespace RPAxe
{
    /// <summary>
    /// The solid box around a drill moves with the deploy animation and ends metres below the machine it hangs on. On a machine that stands
    /// low it would lift the whole base like a jack. And each time a landed base loads, KSP moves it up until its lowest solid part is above
    /// the ground, so it would drop onto its own drill. In flight the boxes named here aren't solid. What you see doesn't change.
    /// </summary>
    public class ModuleAxeSoftDrill : PartModule
    {
        /// <summary>Names from the part's model, with commas between them.</summary>
        [KSPField]
        public string boxes = "";

        public override void OnStart(StartState state)
        {
            base.OnStart(state);
            if (!HighLogic.LoadedSceneIsFlight) return;
            string[] names = boxes.Split(',').Select(n => n.Trim()).ToArray();
            Collider[] all = part.GetPartColliders(), soft = all.Where(c => names.Contains(c.name)).ToArray();
            foreach (Collider c in soft) c.enabled = false;
            if (soft.Length == 0) Debug.LogWarning("[AXE] ModuleAxeSoftDrill: " + part.partInfo?.name + " has no box called " + boxes);
            // the one box KSP knows by name (how large the part is in water) has to be a solid one
            Collider solid = all.FirstOrDefault(c => c.enabled && !c.isTrigger);
            if (solid != null && soft.Contains(part.collider)) part.collider = solid;
        }
    }
}
