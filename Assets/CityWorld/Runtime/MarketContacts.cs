using System.Collections.Generic;
using ShotgunNeko.Contracts;
using ShotgunNeko.Night;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotgunNeko.World
{
    /// <summary>One draw for the cat's footing and the height cues under nearby machines.</summary>
    internal sealed class MarketContacts : MonoBehaviour
    {
        readonly List<AlleyMachine> actors = new(32);
        readonly List<Vector3> positions = new(160);
        readonly List<Vector2> uv = new(160);
        readonly List<Color32> color = new(160);
        readonly List<int> triangles = new(240);
        readonly RaycastHit[] samples = new RaycastHit[12];
        Material shade;
        Mesh mesh;
        MeshRenderer draw;
        CityWorld world;
        Transform cat;
        Matrix4x4 local;

        public void Bind(CityWorld city, Transform player)
        {
            world = city;
            cat = player;
            var shader = Resources.Load<Shader>("Market Light Pools");
            if (!shader || !cat) { enabled = false; return; }
            shade = new Material(shader) { name = "Footing at dusk", renderQueue = 2960 };
            mesh = new Mesh { name = "Footing" };
            mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            draw = gameObject.AddComponent<MeshRenderer>();
            draw.sharedMaterial = shade;
            draw.shadowCastingMode = ShadowCastingMode.Off;
            draw.lightProbeUsage = LightProbeUsage.Off;
            draw.reflectionProbeUsage = ReflectionProbeUsage.Off;
            draw.receiveShadows = false;
        }

        void LateUpdate()
        {
            if (!world || !cat || world.Run.Current.Phase != RunPhase.Combat)
            {
                if (draw) draw.enabled = false;
                return;
            }
            if (Time.deltaTime <= 0f) return;
            local = transform.worldToLocalMatrix;
            positions.Clear(); uv.Clear(); color.Clear(); triangles.Clear();
            Vector3 feet = cat.position;
            Ground(feet, .53f, true);
            world.Enemies.CollectPresentedMachines(actors);
            foreach (var actor in actors)
            {
                if (actor.IsRetiring || (actor.transform.position - feet).sqrMagnitude > 19f * 19f) continue;
                Ground(actor.Anchor, actor.IsBoss ? 1.50f : .65f, false);
            }
            draw.enabled = triangles.Count > 0;
            if (!draw.enabled) return;
            mesh.Clear(false);
            mesh.SetVertices(positions);
            mesh.SetUVs(0, uv);
            mesh.SetColors(color);
            mesh.SetTriangles(triangles, 0);
        }

        void Ground(Vector3 pivot, float radius, bool player)
        {
            int count = Physics.RaycastNonAlloc(pivot + Vector3.up * .19f, Vector3.down, samples, 9f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = 9f;
            Vector3 contact = default;
            for (int i = 0; i < count; i++)
            {
                var sample = samples[i];
                if (sample.distance >= best || sample.normal.y < .97f ||
                    !AlleyCameraOcclusion.IsWorldSurface(sample.collider)) continue;
                best = sample.distance;
                contact = sample.point + Vector3.up * .017f;
            }
            if (best >= 9f) return;
            float distance = Mathf.Max(best - .19f, 0f);
            float size = radius * (1f + Mathf.Min(.6f, distance * .13f));
            float opacity = (player ? 188f : 166f) / (1f + .52f * distance);
            Patch(contact, size, size * .88f, (byte)opacity);
            if (player && distance < .35f)
            {
                float dark = (1f - distance / .35f) * 156f;
                Patch(contact - cat.right * .108f, .17f, .26f, (byte)dark);
                Patch(contact + cat.right * .108f, .17f, .26f, (byte)dark);
            }
        }

        void Patch(Vector3 center, float width, float depth, byte alpha)
        {
            int start = positions.Count;
            for (int i = 0; i < 4; i++)
            {
                float x = i < 2 ? -1f : 1f, z = i is 0 or 3 ? -1f : 1f;
                positions.Add(local.MultiplyPoint3x4(center + new Vector3(x * width, 0f, z * depth)));
                uv.Add(new Vector2(x, z));
                color.Add(new Color32(8, 9, 22, alpha));
            }
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (shade) Destroy(shade);
        }
    }
}
