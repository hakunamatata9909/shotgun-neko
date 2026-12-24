using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MarketHudGlyph : MaskableGraphic
    {
        bool cartridge;
        static readonly Color32 Shadow = new(30, 23, 26, 255);
        static readonly Color32 Heart = new(239, 73, 79, 255);
        static readonly Color32 HeartLight = new(255, 160, 157, 255);
        static readonly Color32 Casing = new(172, 63, 65, 255);
        static readonly Color32 CasingLight = new(231, 116, 105, 255);
        static readonly Color32 Brass = new(220, 154, 75, 255);
        static readonly Color32 BrassLight = new(255, 214, 133, 255);

        internal void UseCartridge() { cartridge = true; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (cartridge)
            {
                Box(vh, .22f, .04f, .78f, .95f, Shadow);
                Box(vh, .30f, .28f, .71f, .90f, Casing);
                Box(vh, .32f, .31f, .43f, .86f, CasingLight);
                Box(vh, .26f, .12f, .74f, .30f, Brass);
                Box(vh, .22f, .08f, .78f, .16f, BrassLight);
                Box(vh, .35f, .19f, .68f, .25f, BrassLight);
                Box(vh, .34f, .86f, .67f, .92f, CasingLight);
                return;
            }

            Polygon(vh, Shadow, new(.5f,.04f), new(.03f,.49f), new(.04f,.74f), new(.22f,.93f),
                new(.39f,.91f), new(.5f,.80f), new(.61f,.91f), new(.78f,.93f), new(.96f,.74f), new(.97f,.49f));
            Polygon(vh, Heart, new(.5f,.14f), new(.1f,.52f), new(.11f,.71f), new(.25f,.85f),
                new(.36f,.84f), new(.5f,.71f), new(.64f,.84f), new(.75f,.85f), new(.89f,.71f), new(.90f,.52f));
            Box(vh, .20f,.62f,.32f,.73f,HeartLight);
        }

        void Box(VertexHelper mesh, float x, float y, float right, float top, Color32 tint) =>
            Polygon(mesh, tint, new(x,y), new(x,top), new(right,top), new(right,y));

        void Polygon(VertexHelper mesh, Color32 tint, params Vector2[] path)
        {
            int start = mesh.currentVertCount;
            Rect rect = rectTransform.rect;
            foreach (var point in path)
                mesh.AddVert(rect.min + Vector2.Scale(point, rect.size), tint, Vector2.zero);
            for (int i = 1; i < path.Length - 1; i++) mesh.AddTriangle(start, start+i, start+i+1);
        }
    }
}
