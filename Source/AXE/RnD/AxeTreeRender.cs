using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSP.UI;
using KSP.UI.Screens;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RPAxe.RnD
{
    /// <summary>
    /// In-game R&amp;D render port (enhance-stock, config-toggleable). Ports the HTML prototype's
    /// discipline-band layout + lane-routed arrows into the live R&amp;D scene via two hooks:
    ///   * RDTechTree.OnTechTreeSpawn (event, fires right after LoadTechTree fills RDController.nodes
    ///     and BEFORE the nodes' next-frame Setup): compute the bands layout from AxeTreeMeta and
    ///     overwrite each RDNode's private `pos` field, which Setup then applies (localPosition = pos)
    ///     and draws arrows against — no teardown/redraw races. Also precomputes the lane routes.
    ///   * Harmony prefix on RDNode.GetVectorArray(Parent): return the precomputed routed points
    ///     (world space) instead of the stock elbow, when a routing override (lanes / ortho-late) is on.
    /// Colour/width are left to stock (per the prototype ledger: never vary width -> Vectrosity rebuild).
    /// Everything is guarded + try/catch'd; layout=stock (or any failure) falls back to the stock tree.
    ///
    /// KSP's EventData does `evt.Target.GetType()` on subscribe and drops subscribers whose originator
    /// is null, so the handler MUST be an instance method on an object that survives the session — hence
    /// the DontDestroyOnLoad host below (a static handler NREs in EvtDelegate's ctor).
    ///
    /// Vertical convention: stock puts RDNode.pos.y at the node TOP with the body toward smaller y
    /// (Unity UI y-up); the prototype is y-down. FlipY() mirrors the prototype coords into KSP space,
    /// applied consistently to node positions AND route points so geometry stays connected.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    public class AxeTreeRenderBootstrap : MonoBehaviour
    {
        private static bool created;
        private void Awake()
        {
            if (created) return;
            created = true;
            var go = new GameObject("RPAxe.AxeTreeRenderHost");
            DontDestroyOnLoad(go);
            go.AddComponent<AxeTreeRenderHost>();
        }
    }

    public class AxeTreeRenderHost : MonoBehaviour
    {
        private const float SPACING_F = 0.7f;          // compact (prototype default)
        private const float SUG_SPACING_Y = 122f;       // sugiyama px per rank unit (prototype 94 * 1.3 default) — clears the 65px tile
        private const bool FLIP_Y = true;              // top-to-bottom discipline order (flip if bands look inverted)
        private const float NODE_H = 65f;              // stock prefab logical height — legacy bands stacking only
        private const float TILE_PX = 64f;             // the tile's own rect after AlignNode (graphics-local units)

        // The node's VISUAL box measured in pos-space (the space RDNode.pos and our routes live in). Not 64:
        // RDNode.Setup does graphics.transform.SetParent(node.transform) with worldPositionStays, which pins the
        // node art at the content's scale AT SPAWN, while positions/routes scale with the content. So the tile is
        // TILE_PX * (graphicsScale / rootScale) pos-units — measured ~53 at the default zoom, vs the 70x65 the
        // routing used to assume. That mismatch is what put every edge ~20px right of the tile edge and ~7px
        // below its centre. Calibrated once per spawn from the live transforms, so zoom/resolution can't drift it.
        private static float BoxW = TILE_PX, BoxH = TILE_PX;

        private const bool DEBUG_DUMP = false;         // flip on to log coordinate-space numbers 1.5s after tree spawn

        private static bool installed;
        private static bool ready;
        private static bool routesBuilt;               // routing is DEFERRED to first use (needs the calibration above)
        private static List<AxeTreeLayout.LNode> PendingNodes;
        private static List<AxeTreeLayout.LEdge> PendingEdges;
        private static Dictionary<string, AxeTreeLayout.LNode> PendingById;
        private static float PendingAy = -1f;
        private static readonly Dictionary<string, RDNode> NodeById = new Dictionary<string, RDNode>();
        private static readonly Dictionary<string, List<Vector2>> Routes = new Dictionary<string, List<Vector2>>();
        private static readonly List<AxeTreeLayout.JunctionDot> Dots = new List<AxeTreeLayout.JunctionDot>();   // junction-bus branch dots
        private static readonly List<GameObject> DotPool = new List<GameObject>();   // pooled dot Images (children of RDNodeRoot)
        private static Sprite DotSprite;
        internal static readonly Color RND_BG = new Color(0.078f, 0.086f, 0.110f, 1f);   // #14161c — matches the prototype backdrop (renderer.js RND_BG)
        private static readonly FieldInfo PosField = AccessTools.Field(typeof(RDNode), "pos");
        private static readonly FieldInfo WidthF = AccessTools.Field(typeof(RDNode), "width");
        private static readonly FieldInfo HeightF = AccessTools.Field(typeof(RDNode), "height");
        private static readonly FieldInfo TechIconF = AccessTools.Field(typeof(RDNodePrefab), "techIcon");   // the node glyph (Image 'ImageIcon')
        private static readonly FieldInfo SelectionF = AccessTools.Field(typeof(RDNodePrefab), "selection");   // the green selection halo (Image 'Selection', twin of searchHighlight)
        private const float ICON_SCALE = 0.78f;   // shrink the glyph a bit for easier navigation (prototype icon ~0.72 of tile)

        private void Awake()
        {
            if (installed) return;
            installed = true;
            try
            {
                RDTechTree.OnTechTreeSpawn.Add(OnTreeSpawn);   // INSTANCE method -> non-null delegate Target
                var h = new Harmony("rpaxe.tree.render");
                // Manual patch (no [HarmonyPatch] attr) so AxeHarmony's assembly-wide pass can't also
                // grab it -> applied exactly once.
                MethodInfo orig = AccessTools.Method(typeof(RDNode), "GetVectorArray", new[] { typeof(RDNode.Parent) });
                if (orig == null)
                    Debug.LogError("[AXE] render-port: RDNode.GetVectorArray(Parent) not found; lane routing disabled (reposition still active).");
                else
                    h.Patch(orig, prefix: new HarmonyMethod(typeof(AxeTreeRenderHost), nameof(GetVectorArray_Prefix)));
                MethodInfo ug = AccessTools.Method(typeof(RDNode), "UpdateGraphics");
                if (ug != null)
                    h.Patch(ug, postfix: new HarmonyMethod(typeof(AxeTreeRenderHost), nameof(UpdateGraphics_Postfix)));
                Debug.Log("[AXE] R&D render-port patches applied.");
            }
            catch (Exception e) { Debug.LogError("[AXE] render-port apply failed: " + e); }
        }

        // Compute layout + reposition + precompute routes, once per tree spawn (before the nodes' Setup).
        private void OnTreeSpawn(RDTechTree tree)
        {
            ready = false;
            routesBuilt = false;
            PendingNodes = null; PendingEdges = null; PendingById = null;
            Routes.Clear();
            NodeById.Clear();
            Dashed.Clear();   // the VectorLines are rebuilt per spawn -> the old handles are dead
            _over = null; _lastMousePos = new Vector3(float.NaN, float.NaN, 0f);   // force a fresh raycast next frame (no stale node ref across a reopen)
            try
            {
                AxeTreeMeta.EnsureLoaded();
                string layoutMode = AxeTreeMeta.Render.Layout;
                // reposition = C# computes + applies node positions (legacy sugiyama/bands). Otherwise
                // (layout=stock) we CONSUME the emitter's positions (build_tree.py's Brandes-Kopf pass) and
                // only re-route edges — the intended split: emitter owns positions, this port owns edges.
                bool reposition = layoutMode == "bands" || layoutMode == "sugiyama";
                if (!reposition && !AxeTreeMeta.Render.RouteOverride) return;   // fully stock -> nothing to do
                RDController ctrl = RDController.Instance;
                if (ctrl == null || ctrl.nodes == null || ctrl.nodes.Count == 0) return;

                // The in-game tree can contain DUPLICATE RDNodes per techID (e.g. a stray editor TechTree
                // in the DB). Build the layout model on UNIQUE ids only; a computed position is applied to
                // EVERY RDNode of that id (repositon path) so dups stack.
                var lnodes = new List<AxeTreeLayout.LNode>();
                var byId = new Dictionary<string, AxeTreeLayout.LNode>();
                foreach (RDNode rd in ctrl.nodes)
                {
                    string id = rd?.tech?.techID;
                    if (string.IsNullOrEmpty(id)) continue;
                    if (!NodeById.ContainsKey(id)) NodeById[id] = rd;   // techID -> node, for O(1) state reads (junction dots)
                    if (byId.ContainsKey(id) || !AxeTreeMeta.Nodes.TryGetValue(id, out AxeTreeMeta.NodeMeta m)) continue;
                    var ln = new AxeTreeLayout.LNode { Id = id, Discipline = m.Discipline, Tier = m.Tier, Cost = m.Cost };
                    lnodes.Add(ln); byId[id] = ln;
                }
                if (lnodes.Count == 0) { Debug.LogWarning("[AXE] render-port: no RDNodes matched the metadata; skipping."); return; }

                var edges = new List<AxeTreeLayout.LEdge>();
                var seenEdge = new HashSet<string>();
                foreach (RDNode rd in ctrl.nodes)
                {
                    string to = rd?.tech?.techID;
                    if (string.IsNullOrEmpty(to) || !byId.ContainsKey(to) || rd.parents == null) continue;
                    foreach (RDNode.Parent par in rd.parents)
                    {
                        string from = par?.parent?.node?.tech?.techID;
                        if (!string.IsNullOrEmpty(from) && byId.ContainsKey(from) && seenEdge.Add(from + ">" + to))
                            edges.Add(new AxeTreeLayout.LEdge { From = from, To = to,
                                // same_tier stack: build_tree writes lineTo = TOP/BOTTOM only for these
                                Stack = par.anchor == RDNode.Anchor.TOP || par.anchor == RDNode.Anchor.BOTTOM });
                    }
                }

                int placed = 0;
                float ay;   // sign of the vertical axis in the final pos-space (drives the fan-side offset)
                if (reposition)
                {
                    // Stock (cfg) position envelope, read BEFORE we move anything, so our layout fits INTO the
                    // box the scroll content is sized for.
                    float sMinX = 1e9f, sMaxX = -1e9f, sMinY = 1e9f, sMaxY = -1e9f;
                    foreach (RDNode rd in ctrl.nodes)
                    {
                        if (rd == null || PosField == null) continue;
                        Vector3 sp = (Vector3)PosField.GetValue(rd);
                        if (sp.x < sMinX) sMinX = sp.x; if (sp.x > sMaxX) sMaxX = sp.x;
                        if (sp.y < sMinY) sMinY = sp.y; if (sp.y > sMaxY) sMaxY = sp.y;
                    }

                    var discOrder = new Dictionary<string, int>();
                    foreach (var kv in AxeTreeMeta.Disciplines) discOrder[kv.Key] = kv.Value.Order;

                    if (layoutMode == "sugiyama")
                        AxeTreeLayout.LayoutSugiyama(lnodes, edges, byId, discOrder, AxeTreeMeta.TierWidth,
                            SUG_SPACING_Y, AxeTreeMeta.MarginX, AxeTreeMeta.MarginY, false);
                    else
                        AxeTreeLayout.LayoutBands(lnodes, edges, byId, discOrder, AxeTreeMeta.TierWidth,
                            AxeTreeMeta.MarginX, AxeTreeMeta.MarginY, NODE_H, SPACING_F, false);

                    // Fit our layout's bbox onto the stock envelope: X is ~identity (tiers already match), Y is
                    // scaled to fit + optionally flipped so discipline order reads top-to-bottom. Applied to node
                    // positions AND edge waypoints so routing (below) works entirely in the final coordinate space.
                    float mMinX = 1e9f, mMaxX = -1e9f, mMinY = 1e9f, mMaxY = -1e9f;
                    foreach (AxeTreeLayout.LNode ln in lnodes)
                    {
                        if (ln.X < mMinX) mMinX = ln.X; if (ln.X > mMaxX) mMaxX = ln.X;
                        if (ln.Y < mMinY) mMinY = ln.Y; if (ln.Y > mMaxY) mMaxY = ln.Y;
                    }
                    float ax = mMaxX > mMinX ? (sMaxX - sMinX) / (mMaxX - mMinX) : 1f;
                    float bx = sMinX - ax * mMinX;
                    // Y fit: STRETCH a short tree to fill the envelope, but NEVER compress a tall one below its
                    // natural spacing (compression overlaps stacks). When taller than the envelope we keep
                    // ayMag=1 and grow scrollRect.content so the extra height scrolls. Anchor bottom at ENV_BOT.
                    const float ENV_BOT = 80f, ENV_TOP = 2255f;
                    float envH = ENV_TOP - ENV_BOT, naturalH = Mathf.Max(1f, mMaxY - mMinY);
                    float ayMag = naturalH <= envH ? envH / naturalH : 1f;
                    ay = FLIP_Y ? -ayMag : ayMag;
                    float by = FLIP_Y ? ENV_BOT + ayMag * mMaxY : ENV_BOT - ayMag * mMinY;
                    float layoutTopY = ENV_BOT + ayMag * naturalH;   // highest node centre (drives the content-height grow)
                    Debug.Log($"[AXE] FIT naturalH={naturalH:F0} ayMag={ayMag:F3} env={envH:F0} topY={layoutTopY:F0}");
                    foreach (AxeTreeLayout.LNode ln in lnodes) { ln.X = ax * ln.X + bx; ln.Y = ay * ln.Y + by; }
                    foreach (AxeTreeLayout.LEdge e in edges)
                        if (e.Waypoints != null)
                            for (int i = 0; i < e.Waypoints.Count; i++)
                                e.Waypoints[i] = new Vector2(ax * e.Waypoints[i].x + bx, ay * e.Waypoints[i].y + by);

                    var posById = new Dictionary<string, Vector2>(lnodes.Count);
                    foreach (AxeTreeLayout.LNode ln in lnodes) posById[ln.Id] = new Vector2(ln.X, ln.Y);
                    foreach (RDNode rd in ctrl.nodes)
                    {
                        string id = rd?.tech?.techID;
                        if (id != null && posById.TryGetValue(id, out Vector2 p)) { SetPos(rd, p.x, p.y); placed++; }
                    }

                    // RDNodeRoot IS scrollRect.content (verified) -> node localPos is content-local. When the
                    // layout is taller than the stock scroll rect, grow the content height so the top row stays
                    // reachable by scrolling instead of clipping.
                    RectTransform content = ctrl.gridArea != null && ctrl.gridArea.scrollRect != null ? ctrl.gridArea.scrollRect.content : null;
                    if (content != null)
                    {
                        float need = layoutTopY + ENV_BOT;
                        if (content.sizeDelta.y < need)
                            content.sizeDelta = new Vector2(content.sizeDelta.x, need);
                    }
                }
                else
                {
                    // STOCK POSITIONS: consume the emitter's (Brandes-Kopf) RDNode.pos as-is — no reposition,
                    // no fit — and route edges against them. The fan-side sign is a config switch (flipY) so a
                    // wrong-side result is a one-line cfg toggle + restart, not a rebuild.
                    foreach (RDNode rd in ctrl.nodes)
                    {
                        string id = rd?.tech?.techID;
                        if (id != null && PosField != null && byId.TryGetValue(id, out AxeTreeLayout.LNode ln))
                        {
                            Vector3 sp = (Vector3)PosField.GetValue(rd);
                            ln.X = sp.x; ln.Y = sp.y;
                        }
                    }
                    ay = AxeTreeMeta.Render.FlipY ? -1f : 1f;
                }

                // Routing is DEFERRED (see EnsureRoutes): the endpoint offsets are the node's VISUAL box, which
                // can only be measured once the nodes' graphics exist (Setup runs next frame). Stash the model.
                PendingNodes = lnodes; PendingEdges = edges; PendingById = byId; PendingAy = ay;

                ready = true;
                Debug.Log($"[AXE] render-port: {lnodes.Count} unique nodes ({(reposition ? placed + " placed" : "stock pos")}), {edges.Count} edges pending route " +
                          $"(layout={AxeTreeMeta.Render.Layout} routing={AxeTreeMeta.Render.Routing} fan={AxeTreeMeta.Render.Fan})");
                StartCoroutine(FitContentToNodes());   // grow the scroll content to bound a tall/wide tree (else it clips)
                OverrideBackground(ctrl);               // replace the stock grid with a solid backdrop (matches the prototype)
                if (DEBUG_DUMP) StartCoroutine(DebugDump());
                if (AxeRenderPerf.Enabled) StartCoroutine(AxeRenderPerf.HoverBench());   // -axe-perf: time the lineage recolour at the live node count
            }
            catch (Exception e) { Debug.LogError("[AXE] render-port OnTreeSpawn failed: " + e); ready = false; }
        }

        // Measure the node's visual box IN POS-SPACE, then route. Deferred out of OnTreeSpawn because the
        // measurement needs a live RDNodePrefab (created in RDNode.Setup, a frame later). Idempotent; called
        // from both the fit coroutine and the arrow hook, whichever reaches it first.
        private static void EnsureRoutes(RDNode probe)
        {
            if (routesBuilt || !ready || PendingEdges == null) return;
            routesBuilt = true;   // set first: a throw must not retry forever, it falls back to stock elbows
            try
            {
                RDController ctrl = RDController.Instance;
                if (ctrl == null) return;
                Calibrate(probe, ctrl);
                if (!AxeTreeMeta.Render.RouteOverride) return;

                List<AxeTreeLayout.LNode> lnodes = PendingNodes;
                Dictionary<string, AxeTreeLayout.LNode> byId = PendingById;
                // same_tier stacks route on their own (vertical hop between facing tile edges): keep them out of the
                // side fan slots, the junction buses, the lanes and the node-avoid detour, which all assume left->right.
                var edges = new List<AxeTreeLayout.LEdge>(); var stacks = new List<AxeTreeLayout.LEdge>();
                foreach (AxeTreeLayout.LEdge e in PendingEdges) (e.Stack ? stacks : edges).Add(e);
                AxeTreeLayout.ComputeSlots(edges, byId, AxeTreeMeta.Render.Fan);
                // The fan endpoint offset is in Y, so the box height must follow the vertical-axis sign to stay on the node's side.
                float signedH = BoxH * Mathf.Sign(PendingAy);
                bool xf = AxeTreeMeta.Render.Xfan; float xp = AxeTreeMeta.Render.XfanPitch;
                Dots.Clear();
                switch (AxeTreeMeta.Render.Routing)
                {
                    case "ortho-late":  AxeTreeLayout.RouteOrthoLate(edges, byId, BoxW, signedH, xf, xp); break;
                    case "ortho-early": AxeTreeLayout.RouteOrthoEarly(edges, byId, BoxW, signedH, xf, xp); break;
                    case "junction":    AxeTreeLayout.RouteJunctionBus(edges, byId, BoxW, signedH, Dots); break;
                    default:            AxeTreeLayout.BuildLaneRoutes(lnodes, edges, BoxW, signedH, AxeTreeMeta.Render.LanePitch); break;
                }
                if (AxeTreeMeta.Render.Avoid)   // detour edge runs around the node boxes they'd cross
                    foreach (AxeTreeLayout.LEdge e in edges)
                        if (e.Geom != null) e.Geom = AxeTreeLayout.AvoidNodes(e.Geom, lnodes, BoxW, signedH);
                AxeTreeLayout.RouteStack(stacks, byId, BoxW, signedH);
                foreach (AxeTreeLayout.LEdge e in PendingEdges)
                    if (e.Geom != null) Routes[e.From + ">" + e.To] = e.Geom;
                BuildJunctionDots(ctrl);   // instantiate/refresh bus branch dots (no-op unless routing=junction)
                Debug.Log($"[AXE] render-port: {Routes.Count} edges routed ({stacks.Count} same-tier stack(s)), node box {BoxW:F1}x{BoxH:F1} pos-units");
            }
            catch (Exception e) { Debug.LogError("[AXE] render-port EnsureRoutes failed: " + e); }
        }

        // The tile's rect is TILE_PX in GRAPHICS-local units, but routes are built in pos-space (RDNodeRoot-local).
        // Those two differ by the ratio of their world scales — RDNode.Setup reparents the prefab with
        // worldPositionStays, so the art keeps the world scale it was instantiated at while pos-space scales with
        // the content. Convert: box = TILE_PX * graphicsScale / rootScale. Falls back to TILE_PX (the 1:1 case).
        private static void Calibrate(RDNode probe, RDController ctrl)
        {
            BoxW = BoxH = TILE_PX;
            RDNodePrefab g = probe != null ? probe.graphics : null;
            if (g == null && ctrl.nodes != null)
                foreach (RDNode n in ctrl.nodes) { if (n != null && n.graphics != null) { g = n.graphics; break; } }
            Transform root = ctrl.RDNodeRoot;
            if (g == null || root == null) { Debug.LogWarning("[AXE] render-port: no live node graphics to calibrate against; using 1:1 node box."); return; }
            // The TILE's own transform (SetScale puts the node scale on 'scalar', a child of the prefab root), so
            // measure there rather than on the prefab root — they only agree while node scale == 1.
            Transform tile = g.button != null && g.button.Image != null ? g.button.Image.transform : g.transform;
            float gs = tile.lossyScale.x, rs = root.lossyScale.x;
            if (gs <= 1e-4f || rs <= 1e-4f) return;
            BoxW = BoxH = TILE_PX * gs / rs;
        }

        // TEMP instrumentation: dump the live coordinate space once, after Setup + scroll settle.
        private System.Collections.IEnumerator DebugDump()
        {
            yield return new WaitForSecondsRealtime(1.5f);
            DumpNow();
        }

        // Grow the R&D scroll content to bound the whole tree. KSP ships a fixed-size content canvas
        // (~4000x2300); the emitter's `stock` layout can place nodes far past it (dump: nodes reach y~6000
        // but content is ~2300 tall -> the top clips with no way to scroll to it, and nodes right of x=0
        // fall outside the pivot=(1,0) content). The reposition path grows content itself; the stock path
        // never did. Read the ACTUAL post-Setup node localPositions (RDNodeRoot IS content, scale 1) and
        // UNION the content rect to cover them + a margin, choosing the pivot so the rect brackets the node
        // cloud while the tree stays visually put (preserve world position). Monotonic (grow-only), so a
        // tree that already fits is left untouched. Re-run once after a beat to survive late stock re-sizes.
        private System.Collections.IEnumerator FitContentToNodes()
        {
            yield return null; yield return null; yield return null;   // let the nodes' Setup apply localPositions
            EnsureRoutes(null);   // graphics exist now -> calibrate the node box + route (before/with the arrow draw)
            FitContentNow();
            DashOrEdges(RDController.Instance);      // dash OR (anyToUnlock) edges if their lines exist yet
            CenterOnStart(RDController.Instance);   // land the initial view on the start node
            yield return new WaitForSecondsRealtime(1.25f);
            FitContentNow();
            DashOrEdges(RDController.Instance);      // ...and again for any drawn late (no-op for ones already done)
        }

        // Scroll the initial view to the start node: vertically centred, ~25% from the left (the tree only
        // extends rightward from start, so the left is empty). Runs once at open; setting content.position
        // is a scroll offset only (not a pivot change), so it doesn't affect zoom.
        private static void CenterOnStart(RDController ctrl)
        {
            try
            {
                UnityEngine.UI.ScrollRect sr = ctrl != null && ctrl.gridArea != null ? ctrl.gridArea.scrollRect : null;
                RectTransform content = sr != null ? sr.content : null;
                RectTransform vp = sr != null ? (sr.viewport != null ? sr.viewport : sr.transform as RectTransform) : null;
                if (content == null || vp == null || ctrl.nodes == null) return;

                RDNode start = null;
                foreach (RDNode n in ctrl.nodes) if (n != null && n.tech != null && n.tech.techID == "start") { start = n; break; }
                if (start == null)   // fallback: the leftmost node (tier 0)
                {
                    float mnx = 1e9f;
                    foreach (RDNode n in ctrl.nodes) if (n != null && n.transform.localPosition.x < mnx) { mnx = n.transform.localPosition.x; start = n; }
                }
                if (start == null) return;

                Rect vr = vp.rect;
                Vector2 targetLocal = new Vector2(vr.xMin + vr.width * 0.25f, vr.center.y);   // 25% from left, vertical centre
                Vector3 delta = vp.TransformPoint(targetLocal) - start.transform.position;
                content.position += new Vector3(delta.x, delta.y, 0f);
                if (sr != null) sr.velocity = Vector2.zero;
            }
            catch (Exception e) { Debug.LogError("[AXE] center-on-start failed: " + e); }
        }

        private static void FitContentNow()
        {
            try
            {
                RDController ctrl = RDController.Instance;
                if (ctrl == null || ctrl.nodes == null || ctrl.nodes.Count == 0) return;
                OverrideBackground(ctrl);   // re-assert the solid backdrop after Setup/scroll settle
                RectTransform content = ctrl.gridArea != null && ctrl.gridArea.scrollRect != null ? ctrl.gridArea.scrollRect.content : null;
                if (content == null) return;

                float mnx = 1e9f, mxx = -1e9f, mny = 1e9f, mxy = -1e9f;
                foreach (RDNode rd in ctrl.nodes)
                {
                    if (rd == null) continue;
                    Vector3 p = rd.transform.localPosition;
                    if (p.x < mnx) mnx = p.x; if (p.x + BoxW > mxx) mxx = p.x + BoxW;   // include the tile's right extent
                    if (p.y < mny) mny = p.y; if (p.y > mxy) mxy = p.y;
                }
                if (mxx < mnx) return;

                const float PAD = 400f;   // scroll a bit past the tree on the grown sides (left/top)
                Rect r = content.rect;
                Vector2 pv = content.pivot;
                // Grow ONLY sizeDelta — never pivot or position — so KSP's zoom-to-cursor and scroll math stay
                // intact (changing the pivot reset the view on zoom and shifted the junction dots). sizeDelta
                // growth moves each rect edge by a pivot-weighted share, so cover each overflowing side where the
                // pivot allows; the emitter's tighter x-spacing keeps the tree left of the (pivot-pinned) right edge.
                float overTop = Mathf.Max(0f, (mxy + PAD) - r.yMax), overBot = Mathf.Max(0f, r.yMin - (mny - PAD));
                float overRight = Mathf.Max(0f, (mxx + PAD) - r.xMax), overLeft = Mathf.Max(0f, r.xMin - (mnx - PAD));
                float dH = 0f, dW = 0f;
                if (overTop > 0f && pv.y < 0.999f) dH = Mathf.Max(dH, overTop / (1f - pv.y));
                if (overBot > 0f && pv.y > 0.001f) dH = Mathf.Max(dH, overBot / pv.y);
                if (overRight > 0f && pv.x < 0.999f) dW = Mathf.Max(dW, overRight / (1f - pv.x));
                if (overLeft > 0f && pv.x > 0.001f) dW = Mathf.Max(dW, overLeft / pv.x);
                if (dW <= 1f && dH <= 1f) return;   // already contains everything

                content.sizeDelta = new Vector2(content.sizeDelta.x + dW, content.sizeDelta.y + dH);
                Debug.Log($"[AXE] content-fit: nodes x[{mnx:F0}..{mxx:F0}] y[{mny:F0}..{mxy:F0}] grow=({dW:F0},{dH:F0}) -> sizeDelta={content.sizeDelta} (pivot {pv} unchanged)");
            }
            catch (Exception e) { Debug.LogError("[AXE] content-fit failed: " + e); }
        }

        // Replace the stock R&D blueprint grid with a solid backdrop that matches the prototype. BGDUMP showed
        // the grid IS the scroll-content node's own Image (RDNodeRoot == "Grid", sprite=R&D_grid), with every
        // RDNode rendered as its child on top. So we recolour THAT Image: drop the grid sprite + set the solid
        // colour -> a plain fill behind all nodes, panning/scaling with them. Per-scene + reset from the prefab
        // on the next R&D open, so it's non-destructive. Re-asserted from FitContentNow to survive rebuilds.
        internal static void OverrideBackground(RDController ctrl)
        {
            if (!AxeTreeMeta.Render.SolidBg) return;
            try
            {
                RectTransform content = ctrl != null && ctrl.gridArea != null && ctrl.gridArea.scrollRect != null ? ctrl.gridArea.scrollRect.content : null;
                Image grid = content != null ? content.GetComponent<Image>() : null;
                if (grid == null) return;
                grid.sprite = null;                    // drop the R&D_grid texture
                grid.overrideSprite = null;
                grid.type = Image.Type.Simple;         // a null-sprite Simple Image renders a solid quad
                grid.color = RND_BG;                   // -> solid backdrop behind all nodes
            }
            catch (Exception e) { Debug.LogError("[AXE] backdrop override failed: " + e); }
        }

        private static void LogGeom(string tag, RectTransform rt)
        {
            if (rt == null) { Debug.Log($"[AXE] GEOM {tag}=null"); return; }
            Vector3 wc = rt.TransformPoint(rt.rect.center);
            Debug.Log($"[AXE] GEOM {tag}: aPos={rt.anchoredPosition} pivot={rt.pivot} size={rt.sizeDelta} worldC=({wc.x:F1},{wc.y:F1}) parent={(rt.parent != null ? rt.parent.name : "-")}");
        }

        private static void LogComps(string tag, Transform t)
        {
            if (t == null) { Debug.Log($"[AXE] COMP {tag}=null"); return; }
            var sb = new System.Text.StringBuilder();
            foreach (Component c in t.GetComponents<Component>()) { if (c != null) sb.Append(c.GetType().Name); sb.Append(' '); }
            RectTransform rt = t as RectTransform;
            string rti = rt != null ? $" | anchorMin={rt.anchorMin} anchorMax={rt.anchorMax} offMin={rt.offsetMin} offMax={rt.offsetMax}" : "";
            Debug.Log($"[AXE] COMP {tag} '{t.name}': [ {sb}]{rti}");
        }

        private static void DumpNow()
        {
            try
            {
                RDController ctrl = RDController.Instance;
                if (ctrl == null || ctrl.nodes == null || ctrl.nodes.Count == 0) return;
                float mnx = 1e9f, mxx = -1e9f, mny = 1e9f, mxy = -1e9f;
                foreach (RDNode rd in ctrl.nodes)
                {
                    Vector3 p = rd.transform.localPosition;
                    if (p.x < mnx) mnx = p.x; if (p.x > mxx) mxx = p.x;
                    if (p.y < mny) mny = p.y; if (p.y > mxy) mxy = p.y;
                }
                Debug.Log($"[AXE] DUMP localPos bbox x[{mnx:F0}..{mxx:F0}] y[{mny:F0}..{mxy:F0}] n={ctrl.nodes.Count}");
                RDGridArea ga = ctrl.gridArea;
                if (ga != null && ga.scrollRect != null)
                {
                    var sr = ga.scrollRect;
                    if (sr.content != null) Debug.Log($"[AXE] DUMP content rect={sr.content.rect} sizeDelta={sr.content.sizeDelta} anchoredPos={sr.content.anchoredPosition} pivot={sr.content.pivot} anchorMin={sr.content.anchorMin} anchorMax={sr.content.anchorMax}");
                    if (sr.viewport != null) Debug.Log($"[AXE] DUMP viewport rect={sr.viewport.rect}");
                }
                RDNode s = null;   // a real (non-start) in-meta node my postfix processes + AlignNode holds on
                foreach (RDNode n in ctrl.nodes)
                    if (n != null && n.tech != null && AxeTreeMeta.Nodes.ContainsKey(n.tech.techID) && n.state == RDNode.State.RESEARCHABLE) { s = n; break; }
                if (s == null)   // states may not be ready at dump time -> any in-meta node except the special start
                    foreach (RDNode n in ctrl.nodes)
                        if (n != null && n != ctrl.nodes[0] && n.tech != null && AxeTreeMeta.Nodes.ContainsKey(n.tech.techID)) { s = n; break; }
                Debug.Log($"[AXE] DUMP dumped node='{(s != null ? s.tech.techID : "none")}'");
                if (s == null) s = ctrl.nodes[0];
                float w = WidthF != null ? (float)WidthF.GetValue(s) : -1f;
                float h = HeightF != null ? (float)HeightF.GetValue(s) : -1f;
                Vector3 gp = s.graphics != null ? s.graphics.transform.position : Vector3.zero;
                Debug.Log($"[AXE] DUMP node0 id={s.tech?.techID} w={w:F1} h={h:F1} transform.pos={s.transform.position} localPos={s.transform.localPosition} graphics.pos={gp}");
                Debug.Log($"[AXE] DUMP node0 anchorR={s.GetPosition(RDNode.Anchor.RIGHT, Vector3.zero)} anchorL={s.GetPosition(RDNode.Anchor.LEFT, Vector3.zero)}");
                RectTransform s0 = s.transform as RectTransform;
                if (s0 != null) Debug.Log($"[AXE] ANCHDUMP node0 anchorMin={s0.anchorMin} anchorMax={s0.anchorMax} pivot={s0.pivot} anchoredPos={s0.anchoredPosition} sizeDelta={s0.sizeDelta}");
                RDNodePrefab g0 = s.graphics;
                if (g0 != null && g0.searchHighlight != null)   // halo (researchable ring) offset diagnosis
                {
                    RectTransform hr = g0.searchHighlight.rectTransform;
                    Debug.Log($"[AXE] HALODUMP searchHighlight anchorMin={hr.anchorMin} anchorMax={hr.anchorMax} pivot={hr.pivot} anchoredPos={hr.anchoredPosition} sizeDelta={hr.sizeDelta} parent={(hr.parent != null ? hr.parent.name : "null")}");
                }
                if (g0 != null)   // RDNodePrefab's Graphic-typed fields -> find the icon field to shrink it
                    foreach (System.Reflection.FieldInfo fi in g0.GetType().GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance))
                    {
                        object val = fi.GetValue(g0);
                        if (val is Graphic gr)
                            Debug.Log($"[AXE] FIELDDUMP RDNodePrefab.{fi.Name} = {gr.GetType().Name} '{gr.name}' size={gr.rectTransform.sizeDelta} scale={gr.transform.localScale}");
                    }
                if (DotPool.Count > 0 && DotPool[0] != null)   // a junction dot's anchor (vs node's)
                {
                    RectTransform dr = DotPool[0].GetComponent<RectTransform>();
                    Debug.Log($"[AXE] DOTDUMP dot0 anchorMin={dr.anchorMin} anchorMax={dr.anchorMax} pivot={dr.pivot} anchoredPos={dr.anchoredPosition} localPos={dr.localPosition} active={DotPool[0].activeSelf}");
                }
                if (g0 != null)   // GEOM: world-centre of tile / ring / icon -> see how they're offset
                {
                    LogGeom("tile", g0.button != null && g0.button.Image != null ? g0.button.Image.rectTransform : null);
                    LogGeom("ring", g0.searchHighlight != null ? g0.searchHighlight.rectTransform : null);
                    LogGeom("icon", TechIconF != null && TechIconF.GetValue(g0) is Graphic gic ? gic.rectTransform : null);
                    LogGeom("gfxRoot", g0.transform as RectTransform);
                    LogGeom("node", s.transform as RectTransform);
                    // components on the chain -> is there a LayoutGroup / ContentSizeFitter / ILayoutController?
                    Transform tileT = g0.button != null && g0.button.Image != null ? g0.button.Image.transform : null;
                    LogComps("tile", tileT);
                    LogComps("tile.parent", tileT != null ? tileT.parent : null);
                    LogComps("StateButton", g0.searchHighlight != null ? g0.searchHighlight.transform.parent : null);
                    LogComps("gfxRoot", g0.transform);
                    LogComps("gfxRoot.parent", g0.transform.parent);
                }
                // SELECTION-GLOW diagnosis: light the selection glow on s, then dump every Graphic in the node's
                // subtree -> which element is the green selection halo, and how far it's offset from the centre.
                {
                    Vector3 nc = (s.GetPosition(RDNode.Anchor.LEFT, Vector3.zero) + s.GetPosition(RDNode.Anchor.RIGHT, Vector3.zero)) * 0.5f;
                    Debug.Log($"[AXE] SELGLOW node-centre=({nc.x:F1},{nc.y:F1})");
                    try { s.SelectNode(); } catch (Exception e) { Debug.Log($"[AXE] SELGLOW SelectNode threw: {e.Message}"); }
                    foreach (Graphic gr in s.gameObject.GetComponentsInChildren<Graphic>(true))
                    {
                        RectTransform grt = gr.rectTransform;
                        Vector3 wc = grt.TransformPoint(grt.rect.center);
                        Debug.Log($"[AXE] SELGLOW '{gr.name}' {gr.GetType().Name} en={gr.enabled} act={gr.gameObject.activeInHierarchy} col={gr.color:F2} wc=({wc.x:F1},{wc.y:F1}) size={grt.sizeDelta}");
                    }
                }
                Transform root = ctrl.RDNodeRoot;
                if (root != null) Debug.Log($"[AXE] DUMP RDNodeRoot pos={root.position} localScale={root.localScale} euler={root.eulerAngles}");
                // BACKGROUND diagnosis: ancestor chain + the host's children, to locate the stock grid.
                RectTransform contentRT = ctrl.gridArea != null && ctrl.gridArea.scrollRect != null ? ctrl.gridArea.scrollRect.content : null;
                Transform tw = contentRT;
                for (int up = 0; up < 6 && tw != null; up++)
                {
                    Image im = tw.GetComponent<Image>(); RawImage raw = tw.GetComponent<RawImage>();
                    Debug.Log($"[AXE] BGDUMP anc[{up}] '{tw.name}' img={(im != null ? im.color.ToString("F2") + (im.sprite != null ? "/spr:" + im.sprite.name : "") : "-")} raw={(raw != null ? (raw.texture != null ? raw.texture.name : "yes") : "-")} kids={tw.childCount}");
                    tw = tw.parent;
                }
                Transform host = contentRT != null ? contentRT.parent : null;
                if (host != null)
                    for (int i = 0; i < host.childCount; i++)
                    {
                        Transform c = host.GetChild(i);
                        Debug.Log($"[AXE] BGDUMP host.kid[{i}] '{c.name}' img={(c.GetComponent<Image>() != null)} raw={(c.GetComponent<RawImage>() != null)} active={c.gameObject.activeSelf}");
                    }
                RectTransform content = ga != null && ga.scrollRect != null ? ga.scrollRect.content : null;
                if (root != null && content != null)
                    Debug.Log($"[AXE] DUMP root==content? {ReferenceEquals(root, content)} rootLocalY={root.localPosition.y:F0} rootParent={(root.parent != null ? root.parent.name : "null")} contentWorldY={content.position.y:F0} contentParent={(content.parent != null ? content.parent.name : "null")}");
            }
            catch (Exception e) { Debug.LogError("[AXE] DUMP failed: " + e); }
        }

        // Replace the stock elbow with the precomputed lane route (local pos-space -> world).
        // __0 = the original's first arg (the Parent) bound positionally, so we don't depend on its name.
        private static bool GetVectorArray_Prefix(RDNode __instance, RDNode.Parent __0, ref List<Vector2> __result)
        {
            if (!ready || !AxeTreeMeta.Render.RouteOverride) return true;
            try
            {
                if (!routesBuilt) EnsureRoutes(__0?.parent?.node);   // DrawArrow just ran Setup on the parent -> graphics are live
                string from = __0?.parent?.node?.tech?.techID;
                string to = __instance?.tech?.techID;
                if (from == null || to == null) return true;
                if (!Routes.TryGetValue(from + ">" + to, out List<Vector2> local) || local == null || local.Count < 2) return true;

                Transform root = RDController.Instance != null ? RDController.Instance.RDNodeRoot : null;
                var pts = new List<Vector2>(local.Count);
                for (int i = 0; i < local.Count; i++)
                {
                    float lx = local[i].x, ly = local[i].y;   // route points are already in final pos-space
                    if (root != null) { Vector3 w = root.TransformPoint(new Vector3(lx, ly, 0f)); pts.Add(new Vector2(w.x, w.y)); }
                    else pts.Add(new Vector2(lx, ly));
                }
                __result = pts;
                return false;   // skip stock routing
            }
            catch (Exception e) { Debug.LogException(e); return true; }
        }

        private static void SetPos(RDNode rd, float x, float y)
        {
            if (rd == null || PosField == null) return;
            Vector3 cur = (Vector3)PosField.GetValue(rd);   // keep the cfg z (layer)
            PosField.SetValue(rd, new Vector3(x, y, cur.z));
        }

        // Junction-bus branch dots: small Image children of RDNodeRoot (= scroll content), placed by
        // localPosition in the SAME pos-space as the routed points (and the nodes), so they pan/zoom with the
        // tree. Pooled + reused across respawns; coloured by the bus source's discipline. No-op / all hidden
        // unless routing = junction. Placed at OnTreeSpawn (before Setup); localPosition is absolute so it holds.
        private static void BuildJunctionDots(RDController ctrl)
        {
            foreach (GameObject g in DotPool) if (g != null) g.SetActive(false);
            if (AxeTreeMeta.Render.Routing != "junction" || Dots.Count == 0) return;
            Transform root = ctrl != null ? ctrl.RDNodeRoot : null;
            if (root == null) return;
            if (DotSprite == null) DotSprite = MakeCircleSprite(20);
            // Anchor the dots at the content's PIVOT: a child anchored at its parent's pivot keeps
            // localPosition == anchoredPosition no matter how the parent's sizeDelta grows (the content-fit).
            // RDNodes are plain Transforms (immune already); the dots are RectTransforms, so without this a
            // content-fit grow drifts them ~half a tree (center-anchored -> the anchor reference moves).
            RectTransform contentRT = ctrl.gridArea != null && ctrl.gridArea.scrollRect != null ? ctrl.gridArea.scrollRect.content : root as RectTransform;
            Vector2 dotAnchor = contentRT != null ? contentRT.pivot : new Vector2(1f, 0f);
            for (int i = 0; i < Dots.Count; i++)
            {
                GameObject go = i < DotPool.Count ? DotPool[i] : null;
                if (go == null)
                {
                    go = new GameObject("AxeJunctionDot", typeof(RectTransform), typeof(Image));   // Image RequireComponent adds CanvasRenderer
                    Image im0 = go.GetComponent<Image>();
                    im0.raycastTarget = false; im0.sprite = DotSprite;
                    if (i < DotPool.Count) DotPool[i] = go; else DotPool.Add(go);
                }
                RectTransform rt = go.GetComponent<RectTransform>();
                rt.SetParent(root, false);
                rt.anchorMin = dotAnchor; rt.anchorMax = dotAnchor;   // = content pivot -> immune to the content-fit resize
                rt.pivot = new Vector2(0.5f, 0.5f);            // centre the 9x9 dot on its point
                rt.sizeDelta = new Vector2(9f, 9f);
                rt.localPosition = new Vector3(Dots[i].Pos.x, Dots[i].Pos.y, 0f);   // same space as the routed points
                go.GetComponent<Image>().color = DotBaseColor(i);
                go.SetActive(true);
            }
        }

        // A junction dot's resting colour = its bus source's discipline colour (neutral grey fallback) — or
        // done-green once that source is researched, so a dot matches the bus lines it sits on (see EdgeColor).
        private static Color DotBaseColor(int i)
        {
            if (i < 0 || i >= Dots.Count) return new Color(0.54f, 0.56f, 0.59f, 1f);
            string from = Dots[i].From;
            if (NodeById.TryGetValue(from, out RDNode src) && src != null && src.state == RDNode.State.RESEARCHED) return DoneTile;
            if (AxeTreeMeta.Nodes.TryGetValue(from, out AxeTreeMeta.NodeMeta m)
                && AxeTreeMeta.Disciplines.TryGetValue(m.Discipline, out AxeTreeMeta.DiscMeta d)) return d.Color;
            return new Color(0.54f, 0.56f, 0.59f, 1f);
        }

        // Lineage-dim the junction-bus dots the same way the prototype does: a dot's edge is "lit" only if
        // BOTH its ends are on the highlighted lineage; off-lineage dots ghost to a low alpha. Restore =
        // resting discipline colour. Called by AxeHighlighter (Apply/Clear) so dots track hover + selection.
        internal static void HighlightDots(HashSet<string> lineageIds)
        {
            for (int i = 0; i < Dots.Count && i < DotPool.Count; i++)
            {
                GameObject g = DotPool[i];
                if (g == null || !g.activeSelf) continue;
                Image im = g.GetComponent<Image>();
                if (im == null) continue;
                bool lit = lineageIds != null && lineageIds.Contains(Dots[i].From) && lineageIds.Contains(Dots[i].To);
                Color b = DotBaseColor(i);
                im.color = lit ? b : new Color(b.r, b.g, b.b, 0.10f);   // off-lineage -> ghost (prototype DIM_EDGE)
            }
        }

        internal static void RestoreDots()
        {
            for (int i = 0; i < Dots.Count && i < DotPool.Count; i++)
            {
                GameObject g = DotPool[i];
                if (g == null || !g.activeSelf) continue;
                Image im = g.GetComponent<Image>();
                if (im != null) im.color = DotBaseColor(i);
            }
        }

        // ---- OR edges (anyToUnlock) ----------------------------------------------------------------------
        // Stock ships NO visual for an OR node: its two line materials (LineMaterial / LineMaterialGray) split
        // on whether the PARENT is researched, not on OR-ness, and neither is a dash texture — verified by
        // decompile and by the fact that every line in-game renders as a solid run. So "any ONE of these
        // unlocks me" is invisible. Dash those edges, matching the HTML prototype's setLineDash([6,4]).
        //
        // Mechanism: Vectrosity maps one texture repeat per (textureScale * lineWidth) px of line LENGTH and
        // carries the UV offset across segments (SetTextureScale: `offset = (offset + span) % 1`), so a
        // repeating on/off strip dashes the whole routed polyline continuously — rounded corners included —
        // with no geometry change. UVs are only rebuilt on Draw(), which regenerates identical vertices from
        // the unchanged points2 and never touches the transform stock reparented, so a re-draw is safe.
        private const float DASH_PERIOD = 14f;   // px of line length per on+off cycle
        private static Texture2D DashTex;
        private static readonly HashSet<Vectrosity.VectorLine> Dashed = new HashSet<Vectrosity.VectorLine>();

        // One-shot per line (the HashSet), so this is free on the repeat calls that catch late-drawn arrows.
        private static void DashOrEdges(RDController ctrl)
        {
            if (!AxeTreeMeta.Render.OrDash || ctrl == null || ctrl.nodes == null) return;
            try
            {
                int n = 0;
                foreach (RDNode rd in ctrl.nodes)
                {
                    if (rd == null || !rd.AnyParentToUnlock || rd.parents == null) continue;
                    foreach (RDNode.Parent par in rd.parents)
                    {
                        Vectrosity.VectorLine line = par != null ? par.line : null;
                        if (line == null || !Dashed.Add(line)) continue;
                        if (DashTex == null) DashTex = MakeDashTexture();
                        line.texture = DashTex;
                        line.textureScale = DASH_PERIOD / Mathf.Max(0.5f, line.lineWidth);
                        line.Draw();   // regenerate UVs (vertices come out identical)
                        n++;
                    }
                }
                if (n > 0) Debug.Log($"[AXE] render-port: dashed {n} OR (anyToUnlock) edges.");
            }
            catch (Exception e) { Debug.LogError("[AXE] OR-dash failed: " + e); }
        }

        // A 1px-tall on/off strip tiled along the line. Point filtering + Repeat keeps the dash ends crisp and
        // stops the wrap from bleeding; 1px tall because stock's lines render hard-edged (no cross-line AA).
        private static Texture2D MakeDashTexture()
        {
            const int W = 16, ON = 10;   // ~62% duty — reads as a dash, not a dotted line
            var tex = new Texture2D(W, 1, TextureFormat.ARGB32, false)
            { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var px = new Color32[W];
            for (int x = 0; x < W; x++) px[x] = new Color32(255, 255, 255, (byte)(x < ON ? 255 : 0));
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        // A soft-edged white circle sprite (1px AA), tinted per-dot via Image.color.
        private static Sprite MakeCircleSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false) { wrapMode = TextureWrapMode.Clamp };
            float r = size / 2f;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy));   // 1px anti-aliased edge
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px); tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        // Tint each node's icon + its incident (parent) edges by discipline colour, AFTER stock UpdateGraphics
        // set state colours. Runs on spawn, on state changes, and on the lineage-highlight's resets — so the
        // discipline colour is the persistent base the highlight dims relative to.
        private static void UpdateGraphics_Postfix(RDNode __instance)
        {
            if (!ready) return;
            try
            {
                string id = __instance?.tech?.techID;
                if (id == null || !AxeTreeMeta.Nodes.TryGetValue(id, out AxeTreeMeta.NodeMeta m)) return;
                KeepResearchedGreen(__instance);
                StateRing(__instance);   // per-node state halo (researchable = cyan; researched/locked = off)
                AlignNode(__instance);   // trim the 70x70 tile rect to the logical 64x64 + centre the ring/icon
                if (!AxeTreeMeta.Render.DiscColor) return;
                // Tile colour by state: RESEARCHED -> the whole tile turns green (matches the prototype
                // doneStyle='tile'); RESEARCHABLE -> discipline colour; locked (FADED) -> desaturated + dim.
                if (AxeTreeMeta.Disciplines.TryGetValue(m.Discipline, out AxeTreeMeta.DiscMeta d))
                    PaintTile(__instance, __instance.state == RDNode.State.RESEARCHED
                        ? DoneTile
                        : StateTint(d.Color, __instance.state == RDNode.State.FADED));
                if (__instance.parents == null) return;
                foreach (RDNode.Parent par in __instance.parents)   // edge coloured by its SOURCE discipline
                {
                    RDNode src = par?.parent?.node;
                    string from = src?.tech?.techID;
                    if (from != null && AxeTreeMeta.Nodes.TryGetValue(from, out AxeTreeMeta.NodeMeta pm)
                        && AxeTreeMeta.Disciplines.TryGetValue(pm.Discipline, out AxeTreeMeta.DiscMeta pd))
                    {
                        Color ec = EdgeColor(src, pd.Color);   // researched source -> done-green; else receded discipline
                        if (par.line != null) par.line.color = ec;
                        if (par.arrowHead != null) par.arrowHead.color = ec;
                    }
                }
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        // Stock greys out ANY node whose parents are not researched, even one you own. A program can bring a pad
        // before its neighbour is researched (AxeProgramPads), and that pad has to look owned: green, with its
        // count of parts still to buy, and "researched" in the side panel.
        private static void KeepResearchedGreen(RDNode n)
        {
            if (n.state != RDNode.State.FADED || !n.IsResearched) return;
            n.SetButtonState(RDNode.State.RESEARCHED);
            n.graphics.SetAvailablePartsCircle(n.PartsNotUnlocked());
        }

        // An edge's colour. Provenance (the source's discipline) is only worth showing while the source is still
        // AHEAD of the player — once it's researched the edge is history, so it joins the done-green the source's
        // own tile wears. Un-researched sources keep the receded discipline hue (which lane is this coming from).
        internal static Color EdgeColor(RDNode src, Color disc)
            => src != null && src.tech != null && src.IsResearched ? DoneTile : StateTint(disc, true);

        // Recede = desaturate the colour toward its own grey + dim the alpha (locked nodes / un-researched edges).
        private static Color StateTint(Color c, bool recede)
        {
            if (!recede) return c;
            float l = 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;
            return new Color(c.r + (l - c.r) * 0.8f, c.g + (l - c.g) * 0.8f, c.b + (l - c.b) * 0.8f, 0.5f);
        }

        // Paint the whole node TILE (the UIStateButton frame) the given colour + a contrast-ink icon on top,
        // so a node reads like the prototype's coloured tiles instead of stock's grey frame + tinted icon.
        // Runs after stock SetButtonState (in the postfix / the highlight), overriding the state frame colour.
        internal static void PaintTile(RDNode rd, Color tile)
        {
            if (rd == null || rd.graphics == null) return;
            UIStateButton btn = rd.graphics.button;
            if (btn != null && btn.Image != null)
            {
                // Flatten the tile: the stock node-frame sprite averages ~0.5 luminance and KSP multiplies it
                // by our colour, so tiles rendered ~half as bright as the prototype's flat fill (verified: a
                // #c2a0e0 tile came out #604f6f). Drop the sprite -> a flat quad shows the colour at full value.
                btn.Image.sprite = null;
                btn.Image.overrideSprite = null;
                btn.Image.type = Image.Type.Simple;
                btn.Image.color = tile;
            }
            // Draw the discipline glyph in its NATIVE colours — the prototype draws the icon untinted, and
            // the stock RDicon_* glyphs (resolved from the game's own icon atlas via each node's cfg `icon`)
            // are dark line-art that reads on every (bright) discipline tile. White = no multiply; carry the
            // tile's alpha so faded / ghosted nodes dim the icon in step with the tile.
            rd.graphics.SetIconColor(new Color(1f, 1f, 1f, tile.a));
            if (TechIconF != null && TechIconF.GetValue(rd.graphics) is Graphic ic)   // shrink the glyph for easier navigation
                ic.transform.localScale = new Vector3(ICON_SCALE, ICON_SCALE, 1f);
        }

        // Lightweight recolour for the hover highlight: sets ONLY the tile + icon COLOUR. Graphic.color
        // equality-checks, so unchanged nodes cost nothing (no dirty, no canvas rebuild) — unlike PaintTile,
        // which also writes the icon localScale (a transform write per node, ×223 per hover-move = the lag).
        // The sprite/scale setup stays from the last PaintTile (spawn / state change).
        internal static void TintTile(RDNode rd, Color tile)
        {
            if (rd == null || rd.graphics == null) return;
            UIStateButton btn = rd.graphics.button;
            if (btn != null && btn.Image != null) btn.Image.color = tile;
            rd.graphics.SetIconColor(new Color(1f, 1f, 1f, tile.a));
        }

        // Colour-only restore of a node to its RESTING appearance — the SAME final colours UpdateGraphics_Postfix
        // computes (state ring + discipline tile + edge colours), but WITHOUT stock UpdateGraphics or any
        // transform write. This is Clear()'s fast path: repainting all nodes this way costs ~one Apply() sweep
        // instead of N canvas-dirtying UpdateGraphics() calls (measured 66ms -> ~1.5ms at 455 nodes). The stock
        // UpdateGraphics work Clear used to do was immediately overridden by the postfix anyway, so this drops
        // redundant work rather than behaviour. Metadata-less nodes (e.g. start) have no postfix styling, so they
        // fall back to a single stock UpdateGraphics to recover their stock look.
        internal static void RepaintResting(RDNode rd)
        {
            if (rd == null || rd.graphics == null) return;
            string id = rd.tech?.techID;
            if (id == null || !AxeTreeMeta.Nodes.TryGetValue(id, out AxeTreeMeta.NodeMeta m))
            {
                rd.UpdateGraphics();   // rare (no metadata) -> stock restore; the postfix no-ops for these
                return;
            }
            StateRing(rd);
            if (AxeTreeMeta.Render.DiscColor && AxeTreeMeta.Disciplines.TryGetValue(m.Discipline, out AxeTreeMeta.DiscMeta d))
                TintTile(rd, rd.state == RDNode.State.RESEARCHED ? DoneTile : StateTint(d.Color, rd.state == RDNode.State.FADED));
            if (rd.parents == null) return;
            foreach (RDNode.Parent par in rd.parents)   // edge coloured by its SOURCE discipline (lit once researched)
            {
                RDNode src = par?.parent?.node;
                string from = src?.tech?.techID;
                if (from != null && AxeTreeMeta.Nodes.TryGetValue(from, out AxeTreeMeta.NodeMeta pm)
                    && AxeTreeMeta.Disciplines.TryGetValue(pm.Discipline, out AxeTreeMeta.DiscMeta pd))
                {
                    Color ec = EdgeColor(src, pd.Color);
                    if (par.line != null) par.line.color = ec;
                    if (par.arrowHead != null) par.arrowHead.color = ec;
                }
            }
        }

        private static readonly Color RingAvailable = new Color(0.32f, 0.78f, 0.97f, 1f);   // researchable = cyan frontier
        internal static readonly Color DoneTile = new Color(0.184f, 0.635f, 0.373f, 1f);    // #2fa25f — researched tile (prototype doneStyle='tile')

        // Fix the stock prefab's mismatch: the tile (StateButton Image) rect is 70x70 top-left-anchored, but the
        // logical node ('scalar'/gfxRoot) is 64x64, so our flat fill overflows ~3px down-right. Trim the tile
        // rect to 64x64 (matching 'scalar') and zero the ring/icon offsets so they sit on the node centre. No
        // LayoutGroup drives these, so the change holds.
        private static void AlignNode(RDNode rd)
        {
            RDNodePrefab g = rd != null ? rd.graphics : null;
            if (g == null) return;
            if (g.button != null && g.button.Image != null)
            {
                RectTransform t = g.button.Image.rectTransform;
                t.offsetMin = new Vector2(0f, -64f);   // top-left anchor -> rect x[0,64] y[-64,0] = the 64x64 logical node
                t.offsetMax = new Vector2(64f, 0f);
            }
            if (g.searchHighlight != null) g.searchHighlight.rectTransform.anchoredPosition = Vector2.zero;
            if (SelectionF != null && SelectionF.GetValue(g) is Graphic sel) sel.rectTransform.anchoredPosition = Vector2.zero;   // green selection halo -> centre it too
            if (TechIconF != null && TechIconF.GetValue(g) is Graphic ic) ic.rectTransform.anchoredPosition = Vector2.zero;
        }

        // Per-node research-state halo. Only the RESEARCHABLE frontier gets a ring (cyan) — the actionable
        // "what to research next". Researched needs no ring now that its whole tile is green; locked = off.
        internal static void StateRing(RDNode rd)
        {
            RDNodePrefab g = rd != null ? rd.graphics : null;
            if (g == null || g.searchHighlight == null) return;
            g.searchHighlight.raycastTarget = false;   // the ring must never intercept the node's click
            // Blue ring on the RESEARCHABLE frontier — but never on the SELECTED node: its green selection halo
            // occupies the same 79x79 spot, so showing both would double up. Refreshed on selection change (Update).
            RDController ctrl = RDController.Instance;
            if (rd.state == RDNode.State.RESEARCHABLE && (ctrl == null || ctrl.node_selected != rd))
            { g.searchHighlight.color = RingAvailable; g.searchHighlight.enabled = true; }
            else g.searchHighlight.enabled = false;   // researched (green tile) / locked / currently-selected = no blue ring
        }

        // Hover-trace lineage (like the HTML) + click empty background to deselect. Both key off the node
        // under the pointer (UI raycast). Stock R&D only deselects when you re-click the node.
        private Vector3 _downPos;
        private bool _dragged;
        private RDNode _lastHilite;      // last node the lineage highlight was applied for (change detection)
        private RDNode _lastSelected;    // last pinned node (so we re-toggle the blue ring on selection change)
        private RDNode _over;            // cached node-under-pointer (only recomputed when the pointer moves / a button acts)
        private Vector3 _lastMousePos = new Vector3(float.NaN, float.NaN, 0f);
        private static readonly List<RaycastResult> _rayHits = new List<RaycastResult>();

        private void Update()
        {
            RDController ctrl = RDController.Instance;
            if (ctrl == null) return;
            if (AxeRenderPerf.Enabled) AxeRenderPerf.Frame();

            // Node under the pointer, for the hover-trace + empty-click-deselect below. A full
            // EventSystem.RaycastAll (on top of the one Unity's input module already runs) costs ~1-2ms over
            // the dense tree (measured), so only recompute it when the pointer actually moves — a stationary
            // cursor can't change which node it's over — or when a mouse button is in play (the deselect path
            // reads `over` on button-up). Otherwise reuse the cached result: zero raycasts while reading.
            Vector3 mp = Input.mousePosition;
            // Recompute on pointer move, any mouse-button activity, OR a scroll (zoom scales the tree, so a
            // different node can slide under an otherwise-stationary cursor).
            bool act = mp != _lastMousePos || Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)
                       || Input.GetMouseButtonDown(0) || Mathf.Abs(Input.mouseScrollDelta.y) > 0.001f;
            if (act)
            {
                _lastMousePos = mp;
                if (AxeRenderPerf.Enabled) { long _t = AxeRenderPerf.Ts(); _over = NodeUnderPointer(); AxeRenderPerf.AddRay(AxeRenderPerf.Ms(_t)); }
                else _over = NodeUnderPointer();
            }
            RDNode over = _over;

            // Selection change: the blue ring hides on the selected node (green halo shows there) and returns on
            // deselect. StateRing doesn't re-run on its own for a pin change, so refresh both affected nodes.
            if (ctrl.node_selected != _lastSelected)
            {
                RDNode prev = _lastSelected;
                _lastSelected = ctrl.node_selected;
                try
                {
                    if (prev != null) StateRing(prev);
                    if (ctrl.node_selected != null) StateRing(ctrl.node_selected);
                }
                catch (Exception e) { Debug.LogException(e); }
            }

            // Hover: highlight the hovered node's lineage; on hover-out revert to the pinned selection (or
            // stock). Only re-highlight when the hovered node changes. Click still pins via ShowNodePanel.
            if (AxeTreeMeta.Render.Hover && over != _lastHilite)
            {
                _lastHilite = over;
                try
                {
                    if (over != null) AxeHighlighter.Apply(ctrl, over);
                    else if (ctrl.node_selected != null) AxeHighlighter.Apply(ctrl, ctrl.node_selected);
                    else AxeHighlighter.Clear(ctrl);
                }
                catch (Exception e) { Debug.LogException(e); }
            }

            // Click (not drag/pan) on empty background -> deselect. Stock only deselects when you re-click
            // the node; it tracks selection in TWO places -- ctrl.node_selected AND node.selected/graphics.
            // ShowNothingPanel() alone only swaps the side panel to "nothing" (+ our AxeHighlighter.Clear);
            // it leaves node.selected==true and the node's selection glow lit, so the node's own click handler
            // (RDNode.NodeInput) still sees itself as selected and TOGGLES OFF on the next click instead of
            // re-selecting. Replicate stock's full deselect: clear the node's flag+glow via UnselectNode() and
            // drop ctrl.node_selected so both re-click and hover-restore read "nothing pinned".
            if (Input.GetMouseButtonDown(0)) { _downPos = Input.mousePosition; _dragged = false; }
            else if (Input.GetMouseButton(0) && !_dragged && (Input.mousePosition - _downPos).sqrMagnitude > 25f) _dragged = true;
            else if (Input.GetMouseButtonUp(0) && !_dragged && over == null && ctrl.node_selected != null)
            {
                try
                {
                    RDNode sel = ctrl.node_selected;
                    ctrl.ShowNothingPanel();   // side panel -> nothing (+ AxeHighlighter.Clear via postfix)
                    sel.UnselectNode();         // clear node.selected + the selection glow (the missing half)
                    ctrl.node_selected = null;  // controller no longer holds a pinned node
                }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        // Zoom-to-cursor: KSP zooms by scaling the content around its bottom-right pivot, which on our huge
        // tree swings the view wildly (the aPos jump). After KSP applies the scale (its Update), nudge the
        // content so the point that was under the cursor stays under it — LateUpdate runs after Update.
        private float _zoomLastScale = -1f;
        private Vector3 _zoomLastLocal, _zoomStablePos;
        private bool _zoomHaveRef, _zoomHaveStable;
        private void LateUpdate()
        {
            RDController ctrl = RDController.Instance;
            RectTransform content = ctrl != null && ctrl.gridArea != null && ctrl.gridArea.scrollRect != null ? ctrl.gridArea.scrollRect.content : null;
            if (content == null) { _zoomHaveRef = false; _zoomHaveStable = false; return; }
            long _lt = AxeRenderPerf.Enabled ? AxeRenderPerf.Ts() : 0;
            try
            {
                Canvas canvas = content.GetComponentInParent<Canvas>();
                Camera cam = canvas != null ? canvas.worldCamera : null;
                bool haveCursor = RectTransformUtility.ScreenPointToWorldPointInRectangle(content, Input.mousePosition, cam, out Vector3 cursorWorld);
                float scale = content.localScale.x;
                bool scaleChanged = _zoomHaveRef && Mathf.Abs(scale - _zoomLastScale) > 1e-5f;

                if (scaleChanged && haveCursor)
                    content.position += cursorWorld - content.TransformPoint(_zoomLastLocal);   // zoom: keep the cursor point fixed
                else if (!scaleChanged && _zoomHaveStable && Mathf.Abs(Input.mouseScrollDelta.y) > 0.001f)
                    content.position = _zoomStablePos;   // wheel at the zoom LIMIT (scale clamped): KSP yanks aPos -> hold still

                if (haveCursor) _zoomLastLocal = content.InverseTransformPoint(cursorWorld);
                _zoomLastScale = scale;
                _zoomHaveRef = haveCursor;
                _zoomStablePos = content.position;   // authoritative position after correction
                _zoomHaveStable = true;
                if (AxeRenderPerf.Enabled) AxeRenderPerf.AddLate(AxeRenderPerf.Ms(_lt));
            }
            catch (Exception e) { Debug.LogException(e); _zoomHaveRef = false; _zoomHaveStable = false; }
        }

        private static RDNode NodeUnderPointer()
        {
            if (EventSystem.current == null) return null;
            var ped = new PointerEventData(EventSystem.current) { position = Input.mousePosition };
            _rayHits.Clear();
            EventSystem.current.RaycastAll(ped, _rayHits);
            for (int i = 0; i < _rayHits.Count; i++)
            {
                if (_rayHits[i].gameObject == null) continue;
                RDNode n = _rayHits[i].gameObject.GetComponentInParent<RDNode>();
                if (n != null) return n;
            }
            return null;
        }

        // Discipline colour legend, shown while R&D is open (RDController.Instance != null).
        private static GUIStyle _legendTitle, _legendRow;
        private static List<KeyValuePair<string, AxeTreeMeta.DiscMeta>> _legendList;   // built once (disciplines are static) — no per-frame alloc/sort
        private void OnGUI()
        {
            if (!ready || RDController.Instance == null) return;
            // No hover name label — stock R&D already shows the node title on hover.
            if (AxeTreeMeta.Render.Legend && AxeTreeMeta.Disciplines.Count > 0)
            {
                if (AxeRenderPerf.Enabled) { long _t = AxeRenderPerf.Ts(); DrawLegend(); AxeRenderPerf.AddGui(AxeRenderPerf.Ms(_t)); }
                else DrawLegend();
            }
        }

        private static void DrawLegend()
        {
            if (_legendRow == null)
            {
                _legendRow = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleLeft };
                _legendTitle = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
            }
            if (_legendList == null)
            {
                _legendList = new List<KeyValuePair<string, AxeTreeMeta.DiscMeta>>(AxeTreeMeta.Disciplines);
                _legendList.Sort((a, b) => a.Value.Order.CompareTo(b.Value.Order));
            }
            List<KeyValuePair<string, AxeTreeMeta.DiscMeta>> list = _legendList;
            const float w = 280f, rowH = 24f, sw = 18f, pad = 10f;
            float h = list.Count * rowH + pad * 2f + 30f;
            var box = new Rect(10f, 48f, w, h);
            GUI.color = new Color(0f, 0f, 0f, 0.78f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(box.x + pad, box.y + 6f, w, 24f), "Disciplines", _legendTitle);
            float yy = box.y + 34f;
            foreach (KeyValuePair<string, AxeTreeMeta.DiscMeta> kv in list)
            {
                GUI.color = kv.Value.Color;
                GUI.DrawTexture(new Rect(box.x + pad, yy + (rowH - sw) / 2f, sw, sw), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(box.x + pad + sw + 9f, yy, w - pad - sw - 14f, rowH), kv.Value.Title, _legendRow);
                yy += rowH;
            }
        }
    }
}
