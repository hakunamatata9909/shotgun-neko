using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night
{
    sealed class AlleyCameraOcclusion : IDisposable
    {
        internal const float ClearanceRadius = .12f;
        const float ForegroundRadius = .45f;
        const float RestoreDelay = .12f;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        readonly RaycastHit[] surfaces = new RaycastHit[24];
        readonly Collider[] overlap = new Collider[32];
        readonly Dictionary<Material, Material> fadeMaterials = new();
        readonly Dictionary<AlleyMachine, FadedMachine> faded = new();
        readonly List<AlleyMachine> readyToRestore = new();
        Shader fadeShader;
        bool loadedShader;

        sealed class FadedMachine
        {
            public readonly List<(MeshRenderer renderer, Material[] materials)> Original = new();
            public float LastSeen;
        }

        public float WorldClearance(Vector3 pivot, Vector3 direction, float length)
        {
            RaycastHit[] hits = surfaces;
            int count = Physics.SphereCastNonAlloc(pivot, ClearanceRadius, direction, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.SphereCastAll(pivot, ClearanceRadius, direction, length,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (!IsWorldSurface(hit.collider)) continue;
                length = Mathf.Min(length, Mathf.Max(0f, hit.distance - .02f));
            }
            return length;
        }

        internal static bool IsWorldSurface(Collider collider) =>
            collider && collider is not CharacterController && !collider.GetComponentInParent<AlleyMachine>();

        // This extra probe is only needed if the arm would put the camera below the grounded cat's feet.
        public bool FloorAboveCamera(Vector3 cameraPosition, float feet, out float floor)
        {
            const float groundTolerance = .22f;
            Vector3 origin = new(cameraPosition.x, feet + groundTolerance, cameraPosition.z);
            float reach = origin.y - Mathf.Max(cameraPosition.y, feet - groundTolerance);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, surfaces, reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            floor = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = surfaces[i];
                if (hit.normal.y < .55f || !IsWorldSurface(hit.collider)) continue;
                floor = Mathf.Max(floor, hit.point.y);
            }
            return !float.IsNegativeInfinity(floor);
        }

        public void Prepare()
        {
            if (loadedShader) return;
            fadeShader = Resources.Load<Shader>("Machine Camera Fade");
            loadedShader = true;
        }

        public void UpdateForeground(Vector3 cameraPosition, Vector3 pivot)
        {
            if (!fadeShader) return;

            // Machines move their hitboxes in Update. Read the same poses the camera renders.
            Physics.SyncTransforms();
            float now = Time.unscaledTime;
            Vector3 forward = (pivot - cameraPosition).normalized;
            Collider[] contacts = overlap;
            int count = Physics.OverlapCapsuleNonAlloc(cameraPosition, pivot, ForegroundRadius, contacts,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == contacts.Length)
            {
                contacts = Physics.OverlapCapsule(cameraPosition, pivot, ForegroundRadius,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                count = contacts.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var machine = contacts[i].GetComponentInParent<AlleyMachine>();
                if (!machine || !machine.isActiveAndEnabled || machine.IsRetiring) continue;
                // The round end of the query also covers a drone just beyond the cat's
                // shoulder. Keep an incoming kick target solid while it is in front.
                if (!machine.IsBoss && Vector3.Dot(machine.Anchor - pivot, forward) > .14f) continue;
                if (!faded.TryGetValue(machine, out var effect))
                {
                    effect = Fade(machine);
                    faded.Add(machine, effect);
                }
                effect.LastSeen = now;
            }

            foreach (var entry in faded)
                if (!entry.Key || !entry.Key.isActiveAndEnabled || entry.Key.IsRetiring || now - entry.Value.LastSeen >= RestoreDelay)
                    readyToRestore.Add(entry.Key);
            foreach (var machine in readyToRestore)
            {
                Restore(faded[machine]);
                faded.Remove(machine);
            }
            readyToRestore.Clear();
        }

        FadedMachine Fade(AlleyMachine machine)
        {
            var effect = new FadedMachine();
            foreach (var renderer in machine.GetComponentsInChildren<MeshRenderer>())
            {
                // The compactor's warning sheets stay on the street while the
                // camera passes through the body. Keep their original shader.
                if (renderer.sharedMaterial && renderer.sharedMaterial.renderQueue > 2500) continue;
                var originals = renderer.sharedMaterials;
                if (originals.Length == 0) continue;
                var replacements = new Material[originals.Length];
                for (int i = 0; i < originals.Length; i++)
                    replacements[i] = originals[i] ? GetFadeMaterial(originals[i]) : null;
                effect.Original.Add((renderer, originals));
                renderer.sharedMaterials = replacements;
            }
            return effect;
        }

        Material GetFadeMaterial(Material original)
        {
            if (fadeMaterials.TryGetValue(original, out var material)) return material;
            material = new Material(fadeShader) { name = original.name + " (camera fade)" };
            if (original.HasProperty("_BaseMap") || original.HasProperty("_MainTex"))
            {
                material.mainTexture = original.mainTexture;
                material.mainTextureScale = original.mainTextureScale;
                material.mainTextureOffset = original.mainTextureOffset;
            }
            else material.SetColor(BaseColor, new Color(.24f,.32f,.44f));
            if (original.HasProperty(BaseColor) && original.HasProperty("_BaseMap"))
                material.SetColor(BaseColor, original.GetColor(BaseColor));
            fadeMaterials.Add(original, material);
            return material;
        }

        static void Restore(FadedMachine effect)
        {
            foreach (var (renderer, materials) in effect.Original)
                if (renderer) renderer.sharedMaterials = materials;
        }

        public void Clear()
        {
            foreach (var effect in faded.Values) Restore(effect);
            faded.Clear();
        }

        public void Dispose()
        {
            Clear();
            foreach (var material in fadeMaterials.Values) Object.Destroy(material);
            fadeMaterials.Clear();
        }
    }
}
