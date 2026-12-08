using CargoSquad.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CargoSquad.Visuals
{
    [DefaultExecutionOrder(85)]
    [RequireComponent(typeof(ScoutReconPreview))]
    public sealed class ScoutReviewBurstWeapon : MonoBehaviour
    {
        [SerializeField] WeaponDefinition ammunition;
        [SerializeField] AimingConeIndicator conePrefab;
        [SerializeField] Material feedbackMaterial;
        [SerializeField, Min(1)] int bulletsPerBurst = 3;
        [SerializeField, Min(.01f)] float bulletDelay = .10f;
        [SerializeField, Min(0)] float burstDelay = .30f;
        [SerializeField, Range(1, 160)] float coneAngle = 20;

        ScoutReconPreview preview;
        AimingConeIndicator cone;
        WeaponFeedback feedback;
        TacticalSurfaceImpact impacts;
        ReviewMuzzleFlash reviewFlash;
        AudioSource audioSource;
        Vector3 aim;
        int remaining;
        float nextShot, reloadUntil;
        bool aimed, pending, waitForRelease;

        public int Magazine { get; private set; }
        public int Reserve { get; private set; }
        public int Shots { get; private set; }
        public Vector3 LastOrigin { get; private set; }
        public Vector3 LastDirection { get; private set; }
        public AimingConeIndicator Cone => cone;
        public int FireCuesPlayed { get; private set; }
        public AudioSource Voice => audioSource;
        public WeaponDefinition Ammunition => ammunition;
        public string Status => reloadUntil > 0 ? "Reloading" : $"{ammunition.displayName} {Magazine}/{Reserve}";
        public bool InBurst => remaining > 0 || pending;

        void Awake()
        {
            preview = GetComponent<ScoutReconPreview>();
            impacts = preview.Scout.GetComponent<TacticalSurfaceImpact>();
            reviewFlash = preview.Scout.GetComponent<ReviewMuzzleFlash>();
            aim = preview.Scout.transform.forward;
            cone = Instantiate(conePrefab, transform);
            cone.Hide();
            feedback = new GameObject("Scout SMG feedback").AddComponent<WeaponFeedback>();
            feedback.transform.SetParent(transform, false);
            feedback.Initialize(feedbackMaterial);
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            ReviewSurvivorAudio.Ensure(gameObject);
            Magazine = ammunition.magazineCapacity;
            Reserve = ammunition.reserveAmmunition;
        }

        void Update()
        {
            var mouse = Mouse.current;
            var keys = Keyboard.current;
            bool holding = mouse != null && mouse.leftButton.isPressed;
            if (!holding) waitForRelease = false;
            bool ready = !preview.CaptureMode && !preview.IsDown && !preview.IsHolding &&
                preview.Scout.Phase == ScoutReconVisual.LoadPhase.Ready;
            if (!ready || (keys != null && keys.rKey.wasPressedThisFrame))
            {
                remaining = 0;
                reloadUntil = 0;
                aimed = false;
                waitForRelease = holding;
                feedback.Clear();
                return;
            }
            aimed = mouse != null && (holding || mouse.rightButton.isPressed || InBurst);
            if (aimed)
            {
                var direction = preview.CursorDirection(mouse.position.ReadValue());
                direction.y = 0;
                if (direction.sqrMagnitude >= .12f * .12f) aim = direction.normalized;
            }
            if (reloadUntil > 0)
            {
                if (Time.time < reloadUntil) return;
                int loaded = Mathf.Min(Reserve, ammunition.magazineCapacity - Magazine);
                Magazine += loaded;
                Reserve -= loaded;
                reloadUntil = 0;
            }
            if (keys != null && keys.fKey.wasPressedThisFrame && remaining == 0 &&
                Magazine < ammunition.magazineCapacity && Reserve > 0)
            {
                reloadUntil = Time.time + ammunition.reloadDuration;
                Play(ammunition.reloadClip);
                return;
            }
            if (Time.time < nextShot || waitForRelease) return;
            if (remaining == 0)
            {
                if (!holding) return;
                remaining = Mathf.Min(bulletsPerBurst, Magazine);
                if (remaining == 0)
                {
                    if (mouse.leftButton.wasPressedThisFrame) Play(ammunition.emptyClip);
                    return;
                }
            }
            remaining--;
            Magazine--;
            nextShot = Time.time + (remaining > 0 ? bulletDelay : burstDelay);
            pending = true;
            preview.Scout.ShootRapid(false);
            // Every committed round plays the definition's fire clip in the same frame its ammo is spent.
            if (Play(ammunition.fireClip)) FireCuesPlayed++;
        }

        void LateUpdate()
        {
            var muzzle = preview.Scout.MuzzlePoint;
            if (aimed || pending)
                cone.Show(muzzle.position, aim, ammunition.range, coneAngle);
            else cone.Hide();
            if (!pending) return;
            pending = false;
            Shots++;
            LastOrigin = muzzle.position;
            LastDirection = Quaternion.AngleAxis(Random.Range(-coneAngle * .5f, coneAngle * .5f), Vector3.up) * aim;
            Vector3 end = LastOrigin + LastDirection * ammunition.range;
            RaycastHit? nearest = null;
            foreach (var hit in Physics.RaycastAll(LastOrigin, LastDirection, ammunition.range, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(preview.Scout.transform)) continue;
                if (!nearest.HasValue || hit.distance < nearest.Value.distance) nearest = hit;
            }
            if (nearest.HasValue)
            {
                var hit = nearest.Value;
                end = hit.point;
                var target = hit.collider.GetComponentInParent<IDamageable>();
                if (target is Health health) health.ApplyDamage(ammunition.damage, end, hit.normal);
                else target?.ApplyDamage(ammunition.damage);
                if (target == null && impacts) impacts.PlaySurfaceHit(hit);
            }
            feedback.Segment(LastOrigin, end, ammunition.effectColor, .012f);
            if (reviewFlash) reviewFlash.Fire();
            else feedback.Spark(LastOrigin + LastDirection * .023f, ammunition.effectColor, .027f);
        }

        bool Play(AudioClip clip)
        {
            if (!clip) return false;
            audioSource.PlayOneShot(clip, ammunition.volume);
            return true;
        }
    }
}
