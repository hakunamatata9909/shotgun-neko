using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    // An overlay of drifting gold flecks, independent of the illustrated backdrop.
    public sealed class FireflyField : MarketPixels
    {
        float next;
        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f/24f;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r=rectTransform.rect;
            float t=Time.unscaledTime;
            for (int i=0;i<47;i++)
            {
                float a=i*91.651f;
                float life=Mathf.Repeat(a*.567f+t*(.048f+.013f*(i%4)),1f);
                float x=r.xMin+r.width*Mathf.Repeat(.5f+a*.137f,1f)+Mathf.Sin(a+t*.83f)*15;
                float y=r.yMin+r.height*life;
                float strength=Mathf.Sin(life*Mathf.PI)*Mathf.Pow(.5f+.5f*Mathf.Cos(a+t*1.9f),2);
                // The title, mascot and controls stay clean. Let sparks rise in the
                // gap between them and along the skyline beneath the cat instead.
                float u=(x-r.xMin)/r.width, v=(y-r.yMin)/r.height;
                float clearBand=Mathf.Min(Mathf.InverseLerp(.315f,.35f,u),1f-Mathf.InverseLerp(.36f,.392f,u));
                float street=1f-Mathf.InverseLerp(.055f,.138f,v);
                float right= Mathf.InverseLerp(.905f,.971f,u)*(1f-Mathf.InverseLerp(.72f,.82f,v));
                strength*=Mathf.Max(Mathf.Max(street,right),clearBand);
                if (strength<.05f) continue;
                float size=i%6==0 ? 6 : i%3==0 ? 2 : 1;
                var tint=i%5==0?Seafoam:Cream;
                tint.a=(byte)(strength*202);
                var p=new Vector2(Mathf.Round(x),Mathf.Round(y));
                if (size==6)
                {
                    Lozenge(vh,p,1.4f,size*strength,tint);
                    Lozenge(vh,p,size*.75f*strength,1.4f,tint);
                }
                else Box(vh,p.x,p.y,size,size,tint);
            }
        }
    }
}
