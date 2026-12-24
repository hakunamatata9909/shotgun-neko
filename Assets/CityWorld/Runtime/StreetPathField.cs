using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShotgunNeko.World
{
    /// <summary>
    /// A shared pursuit map over the district's actual street crossings. Static edges
    /// are sampled once. A single reverse shortest-path pass serves every machine.
    /// </summary>
    internal sealed class StreetPathField
    {
        readonly struct Link
        {
            public readonly int Next;
            public readonly float Cost;
            public Link(int next, float cost) => (Next, Cost) = (next, cost);
        }

        const float LinkRange = 17.6f;
        // At a dead end a bulky agent cannot occupy the cat's exact location.
        // The final leg only needs a line to the cat. Full road width is still
        // required between junctions, and the movement motor keeps its own radius.
        const float FinalApproachRadius = .19f;
        readonly Vector3[] nodes;
        readonly List<Link>[] edges;
        readonly float[] cost;
        readonly bool[] visited;
        readonly TargetRegistry targets;
        readonly RaycastHit[] hits = new RaycastHit[16];
        bool ready;
        Vector3 destination;
        float floor;

        public StreetPathField(List<Vector3> crossings, TargetRegistry registry)
        {
            targets = registry;
            nodes = crossings.ToArray();
            edges = new List<Link>[nodes.Length];
            cost = new float[nodes.Length];
            visited = new bool[nodes.Length];
            if (nodes.Length == 0) return;
            floor = nodes[0].y;
            for (int i = 0; i < nodes.Length; i++)
            {
                edges[i] = new List<Link>(6);
                for (int j = 0; j < i; j++)
                {
                    float d2 = (nodes[i] - nodes[j]).sqrMagnitude;
                    if (d2 < .01f || d2 > LinkRange * LinkRange || !Open(nodes[i], nodes[j], .41f)) continue;
                    float length = Mathf.Sqrt(d2);
                    edges[i].Add(new Link(j, length));
                    edges[j].Add(new Link(i, length));
                }
            }
        }

        bool Open(Vector3 a, Vector3 b, float radius)
        {
            Vector3 line = b - a;
            line.y = 0f;
            float length = line.magnitude;
            if (length < .05f) return true;
            a.y = floor + .79f;
            int n = Physics.SphereCastNonAlloc(a, radius, line / length, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (n == hits.Length) return false;
            for (int i = 0; i < n; i++)
            {
                Collider surface = hits[i].collider;
                if (!surface || surface is CharacterController || targets.TryGetTargetId(surface, out _)) continue;
                return false;
            }
            return true;
        }

        // The cat can jump and swing freely. The field follows its horizontal position,
        // falling back to the closest corner while the cat crosses a rooftop.
        void Follow(Vector3 goal)
        {
            goal.y = floor;
            if (ready && (goal - destination).sqrMagnitude < 1.45f * 1.45f) return;
            destination = goal;
            ready = true;
            int nearest = 0;
            float best = float.PositiveInfinity;
            bool any = false;
            for (int i = 0; i < nodes.Length; i++)
            {
                visited[i] = false;
                cost[i] = float.PositiveInfinity;
                float gap = (nodes[i] - goal).sqrMagnitude;
                if (gap < best) { best = gap; nearest = i; }
                if (gap > LinkRange * LinkRange || !Open(nodes[i], goal, FinalApproachRadius)) continue;
                cost[i] = Mathf.Sqrt(gap);
                any = true;
            }
            if (!any) cost[nearest] = Mathf.Sqrt(best);
            for (int k = 0; k < nodes.Length; k++)
            {
                int next = -1;
                float min = float.PositiveInfinity;
                for (int i = 0; i < nodes.Length; i++)
                {
                    if (visited[i] || cost[i] >= min) continue;
                    next = i;
                    min = cost[i];
                }
                if (next < 0) return;
                visited[next] = true;
                foreach (var edge in edges[next])
                {
                    float total = min + edge.Cost;
                    if (total < cost[edge.Next]) cost[edge.Next] = total;
                }
            }
        }

        // Return a waypoint only while a wall actually occludes direct pursuit.
        public bool TryTurn(Vector3 origin, Vector3 cat, bool large, out Vector3 point)
        {
            point = default;
            if (nodes.Length == 0) return false;
            origin.y = cat.y = floor;
            float radius = large ? .52f : .34f;
            if (Open(origin, cat, FinalApproachRadius)) return false;
            Follow(cat);
            float best = float.PositiveInfinity;
            for (int i = 0; i < nodes.Length; i++)
            {
                Vector3 gap = nodes[i] - origin;
                float d2 = gap.sqrMagnitude;
                if (d2 > LinkRange * LinkRange || d2 < .48f * .48f || cost[i] >= best) continue;
                float distance = Mathf.Sqrt(d2);
                // A tiny penalty for turns lets us skip a junction on the same open line.
                float estimate = distance * .97f + cost[i];
                if (estimate >= best || !Open(origin, nodes[i], radius)) continue;
                best = estimate;
                point = nodes[i];
            }
            return !float.IsPositiveInfinity(best);
        }
    }
}
