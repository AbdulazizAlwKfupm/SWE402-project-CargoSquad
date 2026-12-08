using System.Collections.Generic;
using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Visuals;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace CargoSquad.Player
{
    public enum SurvivorKind { Heavy, Medic, Scout, Navy }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController), typeof(PlayerStamina), typeof(Health))]
    public sealed class CharacterAbility : MonoBehaviour
    {
        [Header("Heavy / shoulder bash")]
        [SerializeField, Min(0.1f)] private float chargeSpeed = 11f;
        [SerializeField, Min(0.1f)] private float chargeDistance = 3f;
        [SerializeField, Min(0f)] private float chargeDamage = 35f;
        [SerializeField, Min(0f)] private float chargeCooldown = 4f;
        [Header("Medic / second wind")]
        [SerializeField, Min(0f)] private float medicCooldown = 12f;

        [Header("Scout / cargo scan")]
        [SerializeField,Min(0)] private float scoutCooldown=15f;
        [SerializeField,Min(.1f)] private float scanDuration=5f;
        [SerializeField,Min(1)] private float scanRadius=20f;
        [Header("Navy / ammunition overdrive")]
        [SerializeField,Min(0)] private float navyCooldown=15f;
        [SerializeField,Min(.1f)] private float overdriveDuration=5f;
        private float activeUntil;
        public bool ScanActive=>Kind==SurvivorKind.Scout && Time.time<activeUntil && !health.IsDead && (!carrier || !carrier.CarriedCargo);
        public bool UnlimitedAmmo=>Kind==SurvivorKind.Navy && Time.time<activeUntil && !health.IsDead && (!carrier || !carrier.CarriedCargo);
        public float ScanRadius=>scanRadius;
        public float ScanTimeRemaining => ScanActive ? activeUntil - Time.time : 0f;
        private Rigidbody body;
        private CapsuleCollider capsule;
        private PlayerStamina stamina;
        private CargoInteractor carrier;
        private Health health;
        private SurvivorVisual visual;
        private ReviewAbilityEffects visualEffects;
        private ScoutReconVisual rig;
        private NavyReviewRifleGlow rifleGlow;
        private bool poweredLastFrame;
        private float powerStarted, glowFadesAt;
        private float readyAt;
        private float remaining;
        private Vector3 direction;
        private bool selected;
        private bool waitForRelease;
        private int blockedThroughFrame;
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>();

        public SurvivorKind Kind { get; private set; }
        public bool IsCharging => remaining > 0f;
        /// <summary>Presentation cue raised once, after the Medic restore has already been applied.</summary>
        public event System.Action MedicRestoreActivated;
        /// <summary>Presentation cue raised once, after a successful Scout scan activation.</summary>
        public event System.Action ScoutScanActivated;
        /// <summary>Presentation cue raised once, after a successful Navy unlimited-ammo activation.</summary>
        public event System.Action NavyOverdriveActivated;
        public float CooldownDuration => Kind switch {SurvivorKind.Heavy=>chargeCooldown,SurvivorKind.Medic=>medicCooldown,SurvivorKind.Scout=>scoutCooldown,_=>navyCooldown};
        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);
        public float ChargeDistance => chargeDistance;
        public float ChargeSpeed => chargeSpeed;
        public float ChargeDamage => chargeDamage * (stamina && stamina.Definition ? stamina.Definition.DamageStrength : 1f);

        private void Awake()
        {
            body = GetComponent<Rigidbody>(); capsule = GetComponent<CapsuleCollider>();
            stamina = GetComponent<PlayerStamina>(); carrier = GetComponent<CargoInteractor>();
            health = GetComponent<Health>();
        }

        public void Configure(SurvivorKind kind, SurvivorVisual activeVisual, bool useApprovedPresentation = false)
        {
            ClearPresentation();
            CancelCharge(); Kind = kind; visual = activeVisual;
            visualEffects = useApprovedPresentation && visual ? visual.GetComponent<ReviewAbilityEffects>() : null;
            rig = visual ? visual.GetComponent<ScoutReconVisual>() : null;
            rifleGlow = useApprovedPresentation && visual ? visual.GetComponent<NavyReviewRifleGlow>() : null;
            selected = true; readyAt = 0f;activeUntil=0;
            // Guard both event orderings: Start on pointer-up and a press still held when UI disappears.
            blockedThroughFrame = Time.frameCount + 1; waitForRelease = true;
        }

        private void Update()
        {
            if (waitForRelease && Time.frameCount > blockedThroughFrame &&
                (Mouse.current == null || !Mouse.current.leftButton.isPressed) && (Gamepad.current==null || !Gamepad.current.leftShoulder.isPressed)) waitForRelease = false;
            if ((Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame) || (Gamepad.current!=null && Gamepad.current.leftShoulder.wasPressedThisFrame)) TryActivate();
            bool eligible = visual && visual.gameObject.activeInHierarchy && !health.IsDead &&
                (!carrier || !carrier.CarriedCargo);
            if (!eligible)
            {
                CancelCharge();
                activeUntil = 0;
                ClearPresentation();
                return;
            }
            if (Kind == SurvivorKind.Heavy && visualEffects) visualEffects.ObserveBash(IsCharging, true);
            if (Kind == SurvivorKind.Navy && rifleGlow)
            {
                if (poweredLastFrame && !UnlimitedAmmo)
                {
                    glowFadesAt = Time.time + .26f;
                    if (visualEffects && rig) visualEffects.Ammo(rig.MuzzlePoint, false);
                }
                poweredLastFrame = UnlimitedAmmo;
                float remaining = Mathf.Clamp01((glowFadesAt - Time.time) / .26f);
                float power = UnlimitedAmmo ? 1f + .38f * (1f - Mathf.SmoothStep(0f, 1f, (Time.time - powerStarted) / .22f)) :
                    Mathf.SmoothStep(0f, 1f, remaining) * (.8f + .2f * Mathf.Cos(Time.time * 66f));
                rifleGlow.SetPower(1.45f * power);
            }
        }

        public bool PointerOverUI()
        {
            if (PlayerInputContext.GamepadInUse || Mouse.current == null) return false;
            Vector2 position = Mouse.current.position.ReadValue();
            var legacyHud = FindFirstObjectByType<CargoSquad.UI.CargoMissionOverlay>();
            if (legacyHud && legacyHud.ContainsScreenPoint(position)) return true;
            if (!EventSystem.current) return false;
            var pointer = new PointerEventData(EventSystem.current) { position = position };
            uiHits.Clear(); EventSystem.current.RaycastAll(pointer, uiHits);
            return uiHits.Count > 0;
        }

        public bool TryActivate()
        {
            if (!enabled || !selected || !visual || !visual.gameObject.activeInHierarchy ||
                Time.timeScale <= 0f || health.IsDead || (carrier && carrier.CarriedCargo) ||
                (rig && rig.Phase != ScoutReconVisual.LoadPhase.Ready) ||
                waitForRelease || Time.frameCount <= blockedThroughFrame || IsCharging ||
                CooldownRemaining > 0f || PointerOverUI()) return false;
            if (Kind == SurvivorKind.Medic)
            {
                stamina.RestoreTo(100f);
                if (visualEffects) visualEffects.Restore();
                readyAt = Time.time + medicCooldown;
                MedicRestoreActivated?.Invoke();
            }
            else if(Kind==SurvivorKind.Scout || Kind==SurvivorKind.Navy)
            {
                activeUntil=Time.time+(Kind==SurvivorKind.Scout?scanDuration:overdriveDuration);
                readyAt=Time.time+CooldownDuration;
                if (Kind == SurvivorKind.Navy)
                {
                    GetComponent<PlayerWeapon>().CancelReload();
                    powerStarted = Time.time;
                    if (visualEffects && rig) visualEffects.Ammo(rig.MuzzlePoint, true);
                    NavyOverdriveActivated?.Invoke();
                }
                else
                {
                    if (visualEffects) visualEffects.Scan();
                    ScoutScanActivated?.Invoke();
                }
            }
            else
            {
                direction = Vector3.ProjectOnPlane(visual.transform.forward, Vector3.up).normalized;
                remaining = chargeDistance;
                readyAt = Time.time + chargeCooldown;
                if (visual.Animator && !visual.GetComponent<HeavySoldierHandling>())
                {
                    visual.Animator.SetFloat("BashSpeed", 0.65f / (chargeDistance / chargeSpeed + 0.08f));
                    visual.Animator.SetTrigger("Bash");
                }
            }
            return true;
        }

        // Called only by PlayerController's existing FixedUpdate: one owner of gameplay velocity.
        public bool TryGetChargeVelocity(float seconds, out Vector3 velocity)
        {
            velocity = Vector3.zero;
            if (!IsCharging) return false;
            if (health.IsDead || (carrier && carrier.CarriedCargo)) { CancelCharge(); return true; }
            float step = Mathf.Min(chargeSpeed * seconds, remaining);
            const float skin = 0.025f;
            Vector3 scale = transform.lossyScale;
            float radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float half = Mathf.Max(radius, capsule.height * Mathf.Abs(scale.y) * 0.5f);
            Vector3 center = transform.TransformPoint(capsule.center);
            Vector3 upper = center + Vector3.up * (half - radius);
            Vector3 lower = center - Vector3.up * (half - radius);
            var hits = Physics.CapsuleCastAll(lower, upper, Mathf.Max(0.01f, radius - skin), direction,
                step + skin, ~0, QueryTriggerInteraction.Ignore);
            RaycastHit? nearest = null;
            foreach (var hit in hits)
            {
                if (hit.collider.attachedRigidbody == body || hit.collider.transform.IsChildOf(transform) ||
                    Vector3.Dot(hit.normal, Vector3.up) > 0.65f) continue;
                if (!nearest.HasValue || hit.distance < nearest.Value.distance) nearest = hit;
            }
            if (nearest.HasValue)
            {
                step = Mathf.Clamp(nearest.Value.distance - skin, 0f, step);
                var hit = nearest.Value;
                var target = hit.collider.GetComponentInParent<IDamageable>();
                if (target is Health healthTarget)
                    healthTarget.ApplyDamage(ChargeDamage, hit.distance > 0f ? hit.point : null,
                        hit.distance > 0f ? hit.normal : -direction);
                else target?.ApplyDamage(ChargeDamage);
                remaining = 0f;
            }
            else remaining = Mathf.Max(0f, remaining - step);
            velocity = direction * (step / Mathf.Max(seconds, 0.0001f));
            return true;
        }

        public void CancelCharge() => remaining = 0f;
        private void ClearPresentation()
        {
            poweredLastFrame = false;
            glowFadesAt = 0;
            if (rifleGlow) rifleGlow.SetPower(0f);
            if (visualEffects) visualEffects.Clear();
        }

        private void OnDisable()
        {
            CancelCharge();
            activeUntil = 0;
            ClearPresentation();
        }
    }
}
