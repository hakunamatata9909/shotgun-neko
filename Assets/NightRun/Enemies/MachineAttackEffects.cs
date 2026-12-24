using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShotgunNeko.Night
{
    // Telegraphs stay at the locked attack origin while the model moves through them.
    sealed class MachineAttackEffects
    {
        const int RingSegments = 40;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly Color Amber = new(1f, .71f, .17f);
        readonly LineRenderer outline, frontLine;
        readonly Material material;
        readonly MaterialPropertyBlock properties = new();
        readonly MachineKind kind;
        readonly Color activeColor;

        public MachineAttackEffects(Transform parent, MachineKind kind)
        {
            this.kind = kind;
            activeColor = kind switch
            {
                MachineKind.Post or MachineKind.Vent => new Color(.42f, .90f, 1f),
                MachineKind.Signal or MachineKind.Reel => new Color(.90f, .57f, 1f),
                MachineKind.Beacon => new Color(1f, .45f, .83f),
                MachineKind.Mule or MachineKind.Compactor => new Color(1f, .36f, .17f),
                _ => new Color(1f, .82f, .45f)
            };
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            material = new Material(shader) { name = "Machine attack line" };
            outline = CreateLine(parent, "Attack outline");
            frontLine = CreateLine(parent, "Attack front");
        }

        LineRenderer CreateLine(Transform parent, string name)
        {
            var item = new GameObject(name);
            item.transform.SetParent(parent, false);
            var line = item.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = material;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCornerVertices = 2;
            line.numCapVertices = 2;
            line.enabled = false;
            return line;
        }

        public void Draw(MachineAttackShape shape, Vector3 floor, Vector3 anchor, Vector3 forward,
            float reach, float width, float front, float progress, bool warning)
        {
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            SetStyle(outline, warning ? Color.Lerp(Amber * .62f, Amber, progress) : activeColor * .48f,
                warning ? Mathf.Lerp(.025f, .058f, progress) : .027f);
            if (shape == MachineAttackShape.Ring) Circle(outline, floor, reach);
            else Trapezoid(outline, floor, forward, right, reach, shape == MachineAttackShape.Fan ? AlleyMachine.FanBaseWidth : width,
                shape == MachineAttackShape.Fan ? AlleyMachine.FanBaseWidth + reach * width : width);

            if (warning)
            {
                frontLine.enabled = false;
                return;
            }

            SetStyle(frontLine, activeColor, kind == MachineKind.Signal ? .11f : .075f);
            Vector3 raisedFloor = floor + Vector3.up * .025f;
            switch (shape)
            {
                case MachineAttackShape.Ring:
                    Circle(frontLine, raisedFloor, Mathf.Max(.08f, front));
                    break;
                case MachineAttackShape.Fan:
                    FanStroke(raisedFloor, forward, right, front, width, progress);
                    break;
                case MachineAttackShape.Rush:
                    Vector3 nose = raisedFloor + forward * front;
                    frontLine.positionCount = 3;
                    frontLine.SetPosition(0, nose - right * width - forward * .24f);
                    frontLine.SetPosition(1, nose + forward * .20f);
                    frontLine.SetPosition(2, nose + right * width - forward * .24f);
                    break;
                default:
                    LaneStroke(raisedFloor, anchor, forward, right, front, progress);
                    break;
            }
        }

        void SetStyle(LineRenderer line, Color color, float width)
        {
            color.a = 1f;
            properties.SetColor(BaseColor, color);
            line.SetPropertyBlock(properties);
            line.startWidth = line.endWidth = width;
            line.enabled = true;
        }

        public void DrawRepair(Vector3 from, Vector3 to, float progress)
        {
            // A slack turquoise lead with a bright moving section. The recipient
            // wears the same colour on the health bar while the circuit is live.
            SetStyle(outline, new Color(.08f,.84f,.73f), .043f);
            SetStyle(frontLine, new Color(.72f,1f,.91f), .105f);
            const int pieces=12;
            outline.positionCount=pieces+1;
            for (int i=0; i<=pieces; i++) outline.SetPosition(i,Cable((float)i/pieces));
            frontLine.positionCount=3;
            for (int i=0; i<3; i++) frontLine.SetPosition(i,Cable(Mathf.Clamp01(progress + (i-1)*.062f)));
            Vector3 Cable(float t) => Vector3.Lerp(from, to, t) + Vector3.up *
                (Mathf.Sin(t*Mathf.PI)*(.63f+.071f*Mathf.Cos(t*14f-progress*12f)));
        }

        static void Trapezoid(LineRenderer line, Vector3 origin, Vector3 forward, Vector3 right, float length, float baseWidth, float endWidth)
        {
            Vector3 end = origin + forward * length;
            line.positionCount = 5;
            line.SetPosition(0, origin - right * baseWidth);
            line.SetPosition(1, end - right * endWidth);
            line.SetPosition(2, end + right * endWidth);
            line.SetPosition(3, origin + right * baseWidth);
            line.SetPosition(4, origin - right * baseWidth);
        }

        static void Circle(LineRenderer line, Vector3 origin, float radius)
        {
            line.positionCount = RingSegments + 1;
            for (int i = 0; i <= RingSegments; i++)
            {
                float angle = 2f * Mathf.PI * i / RingSegments;
                line.SetPosition(i, origin + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius);
            }
        }

        void FanStroke(Vector3 origin, Vector3 forward, Vector3 right, float front, float width, float progress)
        {
            const int segments = 8;
            frontLine.positionCount = segments + 1;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float distance = kind == MachineKind.Sweeper
                    ? front * Mathf.Lerp(.12f, 1f, t)
                    : Mathf.Max(.1f, front);
                float across = kind == MachineKind.Sweeper
                    ? Mathf.Clamp(2f * progress - 1f + (t - .5f) * .64f, -1f, 1f)
                    : Mathf.Lerp(-1f, 1f, t);
                frontLine.SetPosition(i, origin + forward * distance + right * (across * (AlleyMachine.FanBaseWidth + distance * width))
                    + Vector3.up * (.08f + Mathf.Sin(Mathf.PI * t) * .20f));
            }
        }

        void LaneStroke(Vector3 floor, Vector3 anchor, Vector3 forward, Vector3 right, float length, float progress)
        {
            int segments = kind == MachineKind.Reel ? 12 : 2;
            frontLine.positionCount = segments + 1;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                Vector3 point = Vector3.Lerp(anchor, floor + forward * length + Vector3.up * .15f, t);
                if (kind == MachineKind.Reel)
                    point += right * (Mathf.Sin(t * 10f - progress * 19f) * .19f * Mathf.Sin(t * Mathf.PI));
                if (kind == MachineKind.Mender) point.y += Mathf.Sin(t * Mathf.PI) * (1f - progress) * .40f;
                frontLine.SetPosition(i, point);
            }
        }

        public void Hide()
        {
            outline.enabled = false;
            frontLine.enabled = false;
        }

        public void Dispose() => Object.Destroy(material);
    }
}
