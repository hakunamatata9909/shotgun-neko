using ShotgunNeko.Contracts;
using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    // Aim feedback uses the unshaken sight. Shape as well as colour distinguishes
    // the three ways the line can land.
    public sealed class HuntReticle : MarketPixels
    {
        enum Aim { Free, Wall, Drone, Boss }
        Aim aim;
        int air, cooldown, reload, impact;
        bool radiant;
        readonly static Color32 Orange = new(255, 138, 99, 255);
        readonly static Color32 Blue = new(133, 221, 255, 255);

        internal void Track(AlleyPlayer player, bool hit, bool killed)
        {
            Aim mode = !player.HasAimTarget ? Aim.Free : player.AimKind switch
            {
                TargetKind.Machine => Aim.Drone,
                TargetKind.Boss => Aim.Boss,
                _ => Aim.Wall
            };
            int nextAir = Mathf.CeilToInt(player.AirShotWindow * 16);
            int nextCooldown = Mathf.CeilToInt(player.RopeCooldownRemaining * 16);
            int nextReload = player.Reloading ? 1+Mathf.FloorToInt(player.ReloadProgress*16) : 0;
            int nextImpact = hit ? (killed ? 2 : 1) : 0;
            if (aim == mode && radiant == player.GoldenShellReady && air == nextAir &&
                cooldown == nextCooldown && impact == nextImpact && reload == nextReload) return;
            aim = mode;
            air = nextAir;
            cooldown = nextCooldown;
            reload = nextReload;
            impact = nextImpact;
            radiant = player.GoldenShellReady;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Color32 tint = aim switch
            {
                Aim.Drone => Seafoam,
                Aim.Boss => Orange,
                Aim.Wall => Blue,
                _ => Cream
            };
            if (cooldown > 0) tint = new Color32(236, 236, 224, 198);
            if (radiant)
            {
                Lozenge(vh, Vector2.zero, 4f, 4f, Edge);
                Lozenge(vh, Vector2.zero, 2.5f, 2.5f, Honey);
            }
            else
            {
                Box(vh,-2,-2,4,4,Edge);
                Box(vh,-1,-1,2,2,Cream);
            }

            for (int i=0;i<4;i++)
            {
                Vector2 p = new((i&1)==0 ? -1 : 1, i<2 ? -1 : 1);
                if (impact != 0)
                {
                    float size = impact == 2 ? 14f : 10f;
                    Stroke(vh,p*5,p*size,4f,Edge);
                    Stroke(vh,p*5,p*size,2f,impact==2 ? Honey : (Color32)Color.white);
                }
                else if (aim == Aim.Drone && cooldown == 0)
                {
                    Corner(vh,p,14,7,4,Edge);
                    Corner(vh,p,14,7,2,tint);
                }
                else if (aim == Aim.Boss && cooldown == 0)
                {
                    Vector2 a = new(5*p.x,12*p.y), b = new(12*p.x,5*p.y);
                    Stroke(vh,a,b,4,Edge);
                    Stroke(vh,a,b,2,tint);
                }
                else
                {
                    Vector2 axis = i switch { 0 => Vector2.up, 1 => Vector2.left, 2 => Vector2.down, _ => Vector2.right };
                    float inner = aim == Aim.Wall && cooldown == 0 ? 7f : 5f;
                    Stroke(vh,axis*(inner-1),axis*(inner+5),4,Edge);
                    Stroke(vh,axis*inner,axis*(inner+4),2,tint);
                }
            }
            if (air > 0) Arc(vh,air,Seafoam);
            else if (reload > 0) Arc(vh,reload,Honey);
        }

        static void Corner(VertexHelper vh, Vector2 p, float r, float side, float w, Color32 tint)
        {
            Vector2 center = p*r;
            Stroke(vh,center+Vector2.right*(p.x*w*.5f),center-Vector2.right*(p.x*side),w,tint);
            Stroke(vh,center+Vector2.up*(p.y*w*.5f),center-Vector2.up*(p.y*side),w,tint);
        }

        static void Arc(VertexHelper vh, int value, Color32 tint)
        {
            const float da = Mathf.PI * .72f / 16;
            float start = Mathf.PI * .14f;
            Vector2 a = new(Mathf.Cos(start)*23, Mathf.Sin(start)*23);
            for (int i=0;i<16;i++)
            {
                float t = start+(i+1)*da;
                Vector2 b = new(Mathf.Cos(t)*23, Mathf.Sin(t)*23);
                Stroke(vh,a,b,4,Edge);
                if (i < value) Stroke(vh,a,b,2,tint);
                a=b;
            }
        }
    }
}
