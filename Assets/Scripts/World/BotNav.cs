using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace FlagRush
{
    /// <summary>
    /// Bot navigation on foot, built on Unity's AI Navigation package. Each round the arena's colliders are baked into a
    /// NavMesh (NavMeshSurface), so every floor, roof, stair, balcony and walkway is walkable ground. Ladders and hatches
    /// become NavMeshLinks (climbed going up, dropped down going down) and parked vehicles carve themselves out
    /// (NavMeshObstacle, see Vehicle). Paths come back as corner points tagged with what to do at each one.
    /// </summary>
    public static class BotNav
    {
        public enum Step : byte { Walk, Climb, Drop }

        struct Link { public Vector3 low, high; public Arena.Ladder lad; }

        static readonly List<Link> links = new List<Link>();
        static NavMeshSurface surface;
        static readonly NavMeshPath navPath = new NavMeshPath();
        public static bool Ready => surface != null && surface.navMeshData != null;
        public static float BakeSeconds { get; private set; }
        public static int LinkCount => links.Count;

        /// <summary>Bake the arena's NavMesh and link its ladders. Call after the level is built, before vehicles spawn.</summary>
        public static void Build(Arena arena, Transform root)
        {
            float t0 = Time.realtimeSinceStartup;
            links.Clear();
            surface = root.gameObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.2f;
            surface.BuildNavMesh();

            var linkRoot = new GameObject("NavLinks").transform;
            linkRoot.SetParent(root, false);
            foreach (var l in arena.Ladders)
            {
                if (l.hatch)
                {
                    // Free-standing ladder up through a hole: one link to each side of the hole at the top.
                    if (!Snap(l.bottom, 0.5f, out var low)) continue;
                    Vector3 top = new Vector3(l.bottom.x, l.top, l.bottom.z);
                    foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                        if (Snap(top + d * 1.35f, 0.45f, out var high) && Mathf.Abs(high.y - l.top) < 0.4f)
                            AddLink(linkRoot, low, high, l);
                }
                else
                {
                    // Ladder on an outside wall: from its foot on the street to just inside the parapet gap.
                    if (Snap(l.bottom - l.inward * 0.6f, 0.7f, out var low) &&
                        Snap(new Vector3(l.bottom.x, l.top, l.bottom.z) + l.inward * 1.2f, 0.7f, out var high) && Mathf.Abs(high.y - l.top) < 0.5f)
                        AddLink(linkRoot, low, high, l);
                }
            }
            BakeSeconds = Time.realtimeSinceStartup - t0;
        }

        static void AddLink(Transform parent, Vector3 low, Vector3 high, Arena.Ladder lad)
        {
            var go = new GameObject("Ladder");
            go.transform.SetParent(parent, false);
            var nl = go.AddComponent<NavMeshLink>();
            nl.startPoint = low;
            nl.endPoint = high;
            nl.width = 0f;
            nl.bidirectional = true;
            nl.costModifier = 6f;
            nl.UpdateLink();
            links.Add(new Link { low = low, high = high, lad = lad });
        }

        static bool Snap(Vector3 p, float r, out Vector3 hit)
        {
            if (NavMesh.SamplePosition(p, out var h, r, NavMesh.AllAreas)) { hit = h.position; return true; }
            hit = p;
            return false;
        }

        /// <summary>Is there NavMesh under (or very near) this point?</summary>
        public static bool OnMesh(Vector3 p, float r = 0.8f) => Ready && NavMesh.SamplePosition(p, out _, r, NavMesh.AllAreas);

        /// <summary>
        /// Path on foot. Fills the corner points and what each is: a plain point, a ladder to climb (its foot, at the
        /// height of its top: see Arena.LadderOfStep) or a drop. Returns false when the goal can't be reached, in which
        /// case the path leads as close as it can.
        /// </summary>
        public static bool FindPath(Vector3 from, Vector3 to, List<Vector3> pts, List<Step> steps)
        {
            pts.Clear();
            steps.Clear();
            if (!Ready) return false;
            if (!Snap(from, 2.5f, out var a) && !Snap(from, 5f, out a)) return false;   // e.g. just got out of a vehicle that now carves the mesh
            bool goalOnMesh = Snap(to, 2f, out var b);
            // A goal up in the air (an enemy helicopter): aim for the ground under it instead.
            if (!goalOnMesh && Physics.Raycast(to + Vector3.up * 0.5f, Vector3.down, out var rh, 60f, ~0, QueryTriggerInteraction.Ignore) &&
                Snap(rh.point, 2f, out b)) { }
            else if (!goalOnMesh && !Snap(to, 8f, out b)) return false;
            if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, navPath) || navPath.status == NavMeshPathStatus.PathInvalid) return false;
            var c = navPath.corners;
            for (int i = 1; i < c.Length; i++)
            {
                if (IsLink(c[i - 1], c[i], out var lk, out bool up))
                {
                    if (up)
                    {
                        pts.Add(new Vector3(lk.lad.bottom.x, lk.lad.top, lk.lad.bottom.z)); steps.Add(Step.Climb);
                        pts.Add(c[i]); steps.Add(Step.Walk);
                    }
                    else { pts.Add(c[i]); steps.Add(Step.Drop); }
                    continue;
                }
                pts.Add(c[i]);
                steps.Add(Step.Walk);
            }
            if (pts.Count == 0) { pts.Add(b); steps.Add(Step.Walk); }
            return navPath.status == NavMeshPathStatus.PathComplete && goalOnMesh;
        }

        static bool IsLink(Vector3 p, Vector3 q, out Link found, out bool up)
        {
            foreach (var l in links)
            {
                if ((p - l.low).sqrMagnitude < 0.09f && (q - l.high).sqrMagnitude < 0.09f) { found = l; up = true; return true; }
                if ((p - l.high).sqrMagnitude < 0.09f && (q - l.low).sqrMagnitude < 0.09f) { found = l; up = false; return true; }
            }
            found = default;
            up = false;
            return false;
        }

        /// <summary>Can you walk (and climb) from a to b?</summary>
        public static bool Reachable(Vector3 a, Vector3 b)
        {
            if (!Ready || !Snap(a, 2.5f, out var sa) || !Snap(b, 1f, out var sb)) return false;
            return NavMesh.CalculatePath(sa, sb, NavMesh.AllAreas, navPath) && navPath.status == NavMeshPathStatus.PathComplete;
        }

        /// <summary>The NavMesh point closest to p (for picking goals on upper floors and roofs).</summary>
        public static bool Nearest(Vector3 p, float r, out Vector3 hit) { hit = p; return Ready && Snap(p, r, out hit); }
    }
}
