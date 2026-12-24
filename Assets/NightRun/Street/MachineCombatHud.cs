using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ShotgunNeko.Night
{
    [RequireComponent(typeof(RectTransform))]
    sealed class MachineCombatHud : MonoBehaviour
    {
        static readonly Color32 BarBackground = new(23, 19, 26, 235);
        static readonly Color32 BarFill = new(247, 94, 81, 255);
        static readonly Color32 RepairTint = new(88, 255, 210, 255);
        static readonly Color32 DamageColor = new(255, 237, 208, 255);
        static readonly Color32 LethalColor = new(255, 134, 103, 255);
        readonly List<Entry> entries = new();
        readonly List<Vector2> bars = new(30), popups = new(12);
        readonly RaycastHit[] sightHits = new RaycastHit[8];
        RectTransform field;
        RectTransform serviceMark;
        Font font;

        sealed class Entry
        {
            public RectTransform Bar, Fill;
            public Image Meter;
            public Text Damage;
            public int LastDamage;
        }

        internal void Initialize(Font labelFont)
        {
            field = (RectTransform)transform;
            font = labelFont;
            serviceMark=CreateRect("Repair lead",field);
            serviceMark.sizeDelta=Vector2.one*14f;
            var back=serviceMark.gameObject.AddComponent<Image>();
            back.color=BarBackground;
            back.raycastTarget=false;
            for (int i=0; i<2; i++)
            {
                var stroke=CreateRect("Plus",serviceMark);
                stroke.sizeDelta=i==0 ? new(10,3) : new(3,10);
                var ink=stroke.gameObject.AddComponent<Image>();
                ink.color=RepairTint;
                ink.raycastTarget=false;
            }
            serviceMark.gameObject.SetActive(false);
        }

        internal void Track(Camera camera, List<AlleyMachine> machines, bool campaign)
        {
            int used = 0;
            bool marked = false;
            Rect screen = field.rect;
            bars.Clear();
            popups.Clear();
            foreach (var machine in machines)
            {
                Vector3 barPoint = default, damagePoint = default;
                bool alive = !machine.IsRetiring;
                bool showBar = alive && !(campaign && machine.IsBoss) && machine.HealthFraction > 0f &&
                    Project(camera, machine.HealthBarPosition, out barPoint);
                bool showDamage = machine.HasDamagePopup && Project(camera, machine.DamageOrigin, out damagePoint);
                if (!showBar && !showDamage) continue;
                if (BehindWorld(camera.transform.position, alive ? machine.Anchor : machine.DamageOrigin)) continue;

                Vector2 bar = ToPanel(screen, barPoint);
                if (campaign && showBar)
                {
                    if (bar.y < screen.yMin + 79f || bar.y > screen.yMax - 87f ||
                        Mathf.Abs(bar.x) > screen.width * .5f - 27f ||
                        (Mathf.Abs(bar.x) < 30f && Mathf.Abs(bar.y) < 15f)) showBar = false;
                    for (int i=0; i<bars.Count && showBar; i++)
                        if (Mathf.Abs(bars[i].x - bar.x) < 37f && Mathf.Abs(bars[i].y - bar.y) < 7f)
                            showBar = false;
                    if (showBar) bars.Add(bar);
                }
                if (!showBar && !showDamage) continue;

                if (used == entries.Count) entries.Add(CreateEntry());
                var entry = entries[used++];
                entry.Bar.gameObject.SetActive(showBar);
                entry.Damage.enabled = showDamage;
                if (showBar)
                {
                    float width = machine.IsBoss ? 62f : Mathf.Clamp(74f / Mathf.Sqrt(barPoint.z), 28f, 44f);
                    entry.Bar.sizeDelta = new Vector2(width, 4f);
                    entry.Bar.anchoredPosition = bar;
                    entry.Fill.anchorMax = new Vector2(machine.HealthFraction, 1f);
                    entry.Meter.color = machine.ServiceFlash ? RepairTint : BarFill;
                    if (machine.ServiceFlash && !marked)
                    {
                        marked=true;
                        serviceMark.anchoredPosition=bar+Vector2.left*(width*.5f+10f);
                    }
                }
                if (showDamage)
                {
                    if (entry.LastDamage != machine.PopupDamage)
                    {
                        entry.LastDamage = machine.PopupDamage;
                        entry.Damage.text = entry.LastDamage.ToString();
                    }
                    float progress = machine.PopupProgress;
                    Vector2 at = ToPanel(screen, damagePoint) + new Vector2(18f, 19f + progress * 29f);
                    if (campaign)
                    {
                        at.x = Mathf.Clamp(at.x, screen.xMin + 30f, screen.xMax - 30f);
                        at.y = Mathf.Clamp(at.y, screen.yMin + 94f, screen.yMax - 98f);
                        if (Mathf.Abs(at.x) < 33f && Mathf.Abs(at.y) < 26f)
                            at.x = at.x < 0f ? -35f : 35f;
                        if (machine.IsBoss) at.x = Mathf.Clamp(at.x + 30f, screen.xMin+30f, screen.xMax-30f);
                        for (int i=0; i<popups.Count; i++)
                        {
                            Vector2 gap = at-popups[i];
                            if (Mathf.Abs(gap.x) < 27f && Mathf.Abs(gap.y) < 22f)
                                at.y = popups[i].y + (at.y > 0 ? -23f : 23f);
                        }
                        popups.Add(at);
                    }
                    entry.Damage.rectTransform.anchoredPosition = at;
                    Color32 tint = alive ? DamageColor : LethalColor;
                    tint.a = (byte)Mathf.RoundToInt(255f * (1f - Mathf.InverseLerp(.46f, 1f, progress)));
                    entry.Damage.color = tint;
                }
            }
            if (serviceMark.gameObject.activeSelf!=marked) serviceMark.gameObject.SetActive(marked);
            for (int i = used; i < entries.Count; i++)
            {
                entries[i].Bar.gameObject.SetActive(false);
                entries[i].Damage.enabled = false;
            }
        }

        bool BehindWorld(Vector3 eye, Vector3 point)
        {
            Vector3 gap = point - eye;
            float distance = gap.magnitude;
            if (distance <= .01f) return false;
            var hits = sightHits;
            int count = Physics.RaycastNonAlloc(eye, gap / distance, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(eye, gap / distance, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; i++)
                if (AlleyCameraOcclusion.IsWorldSurface(hits[i].collider)) return true;
            return false;
        }

        static bool Project(Camera camera, Vector3 point, out Vector3 viewport)
        {
            viewport = camera.WorldToViewportPoint(point);
            return viewport.z > camera.nearClipPlane && viewport.x > 0f && viewport.x < 1f && viewport.y > 0f && viewport.y < 1f;
        }

        static Vector2 ToPanel(Rect field, Vector3 point) => Vector2.Scale(field.size, new Vector2(point.x - .5f, point.y - .5f));

        Entry CreateEntry()
        {
            var bar = CreateRect("Robot health bar", field);
            var background = bar.gameObject.AddComponent<Image>();
            background.color = BarBackground;
            background.raycastTarget = false;

            var inset = CreateRect("Health bar inset", bar);
            inset.anchorMin = Vector2.zero;
            inset.anchorMax = Vector2.one;
            inset.offsetMin = Vector2.one;
            inset.offsetMax = -Vector2.one;
            var fill = CreateRect("Robot remaining health", inset);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            var fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.color = BarFill;
            fillImage.raycastTarget = false;

            var label = CreateRect("Robot damage number", field).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = 24;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.rectTransform.sizeDelta = new Vector2(86f, 34f);
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(26, 16, 22, 230);
            outline.effectDistance = new Vector2(1f, -1f);
            return new Entry { Bar = bar, Fill = fill, Meter = fillImage, Damage = label };
        }

        static RectTransform CreateRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
            return rect;
        }
    }
}
