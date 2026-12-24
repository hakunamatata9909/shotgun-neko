using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    // One slot per street. Only a confirmed compactor defeat earns its mark.
    public sealed class PressureStamps : MarketPixels
    {
        int stamps, entered;

        public void Set(int cleared, int stage)
        {
            stamps = cleared;
            entered = stage;
            raycastTarget = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect area = rectTransform.rect;
            for (int i = 0; i < 5; i++)
            {
                Vector2 p = new(area.xMin + (i + .5f) * area.width / 5f, area.center.y);
                bool won = (stamps & (1 << i)) != 0;
                Color32 ink = won ? (i == 4 ? Honey : Seafoam) :
                    i < entered ? new Color32(91,135,150,255) : new Color32(42,70,89,255);
                Ticket(vh, new(p.x - 13, p.y - 13, 26, 26), 4, ink);
                if (!won) Ticket(vh, new(p.x - 11, p.y - 11, 22, 22), 3, Edge);
                Paw(vh, p + new Vector2(0,-1), 1.42f, won ? Edge : ink);
            }
        }
    }
}
