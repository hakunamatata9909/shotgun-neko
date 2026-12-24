using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ShotgunNeko.Night.Editor
{
    internal sealed class MachineShapes
    {
        internal sealed class Part
        {
            public string name;
            public Mesh mesh;
            public Vector3 position, scale;
            public Quaternion rotation;
            public int group;
            public Matrix4x4 Matrix => Matrix4x4.TRS(position, rotation, scale);
        }

        internal const string Source = "Assets/MapAssets/Enemies";
        internal readonly List<Part> parts = new List<Part>(48);
        internal readonly Vector3[] pivots = new Vector3[3];
        internal readonly string[] jointNames = { "Chassis", "Left assembly", "Right assembly" };
        internal MachineTuning tuning;
        internal Vector3 center, size, anchor;

        internal static MachineShapes For(int i)
        {
            var s = new MachineShapes();
            s.tuning.kind = (MachineKind)i;
            switch (s.tuning.kind)
            {
                case MachineKind.Patrol:
                    s.Tune("순찰 드론",4,1,1.55f,1.00f,3.2f,.52f,2.8f,.71f,.55f,.85f,.93f);
                    s.Patrol(); break;
                case MachineKind.Post:
                    s.Tune("우편 글라이더",3,1,2.05f,1.55f,2.8f,.32f,3.35f,.72f,.58f,.9f,1.12f);
                    s.Post(); break;
                case MachineKind.Sweeper:
                    s.Tune("노면 청소기",6,1,1.72f,0,3.5f,.98f,2.1f,.72f,.68f,.92f,1.08f);
                    s.Sweeper(); break;
                case MachineKind.Vent:
                    s.Tune("덕트 환풍기",5,1,1.23f,.7f,4.1f,.72f,2.65f,.92f,.65f,.74f,1.42f);
                    s.Vent(); break;
                case MachineKind.Mender:
                    s.Tune("간판 수리기",4,1,1.78f,.26f,2.6f,.26f,2.00f,.78f,.62f,.9f,.97f);
                    s.Mender(); break;
                case MachineKind.Signal:
                    s.Tune("신호등 감시기",5,1,1.66f,0,2.7f,.05f,2.35f,.88f,.47f,.92f,1.28f);
                    s.Signal(); break;
                case MachineKind.Mule:
                    s.Tune("상자 운반기",7,2,1.50f,0,2.3f,.12f,2.65f,.95f,.8f,1.1f,1.06f);
                    s.Mule(); break;
                case MachineKind.Reel:
                    s.Tune("케이블 릴",4,1,2.12f,0,5.7f,.39f,2.95f,.68f,.55f,.95f,1.04f);
                    s.Reel(); break;
                case MachineKind.Beacon:
                    s.Tune("경보 비콘",3,1,1.80f,1.02f,3.3f,.55f,2.55f,.86f,.53f,.9f,1.45f);
                    s.Beacon(); break;
                case MachineKind.Shutter:
                    s.Tune("셔터 정비기",6,2,1.57f,0,3.9f,.15f,2.1f,.96f,.59f,.9f,1.03f);
                    s.Shutter(); break;
                default:
                    s.Tune("골목 압축 보스",28,2,1.32f,0,1.7f,.04f,2.9f,1.15f,.82f,1.15f,1.96f);
                    s.FromLegacy(true); break;
            }
            return s;
        }

        void Tune(string label,int hp,int damage,float speed,float hover,float stride,float sway,float range,float warning,float act,float recover,float radius)
        {
            tuning.displayName=label; tuning.health=hp; tuning.damage=damage; tuning.speed=speed; tuning.hover=hover;
            tuning.stride=stride; tuning.sway=sway; tuning.attackRange=range; tuning.warning=warning;
            tuning.action=act; tuning.recovery=recover; tuning.contactRadius=radius;
        }

        void Hull(Vector3 bodyCenter, Vector3 extents, Vector3 ropePoint)
        { center=bodyCenter; size=extents; anchor=ropePoint; }
        void Joint(int group,string name,float x,float y,float z)
        { jointNames[group]=name; pivots[group]=new Vector3(x,y,z); }
        void Box(string name,string tile,float x,float y,float z,float w,float h,float d,int g=0,float rx=0,float ry=0,float rz=0)
        { Primitive(name,"Cube "+tile,x,y,z,w,h,d,g,rx,ry,rz); }
        void Drum(string name,string tile,float x,float y,float z,float w,float h,float d,int g=0,float rx=0,float ry=0,float rz=0)
        { Primitive(name,"Cylinder "+tile,x,y,z,w,h*.5f,d,g,rx,ry,rz); }
        void Primitive(string name,string mesh,float x,float y,float z,float w,float h,float d,int g,float rx,float ry,float rz)
        {
            var source=AssetDatabase.LoadAssetAtPath<Mesh>(Source+"/Shared/Primitives/"+mesh+".asset");
            if (!source) throw new System.InvalidOperationException("Missing machine palette shape "+mesh);
            parts.Add(new Part {name=name,mesh=source,position=new Vector3(x,y,z),scale=new Vector3(w,h,d),group=g,rotation=Quaternion.Euler(rx,ry,rz)});
        }
        void Lens(float x,float y,float z,float w,float h,int group=0)
        {
            Box("Optic seal","Dark",x,y,z,w*1.18f,h*1.38f,.09f,group);
            Box("Ruby glass","RedLamp",x,y,z+.052f,w,h,.04f,group);
            Box("Eye shade","Ivory",x,y+h*.77f,z+.045f,w*1.15f,.044f,.16f,group);
        }
        void WheelPair(float x,float y,float z,float diameter,int group=0)
        {
            foreach(int side in new[]{-1,1})
            {
                Drum("Tyre","Tyre",side*x,y,z,diameter,.17f,diameter,group,0,0,90);
                Drum("Wheel hub","Iron",side*(x+.085f),y,z,diameter*.56f,.035f,diameter*.56f,group,0,0,90);
            }
        }
        void FromLegacy(bool boss)
        {
            var original=AssetDatabase.LoadAssetAtPath<GameObject>(Source+(boss?"/Alley Compactor Boss.prefab":"/Alley Patrol Drone.prefab"));
            Vector3 lift=boss?Vector3.zero:Vector3.up*.23f;
            if(boss)
            {
                Joint(1,"Pressure lid",0,1.94f,0); Joint(2,"Front rollers",0,.228f,.675f);
                Hull(new Vector3(0,1.0f,0),new Vector3(1.90f,1.91f,1.9f),new Vector3(0,1.61f,.09f));
            }
            else
            {
                Joint(1,"Left impeller",-.587f,.314f,-.066f); Joint(2,"Right impeller",.587f,.314f,-.066f);
                Hull(new Vector3(0,.25f,0),new Vector3(1.57f,.43f,.64f),new Vector3(0,.53f,-.051f));
            }
            foreach(var mf in original.GetComponentsInChildren<MeshFilter>())
            {
                Transform tr=mf.transform;
                var matrix=original.transform.worldToLocalMatrix*tr.localToWorldMatrix;
                int group=0;
                if (boss)
                {
                    string lower=tr.name.ToLowerInvariant();
                    if (lower.Contains("lid")||lower.StartsWith("lifting cleat")) group=1;
                    if (lower.Contains("front")&&(lower.Contains("roller")||lower.Contains(" hub"))) group=2;
                }
                else
                {
                    for(var p=tr.parent;p!=null;p=p.parent)
                    {
                        if(p.name=="Rotor Left") group=1;
                        if(p.name=="Rotor Right") group=2;
                    }
                }
                parts.Add(new Part{name=tr.name,group=group,mesh=mf.sharedMesh,position=(Vector3)matrix.GetColumn(3)+lift,
                    rotation=matrix.rotation,scale=matrix.lossyScale});
            }
        }

        void Patrol()
        {
            // Keep the two motor axes, body collider and hook socket identical
            // to the original patrol. Only the three baked meshes change.
            Joint(1,"Left impeller",-.587f,.314f,-.066f);
            Joint(2,"Right impeller",.587f,.314f,-.066f);
            Hull(new Vector3(0,.25f,0),new Vector3(1.57f,.43f,.64f),new Vector3(0,.53f,-.051f));

            Box("Hull","Teal",0,.258f,-.018f,.564f,.322f,.478f);
            Box("Power pack","Dark",0,.25f,-.263f,.393f,.185f,.099f);
            Box("Armour brow","Dark",0,.424f,-.018f,.483f,.065f,.493f);
            Box("Top flash","Ivory",0,.457f,.029f,.406f,.027f,.336f);
            Box("Chin","Dark",0,.091f,.039f,.455f,.072f,.354f);
            Box("Face gasket","Dark",0,.257f,.223f,.459f,.253f,.089f);
            Box("Viewing port","Iron",0,.257f,.260f,.340f,.226f,.061f);
            Box("Optical housing","Dark",0,.256f,.288f,.304f,.197f,.039f);
            Box("Sensor","RedLamp",0,.257f,.309f,.252f,.152f,.035f);
            Box("Sun visor","Ivory",0,.406f,.227f,.538f,.057f,.195f,0,7);
            Box("Identification","Chevron",0,.124f,-.316f,.277f,.128f,.023f);
            Box("Hook grip","Yellow",0,.54f,-.051f,.247f,.046f,.077f);
            foreach(int side in new[]{-1,1})
            {
                int group=side==-1?1:2;
                float x=side*.587f;
                Box("Lifting eye","Yellow",side*.107f,.504f,-.051f,.047f,.10f,.076f,0,0,0,side*13);
                Box("Face bumper","Yellow",side*.232f,.255f,.237f,.038f,.201f,.061f);
                Box("Rear lights","RedLamp",side*.128f,.28f,-.308f,.071f,.082f,.033f);
                Box("Motor brace","Iron",side*.35f,.286f,-.065f,.192f,.115f,.15f,0,0,0,side*8);
                Box("Skid","Teal",side*.167f,.065f,.015f,.075f,.072f,.421f);
                Drum("Fan guard","Teal",x,.284f,-.066f,.414f,.158f,.414f);
                Drum("Under ring","Dark",x,.192f,-.066f,.328f,.06f,.328f);
                Drum("Fan well","Dark",x,.368f,-.066f,.347f,.018f,.347f);
                Box("Navigation light","Yellow",x,.292f,.126f,.165f,.06f,.032f);
                for(int n=0;n<3;n++)
                {
                    float direction=n*120f;
                    float a=direction*Mathf.Deg2Rad;
                    Box("Rotor","Ivory",x+.086f*Mathf.Sin(a),.393f,-.066f+.086f*Mathf.Cos(a),
                        .057f,.026f,.142f,group,0,direction,side*9);
                }
                Box("Hub","Yellow",x,.41f,-.066f,.081f,.049f,.081f,group);
            }
        }

        void Post()
        {
            Hull(new Vector3(0,.36f,0),new Vector3(1.78f,.60f,1.04f),new Vector3(0,.55f,.08f));
            Joint(1,"Port folding wing",-.27f,.47f,0); Joint(2,"Starboard folding wing",.27f,.47f,0);
            Box("Canvas mail locker","IvoryPanel",0,.34f,-.03f,.58f,.43f,.89f);
            Box("Locker lid","TealStripe",0,.57f,-.02f,.63f,.11f,.92f);
            Box("Mail slot","Dark",0,.43f,.425f,.34f,.055f,.055f);
            Lens(0,.27f,.44f,.31f,.11f);
            foreach(int side in new[]{-1,1})
            {
                int g=side==-1?1:2;
                Box("Swept wing","Ivory",side*.64f,.48f,-.09f,.82f,.077f,.31f,g,0,side*23,side*-6);
                Box("Painted wingtip","Yellow",side*.98f,.46f,-.25f,.19f,.095f,.27f,g,0,side*23,side*-6);
                Box("Tail fin","Teal",side*.22f,.58f,-.48f,.11f,.33f,.32f,0,-14,0,side*-16);
                Box("Locker rail","Iron",side*.22f,.14f,-.02f,.07f,.11f,.80f);
            }
        }
        void Sweeper()
        {
            Hull(new Vector3(0,.28f,0),new Vector3(1.55f,.55f,1.12f),new Vector3(0,.59f,.08f));
            Joint(1,"Left brush",-.54f,.14f,.4f); Joint(2,"Right brush",.54f,.14f,.4f);
            Box("Waste hopper","TealStripe",0,.36f,-.08f,.96f,.39f,.83f);
            Box("Hopper cover","IvoryPanel",0,.565f,-.16f,.89f,.085f,.61f);
            Box("Low front apron","Chevron",0,.245f,.365f,1.1f,.22f,.20f);
            WheelPair(.44f,.17f,-.32f,.34f);
            Lens(0,.47f,.344f,.32f,.105f);
            foreach(int side in new[]{-1,1})
            {
                int g=side==-1?1:2; float x=.54f*side;
                Box("Sweep linkage","Iron",side*.44f,.24f,.30f,.31f,.09f,.14f);
                Drum("Brush hub","Teal",x,.15f,.4f,.42f,.12f,.42f,g);
                for(int j=0;j<5;j++)
                    Box("Brush strip","Dark",x,.085f,.4f,.08f,.12f,.63f,g,0,j*36);
                Drum("Hub cap","Ivory",x,.222f,.4f,.18f,.035f,.18f,g);
            }
        }
        void Vent()
        {
            Hull(new Vector3(0,.48f,0),new Vector3(1.25f,1.05f,.65f),new Vector3(0,.73f,.08f));
            Joint(1,"Intake fan",0,.54f,.27f); Joint(2,"Outlet flap",0,.93f,-.20f);
            Box("Duct interior","Dark",0,.54f,.08f,.99f,.85f,.27f);
            Box("Top duct lip","TealStripe",0,1.0f,0,1.18f,.15f,.64f);
            Box("Bottom duct lip","Teal",0,.080f,0,1.18f,.16f,.64f);
            for(int s=-1;s<=1;s+=2) Box("Duct cheek","IvoryPanel",s*.54f,.54f,0,.13f,.91f,.61f);
            for(int j=0;j<5;j++)
            {
                float a=j*72*Mathf.Deg2Rad;
                Box("Curved impeller blade","Ivory",-.235f*Mathf.Sin(a),.54f+.235f*Mathf.Cos(a),.275f,.155f,.45f,.07f,1,0,20,j*72-14);
            }
            Drum("Impeller hub","Iron",0,.54f,.31f,.22f,.12f,.22f,1,90);
            Box("Outlet flap","Chevron",0,.91f,-.42f,.99f,.08f,.58f,2);
            Lens(.32f,.99f,.325f,.23f,.072f);
        }
        void Mender()
        {
            Hull(new Vector3(0,.47f,0),new Vector3(1.59f,.81f,.66f),new Vector3(0,.74f,0));
            Joint(1,"Left wrench linkage",-.42f,.53f,.0f); Joint(2,"Right wrench linkage",.42f,.53f,.0f);
            Box("Toolbox","Yellow",0,.38f,0,.74f,.43f,.58f);
            Box("Hinged tool lid","Teal",0,.62f,-.03f,.76f,.1f,.62f);
            Box("Top handle","Iron",0,.77f,-.03f,.36f,.065f,.06f);
            foreach(int s in new[]{-1,1})
            {
                Box("Handle post","Iron",s*.15f,.70f,-.03f,.055f,.15f,.06f);
                int g=s<0?1:2;
                Drum("Clamp pivot","Iron",s*.42f,.53f,.02f,.2f,.21f,.2f,g,90);
                Box("Telescoping arm","Teal",s*.62f,.67f,0,.16f,.55f,.15f,g,0,0,s*-43);
                Box("Clamp back","Ivory",s*.83f,.85f,.02f,.34f,.11f,.21f,g,0,0,s*-18);
                Box("Outer claw","Iron",s*.92f,.94f,.03f,.10f,.24f,.18f,g,0,0,s*12);
                Box("Inner claw","Yellow",s*.71f,.96f,.02f,.085f,.18f,.16f,g,0,0,s*-20);
            }
            Lens(0,.45f,.302f,.37f,.105f);
        }
        void Signal()
        {
            Hull(new Vector3(0,.75f,0),new Vector3(.80f,1.46f,.63f),new Vector3(0,1.10f,0));
            Joint(1,"Swivel signal head",0,.80f,0); Joint(2,"Semaphore paddle",-.30f,.72f,0);
            Box("Street trolley","IvoryPanel",0,.24f,0,.72f,.25f,.59f);
            WheelPair(.30f,.14f,0,.27f);
            Box("Signal mast","Iron",0,.64f,0,.13f,.70f,.14f);
            Box("Three lamp case","Teal",0,1.11f,0,.42f,.86f,.36f,1);
            for(int j=0;j<3;j++)
            {
                float y=.85f+j*.25f;
                Box("Lamp recessed","Dark",0,y,.19f,.27f,.23f,.06f,1);
                Box("Signal lens",new[]{"TealStripe","Yellow","RedLamp"}[j],0,y,.229f,.19f,.15f,.035f,1);
                Box("Deep lamp hood","Iron",0,y+.12f,.224f,.32f,.05f,.23f,1,10);
            }
            Box("Semaphore lever","Iron",-.46f,.72f,0,.40f,.065f,.08f,2);
            Box("Warning flag","Chevron",-.68f,.73f,0,.27f,.20f,.07f,2);
        }
        void Mule()
        {
            Hull(new Vector3(0,.46f,-.04f),new Vector3(1.0f,.90f,1.38f),new Vector3(0,.84f,-.04f));
            Joint(1,"Fork carriage",0,.24f,.36f); Joint(2,"Front drive axle",0,.20f,.32f);
            Box("Wide carriage","Teal",0,.28f,-.07f,1.0f,.30f,.91f);
            Box("Parcel crate","IvoryPanel",0,.65f,-.16f,.80f,.51f,.67f);
            foreach(int s in new[]{-1,1})
            {
                Box("Crate strap","Yellow",s*.23f,.65f,-.16f,.075f,.54f,.69f);
                Box("Fork upright","Iron",s*.29f,.39f,.39f,.10f,.56f,.105f,1);
                Box("Fork tine","Chevron",s*.29f,.15f,.67f,.13f,.085f,.63f,1);
            }
            WheelPair(.47f,.20f,.32f,.40f,2); WheelPair(.47f,.17f,-.35f,.34f);
            Lens(0,.31f,.40f,.34f,.10f);
        }
        void Reel()
        {
            Hull(new Vector3(0,.47f,0),new Vector3(.92f,.95f,1.00f),new Vector3(0,.72f,.06f));
            Joint(1,"Cable drum",0,.48f,0); Joint(2,"Cable guide",.38f,.45f,.04f);
            Drum("Cable coils","Tyre",0,.48f,0,.72f,.62f,.72f,1,0,0,90);
            foreach(int s in new[]{-1,1})
            {
                Drum("Enamel flange","Teal",s*.33f,.48f,0,.94f,.085f,.94f,1,0,0,90);
                Drum("Hub bushing","Iron",s*.387f,.48f,0,.31f,.065f,.31f,1,0,0,90);
                for(int j=0;j<3;j++) Box("Spool spoke","Ivory",s*.382f,.48f,0,.026f,.082f,.71f,1,j*60);
            }
            Box("Axle bridge","Yellow",0,.47f,.42f,.81f,.12f,.15f);
            Box("Guide arm","Iron",.42f,.70f,.05f,.085f,.56f,.11f,2,0,0,7);
            Box("Wire guide cap","Yellow",.39f,.98f,.05f,.26f,.10f,.14f,2);
            Lens(0,.47f,.50f,.26f,.075f);
        }
        void Beacon()
        {
            Hull(new Vector3(0,.51f,0),new Vector3(.82f,1.04f,.73f),new Vector3(0,.70f,0));
            Joint(1,"Rotating siren",0,.66f,0); Joint(2,"Aerial",.19f,.68f,-.12f);
            Drum("Bell skirt","Teal",0,.29f,0,.72f,.28f,.72f);
            Drum("Bell foot","Iron",0,.12f,0,.81f,.12f,.81f);
            Drum("Globe pedestal","Ivory",0,.49f,0,.60f,.14f,.60f);
            Box("Warning globe","RedLamp",0,.68f,0,.34f,.32f,.34f,1,0,45);
            for(int s=-1;s<=1;s+=2)
            {
                Box("Horn throat","Iron",s*.24f,.69f,0,.22f,.12f,.15f,1,0,0,s*8);
                Box("Flared siren","Yellow",s*.42f,.72f,0,.22f,.28f,.27f,1,0,0,s*8);
                Box("Horn interior","Dark",s*.54f,.74f,0,.025f,.17f,.18f,1,0,0,s*8);
            }
            Box("Signal whip","Iron",.23f,.93f,-.12f,.047f,.54f,.05f,2,0,0,-9);
            Box("Aerial cap","Yellow",.27f,1.20f,-.12f,.11f,.09f,.10f,2);
        }
        void Shutter()
        {
            Hull(new Vector3(0,.62f,0),new Vector3(1.16f,1.17f,.74f),new Vector3(0,.94f,.04f));
            Joint(1,"Hinged shutter",0,.95f,.15f); Joint(2,"Drive axle",0,.16f,.16f);
            Box("Motor skid","Teal",0,.24f,-.08f,1.05f,.27f,.64f);
            WheelPair(.45f,.16f,.16f,.32f,2); WheelPair(.45f,.13f,-.31f,.26f);
            foreach(int s in new[]{-1,1}) Box("Guide post","Iron",s*.45f,.62f,-.02f,.10f,.87f,.12f);
            Drum("Shutter barrel","IvoryPanel",0,1.00f,.10f,.27f,1.12f,.27f,0,0,0,90);
            for(int row=0;row<5;row++)
                Box("Overlapping slat",row==0?"Chevron":"TealStripe",0,.44f+row*.118f,.17f,.91f,.13f,.09f,1,-9);
            Box("Shutter lip","Yellow",0,.38f,.20f,1.0f,.075f,.12f,1);
            Lens(0,1.00f,.252f,.32f,.09f);
        }
    }
}
