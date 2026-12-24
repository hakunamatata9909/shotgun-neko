using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    // A horizontal bearing independent of camera pitch. It tracks one live boss,
    // even directly behind a wall or during a high swing. This is not an aim lock.
    public sealed class CompactorBearing : MarketPixels
    {
        public Vector2 Bearing { get; private set; }=Vector2.up;
        Color32 tone=Honey;

        internal void SetBearing(Vector3 forward,Vector3 delta,Color32 tint)
        {
            forward.y=delta.y=0f;
            if(forward.sqrMagnitude<1e-5f || delta.sqrMagnitude<1e-5f)delta=forward=Vector3.forward;
            forward.Normalize();
            delta.Normalize();
            var direction=new Vector2(forward.z*delta.x-forward.x*delta.z, Vector3.Dot(forward,delta));
            if((Bearing-direction).sqrMagnitude<.00008f && tone.r==tint.r && tone.g==tint.g && tone.b==tint.b)return;
            Bearing=direction;
            tone=tint;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var c=rectTransform.rect.center;
            var frame=new Color32(82,128,147,255);
            Box(vh,c.x-14,c.y-1,28,2,frame);
            Box(vh,c.x-1,c.y-14,2,28,frame);
            Box(vh,c.x-8,c.y-8,16,16,new Color32(13,36,53,255));
            var tip=c+Bearing*15f;
            var n=new Vector2(-Bearing.y,Bearing.x);
            var basePoint=c-Bearing*8;
            Quad(vh,tip,basePoint+n*9f,c-Bearing*3f,basePoint-n*9f,tone);
            Stroke(vh,c-Bearing*4f,c+Bearing*5f,3f,Edge);
        }
    }
}
