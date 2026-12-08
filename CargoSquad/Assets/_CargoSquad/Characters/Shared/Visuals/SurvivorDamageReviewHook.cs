using CargoSquad.Combat;
using CargoSquad.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CargoSquad.Visuals
{
    // A review-only input and HUD adapter. The production controller supplies those on integration.
    [DisallowMultipleComponent, DefaultExecutionOrder(180)]
    [RequireComponent(typeof(ScoutReconPreview))]
    public sealed class SurvivorDamageReviewHook : MonoBehaviour
    {
        ScoutReconPreview preview;
        PixelSurvivorDamageFeedback feedback;
        Canvas canvas;
        LowHealthFeedback reviewWarning;
        public Health ReviewedHealth { get; private set; }

        void Start()
        {
            preview = GetComponent<ScoutReconPreview>();
            feedback = preview.Scout.GetComponent<PixelSurvivorDamageFeedback>();
            if (!feedback) { enabled = false; return; }
            ReviewedHealth = preview.Scout.GetComponentInParent<Health>();
            if (!ReviewedHealth)
            {
                var source = new GameObject("Review-only health source");
                source.transform.SetParent(transform, false);
                ReviewedHealth = source.AddComponent<Health>();
                ReviewedHealth.ResetMaximum(preview.Scout.Definition.MaxHealth);
            }

            var hud = new GameObject("Review damage HUD", typeof(RectTransform), typeof(Canvas));
            hud.transform.SetParent(transform, false);
            canvas = hud.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = preview.View;
            canvas.planeDistance = preview.View.nearClipPlane + .12f;
            canvas.sortingOrder = 3;
            feedback.Bind(ReviewedHealth, preview.View, (RectTransform)canvas.transform);
            if (!preview.View.GetComponent<LowHealthFeedback>())
            {
                reviewWarning = preview.View.gameObject.AddComponent<LowHealthFeedback>();
                reviewWarning.BindReviewHealth(ReviewedHealth);
            }
        }

        void Update()
        {
            var keys = Keyboard.current;
            if (keys == null || !ReviewedHealth) return;
            if (keys.kKey.wasPressedThisFrame) PreviewHit(false);
            if (keys.lKey.wasPressedThisFrame) PreviewHit(true);
            if (keys.jKey.wasPressedThisFrame) ReviewedHealth.Restore(ReviewedHealth.Maximum);
        }

        public void PreviewHit(bool powerful)
        {
            if (!ReviewedHealth || ReviewedHealth.IsDead) return;
            float floor = Mathf.Min(1f, ReviewedHealth.Maximum * .10f);
            float amount = Mathf.Min(ReviewedHealth.Current - floor, ReviewedHealth.Maximum * (powerful ? .38f : .12f));
            if (amount <= 0f) return;
            Vector3 direction = powerful ? Vector3.left : Vector3.forward;
            if (powerful) ReviewedHealth.ApplyDamageFrom(amount, direction, true);
            else
            {
                Vector3 point = preview.Scout.transform.position + Vector3.up * 1.08f + direction * .22f;
                ReviewedHealth.ApplyDamage(amount, point, direction);
            }
        }

        void OnDestroy()
        {
            if (feedback) feedback.Bind(null, null, null);
            if (reviewWarning) Destroy(reviewWarning);
        }
    }
}
