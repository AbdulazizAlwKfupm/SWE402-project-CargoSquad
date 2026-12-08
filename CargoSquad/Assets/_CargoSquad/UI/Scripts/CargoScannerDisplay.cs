using System.Collections.Generic;
using CargoSquad.Cargo;
using CargoSquad.Player;
using CargoSquad.Visuals;
using UnityEngine;
using UnityEngine.UI;

namespace CargoSquad.UI
{
    // A presentation of the production Scout ability. It never polls ability input.
    public sealed class CargoScannerDisplay : MonoBehaviour
    {
        [SerializeField, Min(0f)] float identificationDistance = 3f;
        readonly List<Image> icons = new();
        readonly Sprite[] sprites = new Sprite[3];
        CharacterAbility ability;
        RectTransform root;
        Image arc;

        public CargoItem[] Detected
        {
            get
            {
                if (!ability || !ability.ScanActive) return System.Array.Empty<CargoItem>();
                var found = new List<CargoItem>();
                float radiusSquared = ability.ScanRadius * ability.ScanRadius;
                foreach (var item in FindObjectsByType<CargoItem>(FindObjectsSortMode.None))
                    if (!item.IsDestroyed && !item.IsDelivered && !item.IsCarried &&
                        (item.transform.position - transform.position).sqrMagnitude <= radiusSquared)
                        found.Add(item);
                return found.ToArray();
            }
        }

        void Awake()
        {
            ability = GetComponent<CharacterAbility>();
            var canvas = new GameObject("Scout Cargo Scanner", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 85;
            root = (RectTransform)canvas.transform;
            arc = NewImage("Gold cargo direction", 155f);
            arc.sprite = ScoutCargoScanner.MakeHudArc();
            sprites[0] = ScoutCargoScanner.MakeIcon("HEAL", new Color32(244, 62, 75, 255), new[]
                {"........", ".##..##.", "########", "########", ".######.", "..####..", "...##...", "........"});
            sprites[1] = ScoutCargoScanner.MakeIcon("AMMO", new Color32(255, 255, 255, 255), new[]
                {"...##...", "..####..", ".#....#.", "##.##.##", "##.##.##", ".#....#.", "..####..", "...##..."});
            sprites[2] = ScoutCargoScanner.MakeIcon("ARMOR", new Color32(74, 173, 255, 255), new[]
                {"########", "########", "##....##", "##.##.##", ".#.##.#.", ".######.", "..####..", "...##..."});
            root.gameObject.SetActive(false);
        }

        Image NewImage(string label, float size)
        {
            var img = new GameObject(label, typeof(RectTransform)).AddComponent<Image>();
            img.rectTransform.SetParent(root, false);
            img.rectTransform.sizeDelta = Vector2.one * size;
            img.raycastTarget = false;
            return img;
        }

        void LateUpdate()
        {
            var view = Camera.main;
            bool active = view && ability && ability.ScanActive;
            root.gameObject.SetActive(active);
            if (!active) return;

            int used = 0;
            CargoItem distant = null;
            float nearest = float.PositiveInfinity;
            foreach (var item in Detected)
            {
                float distance = Vector3.Distance(item.transform.position, transform.position);
                if (distance > identificationDistance)
                {
                    if (distance < nearest) { nearest = distance; distant = item; }
                    continue;
                }

                int category = (int)item.ResourceCategory - 1;
                if (category < 0 || category >= sprites.Length) continue;
                var point = view.WorldToViewportPoint(item.Collider.bounds.center + Vector3.up * .52f);
                if (point.z <= 0 || point.x < .04f || point.x > .96f || point.y < .05f || point.y > .87f) continue;
                if (used == icons.Count)
                {
                    var icon = NewImage("Cargo resource icon", 30);
                    var outline = icon.gameObject.AddComponent<Outline>();
                    outline.effectDistance = new Vector2(2, 2);
                    outline.effectColor = new Color(0, 0, 0, .85f);
                    icons.Add(icon);
                }
                var image = icons[used++];
                image.enabled = true;
                image.sprite = sprites[category];
                Anchor(image.rectTransform, point);
            }
            for (int i = used; i < icons.Count; i++) icons[i].enabled = false;
            arc.enabled = distant;
            if (!distant) return;
            Anchor(arc.rectTransform, view.WorldToViewportPoint(transform.position + Vector3.up * .25f));
            Vector3 flat = Vector3.ProjectOnPlane(distant.transform.position - transform.position, Vector3.up);
            float angle = Mathf.Atan2(Vector3.Dot(flat, view.transform.up), Vector3.Dot(flat, view.transform.right));
            arc.rectTransform.localEulerAngles = new Vector3(0, 0, angle * Mathf.Rad2Deg);
            float pulse = .8f + .2f * Mathf.Sin(Time.time * 1.4f * Mathf.PI * 2);
            arc.color = new Color(1, .72f, .17f, pulse * Mathf.Clamp01(ability.ScanTimeRemaining / .45f));
        }

        static void Anchor(RectTransform rect, Vector2 point)
        {
            rect.anchorMin = rect.anchorMax = point;
            rect.anchoredPosition = Vector2.zero;
        }

        void OnDisable()
        {
            if (root) root.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (arc) DeleteSprite(arc.sprite);
            foreach (var sprite in sprites) DeleteSprite(sprite);
        }

        static void DeleteSprite(Sprite sprite)
        {
            if (!sprite) return;
            Destroy(sprite.texture);
            Destroy(sprite);
        }
    }
}
