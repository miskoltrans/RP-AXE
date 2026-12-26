using System.Collections.Generic;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;

namespace RPAxe
{
    /// <summary>
    /// A player keeps what they bought when we move a part to another tech node. KSP looks a part up on the node it
    /// sits on NOW, so without this a career that owns the KTDU-5A would lose it the day it moves to a later node.
    ///
    /// The save says who bought what: every researched node lists its bought parts, and a part is only ever listed
    /// under the node it sat on that day. So a moved part still listed under its OLD node was bought before the move.
    /// Its new node is then researched for free, the part is marked as bought there, and the old entry goes. New
    /// careers can never have such an entry, and a second run finds nothing to do.
    ///
    /// Which parts moved is config, design/Tree/AxeMovedParts.cfg. Called once per load by AxeProgramHandler, after
    /// R&amp;D has read its save.
    /// </summary>
    internal static class AxeMovedParts
    {
        private const string Root = "AXE_MOVED_PARTS";

        /// <summary>Returns "part title, node title" for every node this opened.</summary>
        internal static List<string> Apply()
        {
            var opened = new List<string>();
            if (GameDatabase.Instance == null || !AxeProgramPads.Ready) return opened;
            foreach (ConfigNode root in GameDatabase.Instance.GetConfigNodes(Root))
                foreach (ConfigNode move in root.GetNodes("MOVE"))
                    Move(move.GetValue("part"), move.GetValue("from"), move.GetValue("to"), opened);
            if (opened.Count > 0) Tell(opened);
            return opened;
        }

        private static void Move(string name, string from, string to, List<string> opened)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to)) return;
            ProtoTechNode old = ResearchAndDevelopment.Instance.GetTechState(from);
            // KSP turns _ into . in part names, the config keeps the name as written in the part's file.
            string id = name.Replace('_', '.');
            AvailablePart part = old?.partsPurchased?.FirstOrDefault(p => p != null && p.name.Replace('_', '.') == id);
            if (part == null) return;
            if (part.TechRequired != to)
            {
                Debug.LogWarning("[AXE] Moved parts: " + name + " sits on " + part.TechRequired + ", not on " + to + ", skipped.");
                return;
            }
            ProtoTechNode node = AxeProgramPads.Open(to, out bool isNew);
            if (node == null) return;
            if (!node.partsPurchased.Contains(part)) node.partsPurchased.Add(part);
            old.partsPurchased.Remove(part);
            if (isNew) opened.Add(part.title + ": " + ResearchAndDevelopment.GetTechnologyTitle(to));
            Debug.Log("[AXE] " + name + " was bought before it moved from " + from + " to " + to + ": kept"
                      + (isNew ? ", and the new node is researched." : "."));
        }

        private static void Tell(List<string> opened)
        {
            if (MessageSystem.Instance == null) return;
            MessageSystem.Instance.AddMessage(new MessageSystem.Message("Parts you own moved in the tech tree",
                "You already own these, so you keep them, and the node each one sits on now is yours for free:\n\n"
                + string.Join("\n", opened.Select(t => "  • " + t).ToArray()),
                MessageSystemButton.MessageButtonColor.GREEN, MessageSystemButton.ButtonIcons.ACHIEVE));
        }
    }
}
