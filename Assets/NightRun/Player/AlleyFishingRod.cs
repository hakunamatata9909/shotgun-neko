using System.Collections.Generic;
using UnityEngine;

namespace ShotgunNeko.Night
{
    // The wand and its moving tassel share a tiny point-filtered palette.
    internal sealed class AlleyFishingRod
    {
        const int SwatchCount = 9;
        public readonly Transform Root;
        public readonly Transform Tassel;
        public Vector3 Tip => Root.TransformPoint(tip);
        readonly Vector3 tip = new Vector3(0f, -.028f, .62f);
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> faces = new List<int>();
        readonly Mesh mesh, feathers;
        readonly Texture2D palette;
        readonly Material material;

        public AlleyFishingRod(Transform root)
        {
            Root = new GameObject("Cat teaser wand").transform;
            Root.SetParent(root, false);
            Vector3 butt = new Vector3(0f,0f,-.12f);
            Vector3 gripEnd = new Vector3(0f,0f,.09f);
            Vector3 mid = new Vector3(0f,.014f,.39f);
            Segment(butt, gripEnd, .022f, .02f, 0);
            Segment(gripEnd, mid, .015f, .008f, 1);
            Segment(mid, tip, .008f, .0035f, 2);
            Segment(new Vector3(0f,0f,-.095f), new Vector3(0f,0f,-.08f), .023f, .023f,4);
            Segment(new Vector3(0f,.001f,.075f), new Vector3(0f,.001f,.09f), .021f,.021f,4);
            Segment(tip - Vector3.forward*.035f, tip, .007f,.005f, 4);

            mesh = Bake("Cat teaser wand");
            palette = new Texture2D(SwatchCount,1, TextureFormat.RGB24, false) { name = "Wand and feather swatches", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            palette.SetPixels(new [] {
                new Color(.17f,.22f,.22f), new Color(.86f,.54f,.27f), new Color(.45f,.75f,.70f),
                new Color(.18f,.48f,.43f), new Color(.99f,.77f,.33f), new Color(.92f,.28f,.42f),
                new Color(.65f,.13f,.29f), new Color(1f,.85f,.49f), new Color(.84f,.52f,.21f)
            });
            palette.Apply(false,true);
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Wand · lacquer and dyed feathers" };
            material.SetTexture("_BaseMap", palette);
            material.SetFloat("_Smoothness", .18f);
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            Mount(Root, mesh);

            Tassel = new GameObject("Feather tassel").transform;
            Tassel.SetParent(Root, false);
            Segment(Vector3.forward*.003f, Vector3.down*.038f + Vector3.forward*.003f, .018f, .013f, 4);
            Feather(new(-.009f,-.029f,0), new(-.163f,-.174f,-.016f), .093f, 7, 8);
            Feather(new(.012f,-.029f,-.013f), new(.139f,-.200f,-.052f), .081f, 2, 3);
            Feather(new(.001f,-.029f,.016f), new(-.033f,-.255f,.016f), .111f, 5, 6);
            feathers = Bake("Three cut feather silhouettes");
            Mount(Tassel, feathers);
            var tasselRenderer = Tassel.GetComponent<MeshRenderer>();
            tasselRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tasselRenderer.receiveShadows = false;
        }

        Mesh Bake(string name)
        {
            var result = new Mesh { name = name };
            result.SetVertices(vertices);
            result.SetUVs(0, uv);
            result.SetTriangles(faces, 0);
            result.RecalculateNormals();
            result.RecalculateBounds();
            result.UploadMeshData(true);
            vertices.Clear();
            uv.Clear();
            faces.Clear();
            return result;
        }

        void Mount(Transform part, Mesh geometry)
        {
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = geometry;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        void Segment(Vector3 a, Vector3 b, float radiusA, float radiusB, int color)
        {
            const int sides = 6;
            Vector3 axis = (b - a).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            int first = vertices.Count;
            for (int j=0; j<2; j++)
                for (int i=0; i<sides; i++)
                {
                    float angle = i * Mathf.PI * 2f / sides;
                    Vector3 n = Mathf.Cos(angle) * u + Mathf.Sin(angle) * v;
                    vertices.Add((j==0 ? a : b) + n * (j==0 ? radiusA : radiusB));
                    uv.Add(Swatch(color));
                }
            for (int i=0; i<sides; i++)
            {
                int next = (i+1)%sides;
                Triangle(first+i, first+next, first+next+sides);
                Triangle(first+i, first+next+sides, first+i+sides);
            }
            for (int i=1; i<sides-1; i++)
            {
                Triangle(first, first+i+1, first+i);
                Triangle(first+sides, first+sides+i, first+sides+i+1);
            }
        }

        static Vector2 Swatch(int color) => new((color + .5f) / SwatchCount, .5f);

        void Surface(Vector3 a, Vector3 b, Vector3 c, int color)
        {
            int first = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            var sample = Swatch(color);
            uv.Add(sample); uv.Add(sample); uv.Add(sample);
            Triangle(first, first + 1, first + 2);
        }

        void Feather(Vector3 quill, Vector3 tip, float width, int light, int shade)
        {
            Vector3 shaft = tip - quill;
            Vector3 cross = Vector3.Cross(shaft, Vector3.forward).normalized * (width * .5f);
            var edgeProgress = new[] { .12f, .32f, .49f, .53f, .63f, .75f, .90f, 1f };
            var edgeWidths = new[] { 0f, .54f, .98f, .58f, 1f, .82f, .45f, 0f };
            for (int side = -1; side <= 1; side += 2)
            {
                int hue = side < 0 ? light : shade;
                for (int i = 0; i < edgeProgress.Length - 1; i++)
                {
                    Vector3 a = quill + shaft * edgeProgress[i], b = quill + shaft * edgeProgress[i + 1];
                    Vector3 outerA = a + cross * (side * edgeWidths[i]);
                    Vector3 outerB = b + cross * (side * edgeWidths[i + 1]);
                    Vector3 foldA = a + Vector3.forward * (edgeWidths[i] * .013f);
                    Vector3 foldB = b + Vector3.forward * (edgeWidths[i + 1] * .013f);
                    if (i < edgeProgress.Length - 2)
                    {
                        if (side < 0) Surface(foldA, outerB, foldB, hue);
                        else Surface(foldA, foldB, outerB, hue);
                    }
                    if (i > 0)
                    {
                        if (side < 0) Surface(foldA, outerA, outerB, hue);
                        else Surface(foldA, outerB, outerA, hue);
                    }
                }
            }
            Vector3 stem = quill + shaft*.67f + Vector3.forward*.019f;
            Vector3 quillEdge = cross.normalized*.0045f;
            Surface(quill-quillEdge, quill+quillEdge, stem, 7);
        }

        void Triangle(int a,int b,int c) { faces.Add(a); faces.Add(b); faces.Add(c); }
        public void Dispose()
        {
            Object.Destroy(mesh);
            Object.Destroy(feathers);
            Object.Destroy(material);
            Object.Destroy(palette);
        }
    }
}
