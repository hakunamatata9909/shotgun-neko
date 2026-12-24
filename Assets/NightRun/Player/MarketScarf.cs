using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night
{
    // One accessory mesh, skinned to the shoulder frame. Only its two tails
    // change shape. A pause or a return to the title never advances the cloth.
    internal sealed class MarketScarf : IDisposable
    {
        const int Around = 24, Section = 8, Steps = 11;
        const int FoldRings = 6, KnotRings = 6;
        const int TailBegin = Around * FoldRings + Section * KnotRings;
        const int Count = TailBegin + 2 * Section * Steps;
        readonly Transform frame, neck, chest, left, right;
        readonly MeshRenderer renderer;
        readonly Mesh cloth;
        readonly Material material;
        readonly Texture2D colours;
        readonly Vector3[] points = new Vector3[Count];
        readonly Vector3 knot = new(-.043f, .002f, -.119f);
        readonly Vector2[] flow = new Vector2[Steps];
        readonly float[] length = { 0, .11f, .22f, .33f, .44f, .55f, .66f, .75f, .825f, .91f, 1f };
        float phase;
        int current=-1;
        static readonly Color32[][] Fabric={
            new Color32[]{new(147,19,55,255),new(218,27,61,255),new(252,246,233,255)},
            new Color32[]{new(12,91,102,255),new(35,209,175,255),new(238,255,247,255)},
            new Color32[]{new(67,43,123,255),new(148,92,240,255),new(244,201,249,255)},
            new Color32[]{new(12,23,61,255),new(31,52,115,255),new(255,185,43,255)}
        };
        internal static Color32 Sample(int colour,int part) => Fabric[colour][part];
        internal void Dye(int colour)
        {
            if (current==colour || (uint)colour>=Fabric.Length) return;
            current=colour;
            var dye=Fabric[colour];
            colours.SetPixels32(new[]{dye[0],dye[1],dye[2],dye[0]});
            colours.Apply(false,false);
        }

        public MarketScarf(Transform root, Transform neck, Transform chest, Transform left, Transform right, Shader shader)
        {
            this.neck=neck; this.chest=chest; this.left=left; this.right=right;
            frame=new GameObject("Night market kerchief",typeof(MeshFilter),typeof(MeshRenderer)).transform;
            frame.SetParent(root,false);
            colours=new Texture2D(4,1,TextureFormat.RGB24,false)
            {
                name="Kerchief fabric", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Point
            };
            Dye(0);
            material=new Material(shader){name="Festival cotton",mainTexture=colours};
            material.SetFloat("_Fur",.48f);

            var uv=new Vector2[Count];
            var faces=new List<int>(Count*6);
            int index=0;
            void Ring(int steps, int swatch, bool connect)
            {
                for (int i=0;i<steps;i++)
                {
                    int a=index+i,b=index+(i+1)%steps;
                    uv[a]=new Vector2((swatch+.5f)*.25f,.5f);
                    if (!connect) continue;
                    faces.Add(a-steps); faces.Add(b-steps); faces.Add(a);
                    faces.Add(a); faces.Add(b-steps); faces.Add(b);
                }
                index+=steps;
            }
            void Collar(float y,float width,float depth,int colour)
            {
                for (int i=0;i<Around;i++)
                {
                    float a=i*(2f*Mathf.PI/Around), z=Mathf.Cos(a);
                    float front=Mathf.Max(0,z);
                    points[index+i]=new Vector3(Mathf.Sin(a)*width,y-.029f*front*front,z*depth);
                }
                Ring(Around,colour,index!=0);
            }
            Collar(-.034f,.104f,.071f,0);
            Collar(-.032f,.138f,.103f,0);
            Collar(-.021f,.151f,.115f,1);
            Collar(.003f,.154f,.120f,1);
            Collar(.025f,.145f,.113f,1);
            Collar(.032f,.100f,.072f,0);
            for (int k=0;k<KnotRings;k++)
            {
                float tilt=(k/(KnotRings-1f)-.5f)*Mathf.PI;
                float size=Mathf.Cos(tilt);
                for (int i=0;i<Section;i++)
                {
                    float a=i*(Mathf.PI*2f/Section);
                    points[index+i]=knot+new Vector3(.048f*size*Mathf.Sin(a),.042f*Mathf.Sin(tilt),.038f*size*Mathf.Cos(a));
                }
                Ring(Section,k<=1 ? 0 : 1,k>0);
            }
            for(int tail=0;tail<2;tail++)
                for(int j=0;j<Steps;j++) Ring(Section,j==8 ? 2 : 1,j>0);

            cloth=new Mesh{name="Two scarf tails"};
            cloth.MarkDynamic();
            cloth.vertices=points;
            cloth.uv=uv;
            cloth.SetTriangles(faces,0,false);
            cloth.bounds=new Bounds(new Vector3(-.04f,0f,-.155f),new Vector3(.68f,.69f,.69f));
            frame.GetComponent<MeshFilter>().sharedMesh=cloth;
            renderer=frame.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            Reset();
        }

        public void Hide(bool close) => renderer.forceRenderingOff=close;

        public void Reset()
        {
            phase=0f;
            Array.Clear(flow,0,Steps);
        }

        public void Pose(float seconds,Vector3 velocity,float turnRate,bool reeling,float land)
        {
            Vector3 up=(neck.position-chest.position).normalized;
            Vector3 front=Vector3.Cross(right.position-left.position,up);
            if (front.sqrMagnitude<.0001f) return;
            frame.SetPositionAndRotation(neck.position,Quaternion.LookRotation(front,up));
            if (seconds>0f)
            {
                Vector3 local=frame.InverseTransformDirection(velocity);
                float wind=Mathf.Clamp01(new Vector2(local.x,local.z).magnitude/8.8f);
                float lift=Mathf.Clamp(wind*.82f-Mathf.Clamp(local.y*.055f,-.65f,.40f)+land*.48f+
                    (reeling ? .32f : 0),-.14f,1.42f);
                float bend=Mathf.Clamp(local.x*-.16f+turnRate*.0014f,-.88f,.89f);
                // A short response delay near the tip gives the turn a visible arc.
                var target=new Vector2(bend,lift);
                float dt=Mathf.Min(.08f,seconds);
                phase+=dt*(4.8f+wind*6.9f);
                if(phase>Mathf.PI*2) phase-=Mathf.PI*2;
                for(int i=0;i<Steps;i++)
                    flow[i]=Vector2.Lerp(flow[i],target,1f-Mathf.Exp(-dt*Mathf.Lerp(27f,7.8f,length[i])));
            }
            Tail(0);
            Tail(1);
            cloth.SetVertices(points);
            cloth.RecalculateNormals(MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers);
        }

        void Tail(int number)
        {
            int start=TailBegin+Section*Steps*number;
            bool longEnd=number==0;
            Vector3 center=knot;
            for(int j=0;j<Steps;j++)
            {
                float fraction=length[j], bend=flow[j].x, lift=flow[j].y;
                float ripple=Mathf.Sin(phase-fraction*4f+number*1.6f);
                float curve=fraction*.45f;
                Vector3 along=new Vector3(
                    (longEnd ? -.53f : .52f)+bend*(.30f+curve)+ripple*.15f*fraction,
                    -.83f+lift+(longEnd ? .08f : -.16f)+ripple*fraction*(.17f+.19f*lift),
                    -.67f+curve-.58f*lift).normalized;
                if(j>0)center+=along*((fraction-length[j-1])*(longEnd ? .284f : .172f));
                var side=Vector3.ProjectOnPlane(new Vector3(1f,(longEnd ? -.45f : .55f)+ripple*.56f,.2f),along).normalized;
                var face=Vector3.Cross(side,along);
                float width=(longEnd ? .049f : .037f)*Mathf.Lerp(.61f,1f,Mathf.Clamp01(3*fraction));
                for(int i=0;i<Section;i++)
                {
                    float a=i*(Mathf.PI*2f/Section);
                    float across=Mathf.Sin(a);
                    float cut=j==Steps-1 ? .022f*Mathf.Abs(across) : 0f;
                    points[start+j*Section+i]=center+side*(width*across)+face*(.007f*Mathf.Cos(a))+along*cut;
                }
            }
        }

        public void Dispose()
        {
            Object.Destroy(cloth);
            Object.Destroy(material);
            Object.Destroy(colours);
        }
    }
}
