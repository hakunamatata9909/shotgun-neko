using UnityEngine;
using UnityEngine.Rendering;

namespace ShotgunNeko.Night
{
    sealed class CatnipDrop
    {
        internal const float BeaconHeight = 48f;
        const float PickupHeight = .55f;
        readonly GameObject item, marker;
        Vector3 deliveryStart;
        float flight;

        internal Vector3 Position { get; private set; }
        internal bool Available => item && item.activeSelf;

        internal static Material CreateBeaconMaterial() =>
            new(Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit")) { name = "Catnip beacon" };

        internal CatnipDrop(GameObject item, Transform parent, Material material, bool boss)
        {
            this.item = item;
            marker = new GameObject(boss ? "Boss catnip beacon" : "Mid-wave catnip beacon");
            marker.transform.SetParent(parent, false);
            Color color = boss ? new Color(1f, .72f, .22f) : new Color(.25f, 1f, .61f);
            AddColumn("Halo", material, color, 1.25f, .27f);
            AddColumn("Core", material, Color.Lerp(color, Color.white, .42f), .34f, .96f);

            var ring = AddLine("Ground ring", material);
            ring.loop = true;
            ring.positionCount = 24;
            ring.widthMultiplier = .075f;
            ring.startColor = ring.endColor = color;
            for (int i = 0; i < ring.positionCount; i++)
            {
                float angle = i * 2f * Mathf.PI / ring.positionCount;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * .62f, .055f, Mathf.Sin(angle) * .62f));
            }
            Hide();
        }

        internal void Show(Vector3 ground, float pickupHeight = PickupHeight)
        {
            flight = 0f;
            Position = ground + Vector3.up * pickupHeight;
            item.transform.position = Position;
            marker.transform.position = ground;
            marker.SetActive(true);
            item.SetActive(true);
        }

        internal void ReturnTo(Vector3 player, float dt)
        {
            if (!Available || dt <= 0f) return;
            if (flight <= 0f)
            {
                deliveryStart = Position;
                marker.SetActive(false);
            }
            flight = Mathf.Min(1f, flight + dt / .84f);
            float t = flight * flight * (3f - 2f * flight);
            var destination = player + Vector3.up * .36f;
            float height = Mathf.Clamp(Vector3.Distance(deliveryStart, destination) * .28f, 1.45f, 6f);
            Position = Vector3.Lerp(deliveryStart, destination, t) + Vector3.up * (4f * height * t * (1f - t));
            item.transform.position = Position;
        }

        internal void Hide()
        {
            item.SetActive(false);
            marker.SetActive(false);
        }

        internal void Animate(float time)
        {
            if (!Available) return;
            item.transform.SetPositionAndRotation(Position + Vector3.up * (Mathf.Sin(time * 3f) * .09f),
                Quaternion.Euler(0f, time * 60f, 12f));
        }

        void AddColumn(string name, Material material, Color color, float width, float opacity)
        {
            var line = AddLine(name, material);
            line.positionCount = 2;
            line.SetPosition(0, Vector3.up * .06f);
            line.SetPosition(1, Vector3.up * BeaconHeight);
            line.startWidth = width;
            line.endWidth = width * .68f;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, .1f) },
                new[] { new GradientAlphaKey(opacity, 0f), new GradientAlphaKey(opacity * .80f, .55f), new GradientAlphaKey(0f, 1f) });
            line.colorGradient = gradient;
        }

        LineRenderer AddLine(string name, Material material)
        {
            var child = new GameObject(name);
            child.transform.SetParent(marker.transform, false);
            var line = child.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.useWorldSpace = false;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }
    }
}
