using CargoSquad.Player;
using UnityEngine;

namespace CargoSquad.Visuals
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ScoutReconVisual), typeof(PlayerStamina), typeof(ReviewAbilityEffects))]
    public sealed class MedicReviewSupport : MonoBehaviour
    {
        [SerializeField, Min(0f)] float cooldown = 12f;

        PlayerStamina stamina;
        ReviewAbilityEffects effects;
        float readyAt;

        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);
        public float Stamina => stamina.Current;
        public float Maximum => stamina.Maximum;

        void Awake()
        {
            stamina = GetComponent<PlayerStamina>();
            effects = GetComponent<ReviewAbilityEffects>();
            stamina.SetDefinition(GetComponent<ScoutReconVisual>().Definition);
        }

        public void Tick(bool ready, bool sprinting, bool activate)
        {
            if (!isActiveAndEnabled) return;
            // This gauge demonstrates the self-restore without changing the review movement driver.
            stamina.Tick(sprinting, 1f, Time.deltaTime);
            if (!ready || !activate || Time.time < readyAt) return;
            stamina.RestoreTo(100f);
            readyAt = Time.time + cooldown;
            effects.Restore();
        }
    }
}
