using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotgunNeko.Night
{
    // Flat, paint-coloured pieces. Build once for each moving assembly, without
    // runtime primitives, colliders or per-piece materials.
    internal sealed class EnamelMesh
    {
        readonly List<Vector3> points = new(512);
        readonly List<Vector3> normals = new(512);
        readonly List<int> indices = new(768);
        readonly List<Color32> colors = new(512);

        public static Color32 Paint(int rgb, byte lamp = 0) =>
            new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, lamp);

        void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 paint)
        {
            int k = points.Count;
            var n = Vector3.Cross(b - a, c - a).normalized;
            points.Add(a); points.Add(b); points.Add(c); points.Add(d);
            for (int j = 0; j < 4; j++) { colors.Add(paint); normals.Add(n); }
            indices.Add(k); indices.Add(k+1); indices.Add(k+2);
            indices.Add(k); indices.Add(k+2); indices.Add(k+3);
        }

        public void Panel(Vector3 p, Vector3 size, Color32 paint, float roll = 0, float pitch = 0, float yaw = 0)
        {
            var q = Quaternion.Euler(pitch, yaw, roll);
            Vector3 u = q * Vector3.right * (size.x * .5f);
            Vector3 v = q * Vector3.up * (size.y * .5f);
            Vector3 w = q * Vector3.forward * (size.z * .5f);
            Side(p-u-v+w,p+u-v+w,p+u+v+w,p-u+v+w,paint);
            Side(p+u-v-w,p-u-v-w,p-u+v-w,p+u+v-w,paint);
            Side(p+u-v+w,p+u-v-w,p+u+v-w,p+u+v+w,paint);
            Side(p-u-v-w,p-u-v+w,p-u+v+w,p-u+v-w,paint);
            Side(p-u+v+w,p+u+v+w,p+u+v-w,p-u+v-w,paint);
            Side(p-u-v-w,p+u-v-w,p+u-v+w,p-u-v+w,paint);
        }

        public void Drum(Vector3 at, float bottom, float top, float height, Color32 paint, int cuts = 10, float pitch = 0, float roll = 0)
        {
            var q = Quaternion.Euler(pitch, 0, roll);
            Vector3 high = at + q * Vector3.up * (.5f * height);
            Vector3 low = 2 * at - high;
            Vector3 a = q * Vector3.forward;
            for (int i = 1; i <= cuts; i++)
            {
                float theta = 2f * Mathf.PI * i / cuts;
                Vector3 b = q * new Vector3(Mathf.Sin(theta), 0, Mathf.Cos(theta));
                Side(low + a*bottom, low + b*bottom, high + b*top, high + a*top, paint);
                if (top > 0) Side(high, high + a*top, high + b*top, high, paint);
                if (bottom > 0) Side(low, low + b*bottom, low + a*bottom, low, paint);
                a = b;
            }
        }

        public Transform Join(string name, Transform parent, Material material, List<Mesh> meshes)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.UploadMeshData(true);
            meshes.Add(mesh);
            var assembly = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            assembly.transform.SetParent(parent, false);
            assembly.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = assembly.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            points.Clear(); normals.Clear(); colors.Clear(); indices.Clear();
            return assembly.transform;
        }
    }
}
