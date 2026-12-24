using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    public sealed class MarketActionPlate : MarketPixels
    {
        MarketChoice button;
        bool hover, held;
        protected override void Awake()
        {
            base.Awake();
            raycastTarget=false;
            button=GetComponentInParent<MarketChoice>(true);
        }
        void Update()
        {
            if (button && (hover != button.Hovered || held != button.Held))
            {
                hover=button.Hovered;
                held=button.Held;
                SetVerticesDirty();
            }
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r=rectTransform.rect;
            Ticket(mesh,new(r.x-3,r.y-5,r.width+6,r.height+8),6,Edge);
            Ticket(mesh,new(r.x,r.y-2,r.width,r.height+2),5,new Color32(190,69,39,255));
            r.yMin+=held?0:3;
            r.yMax-=held?3:0;
            Ticket(mesh,r,5,hover?Cream:Honey);
            Box(mesh,r.x+5,r.yMax-3,r.width-10,3,new Color32(255,245,192,255));
            Paw(mesh,new Vector2(r.x+29,r.center.y),1.8f, Edge);
            Box(mesh,r.xMax-69,r.center.y-12,56,24,Edge);
        }
    }
}
