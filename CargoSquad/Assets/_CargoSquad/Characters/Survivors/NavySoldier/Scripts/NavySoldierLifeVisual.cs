using CargoSquad.Combat;
using UnityEngine;

namespace CargoSquad.Visuals
{
    // Hit reactions already come from the recon driver. Forward the gameplay death and
    // revival signals when the review visual is mounted on a player with Health.
    [DefaultExecutionOrder(90)]
    [RequireComponent(typeof(ScoutReconVisual))]
    public sealed class NavySoldierLifeVisual : MonoBehaviour
    {
        Health health;
        ScoutReconVisual visual;
        bool down;

        void OnEnable()
        {
            visual = GetComponent<ScoutReconVisual>();
            health = GetComponentInParent<Health>();
            if (!health) return;
            health.Died += OnDeath;
            health.Changed += OnHealthChanged;
            if (health.IsDead) OnDeath();
        }

        void OnDisable()
        {
            if (!health) return;
            health.Died -= OnDeath;
            health.Changed -= OnHealthChanged;
        }

        void OnDeath()
        {
            down = true;
            visual.Die();
        }

        void OnHealthChanged(float current, float maximum)
        {
            if (!down || current <= 0) return;
            down = false;
            visual.ResetPose();
        }
    }
}
