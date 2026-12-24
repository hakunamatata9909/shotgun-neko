using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night
{
    // One reusable quad for each independently validated danger zone. Decorative
    // patterns are driven by the same normalized time and dimensions as hit tests.
    internal sealed class CompactorArea : IDisposable
    {
        static readonly int Timing = Shader.PropertyToID("_Timing");
        readonly Mesh sheet;
        readonly Material material;
        readonly MeshRenderer[] marks;
        int used;

        public CompactorArea(Transform parent, int sheets = 3)
        {
            marks = new MeshRenderer[sheets];
            var shader = Resources.Load<Shader>("Compactor Floor");
            if (!shader) return;
            material = new Material(shader) { name = "Compactor warning" };
            sheet = new Mesh
            {
                name = "Pressure footprint",
                vertices = new[] { new Vector3(-1,0,-1), new Vector3(-1,0,1), new Vector3(1,0,1), new Vector3(1,0,-1) },
                uv = new[] { new Vector2(-1,-1), new Vector2(-1,1), new Vector2(1,1), new Vector2(1,-1) },
                triangles = new[] { 0,1,2, 0,2,3 }
            };
            sheet.UploadMeshData(true);
            for (int i = 0; i < marks.Length; i++)
            {
                var piece = new GameObject("Pressure mark " + i, typeof(MeshFilter), typeof(MeshRenderer));
                piece.transform.SetParent(parent, false);
                piece.GetComponent<MeshFilter>().sharedMesh = sheet;
                var surface = marks[i] = piece.GetComponent<MeshRenderer>();
                surface.sharedMaterial = material;
                surface.shadowCastingMode = ShadowCastingMode.Off;
                surface.receiveShadows = false;
                surface.lightProbeUsage = LightProbeUsage.Off;
                surface.reflectionProbeUsage = ReflectionProbeUsage.Off;
                surface.enabled = false;
            }
        }

        public void Begin(CompactorMove move, float t, bool windup, bool charged, float front)
        {
            used = 0;
            if (material) material.SetVector(Timing, new Vector4((int)move, windup ? t : 1f + t, charged ? 1f : 0f, front));
        }

        static readonly int Gate=Shader.PropertyToID("_Gate");
        public void SetOpening(float slope,float thickness)
        {
            if (material) material.SetVector(Gate,new Vector4(slope,thickness,0,0));
        }

        public void Show(int n, Vector3 center, Vector3 direction, float width, float depth)
        {
            if (!marks[n]) return;
            Transform patch = marks[n].transform;
            patch.SetPositionAndRotation(center, Quaternion.LookRotation(direction));
            patch.localScale = new Vector3(width, 1f, depth);
            marks[n].enabled = true;
            used = n + 1;
        }

        public void End()
        {
            for (int i = used; i < marks.Length; i++)
                if (marks[i]) marks[i].enabled = false;
        }

        public void Hide() { used = 0; End(); }

        public void Dispose()
        {
            if (material) Object.Destroy(material);
            if (sheet) Object.Destroy(sheet);
        }
    }
}
