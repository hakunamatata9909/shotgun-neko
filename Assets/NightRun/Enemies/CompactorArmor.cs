using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using static ShotgunNeko.Night.EnamelMesh;

namespace ShotgunNeko.Night
{
    // An articulated market waste press. The double ram hits the road, a central
    // inspection cover opens, the beacon and both ears ride the original lid.
    internal sealed class CompactorArmor : IDisposable
    {
        static readonly int Status = Shader.PropertyToID("_Status");
        readonly List<Mesh> parts = new(4);
        readonly Material material;
        readonly Transform rams, guard;
        readonly static Color32 Tire = Paint(0x162236), Steel = Paint(0x41526A), Silver = Paint(0xDBE5EC),
            Teal = Paint(0x218188), Red = Paint(0xE45139), Coral = Paint(0xFF6041,255), Milk = Paint(0xFAEEE6);

        public CompactorArmor(Transform housing, Transform lid)
        {
            var shader = Resources.Load<Shader>("Machine Enamel");
            if (!shader) return;
            material = new Material(shader) { name = "Compactor enamel" };
            var geometry = new EnamelMesh();

            // The side clamps fold around the original chassis; leave the painted
            // arrows and roller visible underneath the inspection cover.
            for (int s = -1; s <= 1; s += 2)
            {
                geometry.Panel(new(.94f*s, 1.38f, 0), new(.41f,.62f,.74f), Steel);
                geometry.Panel(new(1.08f*s, 1.57f, 0), new(.36f,.42f,.64f), Teal);
                geometry.Drum(new(1.24f*s, 1.48f, 0), .25f,.25f,.18f, Tire, 8, 0, 90);
                geometry.Drum(new(1.34f*s, 1.48f, 0), .155f,.155f,.06f, Silver, 8, 0, 90);
                geometry.Drum(new(1.38f*s, 1.48f, 0), .095f,.095f,.06f, Steel, 6, 0, 90);
                geometry.Drum(new(1.18f*s, 1.03f, .20f), .133f,.133f,.94f, Steel, 8);
                geometry.Drum(new(1.18f*s, 1.06f, .20f), .098f,.098f,1.21f, Silver, 8);
                geometry.Panel(new(.75f*s, 1.08f, .72f), new(.31f,.65f,.22f), Teal, 0,0,s*28);
                for (int i=0; i<3; i++)
                    geometry.Panel(new(.80f*s, .93f+i*.15f, .822f), new(.245f,.062f,.052f), Tire, 0,0,s*28);
                geometry.Panel(new(.65f*s, 1.62f, -.66f), new(.32f,.64f,.31f), Tire, 0,0,-32*s);
                for (int i=0; i<3; i++)
                    geometry.Panel(new(.72f*s, 1.42f+i*.17f, -.79f), new(.215f,.071f,.06f), Coral, 0,0,-32*s);
            }
            geometry.Panel(new(0,1.51f,1.017f),new(1.27f,.41f,.25f),Tire);
            for (int s = -1; s <= 1; s += 2)
            {
                geometry.Panel(new(.286f*s,1.50f,1.157f),new(.413f,.139f,.072f),Coral,s*16);
                geometry.Panel(new(.30f*s,1.526f,1.202f),new(.25f,.039f,.032f),Milk,s*16);
                geometry.Panel(new(.345f*s,1.66f,1.152f),new(.661f,.101f,.19f),Teal,s*13);
            }
            geometry.Panel(new(0,1.24f,1.05f), new(.79f,.17f,.24f), Steel);
            for (int i = -2; i<=2; i++)
                geometry.Panel(new(i*.142f,1.237f,1.177f), new(.078f,.115f,.052f),Tire);
            geometry.Join("Press chassis",housing,material,parts);

            // Triangular silhouette, like a pair of industrial lifting eyes.
            for (int s = -1; s <= 1; s += 2)
            {
                geometry.Panel(new(.71f*s,.31f,.04f), new(.31f,.39f,.39f),Tire,-s*22);
                geometry.Panel(new(.76f*s,.459f,.04f), new(.28f,.26f,.33f),Teal,-s*22);
                geometry.Panel(new(.76f*s,.442f,.215f),new(.119f,.154f,.065f),Coral,-s*22);
                geometry.Panel(new(.50f*s,.254f,.01f), new(.4f,.14f,.25f),Steel);
            }
            geometry.Drum(new(0,.27f,0),.28f,.26f,.12f,Tire,12);
            geometry.Drum(new(0,.417f,0),.217f,.19f,.22f,Coral,12);
            geometry.Drum(new(0,.534f,0),.208f,.149f,.062f,Red,12);
            geometry.Join("Press beacon",lid,material,parts);

            for (int s = -1; s <= 1; s += 2)
            {
                geometry.Drum(new(1.18f*s,.65f,.2f),.243f,.203f,.62f,Red,8);
                geometry.Drum(new(1.18f*s,.943f,.2f),.24f,.24f,.11f,Steel,8);
                geometry.Panel(new(1.19f*s,.447f,.29f),new(.59f,.39f,.89f),Tire);
                geometry.Panel(new(1.19f*s,.49f,.31f),new(.62f,.27f,.92f),Red);
                geometry.Panel(new(1.19f*s,.269f,.31f),new(.65f,.125f,.99f),Steel);
                for (int i=-1; i<=1; i++)
                    geometry.Panel(new(1.19f*s+i*.165f,.496f,.777f),new(.08f,.258f,.05f),Tire,-s*23);
            }
            rams = geometry.Join("Twin stampers",housing,material,parts);
            geometry.Panel(new(0,.806f,1.134f),new(.96f,.563f,.151f),Tire);
            geometry.Drum(new(0,.806f,1.225f),.248f,.214f,.112f,Steel,8,90);
            geometry.Drum(new(0,.806f,1.30f),.165f,.165f,.09f,Coral,8,90);
            geometry.Panel(new(0,.806f,1.352f),new(.155f,.155f,.018f),Milk,45);
            guard = geometry.Join("Exposed capacitor",housing,material,parts);
            guard.gameObject.SetActive(false);
        }

        public void Pose(CompactorMove move, MachinePhase phase, float charge, float progress, float opening, bool overload)
        {
            if (!material) return;
            bool acting = phase == MachinePhase.Acting;
            bool rushing = move == CompactorMove.Rush;
            if (acting && move==CompactorMove.DoublePulse)
            {
                progress=progress>=.5f ? (progress-.5f)*2f : progress*2f;
            }
            float raised = rushing ? .16f : .52f;
            float fall = acting ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.0f, rushing ? .41f : .124f,progress)) : 0;
            float offset = charge * raised;
            if (acting) offset = Mathf.Lerp(raised, -.175f, fall) + .138f * Mathf.SmoothStep(0,1,progress);
            if (acting && move==CompactorMove.DoublePulse)
                offset+=.56f*Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.65f,1f,progress));
            rams.localPosition = new Vector3(0,offset,rushing && (charge > 0 || acting) ? .27f * (acting ? 1 : charge) : 0);
            bool open = opening > 0;
            if (guard.gameObject.activeSelf != open) guard.gameObject.SetActive(open);
            if (open) guard.localPosition = Vector3.forward * (.082f * Mathf.Sin(opening*Mathf.PI));
            float pulse = charge * (.69f + .31f * Mathf.Cos(19f*charge));
            material.SetVector(Status, new Vector4(acting ? .92f : pulse, open ? 1 : 0, overload ? 1 : 0,
                phase == MachinePhase.Retiring ? 1 : 0));
        }

        public void Dispose()
        {
            if (material) Object.Destroy(material);
            foreach (var mesh in parts) if (mesh) Object.Destroy(mesh);
            parts.Clear();
        }
    }
}
