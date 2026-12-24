using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    // World-space direction is sampled on damage. It continues to point to that
    // position if the player swings the camera while the marker fades out.
    public sealed class DamageCompass : MarketPixels
    {
        Vector3 source;
        Vector2 direction;
        float started = float.NegativeInfinity;
        int frame;

        internal void Show(Vector3 from)
        {
            started = Time.time;
            from.y=0;
            source=from.normalized;
        }

        internal void ResetCue()
        {
            started = float.NegativeInfinity;
            if (frame==0) return;
            frame=0;
            SetVerticesDirty();
        }

        internal void Track(Vector3 aim)
        {
            int next = Mathf.CeilToInt(25 * (1f-Mathf.Clamp01((Time.time-started)/.66f)));
            if (frame==0 && next==0) return;
            aim.y=0;
            aim.Normalize();
            Vector2 d = new(Vector3.Dot(Vector3.Cross(Vector3.up,aim),source),Vector3.Dot(aim,source));
            if (next==frame && (direction-d).sqrMagnitude<.0001f) return;
            direction=d;
            frame=next;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (frame<=0) return;
            Rect screen=rectTransform.rect;
            float fraction=frame/25f;
            if (fraction>.47f)
            {
                float pulse=Mathf.InverseLerp(.47f,1f,fraction);
                for (int k=0;k<6;k++)
                {
                    float s=7f*k;
                    var edge=new Color32(241,48,42,(byte)(95*pulse*(1f-k/6f)));
                    Box(vh,screen.xMin+s,screen.yMin+s,screen.width-2*s,7,edge);
                    Box(vh,screen.xMin+s,screen.yMax-s-7,screen.width-2*s,7,edge);
                    Box(vh,screen.xMin+s,screen.yMin+s+7,7,screen.height-14-2*s,edge);
                    Box(vh,screen.xMax-s-7,screen.yMin+s+7,7,screen.height-14-2*s,edge);
                }
            }
            if (direction.sqrMagnitude<.1f) return;
            Vector2 axis=direction.normalized, right=new(-axis.y,axis.x);
            Vector2 tip=screen.center+axis*(88f+8f*fraction);
            var color=new Color32(255,79,61,(byte)(255*Mathf.Min(1,fraction*2f)));
            var outline=Edge;
            outline.a=color.a;
            for (int side=-1;side<=1;side+=2)
            {
                Vector2 wing=tip+right*(21f*side)-axis*10f;
                Stroke(vh,tip+right*(-side*2f),wing,8f,outline);
                Stroke(vh,tip,wing,5f,color);
            }
        }
    }
}
