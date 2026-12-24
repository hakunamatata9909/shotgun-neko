using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotgunNeko.World
{
    // Visual set dressing for the generated city. No colliders, target IDs or new
    // navigation rules. The entire block shares one material per district.
    internal sealed partial class MarketScenery : MonoBehaviour
    {
        static readonly Vector3 up = Vector3.up;
        static readonly Color32 Ink = new(34,48,69,0);
        static readonly Color32 Metal = new(82,98,120,0);
        static readonly Color32 Pale = new(218,231,238,0);
        static readonly Color32 Paper = new(255,246,247,241);
        static readonly Color32 Red = new(239,69,86,225);
        static readonly Color32[] Trim =
        {
            new(32,127,161,0), new(203,57,70,0), new(41,142,144,0), new(61,129,96,0),
            new(211,79,127,0), new(124,71,57,0), new(61,92,168,0), new(127,76,180,0)
        };
        // These paired shops at the first intersection make each district recognizable
        // immediately. The rest of the route mixes the eight shop fronts by city seed.
        static readonly int[] LeftCorner = { 0, 2, 6, 7, 3 };
        static readonly int[] RightCorner = { 1, 4, 7, 5, 0 };
        static readonly Color32[] Glass =
        {
            new(255,223,214,161), new(182,223,247,150), new(255,196,183,184), new(174,207,235,165), new(229,222,254,169)
        };

        readonly List<Mesh> blocks=new();
        List<Vector3> vertices, normals;
        List<Vector4> uv;
        List<Color32> colors;
        List<int> indices;
        Material trim, stone;
        Matrix4x4 local;
        int stage, facadeNumber;
        System.Random random;
        float sway;
        Vector3 lampPivot;
        const int SafeVertices = 50000;
        int roll => random.Next(100);

        internal void Begin(int district,int seed,MeshRenderer ground)
        {
            stage=Mathf.Clamp(district,1,5);
            random=new System.Random(unchecked(seed*397 ^ 0x457));
            local=transform.worldToLocalMatrix;
            if (ground && ground.sharedMaterial)
            {
                var pavement=Resources.Load<Texture2D>("Daybreak/Market Stone");
                if (pavement)
                {
                    stone=new Material(ground.sharedMaterial) { name="Slate pavement" };
                    Vector3 size=ground.transform.lossyScale;
                    stone.SetTexture("_BaseMap",pavement);
                    stone.SetTextureScale("_BaseMap",new Vector2(size.x/2.25f,size.z/2.25f));
                    stone.SetColor("_BaseColor",Color.white);
                    stone.SetFloat("_Smoothness",.085f);
                    ground.sharedMaterial=stone;
                }
            }
            var shader=Resources.Load<Shader>("Market Trim");
            if (!shader) return;
            trim=new Material(shader) { name="District storefronts" };
            trim.SetTexture("_BaseMap",Resources.Load<Texture2D>("Daybreak/Market Stalls"));
            trim.SetTexture("_SideStreet",Resources.Load<Texture2D>("Daybreak/Side Street"));
            var murals=Resources.Load<Texture2D>("Daybreak/Shop Symbols");
            hasArt=murals;
            if(hasArt) trim.SetTexture("_Murals",murals);
            // The light tint is independent of the base colour textures.
            trim.SetColor("_Window",stage==3 ? new Color(.89f,.95f,1f) : Color.white);
            trim.SetColor("_Lamp",new Color(1,.985f,.985f));
            trim.SetColor("_SkyFill",stage is 3 or 4 ? new Color(.54f,.62f,.78f) : new Color(.70f,.76f,.88f));
            vertices=new List<Vector3>(32000);
            normals=new List<Vector3>(32000);
            uv=new List<Vector4>(32000);
            colors=new List<Color32>(32000);
            indices=new List<int>(48000);
        }

        internal void Dress(Transform building, Vector3 playerSpawn)
        {
            if (!trim) return;
            // Work from the largest actual ground-floor wall, not total prefab bounds.
            // Insets, penthouses, balconies and uneven roofs have different extents.
            Bounds wall=default;
            float ground=playerSpawn.y-.05f;
            float high=ground;
            foreach (var box in building.GetComponentsInChildren<BoxCollider>())
            {
                if (box.isTrigger || !box.enabled) continue;
                var b=box.bounds;
                high=Mathf.Max(high,b.max.y);
                if (b.min.y>ground+.18f || b.size.y<1.1f || b.size.z*b.size.x<=wall.size.z*wall.size.x) continue;
                wall=b;
            }
            if(wall.size.z<1.6f || wall.size.x<1.3f) return;
            bool onLeft=wall.center.x<playerSpawn.x;
            bool opening=Mathf.Abs(wall.center.x-playerSpawn.x)<8f && wall.center.z-playerSpawn.z<9f;
            Vector3 face=opening ? onLeft ? Vector3.right : Vector3.left : -building.forward;
            Vector3 axis=Vector3.Cross(face,up).normalized;
            Vector3 floor=new Vector3(wall.center.x,ground,wall.center.z)+face*wall.extents.x;
            float width=wall.size.z;
            int store = opening ? (onLeft ? LeftCorner[stage-1] : RightCorner[stage-1]) :
                (facadeNumber * 3 + stage + random.Next(3)) % Trim.Length;
            Spread(floor+up*.016f,axis*width*.85f,face*1.48f,new Color32(7,14,37,166));
            if (opening || roll<54)
            {
                float height=Mathf.Min(2.61f, Mathf.Max(wall.size.y,Mathf.Min(1.9f,high-ground))-.04f);
                float span=Mathf.Min(width-.12f, height*1.56f);
                Storefront(floor,face,axis,span,height,store);
            }
            else if (wall.size.y>1.7f)
            {
                var pole=floor+axis*(width*.40f)+face*.085f;
                Beam(pole,pole+up*(wall.size.y-.1f),.05f,Metal);
                if (roll<64) Lamp(pole+up*(wall.size.y-.42f)+face*.18f,.13f,roll,stage%2==0);
            }
            Curb(floor,axis,face,width);
            WallDetail(wall,floor,face,axis,opening);
            if (facadeNumber%3==1) Drain(floor+face*.92f+up*.014f,axis,face);
            var surfaces=building.GetComponentsInChildren<MeshRenderer>();
            HangPoster(wall,face,opening,store,surfaces);
            Windows(building,ground,surfaces);
            facadeNumber++;
            if (vertices.Count>SafeVertices) Flush();
        }

        void Storefront(Vector3 floor,Vector3 face,Vector3 right,float span,float height,int kind)
        {
            Vector3 basePoint=floor+face*.043f+up*.018f;
            Spread(floor+face*.35f+up*.024f,right*(span*.77f),face*2f,
                kind is 0 or 2 or 6 or 7 ? new Color32(103,193,251,36) : new Color32(252,137,145,34));
            Vector3 side=right*(span*.5f);
            float u=(kind%2)*.5f, v=kind%4<2 ? .5f : 0f;
            Quad(basePoint-side,basePoint-side+up*height,basePoint+side+up*height,basePoint+side,
                new Color32(255,255,255,89),kind < 4 ? 1 : 3, new Rect(u+.004f,v+.004f,.492f,.492f));
            var cornice=basePoint+up*height;
            Beam(cornice-side,cornice+side,.052f,Ink);
            Beam(basePoint-side,cornice-side,.042f,Ink);
            Beam(basePoint+side,cornice+side,.042f,Ink);
            Beam(basePoint-side,basePoint+side,.041f,Metal);
            // Canvas valance above the lettering, open on both sides.
            int stripes=Mathf.Clamp(Mathf.RoundToInt(span/.36f),5,14);
            Vector3 top=cornice+up*.06f-side, lip=top+face*.43f-up*.11f;
            Vector3 step=side*(2f/stripes);
            for(int i=0;i<stripes;i++)
            {
                Color32 color=i%2==0 ? Trim[kind] : Pale;
                Vector3 a=top+step*i, b=lip+step*i;
                Quad(b,a,a+step,b+step,color);
                Quad(b-up*.077f,b,b+step,b+step-up*.077f,color);
            }
            if (height>1.68f)
            {
                var end=cornice+face*.27f+right*(span*.5f+.13f);
                Beam(end-face*.28f,end,.026f,Ink);
                Lamp(end-up*.30f,.163f,roll,false);
            }
        }

        void Windows(Transform building,float ground,MeshRenderer[] surfaces)
        {
            foreach(var panel in surfaces)
            {
                if (!panel.name.StartsWith("Window",System.StringComparison.Ordinal) || roll>55) continue;
                var bounds=panel.bounds;
                if (bounds.min.y<ground+1.85f || bounds.size.y<.38f) continue;
                Vector3 face=bounds.size.x>bounds.size.z ?
                    (bounds.center.z<building.position.z ? Vector3.back : Vector3.forward) :
                    (bounds.center.x<building.position.x ? Vector3.left : Vector3.right);
                Vector3 side=Vector3.Cross(face,up).normalized;
                float half=Mathf.Max(bounds.size.x,bounds.size.z)*.39f;
                Vector3 high=up*bounds.size.y*.37f;
                Vector3 center=bounds.center+face*(.017f+Mathf.Min(bounds.extents.x,bounds.extents.z));
                var lit=Glass[(stage-1+random.Next(2))%Glass.Length];
                lit.r=(byte)(lit.r*.83f);
                lit.g=(byte)(lit.g*.83f);
                lit.b=(byte)(lit.b*.83f);
                Vector3 edge=side*half;
                Quad(center-edge-high,center-edge+high,center+edge+high,center+edge-high,Ink);
                for (int j=0;j<2;j++)
                {
                    Vector3 pane=center+edge*(j==0 ? -.5f : .5f)+face*.009f;
                    Vector3 h=high*.88f, w=edge*.427f;
                    bool shut=j==1 && roll<37;
                    Quad(pane-w-h,pane-w+h,pane+w+h,pane+w-h,shut ? Metal : lit);
                    if(!shut)
                    {
                        var middle=pane+h*.43f+face*.011f;
                        Quad(middle-w,middle-w+up*.035f,middle+w+up*.035f,middle+w,Metal);
                    }
                }
            }
        }

        void Curb(Vector3 center, Vector3 along, Vector3 outward, float width)
        {
            int count=Mathf.Max(2,Mathf.RoundToInt(width/.67f));
            Vector3 step=along*(width/count);
            for (int i=0;i<count;i++)
            {
                Vector3 a=center-along*(width*.5f)+step*i+up*.012f;
                Vector3 b=a+outward*.36f;
                byte l=(byte)random.Next(88,116);
                var color = new Color32(l,(byte)(l+9),(byte)(l+21),0);
                Quad(a,b,b+step*.978f,a+step*.978f,color);
            }
            Vector3 left=center-along*(width*.5f)+outward*.425f+up*.015f;
            Quad(left,left+outward*.036f,left+outward*.036f+along*width,left+along*width,new Color32(136,154,173,0));
        }

        void Drain(Vector3 center, Vector3 right, Vector3 face)
        {
            Vector3 u=right*.31f, v=face*.18f;
            Quad(center-u-v,center-u+v,center+u+v,center+u-v,Ink);
            for(int i=0;i<7;i++)
            {
                Vector3 c=center+u*((i-3)/3.4f)+up*.005f;
                Quad(c-v,c+v,c+v+right*.032f,c-v+right*.032f,Metal);
            }
        }

        internal void Across(Vector3 node, float streetWidth, float pitch, bool opening)
        {
            if (!trim) return;
            float y=opening ? 4.25f : 3.95f+roll*.014f;
            float half=streetWidth*.50f+.27f;
            Vector3 middle=node+Vector3.forward*(pitch*.66f);
            Vector3 left=middle-Vector3.right*half, right=middle+Vector3.right*half;
            Vector3 a=left+up*y, b=right+up*(y+.29f)+Vector3.forward*.58f;
            // Thin masts are on the property line. Leave the walkable avenue clear.
            Beam(left,a+up*.36f,.045f,Metal);
            Beam(right,b+up*.36f,.045f,Metal);
            Vector3 last=a;
            int lamps=opening ? 5 : stage==4 ? 2 : 4;
            int pieces=(lamps+1)*2;
            for(int i=1;i<=pieces;i++)
            {
                float t=(float)i/pieces;
                Vector3 next=Vector3.Lerp(a,b,t)-up*(4f*t*(1f-t)*.512f);
                sway=-1f;
                Beam(last,next,.016f,Ink);
                Beam(last+up*.22f+Vector3.forward*.035f,next+up*.22f+Vector3.forward*.035f,.011f,Ink);
                sway=0f;
                if (i%2==0 && i<pieces)
                    Lamp(next-up*.287f,.165f,i+t*17f,stage==2 || stage==4);
                last=next;
            }
            if(vertices.Count>SafeVertices) Flush();
        }

        void Lamp(Vector3 center,float r,float phase,bool turquoise)
        {
            lampPivot=center;
            sway=1f+phase;
            var accent=turquoise ? new Color32(57,208,209,215) : Red;
            var end=new Color32(45,42,63,7);
            washes.Add(new Wash { middle=center, phase=sway, halo=.66f,
                tint=turquoise ? new Color32(85,236,255,97) : new Color32(255,119,120,101) });
            var foot=new Vector3(center.x,transform.position.y+.025f,center.z);
            Spread(foot,Vector3.right*1.3f,Vector3.forward*1.8f,
                turquoise ? new Color32(95,215,253,17) : new Color32(255,128,130,18));
            Vector3 p=center+up*(r*1.35f);
            Beam(p,p+up*.09f,.011f,Ink);
            const int sides=8;
            Vector3 previous=Vector3.right*r;
            for(int k=1;k<=sides;k++)
            {
                float angle=k*Mathf.PI*2/sides;
                Vector3 next=(Vector3.right*Mathf.Cos(angle)+Vector3.forward*Mathf.Sin(angle))*r;
                Band(-1.3f,-1.06f,.43f,.43f,end,previous,next);
                Band(-1.06f,-.64f,.51f,.92f,accent,previous,next);
                var panel=k%4 is 2 or 3 ? Paper : accent;
                Band(-.64f,-.07f,.92f,1f,panel,previous,next);
                Band(-.07f,.01f,1f,1f,accent,previous,next);
                Band(.01f,.64f,1f,.92f,panel,previous,next);
                Band(.64f,1.06f,.92f,.51f,accent,previous,next);
                Band(1.06f,1.3f,.43f,.43f,end,previous,next);
                previous=next;
            }
            sway=0f;
            void Band(float low, float high, float nearRadius,float farRadius, Color32 hue,Vector3 a,Vector3 b)
            {
                Vector3 bottom=center+up*(low*r), top=center+up*(high*r);
                Quad(bottom+a*nearRadius,top+a*farRadius,top+b*farRadius,bottom+b*nearRadius,hue,2);
            }
        }

        void Beam(Vector3 start,Vector3 end,float radius,Color32 tint)
        {
            Vector3 along=(end-start).normalized;
            Vector3 side=Vector3.Cross(along,Mathf.Abs(along.y)>.9f ? Vector3.forward : up).normalized*radius;
            Vector3 rise=Vector3.Cross(along,side);
            Quad(start-side,start+side,end+side,end-side,tint);
            Quad(start-rise,start+rise,end+rise,end-rise,tint);
        }

        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color32 tint,float mode=0,Rect tile=default)
        {
            int first=vertices.Count;
            Vector3 normal=Vector3.Cross(b-a,c-a).normalized;
            if (normal.y<-.8f) normal=-normal;
            vertices.Add(local.MultiplyPoint3x4(a)); vertices.Add(local.MultiplyPoint3x4(b));
            vertices.Add(local.MultiplyPoint3x4(c)); vertices.Add(local.MultiplyPoint3x4(d));
            if (sway > 0f)
            {
                // The animated paper lanterns have no image map. Send each corner's
                // offset so every panel retracts around the same point near the camera.
                LampCorner(a); LampCorner(b); LampCorner(c); LampCorner(d);
            }
            else
            {
                uv.Add(new Vector4(tile.xMin,tile.yMin,mode,sway)); uv.Add(new Vector4(tile.xMin,tile.yMax,mode,sway));
                uv.Add(new Vector4(tile.xMax,tile.yMax,mode,sway)); uv.Add(new Vector4(tile.xMax,tile.yMin,mode,sway));
            }
            for (int i=0;i<4;i++) { normals.Add(normal); colors.Add(tint); }
            indices.Add(first); indices.Add(first+1); indices.Add(first+2);
            indices.Add(first); indices.Add(first+2); indices.Add(first+3);
        }

        void LampCorner(Vector3 world)
        {
            Vector3 offset=world-lampPivot;
            uv.Add(new Vector4(offset.x,offset.y,offset.z,sway));
        }

        void Flush()
        {
            if(vertices==null || vertices.Count==0) return;
            var mesh = new Mesh { name="Market quarter "+blocks.Count };
            mesh.SetVertices(vertices); mesh.SetColors(colors);
            mesh.SetNormals(normals); mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0,true);
            mesh.UploadMeshData(true);
            blocks.Add(mesh);
            var holder = new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
            holder.transform.SetParent(transform,false);
            holder.GetComponent<MeshFilter>().sharedMesh=mesh;
            var draw=holder.GetComponent<MeshRenderer>();
            draw.sharedMaterial=trim;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.lightProbeUsage=LightProbeUsage.Off;
            draw.reflectionProbeUsage=ReflectionProbeUsage.Off;
            vertices.Clear(); normals.Clear(); colors.Clear(); indices.Clear(); uv.Clear();
        }

        internal void Finish()
        {
            Flush();
            PaintLight();
            vertices=normals=null;
            indices=null; colors=null; uv=null; random=null;
        }

        void OnDestroy()
        {
            foreach (var mesh in blocks) if(mesh) Destroy(mesh);
            if (stone) Destroy(stone);
            if (facade) Destroy(facade);
            if (trim) Destroy(trim);
            if (glow) Destroy(glow);
        }
    }
}
