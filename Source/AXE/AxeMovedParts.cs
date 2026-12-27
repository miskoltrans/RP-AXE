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
    /// A whole node can go too (NODE). A save keeps the nodes it had researched even when the tree has lost them, so that
    /// works the same way: who had it gets the node its parts went to.
    ///
    /// Lab experiments (EXPERIMENTS) leave no such trace: they open with a node, and the old node is still there. That rule
    /// runs once per career, at its first load, and AxeProgramHandler remembers that it did.
    ///
    /// What moved is config, design/Tree/AxeMovedParts.cfg. Called once per load by AxeProgramHandler, after R&amp;D has
    /// read its save.
    /// </summary>
    internal static class AxeMovedParts
    {
        private const string Root = "AXE_MOVED_PARTS";

        /// <summary>Returns "what moved: node title" for every node this opened. <paramref name="once"/> holds the
        /// one-time rules this career has had; it is added to.</summary>
        internal static List<string> Apply(HashSet<string> once)
        {
            var opened = new List<string>();
            if (GameDatabase.Instance == null || !AxeProgramPads.Ready) return opened;
            foreach (ConfigNode root in GameDatabase.Instance.GetConfigNodes(Root))
            {
                foreach (ConfigNode n in root.GetNodes("MOVE"))
                    Move(n.GetValue("part"), n.GetValue("from"), n.GetValue("to"), opened);
                foreach (ConfigNode n in root.GetNodes("NODE"))
                    Replace(n.GetValue("title"), n.GetValue("from"), n.GetValue("to"), opened);
                foreach (ConfigNode n in root.GetNodes("EXPERIMENTS"))
                    Follow(n.GetValue("names"), n.GetValue("from"), n.GetValue("to"), once, opened);
            }
            if (opened.Count > 0) Tell(opened);
            return opened;
        }

        private static void Replace(string title, string from, string to, List<string> opened)
        {
            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to)) return;
            ProtoTechNode old = ResearchAndDevelopment.Instance.GetTechState(from);
            if (old == null || old.state != RDTech.State.Available) return;
            ProtoTechNode node = AxeProgramPads.Open(to, out bool isNew);
            if (node == null) return;
            // Only what sits on the new node now. A part that went elsewhere has a MOVE line of its own.
            List<AvailablePart> parts = old.partsPurchased == null ? new List<AvailablePart>()
                : old.partsPurchased.Where(p => p != null && p.TechRequired == to).ToList();
            foreach (AvailablePart part in parts)
            {
                if (!node.partsPurchased.Contains(part)) node.partsPurchased.Add(part);
                old.partsPurchased.Remove(part);
            }
            if (isNew) opened.Add(title + ": " + ResearchAndDevelopment.GetTechnologyTitle(to));
            if (isNew || parts.Count > 0)
                Debug.Log("[AXE] " + from + " is gone from the tree, " + to + (isNew ? " researched instead" : " was researched already")
                          + ", " + parts.Count + " bought part(s) kept.");
        }

        private static void Follow(string names, string from, string to, HashSet<string> once, List<string> opened)
        {
            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || once == null || !once.Add(from + ">" + to)) return;
            if (ResearchAndDevelopment.GetTechnologyState(from) != RDTech.State.Available) return;
            if (AxeProgramPads.Open(to, out bool isNew) == null || !isNew) return;
            opened.Add(names + ": " + ResearchAndDevelopment.GetTechnologyTitle(to));
            Debug.Log("[AXE] " + names + " opened with " + from + " before, now with " + to + ": researched.");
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
            MessageSystem.Instance.AddMessage(new MessageSystem.Message("Things you own moved in the tech tree",
                "You keep all of them. The node each one belongs to now is yours for free:\n\n"
                + string.Join("\n", opened.Select(t => "  • " + t).ToArray()),
                MessageSystemButton.MessageButtonColor.GREEN, MessageSystemButton.ButtonIcons.ACHIEVE));
        }
    }
}
