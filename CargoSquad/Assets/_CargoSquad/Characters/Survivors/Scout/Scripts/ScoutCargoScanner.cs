using CargoSquad.Cargo;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CargoSquad.Visuals
{
    [RequireComponent(typeof(ScoutReconPreview))]
    public sealed class ScoutCargoScanner : MonoBehaviour
    {
        [SerializeField, Min(0)] float scanRadius = 20;
        [SerializeField, Min(.1f)] float scanDuration = 5;
        [SerializeField, Min(0)] float cooldown = 15;
        [SerializeField, Range(.5f, 2)] float hudArcScale = 1.25f;
        [SerializeField, Range(0, 1)] float brightness = 1;
        [SerializeField, Min(0)] float pulseSpeed = 1.4f;
        [SerializeField, Min(0)] float identificationDistance = 3;
        [SerializeField] CargoItem[] cargo;

        ScoutReconPreview preview;
        ReviewAbilityEffects effects;
        Image arc;
        Image[] icons;
        readonly Sprite[] sprites = new Sprite[3];
        bool[] detected;
        float ends, readyAt;
        public bool Active => Time.time < ends;
        public CargoItem DirectionTarget { get; private set; }
        public Vector2 HudDirection { get; private set; }
        public Sprite VisibleIcon(int index) => icons[index].enabled ? icons[index].sprite : null;

        void Awake()
        {
            preview = GetComponent<ScoutReconPreview>();
            effects = preview.Scout.GetComponent<ReviewAbilityEffects>();
            var canvas = new GameObject("Scout scanner HUD", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = preview.View;
            canvas.planeDistance = preview.View.nearClipPlane + .1f;
            arc = new GameObject("Gold cargo direction", typeof(RectTransform)).AddComponent<Image>();
            arc.sprite = MakeHudArc();
            arc.rectTransform.SetParent(canvas.transform, false);
            arc.rectTransform.sizeDelta = new Vector2(124f, 124f);
            arc.rectTransform.localScale = Vector3.one * hudArcScale;
            arc.raycastTarget = false;
            arc.enabled = false;

            sprites[0] = MakeIcon("HEAL", new Color32(244, 62, 75, 255), new[]
            {"........", ".##..##.", "########", "########", ".######.", "..####..", "...##...", "........"});
            sprites[1] = MakeIcon("AMMO", new Color32(255, 255, 255, 255), new[]
            {"...##...", "..####..", ".#....#.", "##.##.##", "##.##.##", ".#....#.", "..####..", "...##..."});
            sprites[2] = MakeIcon("ARMOR", new Color32(74, 173, 255, 255), new[]
            {"########", "########", "##....##", "##.##.##", ".#.##.#.", ".######.", "..####..", "...##..."});
            icons = new Image[cargo.Length];
            detected = new bool[cargo.Length];
            for (int i = 0; i < cargo.Length; i++)
            {
                var icon = new GameObject("Cargo resource icon", typeof(RectTransform)).AddComponent<Image>();
                icon.rectTransform.SetParent(canvas.transform, false);
                icon.rectTransform.sizeDelta = new Vector2(30, 30);
                int category = (int)cargo[i].ResourceCategory - 1;
                if (category >= 0 && category < sprites.Length) icon.sprite = sprites[category];
                icon.raycastTarget = false;
                icon.enabled = false;
                var outline = icon.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0, 0, 0, .85f);
                outline.effectDistance = new Vector2(2, 2);
                icons[i] = icon;
            }
        }

        // Match the damage indicator's tapered band and directional span.
        internal static Sprite MakeHudArc()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + .5f - size / 2, y + .5f - size / 2);
                    float angle = Mathf.Abs(Mathf.Atan2(p.y, p.x));
                    float inner = 48f + 6f * Mathf.Clamp01(angle / .48f);
                    float opacity = angle <= .48f
                        ? Mathf.Clamp01(Mathf.Min(p.magnitude - inner, 57f - p.magnitude) + .5f) : 0;
                    texture.SetPixel(x, y, new Color(1, 1, 1, opacity));
                }
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f);
        }

        internal static Sprite MakeIcon(string name, Color32 color, string[] pixels)
        {
            var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                    texture.SetPixel(x, 7 - y, pixels[y][x] == '#' ? color : Color.clear);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.one * .5f);
            sprite.name = name;
            return sprite;
        }

        void OnDestroy()
        {
            if (arc && arc.sprite)
            {
                Destroy(arc.sprite.texture);
                Destroy(arc.sprite);
            }
            foreach (var sprite in sprites)
            {
                if (!sprite) continue;
                Destroy(sprite.texture);
                Destroy(sprite);
            }
        }

        static void Anchor(RectTransform rect, Vector2 viewport)
        {
            rect.anchorMin = rect.anchorMax = viewport;
            rect.anchoredPosition = Vector2.zero;
        }

        bool Available(CargoItem item) => item && item.isActiveAndEnabled && !item.IsDestroyed &&
            !item.IsCarried && !item.IsDelivered && !preview.IsPresenting(item.transform);

        public Transform ClosestParcel()
        {
            Transform nearest = null;
            float radius = identificationDistance;
            foreach (var item in cargo)
            {
                if (!Available(item)) continue;
                float distance = Vector3.Distance(item.transform.position, preview.Scout.transform.position);
                if (distance > radius) continue;
                nearest = item.transform;
                radius = distance;
            }
            return nearest;
        }

        void LateUpdate()
        {
            var keys = Keyboard.current;
            bool enabledForScout = !preview.CaptureMode && !preview.IsDown;
            if (!enabledForScout || (keys != null && keys.rKey.wasPressedThisFrame))
            {
                ends = 0;
                if (effects) effects.Clear();
            }
            else if (keys != null && keys.qKey.wasPressedThisFrame && !Active && Time.time >= readyAt)
            {
                ends = Time.time + scanDuration;
                readyAt = Time.time + cooldown;
                if (effects) effects.Scan();
                for (int i = 0; i < cargo.Length; i++)
                    detected[i] = Available(cargo[i]) &&
                        Vector3.Distance(cargo[i].transform.position, preview.Scout.transform.position) <= scanRadius;
            }
            var camera = preview.View;
            var scout = preview.Scout.transform.position;
            DirectionTarget = null;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < cargo.Length; i++)
            {
                var item = cargo[i];
                var icon = icons[i];
                icon.enabled = false;
                if (!Active || !detected[i] || !Available(item)) continue;
                float distance = Vector3.Distance(item.transform.position, scout);
                if (distance <= identificationDistance)
                {
                    Vector3 point = camera.WorldToViewportPoint(item.Collider.bounds.center + Vector3.up * .52f);
                    icon.enabled = icon.sprite && point.z > 0 && point.x > .04f && point.x < .96f &&
                        point.y > .05f && point.y < .87f;
                    if (icon.enabled) Anchor(icon.rectTransform, point);
                }
                else if (distance < nearest)
                {
                    nearest = distance;
                    DirectionTarget = item;
                }
            }
            arc.enabled = DirectionTarget;
            if (!arc.enabled) return;

            Vector3 center = camera.WorldToViewportPoint(scout + Vector3.up * .85f);
            Anchor(arc.rectTransform, center);
            Vector3 flat = DirectionTarget.Collider.bounds.center - scout;
            flat.y = 0;
            Vector2 direction = new Vector2(Vector3.Dot(flat, camera.transform.right),
                Vector3.Dot(flat, camera.transform.up)).normalized;
            float fade = Mathf.Clamp01((ends - Time.time) / .45f);
            float pulse = .8f + .2f * Mathf.Sin(Time.time * pulseSpeed * 2 * Mathf.PI);
            float opacity = brightness * fade * pulse;
            HudDirection = direction;
            arc.rectTransform.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            arc.color = new Color(1, .72f, .17f, opacity);
        }
    }
}
