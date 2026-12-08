using CargoSquad.Combat;
using UnityEngine;

namespace CargoSquad.Visuals
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ScoutReconVisual))]
    public sealed class ReviewMuzzleFlash : MonoBehaviour
    {
        [SerializeField] TacticalShotgunFlash particlePrefab;
        [SerializeField] TacticalShotgunFlash.ReviewStyle style;

        ScoutReconVisual visual;
        TacticalShotgunFlash emitter;

        void Awake() => visual = GetComponent<ScoutReconVisual>();

        // Called by the review weapon exactly once after its pending round is resolved.
        public void Fire()
        {
            if (!isActiveAndEnabled || !particlePrefab || !visual.MuzzlePoint) return;
            if (!emitter)
            {
                emitter = Instantiate(particlePrefab, visual.MuzzlePoint, false);
                emitter.name = style + " Review Muzzle";
                emitter.ConfigureReview(style);
            }

            // Follow the rendered bore even when a particular round deviates due to spread.
            emitter.BurstReview(style, visual.MuzzlePoint.forward);
        }

        void OnDisable()
        {
            if (emitter) emitter.ClearReview();
        }
    }
}
