using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotgunNeko.Night
{
    // Keep the cat's short-lived dust, glints and impact streaks together in a
    // single world mesh. The depth buffer hides them behind buildings.
    internal sealed class MarketSparks : IDisposable
    {
        enum Shape { Trail, Glint, Puff, Hoop }
        struct Particle
        {
            public Vector3 origin, velocity;
            public float start, lifetime, size, fall;
            public Shape shape;
            public Color32 tint;
        }

        static readonly Color32 Amber = new(255,157,49,255);
        static readonly Color32 Lemon = new(255,224,74,255);
        static readonly Color32 Frost = new(251,255,222,255);
        static readonly Color32 Mint = new(79,247,201,255);
        static readonly Color32 Cloud = new(246,217,163,140);
        static readonly Color32 Blush = new(255,125,112,255);
        readonly Particle[] particles = new Particle[192];
        readonly List<Vector3> points = new(2048);
        readonly List<Color32> colors = new(2048);
        readonly List<int> faces = new(3072);
        readonly Mesh mesh;
        readonly MeshRenderer draw;
        readonly Material material;
        Matrix4x4 local;
        Vector3 right, up, eye;
        int count;
        float nextTrail;
        uint random = 0xAC8739u;

        public MarketSparks(Transform parent)
        {
            var holder = new GameObject("Footfall and action glints",typeof(MeshFilter),typeof(MeshRenderer));
            holder.transform.SetParent(parent,false);
            mesh = new Mesh { name = "Night market sparks" };
            mesh.MarkDynamic();
            holder.GetComponent<MeshFilter>().sharedMesh=mesh;
            draw=holder.GetComponent<MeshRenderer>();
            draw.enabled=false;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.receiveShadows=false;
            draw.lightProbeUsage=LightProbeUsage.Off;
            draw.reflectionProbeUsage=ReflectionProbeUsage.Off;
            var shader=Resources.Load<Shader>("Market Sparks");
            if (!shader) return;
            material=new Material(shader) { name="Market sparks" };
            draw.sharedMaterial=material;
        }

        internal void Clear()
        {
            count=0;
            nextTrail=0;
            if (draw) draw.enabled=false;
        }

        public void Dispose()
        {
            if (material) UnityEngine.Object.Destroy(material);
            if (mesh) UnityEngine.Object.Destroy(mesh);
            if (draw) UnityEngine.Object.Destroy(draw.gameObject);
        }

        float Unit()
        {
            // Presentation randomness never changes a level or reward seed.
            random ^= random<<13;
            random ^= random>>17;
            random ^= random<<5;
            return (random & 65535)/65535f;
        }

        void Add(Shape shape, Vector3 origin, Vector3 velocity, float size, float life, Color32 tint, float fall=0f)
        {
            if (count==particles.Length) return;
            particles[count++] = new Particle { shape=shape, origin=origin, velocity=velocity, size=size,
                start=Time.time, lifetime=life, tint=tint, fall=fall };
        }

        internal void Dust(Vector3 at, float strength)
        {
            int n = strength>.7f ? 10 : 6;
            for (int i=0;i<n;i++)
            {
                float a=i*(2f*Mathf.PI/n);
                Vector3 dir=new(Mathf.Cos(a),0,Mathf.Sin(a));
                Add(Shape.Puff,at+dir*.13f+Vector3.up*.032f,dir*(.55f+Unit()*1.6f)*strength+
                    Vector3.up*(.24f+Unit()*.4f),.075f+Unit()*.09f,.23f+Unit()*.15f,Cloud,.9f);
            }
        }

        internal void Ripple(Vector3 at, float radius)
        {
            for (int i=0; i<24; i++)
            {
                float angle=i*Mathf.PI/12;
                Vector3 dir=new(Mathf.Cos(angle),0,Mathf.Sin(angle));
                Add(i%4 == 0 ? Shape.Glint : Shape.Trail, at+dir*.18f, dir*((radius-.18f)/.27f),
                    .13f,.29f,i%2 == 0 ? Mint : Frost);
            }
        }

        internal void Firework(Vector3 at, float radius)
        {
            Add(Shape.Hoop,at,Vector3.zero,radius*.64f,.28f,Blush);
            for (int i=0; i<20; i++)
            {
                float angle=i*Mathf.PI/10f;
                Vector3 dir=new(Mathf.Cos(angle),0,Mathf.Sin(angle));
                Vector3 speed=dir*((radius-.12f)/.32f)+Vector3.up*(i%2==0 ? 2.4f : 4.6f);
                Add(i%4==0 ? Shape.Glint : Shape.Trail,at+dir*.12f,speed,
                    i%4==0 ? .32f : .19f,.34f,i%2==0 ? Blush : Frost,12f);
            }
        }

        internal void Fire(Vector3 muzzle, Vector3 direction, bool golden, bool enhanced)
        {
            float size=golden ? .25f : enhanced ? .16f : .115f;
            Add(Shape.Glint,muzzle,direction*1.7f,size,.09f,Frost);
            if (golden) Add(Shape.Hoop,muzzle,direction*6f,.44f,.17f,Lemon);
            for (int i=0;i<(golden ? 14 : 6);i++)
            {
                Vector3 spread = new(Unit()-.5f, Unit()-.45f, Unit()-.5f);
                Add(Shape.Trail,muzzle,(direction+spread*.97f)*(3f+Unit()*6f),size*.47f,
                    .08f+Unit()*.09f,i%2==0 ? Frost : golden ? Lemon : Amber,4f);
            }
        }

        internal void Hit(Vector3 at, bool fatal, bool kick=false, bool boss=false)
        {
            Color32 hot=kick ? Mint : boss ? Blush : Amber;
            float width=boss ? 1.5f : kick ? 1.25f : 1f;
            int pieces = fatal ? boss ? 36 : 18 : 7;
            if (fatal)
            {
                Add(Shape.Hoop,at,Vector3.zero,.86f*width,.22f,hot);
                Add(Shape.Glint,at,Vector3.zero,.49f*width,.12f,Frost);
            }
            for (int i=0;i<pieces;i++)
            {
                float a=(i+Unit()*.6f)*2f*Mathf.PI/pieces;
                Vector3 d=new(Mathf.Cos(a), Mathf.Sin(a)+.23f, Unit()-.5f);
                Vector3 velocity=Quaternion.Euler(0,Unit()*160f,0)*d*(2.4f+Unit()*3.7f)*width;
                Color32 c=i%3==0 ? Frost : i%2==0 ? Lemon : hot;
                Add(fatal && i%4==0 ? Shape.Glint : Shape.Trail,at+velocity*.035f,velocity,
                    (.08f+Unit()*.16f)*width,(fatal ? .22f : .12f)+.16f*Unit(),c,9f);
            }
        }

        internal void Burst(Vector3 at, bool golden=false, bool heal=false)
        {
            Color32 tint=golden ? Lemon : heal ? Blush : Mint;
            for (int i=0;i<10;i++)
            {
                float a=i*Mathf.PI*.2f;
                Vector3 d=new(Mathf.Cos(a),0,Mathf.Sin(a));
                Add(Shape.Glint,at+d*(.14f+.19f*Unit()),d*.7f+Vector3.up*(.85f+Unit()*1.5f),
                    .055f+Unit()*.065f,.34f+Unit()*.19f,i%3==0 ? Frost : tint,2.4f);
            }
        }

        internal void Trail(Vector3 at, Vector3 velocity, bool fast)
        {
            if (!fast || nextTrail>Time.time) return;
            nextTrail=Time.time+.025f;
            Vector3 spread=new(Unit()-.5f,Unit()-.5f,Unit()-.5f);
            Add(Shape.Trail,at+spread*.56f,-velocity*.12f,.065f,.17f,Unit()>.5f ? Mint : Frost);
        }

        internal void Render(Camera view)
        {
            if (!draw || !material) return;
            if (count==0) { if (draw.enabled) draw.enabled=false; return; }
            points.Clear(); colors.Clear(); faces.Clear();
            local=draw.transform.worldToLocalMatrix;
            right=view.transform.right;
            up=view.transform.up;
            eye=view.transform.position;
            float now=Time.time;
            for (int i=count-1;i>=0;i--)
            {
                ref Particle p=ref particles[i];
                float age=now-p.start;
                float t=age/p.lifetime;
                if (t>=1)
                {
                    particles[i]=particles[--count];
                    continue;
                }
                Vector3 pos=p.origin+p.velocity*age-Vector3.up*(p.fall*age*age*.5f);
                float size=p.size*(1f-t*t);
                Color32 tint=p.tint;
                tint.a=(byte)(tint.a*Mathf.Min(1f,(1f-t)*2.4f));
                switch (p.shape)
                {
                    case Shape.Trail:
                        Vector3 heading=(p.velocity-Vector3.up*(p.fall*age)).normalized;
                        Vector3 span=Vector3.Cross(heading,eye-pos).normalized*size*.14f;
                        Quad(pos+heading*size,pos+span,pos-heading*size,pos-span,tint);
                        break;
                    case Shape.Glint:
                        Diamond(pos,right*(size*.23f),up*size,tint);
                        Diamond(pos,right*(size*.84f),up*(size*.21f),tint);
                        break;
                    case Shape.Puff:
                        Diamond(pos,right*size,up*size*.58f,tint);
                        break;
                    case Shape.Hoop:
                        Hoop(pos,p.size*(.22f+.78f*(1-(1-t)*(1-t))),size*.055f,tint);
                        break;
                }
            }
            mesh.Clear();
            draw.enabled=points.Count>0;
            if (!draw.enabled) return;
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            mesh.SetTriangles(faces,0,true);
        }

        void Hoop(Vector3 pos, float radius, float width, Color32 color)
        {
            Vector3 previous=right;
            for(int i=1;i<=20;i++)
            {
                float a=i*Mathf.PI*.1f;
                Vector3 next=Mathf.Cos(a)*right+Mathf.Sin(a)*up;
                Quad(pos+previous*radius,pos+next*radius,pos+next*(radius-width),pos+previous*(radius-width),color);
                previous=next;
            }
        }

        void Diamond(Vector3 pos, Vector3 x, Vector3 y, Color32 color) =>
            Quad(pos+x,pos+y,pos-x,pos-y,color);

        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color32 color)
        {
            int start=points.Count;
            points.Add(local.MultiplyPoint3x4(a)); points.Add(local.MultiplyPoint3x4(b));
            points.Add(local.MultiplyPoint3x4(c)); points.Add(local.MultiplyPoint3x4(d));
            for (int i=0;i<4;i++) colors.Add(color);
            faces.Add(start); faces.Add(start+1); faces.Add(start+2);
            faces.Add(start); faces.Add(start+2); faces.Add(start+3);
        }
    }
}
