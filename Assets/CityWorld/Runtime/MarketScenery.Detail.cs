using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotgunNeko.World
{
    internal sealed partial class MarketScenery
    {
        struct Wash
        {
            public Vector3 middle, u, v;
            public Color32 tint;
            public float halo, phase;
        }
        readonly List<Wash> washes=new(512);
        Material glow;

        void Spread(Vector3 at, Vector3 width, Vector3 length, Color32 tint)
        {
            washes.Add(new Wash { middle=at, u=width, v=length, tint=tint });
        }

        void WallDetail(Bounds baseWall, Vector3 center, Vector3 face, Vector3 side, bool first)
        {
            // A few tall downpipes and small wall vents on the otherwise flat
            // side returns. They sit against the facade, outside the route.
            float high=baseWall.size.y;
            Vector3 edge=center+side*(baseWall.extents.z-.18f)+face*.092f;
            if (roll<61 || first)
            {
                Beam(edge,edge+up*high,.053f,Metal);
                Beam(edge+face*.036f,edge+face*.036f+up*high,.017f,Pale);
                for(float h=.34f;h<high;h+=1.13f)
                    Beam(edge+up*h,edge+up*(h+.055f),.080f,Ink);
            }

            Vector3 outward=Vector3.back, along=Vector3.right;
            float width=baseWall.size.x;
            if (width<1.6f || high<1.24f) return;
            Vector3 wall=new(baseWall.center.x,baseWall.min.y,baseWall.min.z);
            Spread(wall+up*.016f,along*width*.87f,outward*1.18f,new Color32(6,13,31,133));
            if (!first && roll>36) return;
            float y=Mathf.Min(high*.74f,1.66f);
            var mount=wall+face*(width*.5f-.75f)+up*y+outward*.105f;
            var shadow=mount-outward*.058f;
            Spread(shadow,along*.92f,up*.52f,new Color32(15,18,47,133));

            float half=.405f;
            Vector3 left=mount-along*half;
            Vector3 hMid=up*.23f;
            Quad(left-hMid,left+hMid,left+hMid+along*.81f,left-hMid+along*.81f,
                new Color32(168,180,188,0));
            Beam(left+hMid,left+hMid+along*.81f,.027f,Pale);
            Beam(left-hMid,left-hMid+along*.81f,.025f,Ink);
            for(int row=0;row<6;row++)
            {
                var start=left+outward*.017f+up*(row*.05f-.127f)+along*.47f;
                Quad(start,start+up*.026f,start+up*.026f+along*.262f,start+along*.262f,Metal);
            }
            Vector3 fan=left+along*.235f+outward*.018f;
            var ring=along*.176f;
            for(int i=1;i<=12;i++)
            {
                float a=i*Mathf.PI/6f;
                var next=(along*Mathf.Cos(a)+up*Mathf.Sin(a))*.176f;
                Quad(fan,fan+ring,fan+next,fan,i%3==0 ? Metal : Ink);
                ring=next;
            }
            Vector3 line=mount+along*.22f-up*.22f;
            Beam(line,line-up*.178f,.027f,Metal);
            Beam(line-up*.178f,line-up*.178f+face*.573f,.027f,Metal);
            if (first)
            {
                // Narrow drain line along the side wall, with a clamp above the ground.
                Vector3 pipe=wall+face*(width*.5f-.105f)+outward*.057f;
                Beam(pipe,pipe+up*high,.052f,Metal);
                Beam(pipe+up*.18f,pipe+up*.26f,.084f,Ink);
            }
        }

        void PaintLight()
        {
            var shader=Resources.Load<Shader>("Market Light Pools");
            if(!shader || washes.Count==0) return;
            glow=new Material(shader) { name="Lantern light and contact softening" };
            int size=washes.Count*4;
            var pts=new Vector3[size];
            var map=new List<Vector4>(size);
            var tint=new Color32[size];
            var triangles=new int[washes.Count*6];
            for(int i=0;i<washes.Count;i++)
            {
                var p=washes[i];
                int v=i*4,j=i*6;
                for(int k=0;k<4;k++)
                {
                    float x=k<2 ? -1f : 1f;
                    float y=k==0 || k==3 ? -1f : 1f;
                    pts[v+k]=local.MultiplyPoint3x4(p.middle+p.u*x+p.v*y);
                    tint[v+k]=p.tint;
                    map.Add(new Vector4(x,y,p.halo,p.phase));
                }
                triangles[j]=v; triangles[j+1]=v+1; triangles[j+2]=v+2;
                triangles[j+3]=v; triangles[j+4]=v+2; triangles[j+5]=v+3;
            }
            Mesh mesh=new Mesh { name="Lantern pools" };
            mesh.vertices=pts;
            mesh.SetUVs(0,map);
            mesh.colors32=tint;
            mesh.triangles=triangles;
            mesh.UploadMeshData(true);
            blocks.Add(mesh);
            var holder=new GameObject("Light spills",typeof(MeshFilter),typeof(MeshRenderer));
            holder.transform.SetParent(transform,false);
            holder.GetComponent<MeshFilter>().sharedMesh=mesh;
            var draw=holder.GetComponent<MeshRenderer>();
            draw.sharedMaterial=glow;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.lightProbeUsage=LightProbeUsage.Off;
            draw.reflectionProbeUsage=ReflectionProbeUsage.Off;
            washes.Clear();
        }
    }
}
