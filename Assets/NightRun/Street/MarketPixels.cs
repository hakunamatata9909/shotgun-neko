using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    // Small untextured HUD drawings share the built-in UI material. Keep geometry in local pixels.
    [RequireComponent(typeof(CanvasRenderer))]
    public abstract class MarketPixels : MaskableGraphic
    {
        protected static readonly Color32 Edge = new(11, 21, 38, 255);
        protected static readonly Color32 Honey = new(255, 193, 78, 255);
        protected static readonly Color32 Cream = new(255, 241, 189, 255);
        protected static readonly Color32 Seafoam = new(104, 243, 207, 255);

        protected static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
        {
            int start = vh.currentVertCount;
            vh.AddVert(a, tint, Vector2.zero);
            vh.AddVert(b, tint, Vector2.zero);
            vh.AddVert(c, tint, Vector2.zero);
            vh.AddVert(d, tint, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
        protected static void Box(VertexHelper vh, float x, float y, float w, float h, Color32 tint) =>
            Quad(vh, new(x,y),new(x,y+h),new(x+w,y+h),new(x+w,y),tint);

        protected static void Stroke(VertexHelper vh, Vector2 a, Vector2 b, float width, Color32 tint)
        {
            Vector2 delta = b-a;
            Vector2 n = new Vector2(-delta.y,delta.x).normalized*(width*.5f);
            Quad(vh,a-n,a+n,b+n,b-n,tint);
        }

        protected static void Lozenge(VertexHelper vh, Vector2 center, float w, float h, Color32 tint) =>
            Quad(vh,center+Vector2.up*h,center+Vector2.right*w,center-Vector2.up*h,center-Vector2.right*w,tint);

        protected static void Ticket(VertexHelper vh, Rect r, float cut, Color32 tint)
        {
            Box(vh,r.xMin+cut,r.yMin,r.width-cut*2,r.height,tint);
            Box(vh,r.xMin,r.yMin+cut,cut,r.height-cut*2,tint);
            Box(vh,r.xMax-cut,r.yMin+cut,cut,r.height-cut*2,tint);
        }

        protected static void Paw(VertexHelper vh, Vector2 at, float scale, Color32 tint)
        {
            Box(vh,at.x-4*scale,at.y-5*scale,8*scale,4*scale,tint);
            Box(vh,at.x-2*scale,at.y-1*scale,4*scale,2*scale,tint);
            Box(vh,at.x-6*scale,at.y,2*scale,3*scale,tint);
            Box(vh,at.x-3*scale,at.y+3*scale,2*scale,3*scale,tint);
            Box(vh,at.x+scale,at.y+3*scale,2*scale,3*scale,tint);
            Box(vh,at.x+4*scale,at.y,2*scale,3*scale,tint);
        }
    }
}
