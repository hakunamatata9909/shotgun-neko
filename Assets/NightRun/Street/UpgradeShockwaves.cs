using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotgunNeko.Night
{
    internal static class ScrapDomino
    {
        internal static readonly Color RingColor = new(1f, .61f, .23f);

        internal static (float Radius, int Damage) BurstAtRank(int rank)
        {
            int stacks = Mathf.Min(rank, 10) - 1;
            return (2.5f + .35f * stacks, 4 + 2 * stacks);
        }
    }

    internal sealed class UpgradeShockwaves
    {
        struct Ring
        {
            public LineRenderer line;
            public Vector3 origin;
            public float radius, timeLeft;
        }

        const float BurstSeconds = .34f;
        const int BurstSides = 24;
        readonly Ring[] rings = new Ring[12];
        readonly Transform parent;
        Material material;

        internal UpgradeShockwaves(Transform parent) => this.parent = parent;

        internal void Show(Vector3 origin, float radius, Color color)
        {
            int index = 0;
            for (int i = 1; i < rings.Length; i++)
                if (rings[i].timeLeft < rings[index].timeLeft) index = i;
            ref var ring = ref rings[index];
            if (!ring.line)
            {
                if (!material)
                    material = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit"))
                    { name = "Upgrade shockwave" };
                var holder = new GameObject("Upgrade shockwave");
                holder.transform.SetParent(parent, false);
                ring.line = holder.AddComponent<LineRenderer>();
                ring.line.sharedMaterial = material;
                ring.line.positionCount = BurstSides;
                ring.line.loop = true;
                ring.line.useWorldSpace = true;
                ring.line.alignment = LineAlignment.View;
                ring.line.shadowCastingMode = ShadowCastingMode.Off;
                ring.line.receiveShadows = false;
            }

            ring.origin = origin + Vector3.up * .12f;
            ring.radius = radius;
            ring.timeLeft = BurstSeconds;
            ring.line.startColor = ring.line.endColor = color;
            Draw(ref ring);
        }

        internal void Tick(float dt)
        {
            foreach (ref var ring in rings.AsSpan())
            {
                if (ring.timeLeft <= 0f) continue;
                ring.timeLeft = Mathf.Max(0f, ring.timeLeft - dt);
                Draw(ref ring);
            }
        }

        static void Draw(ref Ring ring)
        {
            ring.line.enabled = ring.timeLeft > 0f;
            if (!ring.line.enabled) return;
            float remaining = ring.timeLeft / BurstSeconds;
            float reach = ring.radius * Mathf.Lerp(.18f, 1f, 1f - remaining * remaining);
            ring.line.widthMultiplier = .075f * remaining;
            for (int i = 0; i < BurstSides; i++)
            {
                float angle = i * (2f * Mathf.PI / BurstSides);
                ring.line.SetPosition(i, ring.origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * reach);
            }
        }

        internal void Clear()
        {
            foreach (ref var ring in rings.AsSpan())
            {
                ring.timeLeft = 0f;
                if (ring.line) ring.line.enabled = false;
            }
        }

        internal void Dispose()
        {
            if (material) UnityEngine.Object.Destroy(material);
        }
    }
}
