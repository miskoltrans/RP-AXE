using System.Collections.Generic;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;

namespace RPAxe
{
    /// <summary>
    /// Launch pads that come free with a program: starting it unlocks the pad's tech node and buys every part on
    /// it. Which program brings which pad is config, design/Programs/AxeProgramPads.cfg.
    ///
    /// Called by AxeProgramHandler when a program starts, and once per load for every program already started or
    /// concluded, so a career older than this feature gets its pads too. Safe to repeat: a pad the player already
    /// has in full is left alone and says nothing.
    ///
    /// Not Contract Configurator's UnlockTech behaviour: that writes a science cost of 9999 into the save and, in
    /// a career where parts are bought one by one, leaves every part on the node unbought.
    /// </summary>
    internal static class AxeProgramPads
    {
        private const string Root = "AXE_PROGRAM_PADS";

        /// <summary>Tech node -> programs that bring it, in file order.</summary>
        internal static List<KeyValuePair<string, string[]>> Pads()
        {
            var pads = new List<KeyValuePair<string, string[]>>();
            if (GameDatabase.Instance == null) return pads;
            foreach (ConfigNode root in GameDatabase.Instance.GetConfigNodes(Root))
                foreach (ConfigNode pad in root.GetNodes("PAD"))
                    if (!string.IsNullOrEmpty(pad.GetValue("tech")))
                        pads.Add(new KeyValuePair<string, string[]>(pad.GetValue("tech"), pad.GetValues("program")));
            return pads;
        }

        /// <summary>R&amp;D exists and has read its save. Before that it reads as "nothing researched", and a node
        /// written into it would be wiped by its own load. The start node is researched in every game.</summary>
        internal static bool Ready =>
            ResearchAndDevelopment.Instance != null && PartLoader.Instance != null
            && ResearchAndDevelopment.GetTechnologyState("start") == RDTech.State.Available;

        /// <summary>Hand over every pad these programs bring. Returns the titles of pads that were new.</summary>
        internal static List<string> Grant(ICollection<string> programs)
        {
            var given = new List<string>();
            if (programs == null || programs.Count == 0 || !Ready) return given;
            foreach (KeyValuePair<string, string[]> pad in Pads())
                if (pad.Value.Any(programs.Contains) && Unlock(pad.Key))
                    given.Add(ResearchAndDevelopment.GetTechnologyTitle(pad.Key));
            if (given.Count > 0) Tell(given);
            return given;
        }

        /// <summary>Research a node for free, at the tree's science price, with no parts bought. Null if the tree has
        /// no such node. <paramref name="opened"/> is false when the player already had it.</summary>
        internal static ProtoTechNode Open(string tech, out bool opened)
        {
            opened = false;
            ResearchAndDevelopment rnd = ResearchAndDevelopment.Instance;
            int cost = ScienceCost(tech);
            if (cost < 0)
            {
                Debug.LogWarning("[AXE] No tech node " + tech + " in the tree, skipped.");
                return null;
            }
            ProtoTechNode node = rnd.GetTechState(tech);
            if (node != null && node.state == RDTech.State.Available) return node;
            node = new ProtoTechNode
            {
                techID = tech,
                state = RDTech.State.Available,
                scienceCost = cost,
                partsPurchased = new List<AvailablePart>()
            };
            rnd.SetTechState(tech, node);
            opened = true;
            return node;
        }

        /// <summary>True if this changed anything: the node was locked, or some of its parts were not bought.</summary>
        private static bool Unlock(string tech)
        {
            ProtoTechNode node = Open(tech, out bool changed);
            if (node == null) return false;
            foreach (AvailablePart part in PartLoader.LoadedPartsList)
            {
                if (part.TechRequired != tech || node.partsPurchased.Contains(part)) continue;
                node.partsPurchased.Add(part);
                changed = true;
            }
            if (changed)
                Debug.Log("[AXE] Program pad unlocked: " + tech + " with " + node.partsPurchased.Count + " part(s).");
            return changed;
        }

        private static int ScienceCost(string tech)
        {
            foreach (ConfigNode n in AssetBase.RnDTechTree.GetTreeConfigNode().GetNodes("RDNode"))
            {
                int cost = 0;
                if (n.GetValue("id") == tech) return n.TryGetValue("cost", ref cost) ? cost : 0;
            }
            return -1;
        }

        private static void Tell(List<string> titles)
        {
            string list = string.Join("\n", titles.Select(t => "  • " + t).ToArray());
            string head = titles.Count == 1 ? "New launch pad" : "New launch pads";
            ScreenMessages.PostScreenMessage("<color=#a0e0a0>" + head + ": " + string.Join(", ", titles.ToArray()) + "</color>",
                8f, ScreenMessageStyle.UPPER_CENTER);
            if (MessageSystem.Instance != null)
                MessageSystem.Instance.AddMessage(new MessageSystem.Message(head,
                    "Your programs come with these, free, parts included:\n\n" + list
                    + "\n\nFind them in the VAB with the other launch clamps and towers.",
                    MessageSystemButton.MessageButtonColor.GREEN, MessageSystemButton.ButtonIcons.ACHIEVE));
        }
    }
}
