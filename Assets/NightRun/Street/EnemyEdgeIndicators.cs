using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class EnemyEdgeIndicators : MaskableGraphic
    {
        readonly List<Arrow> arrows = new();
        const float EdgeInset = 17f;
        static readonly Color32 Outline = new(29, 21, 26, 244);
        static readonly Color32 Fill = new(247, 126, 103, 255);
        static readonly Color32 MidRewardFill = new(133, 247, 126, 255);
        static readonly Color32 CompletionRewardFill = new(255, 220, 122, 255);
        static readonly Color32 WindupFill = new(255, 180, 73, 255);
        static readonly Color32 BossFill = new(255, 73, 93, 255);
        enum Mark { Regular, Attack, Boss, Reward, Snack }

        readonly struct Arrow
        {
            public readonly Vector2 Position, Direction;
            public readonly Color32 Tint;
            public readonly Mark Kind;
            public Arrow(Vector2 position, Vector2 direction, Color32 tint, Mark kind) =>
                (Position, Direction, Tint, Kind) = (position, direction, tint, kind);
        }

        internal void Track(Camera camera, List<AlleyMachine> enemies, Vector3? midReward, Vector3? completionReward,
            RectTransform health, RectTransform ammo, RectTransform district, bool campaign, bool bossActive, Vector3? snack = null)
        {
            Rect field = rectTransform.rect;
            if (field.width < 2 * EdgeInset || field.height < 2 * EdgeInset) return;
            bool hadArrows = arrows.Count > 0;
            arrows.Clear();
            Vector2 half = field.size * .5f - Vector2.one * EdgeInset;
            if (midReward.HasValue) AddOffscreen(midReward.Value, MidRewardFill, Mark.Reward);
            if (completionReward.HasValue) AddOffscreen(completionReward.Value, CompletionRewardFill, Mark.Reward);
            if (snack.HasValue) AddOffscreen(snack.Value, new Color32(107,246,236,255), Mark.Snack);
            // Important markers own their space first. A cluster of regular
            // machines on one bearing needs just one arrow.
            for (int pass = campaign ? 2 : 0; pass >= 0; pass--)
            foreach (var enemy in enemies)
            {
                if (enemy.IsRetiring) continue;
                bool warning = enemy.Phase is MachinePhase.Warning or MachinePhase.RoofWarning
                    or MachinePhase.CutoffWarning or MachinePhase.Acting;
                Mark mark = !campaign ? Mark.Regular : enemy.IsBoss ? Mark.Boss :
                    warning ? Mark.Attack : Mark.Regular;
                if ((int)mark != pass) continue;
                var tint = mark == Mark.Boss && !warning ? BossFill : warning && campaign ? WindupFill : Fill;
                AddOffscreen(enemy.Anchor, tint, mark);
            }
            if (hadArrows || arrows.Count > 0) SetVerticesDirty();

            void AddOffscreen(Vector3 position, Color32 tint, Mark kind)
            {
                Vector3 viewport = camera.WorldToViewportPoint(position);
                if (viewport.z > camera.nearClipPlane && viewport.x >= 0f && viewport.x <= 1f &&
                    viewport.y >= 0f && viewport.y <= 1f) return;

                Vector3 local = camera.transform.InverseTransformPoint(position);
                Vector2 direction = new(local.x, local.y);
                // Perspective projection reverses points behind the camera. Keep their side
                // consistent, and put points directly behind the player along the bottom.
                if (local.z <= camera.nearClipPlane)
                    direction.y = Mathf.Min(direction.y, -Mathf.Abs(local.z) * .55f);
                if (direction.sqrMagnitude < .0001f) direction = Vector2.down;
                Vector2 offset = direction / Mathf.Max(Mathf.Abs(direction.x) / half.x, Mathf.Abs(direction.y) / half.y);
                Vector2 border = field.center + offset;
                bool side = Mathf.Abs(offset.x) >= half.x - .01f;
                border = AvoidWidget(border, health, side, lower: true, left: true);
                border = AvoidWidget(border, ammo, side, lower: true, left: false);
                border = AvoidWidget(border, district, side, lower: false, left: true);
                if (campaign)
                {
                    // Leave the top combat strip, boss meter and pause key legible.
                    if (border.y > field.yMax - 88f && (bossActive && border.x > -234f && border.x < 177f ||
                        border.x > field.xMax - 133f))
                        border.y = field.yMax - 94f;
                    Vector2 original = border;
                    for (int attempt=0; Overlaps(border); attempt++)
                    {
                        if (kind == Mark.Regular || attempt >= 6) return;
                        float shift = (attempt%2 == 0 ? 1f : -1f) * (attempt/2+1)*25f;
                        border = original + (side ? Vector2.up : Vector2.right) * shift;
                        if (Mathf.Abs(border.x) > half.x || Mathf.Abs(border.y) > half.y)
                            border = original;
                    }
                }
                arrows.Add(new Arrow(border, direction.normalized, tint, kind));
            }
        }

        bool Overlaps(Vector2 point)
        {
            foreach (var placed in arrows)
                if ((placed.Position - point).sqrMagnitude < 21f * 21f) return true;
            return false;
        }

        Vector2 AvoidWidget(Vector2 point, RectTransform widget, bool side, bool lower, bool left)
        {
            const float padding = 9f;
            Rect rect = widget.rect;
            Vector3 position = rectTransform.InverseTransformPoint(widget.position);
            Vector2 min = (Vector2)position + rect.min - Vector2.one * padding;
            Vector2 max = (Vector2)position + rect.max + Vector2.one * padding;
            if (point.x < min.x || point.x > max.x || point.y < min.y || point.y > max.y) return point;
            if (side) point.y = lower ? max.y : min.y;
            else point.x = left ? max.x : min.x;
            return point;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            foreach (var arrow in arrows)
            {
                Vector2 axis = arrow.Direction, cross = new(-axis.y, axis.x);
                if (arrow.Kind == Mark.Snack)
                {
                    Vector2 stick = arrow.Position - axis * 15f;
                    DrawBar(mesh,stick,4.2f,7.8f,Outline);
                    DrawBar(mesh,stick,7.8f,4.2f,Outline);
                    DrawBar(mesh,stick,2.4f,6.2f,arrow.Tint);
                    DrawBar(mesh,stick,6.2f,2.4f,arrow.Tint);
                }
                else if (arrow.Kind == Mark.Reward)
                {
                    Vector2 stem = arrow.Position - axis * 12f;
                    DrawDiamond(mesh, stem, axis, cross, 7f, Outline);
                    DrawDiamond(mesh, stem, axis, cross, 5f, arrow.Tint);
                }
                else if (arrow.Kind == Mark.Boss)
                {
                    Vector2 back = arrow.Position - axis * 10f;
                    Draw(mesh, back, axis, cross, 9f, 6.5f, 9f, Outline);
                    Draw(mesh, back, axis, cross, 6f, 4f, 6.5f, arrow.Tint);
                }
                else if (arrow.Kind == Mark.Attack)
                {
                    DrawDiamond(mesh, arrow.Position - axis * 12f, axis, cross, 4.6f, Outline);
                    DrawDiamond(mesh, arrow.Position - axis * 12f, axis, cross, 2.7f, WindupFill);
                }
                Draw(mesh, arrow.Position, axis, cross, 9f, 6.5f, 7f, Outline);
                Draw(mesh, arrow.Position, axis, cross, 6.6f, 4.6f, 4.85f, arrow.Tint);
            }
        }

        static void DrawBar(VertexHelper mesh, Vector2 p, float x, float y, Color32 tint)
        {
            int start=mesh.currentVertCount;
            mesh.AddVert(p + new Vector2(-x,-y),tint,Vector2.zero);
            mesh.AddVert(p + new Vector2(-x, y),tint,Vector2.zero);
            mesh.AddVert(p + new Vector2( x, y),tint,Vector2.zero);
            mesh.AddVert(p + new Vector2( x,-y),tint,Vector2.zero);
            mesh.AddTriangle(start,start+1,start+2);
            mesh.AddTriangle(start,start+2,start+3);
        }

        static void DrawDiamond(VertexHelper mesh, Vector2 center, Vector2 axis, Vector2 cross, float radius, Color32 tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(center + axis * radius, tint, Vector2.zero);
            mesh.AddVert(center + cross * radius, tint, Vector2.zero);
            mesh.AddVert(center - axis * radius, tint, Vector2.zero);
            mesh.AddVert(center - cross * radius, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }

        static void Draw(VertexHelper mesh, Vector2 center, Vector2 axis, Vector2 cross,
            float nose, float tail, float halfWidth, Color32 tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(center + axis * nose, tint, Vector2.zero);
            mesh.AddVert(center - axis * tail + cross * halfWidth, tint, Vector2.zero);
            mesh.AddVert(center - axis * tail - cross * halfWidth, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
        }
    }
}
