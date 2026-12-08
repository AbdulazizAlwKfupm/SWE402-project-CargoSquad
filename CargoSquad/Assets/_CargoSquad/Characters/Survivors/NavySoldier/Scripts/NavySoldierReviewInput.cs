using CargoSquad.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CargoSquad.Visuals
{
    // The shared preview owns cursor projection and the sample cargo's presentation.
    // This scene supplies Navy controls and reads cadence from the existing rifle definition.
    [DefaultExecutionOrder(85)]
    [RequireComponent(typeof(ScoutReconPreview))]
    public sealed class NavySoldierReviewInput : MonoBehaviour
    {
        [SerializeField] WeaponDefinition rifle;
        [SerializeField] Material feedbackMaterial;
        [SerializeField] AimingConeIndicator medicConePrefab;
        [SerializeField, Range(8f, 90f)] float medicConeAngle = 45f;
        [SerializeField, Min(.1f)] float medicRange = 4f;
        [SerializeField, Range(0, 3)] float spreadDegrees;
        [SerializeField, Min(.1f)] float unlimitedAmmoDuration = 5f;
        [SerializeField, Min(0)] float abilityCooldown = 15f;
        [SerializeField, Range(0, 1)] float abilityFeedbackIntensity = .65f;
        ScoutReconPreview preview;
        WeaponFeedback feedback;
        TacticalSurfaceImpact impacts;
        LineRenderer sight, accent, receiverAccent;
        ReviewMuzzleFlash reviewFlash;
        ReviewAbilityEffects abilityEffects;
        MedicReviewSupport medic;
        NavyReviewRifleGlow rifleGlow;
        AimingConeIndicator medicCone;
        bool ammoWasActive;
        AudioSource audioSource;
        float activeUntil, cooldownUntil, reloadUntil;
        bool aimed, pending;
        public int Magazine { get; private set; }
        public int Reserve { get; private set; }
        public int Shots { get; private set; }
        public bool Unlimited => Time.time < activeUntil;
        float FiringRange => medic ? medicRange : rifle.range;
        public Vector3 LastShotOrigin { get; private set; }
        public Vector3 LastShotDirection { get; private set; }
        public LineRenderer AimLine => sight;
        Transform actor;
        Vector3 spawn;
        Quaternion heading;
        bool carrying, down;
        float nextShot;

        void Awake()
        {
            preview = GetComponent<ScoutReconPreview>();
            preview.CaptureMode = true;
            actor = preview.Scout.transform;
            impacts = actor.GetComponent<TacticalSurfaceImpact>();
            reviewFlash = actor.GetComponent<ReviewMuzzleFlash>();
            abilityEffects = actor.GetComponent<ReviewAbilityEffects>();
            medic = actor.GetComponent<MedicReviewSupport>();
            rifleGlow = actor.GetComponent<NavyReviewRifleGlow>();
            if (medic && medicConePrefab)
            {
                medicCone = Instantiate(medicConePrefab, transform);
                medicCone.Hide();
            }
            spawn = actor.position;
            heading = actor.rotation;
            Magazine = rifle.magazineCapacity;
            Reserve = rifle.reserveAmmunition;
            feedback = new GameObject("Rifle feedback").AddComponent<WeaponFeedback>();
            feedback.transform.SetParent(transform, false);
            feedback.Initialize(feedbackMaterial);
            sight = MakeLine("Rifle sight", .008f);
            accent = MakeLine("Unlimited ammo accent", .017f);
            if (rifleGlow) receiverAccent = MakeLine("Unlimited ammo receiver accent", .020f);
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            ReviewSurvivorAudio.Ensure(gameObject);
        }

        LineRenderer MakeLine(string label, float width)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = feedbackMaterial;
            line.positionCount = 2;
            line.widthMultiplier = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.enabled = false;
            return line;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null) return;
            var visual = preview.Scout;
            if (keyboard.backspaceKey.wasPressedThisFrame)
            {
                carrying = down = false;
                preview.Hold(false);
                actor.SetPositionAndRotation(spawn, heading);
                visual.ResetPose();
                if (abilityEffects) abilityEffects.Clear();
                activeUntil = reloadUntil = 0;
            }
            if (keyboard.vKey.wasPressedThisFrame)
                preview.View.orthographicSize = preview.View.orthographicSize > 3 ? 1.35f : 6;
            if (keyboard.xKey.wasPressedThisFrame)
            {
                visual.Die();
                down = true;
                activeUntil = reloadUntil = 0;
                aimed = false;
                if (abilityEffects) abilityEffects.Clear();
            }
            if (down) return;
            if (keyboard.hKey.wasPressedThisFrame) visual.Hit();
            if (keyboard.tKey.wasPressedThisFrame) actor.Rotate(0, 45, 0);
            if (keyboard.eKey.wasPressedThisFrame)
            {
                carrying = !carrying;
                activeUntil = reloadUntil = 0;
                preview.Hold(carrying);
                if (abilityEffects) abilityEffects.Clear();
            }

            var direction = new Vector3(keyboard.dKey.ReadValue() - keyboard.aKey.ReadValue(), 0,
                                        keyboard.wKey.ReadValue() - keyboard.sKey.ReadValue()).normalized;
            float speed = carrying ? ScoutReconVisual.CarryRate :
                keyboard.leftShiftKey.isPressed ? visual.Definition.RunSpeed : visual.Definition.WalkSpeed;
            Vector3 velocity = visual.CanTravel ? direction * speed : Vector3.zero;
            actor.position += velocity * Time.deltaTime;
            var camera = preview.View;
            camera.transform.position = actor.position + Vector3.up * .85f - camera.transform.forward * 8;
            bool ready = !carrying && visual.Phase == ScoutReconVisual.LoadPhase.Ready;
            bool activate = keyboard.qKey.wasPressedThisFrame;
            if (medic) medic.Tick(ready, !carrying && keyboard.leftShiftKey.isPressed && velocity.sqrMagnitude > .01f, activate);
            else if (ready && activate && !Unlimited && Time.time >= cooldownUntil)
            {
                activeUntil = Time.time + unlimitedAmmoDuration;
                cooldownUntil = activeUntil + abilityCooldown;
                if (abilityEffects && abilityFeedbackIntensity > 0f) abilityEffects.Ammo(visual.MuzzlePoint, true);
                reloadUntil = 0;
            }
            if (reloadUntil > 0 && Time.time >= reloadUntil)
            {
                int loaded = Mathf.Min(Reserve, rifle.magazineCapacity - Magazine);
                Magazine += loaded;
                Reserve -= loaded;
                reloadUntil = 0;
            }
            if (ready && !Unlimited && reloadUntil == 0 && keyboard.rKey.wasPressedThisFrame &&
                Magazine < rifle.magazineCapacity && Reserve > 0)
            {
                reloadUntil = Time.time + rifle.reloadDuration;
                Play(rifle.reloadClip);
            }
            bool fire = mouse != null && mouse.leftButton.isPressed;
            aimed = ready && mouse != null && (fire || mouse.rightButton.isPressed);
            visual.SetMotion(velocity, aimed, mouse != null ? preview.CursorDirection(mouse.position.ReadValue()) : Vector3.zero);
            bool trigger = medic ? mouse != null && mouse.leftButton.wasPressedThisFrame : fire;
            if (!ready || !trigger || reloadUntil > 0 || Time.time < nextShot) return;
            if (!Unlimited && Magazine == 0)
            {
                if (mouse.leftButton.wasPressedThisFrame) Play(rifle.emptyClip);
                return;
            }
            if (!Unlimited) Magazine--;
            nextShot = Time.time + 1f / rifle.shotsPerSecond;
            pending = true;
            if (medic) visual.Shoot();
            else visual.ShootRapid(true);
            Play(rifle.fireClip);
        }

        void LateUpdate()
        {
            var muzzle = preview.Scout.MuzzlePoint;
            Vector3 origin = muzzle.position;
            Vector3 axis = muzzle.forward;
            sight.enabled = aimed && !medicCone;
            bool ammoActive = Unlimited;
            if (ammoWasActive && !ammoActive && activeUntil > 0f && abilityEffects && abilityFeedbackIntensity > 0f)
                abilityEffects.Ammo(muzzle, false);
            ammoWasActive = ammoActive;
            DrawAmmoPower(muzzle, ammoActive);
            if (medicCone)
            {
                if (aimed)
                    medicCone.Show(origin, Vector3.ProjectOnPlane(axis, Vector3.up).normalized, FiringRange, medicConeAngle);
                else medicCone.Hide();
            }
            else if (aimed)
                Draw(sight, origin, Trace(origin, axis, false), new Color(.25f, .9f, 1f, .66f));
            if (!pending) return;
            pending = false;
            var direction = Quaternion.AngleAxis(Random.Range(-spreadDegrees, spreadDegrees), Vector3.up) * axis;
            LastShotOrigin = origin;
            LastShotDirection = direction;
            Shots++;
            feedback.Segment(origin, Trace(origin, direction, true), rifle.effectColor, .012f);
            if (reviewFlash) reviewFlash.Fire();
        }

        void DrawAmmoPower(Transform muzzle, bool active)
        {
            const float fadeLength = .24f;
            float afterExpiry = Time.time - activeUntil;
            bool ending = activeUntil > 0f && !active && afterExpiry < fadeLength;
            bool show = (active || ending) && abilityFeedbackIntensity > 0f;
            accent.enabled = show;
            if (receiverAccent) receiverAccent.enabled = show;
            if (!show)
            {
                if (rifleGlow) rifleGlow.SetPower(0f);
                return;
            }

            float elapsed = unlimitedAmmoDuration + afterExpiry;
            float pulse = 1f + .38f * (1f - Mathf.SmoothStep(0f, 1f, elapsed / .22f));
            float fade = ending ? (1f - Mathf.SmoothStep(0f, 1f, afterExpiry / fadeLength)) *
                (.8f + .2f * Mathf.Cos(afterExpiry * 66f)) : 1f;
            float power = abilityFeedbackIntensity * pulse * fade;
            if (rifleGlow) rifleGlow.SetPower(1.45f * power);

            var tint = new Color(.23f, .86f, 1f, Mathf.Clamp01(power * 1.32f));
            Draw(accent, muzzle.position + muzzle.up * .028f - muzzle.forward * .045f,
                muzzle.position + muzzle.up * .030f - muzzle.forward * .225f, tint);
            if (receiverAccent)
                Draw(receiverAccent, muzzle.position + muzzle.up * .056f - muzzle.forward * .30f,
                    muzzle.position + muzzle.up * .056f - muzzle.forward * .51f, tint);
        }

        Vector3 Trace(Vector3 origin, Vector3 direction, bool damage)
        {
            RaycastHit? nearest = null;
            foreach (var hit in Physics.RaycastAll(origin, direction, FiringRange, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(actor)) continue;
                if (!nearest.HasValue || hit.distance < nearest.Value.distance) nearest = hit;
            }
            if (!nearest.HasValue) return origin + direction * FiringRange;
            var contact = nearest.Value;
            if (damage)
            {
                var target = contact.collider.GetComponentInParent<IDamageable>();
                if (target is Health health) health.ApplyDamage(rifle.damage, contact.point, contact.normal);
                else target?.ApplyDamage(rifle.damage);
                if (target == null && impacts) impacts.PlaySurfaceHit(contact);
            }
            return contact.point;
        }

        static void Draw(LineRenderer line, Vector3 start, Vector3 end, Color color)
        {
            line.startColor = line.endColor = color;
            line.SetPosition(0, start);
            line.SetPosition(1, end);
        }

        void Play(AudioClip clip)
        {
            if (clip) audioSource.PlayOneShot(clip, rifle.volume);
        }

        void OnDisable()
        {
            if (rifleGlow) rifleGlow.SetPower(0f);
            if (accent) accent.enabled = false;
            if (receiverAccent) receiverAccent.enabled = false;
            if (medicCone) medicCone.Hide();
        }

        void OnGUI()
        {
            string status = Unlimited ? $"Unlimited ammo {activeUntil - Time.time:F1}s" :
                reloadUntil > 0 ? "Reloading" :
                Time.time < cooldownUntil ? $"Q cooldown {cooldownUntil - Time.time:F1}s" : "Q unlimited ammo";
            if (medic)
                status = $"Stamina {medic.Stamina:F0}/{medic.Maximum:F0}   Â·   " +
                    (medic.CooldownRemaining > 0f ? $"Q restore {medic.CooldownRemaining:F1}s" : "Q self-restore");
            string weaponName = medic ? "Stun gun" : "Rifle";
            GUI.Box(new Rect(10, 10, 610, 70),
                $"WASD move   Â·   Shift sprint   Â·   RMB aim   Â·   {(medic ? "Click LMB fire" : "Hold LMB fire")}   Â·   E cargo\n" +
                $"R reload   Â·   T turn   Â·   V zoom   Â·   H hit   Â·   X death   Â·   Backspace reset\n" +
                $"{weaponName} {Magazine}/{Reserve}   Â·   {status}");
        }
    }
}
