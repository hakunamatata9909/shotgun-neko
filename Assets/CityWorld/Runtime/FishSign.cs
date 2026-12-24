using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShotgunNeko.World
{
    // A non-colliding enamel shop sign. The real building is always the
    // grapple target, including for a cast aimed directly through the badge.
    internal sealed class FishSign : IDisposable
    {
        readonly GameObject body;
        readonly Material paint;
        readonly Mesh enamel;
        readonly List<Vector3> points = new(384);
        readonly List<Color32> swatches = new(384);
        readonly List<int> triangles = new(660);
        readonly Color32 ink = new(15,36,60,166);
        readonly Color32 glass = new(14,81,118,175);
        readonly Color32 white = new(246,255,254,242);
        readonly Color32 sea = new(82,245,215,245);
        readonly Color32 orange = new(236,91,39,224);
        readonly Color32 honey = new(255,192,53,243);
        Vector3 origin;
        float age;

        internal FishSign(Transform parent)
        {
            body = new GameObject("Golden fish sign",typeof(MeshFilter),typeof(MeshRenderer));
            body.SetActive(false);
            body.transform.SetParent(parent,false);
            paint = new Material(Resources.Load<Shader>("Market Trim")) { name="Flying fish enamel" };
            paint.SetColor("_Window",Color.white);
            paint.SetColor("_SkyFill",new Color(.61f,.72f,.91f));

            // Slightly raised rings, three fins and a pinstripe on the belly.
            Disc(Vector2.zero,.798f,.693f,.010f,ink,40);
            Disc(Vector2.zero,.748f,.645f,.024f,sea,40);
            Disc(Vector2.zero,.691f,.584f,.035f,ink,40);
            Disc(Vector2.zero,.619f,.513f,.044f,glass,40);
            Tri(new(-.35f,.04f),new(-.67f,.31f),new(-.56f,-.26f),.055f,ink);
            Tri(new(-.37f,.04f),new(-.627f,.254f),new(-.53f,-.19f),.070f,honey);
            Tri(new(-.21f,.20f),new(-.08f,.415f),new(.13f,.21f),.055f,orange);
            Tri(new(-.22f,-.16f),new(-.16f,-.34f),new(.18f,-.16f),.056f,orange);
            Disc(new(.073f,0),.497f,.323f,.075f,ink,28);
            Disc(new(.073f,0),.455f,.284f,.087f,honey,28);
            Disc(new(.066f,-.146f),.336f,.116f,.099f,white,22);
            Disc(new(.088f,.043f),.376f,.211f,.112f,honey,26);
            Disc(new(.293f,.067f),.094f,.094f,.126f,ink,16);
            Disc(new(.319f,.095f),.027f,.027f,.139f,white,10);
            Tri(new(.043f,.027f),new(-.15f,.133f),new(-.168f,-.102f),.146f,orange);
            Shine(new(-.529f,.474f),.128f);
            Shine(new(.541f,-.392f),.101f);
            Shine(new(.398f,.39f),.066f);
            enamel = new Mesh {name="Flying fish"};
            enamel.SetVertices(points);
            enamel.SetColors(swatches);
            enamel.SetUVs(0,new Vector4[points.Count]);
            enamel.SetTriangles(triangles,0,true);
            enamel.RecalculateNormals();
            enamel.UploadMeshData(true);
            body.GetComponent<MeshFilter>().sharedMesh=enamel;
            var draw=body.GetComponent<MeshRenderer>();
            draw.sharedMaterial=paint;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.lightProbeUsage=LightProbeUsage.Off;
            draw.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }

        void Add(Vector2 p, float z, Color32 tint)
        {
            points.Add(new Vector3(p.x,p.y,-z));
            swatches.Add(tint);
        }

        void Tri(Vector2 a, Vector2 b, Vector2 c,float z,Color32 tint)
        {
            int n=points.Count;
            Add(a,z,tint); Add(b,z,tint); Add(c,z,tint);
            triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
        }

        void Disc(Vector2 p, float x, float y, float z, Color32 tint,int count)
        {
            int n=points.Count;
            Add(p,z,tint);
            for(int i=0;i<count;i++)
            {
                float angle = i*(2*Mathf.PI/count);
                Add(p+new Vector2(Mathf.Cos(angle)*x,Mathf.Sin(angle)*y),z,tint);
                triangles.Add(n); triangles.Add(n+1+(i+1)%count); triangles.Add(n+1+i);
            }
        }

        void Shine(Vector2 center, float radius)
        {
            var x=Vector2.right*(radius*.71f);
            var y=Vector2.up*radius;
            var inner=x*.30f;
            Tri(center-inner,center+y,center+inner,.155f,white);
            Tri(center-inner,center-y,center+inner,.155f,white);
            Tri(center-y*.22f,center+x,center+y*.22f,.155f,white);
            Tri(center-y*.22f,center-x,center+y*.22f,.155f,white);
        }

        internal void Hang(Vector3 position,Vector3 outward)
        {
            age=0;
            origin=position;
            // Turn slightly toward the street so the crest can be read at a glancing angle.
            body.transform.SetPositionAndRotation(position,Quaternion.LookRotation(-outward,Vector3.up));
            body.SetActive(true);
        }

        internal void Sway(float dt)
        {
            age+=dt;
            float wave=Mathf.Sin(age*3.1f);
            body.transform.position=origin+Vector3.up*(.036f*wave);
            body.transform.localScale=Vector3.one*(1f+.028f*wave);
        }

        internal void Hide() => body.SetActive(false);

        public void Dispose()
        {
            if (body) Object.Destroy(body);
            Object.Destroy(enamel);
            Object.Destroy(paint);
        }
    }
}
