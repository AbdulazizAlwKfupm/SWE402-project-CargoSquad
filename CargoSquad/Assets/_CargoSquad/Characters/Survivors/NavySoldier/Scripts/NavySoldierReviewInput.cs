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
        [SerializeField] TacticalShotgunFlash muzzleFlash;
        [SerializeField, Range(0, 3)] float spreadDegrees;
        [SerializeField, Min(.1f)] float unlimitedAmmoDuration = 5f;
        [SerializeField, Min(0)] float abilityCooldown = 15f;
        [SerializeField, Range(0, 1)] float abilityFeedbackIntensity = .65f;
        ScoutReconPreview preview;
        WeaponFeedback feedback;
        LineRenderer sight, accent;
        TacticalShotgunFlash flash;
        AudioSource audioSource;
        float activeUntil, cooldownUntil, reloadUntil;
        bool aimed, pending;
        public int Magazine { get; private set; }
        public int Reserve { get; private set; }
        public int Shots { get; private set; }
        public bool Unlimited => Time.time < activeUntil;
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
            spawn = actor.position;
            heading = actor.rotation;
            Magazine = rifle.magazineCapacity;
            Reserve = rifle.reserveAmmunition;
            feedback = new GameObject("Rifle feedback").AddComponent<WeaponFeedback>();
            feedback.transform.SetParent(transform, false);
            feedback.Initialize(feedbackMaterial);
            sight = MakeLine("Rifle sight", .008f);
            accent = MakeLine("Unlimited ammo accent", .014f);
            if (muzzleFlash) flash = Instantiate(muzzleFlash, preview.Scout.MuzzlePoint, false);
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
                activeUntil = reloadUntil = 0;
            }
            if (keyboard.vKey.wasPressedThisFrame)
                preview.View.orthographicSize = preview.View.orthographicSize > 3 ? 1.35f : 6;
            if (keyboard.xKey.wasPressedThisFrame) { visual.Die(); down = true; activeUntil = reloadUntil = 0; aimed = false; }
            if (down) return;
            if (keyboard.hKey.wasPressedThisFrame) visual.Hit();
            if (keyboard.tKey.wasPressedThisFrame) actor.Rotate(0, 45, 0);
            if (keyboard.eKey.wasPressedThisFrame)
            {
                carrying = !carrying;
                activeUntil = reloadUntil = 0;
                preview.Hold(carrying);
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
            if (ready && keyboard.qKey.wasPressedThisFrame && !Unlimited && Time.time >= cooldownUntil)
            {
                activeUntil = Time.time + unlimitedAmmoDuration;
                cooldownUntil = activeUntil + abilityCooldown;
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
            if (!ready || !fire || reloadUntil > 0 || Time.time < nextShot) return;
            if (!Unlimited && Magazine == 0)
            {
                if (mouse.leftButton.wasPressedThisFrame) Play(rifle.emptyClip);
                return;
            }
            if (!Unlimited) Magazine--;
            nextShot = Time.time + 1f / rifle.shotsPerSecond;
            pending = true;
            visual.Shoot();
            Play(rifle.fireClip);
        }

        void LateUpdate()
        {
            var muzzle = preview.Scout.MuzzlePoint;
            Vector3 origin = muzzle.position;
            Vector3 axis = muzzle.forward;
            sight.enabled = aimed;
            accent.enabled = Unlimited && abilityFeedbackIntensity > 0;
            if (accent.enabled)
                Draw(accent, origin + muzzle.up * .019f - axis * .04f,
                    origin + muzzle.up * .019f - axis * .17f, new Color(.18f, .88f, 1f, abilityFeedbackIntensity));
            if (aimed)
                Draw(sight, origin, Trace(origin, axis, false), new Color(.25f, .9f, 1f, .66f));
            if (!pending) return;
            pending = false;
            var direction = Quaternion.AngleAxis(Random.Range(-spreadDegrees, spreadDegrees), Vector3.up) * axis;
            LastShotOrigin = origin;
            LastShotDirection = direction;
            Shots++;
            feedback.Segment(origin, Trace(origin, direction, true), rifle.effectColor, .012f);
            if (flash) flash.Burst(direction);
        }

        Vector3 Trace(Vector3 origin, Vector3 direction, bool damage)
        {
            RaycastHit? nearest = null;
            foreach (var hit in Physics.RaycastAll(origin, direction, rifle.range, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(actor)) continue;
                if (!nearest.HasValue || hit.distance < nearest.Value.distance) nearest = hit;
            }
            if (!nearest.HasValue) return origin + direction * rifle.range;
            var contact = nearest.Value;
            if (damage)
            {
                var target = contact.collider.GetComponentInParent<IDamageable>();
                if (target is Health health) health.ApplyDamage(rifle.damage, contact.point, contact.normal);
                else target?.ApplyDamage(rifle.damage);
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

        void OnGUI()
        {
            string status = Unlimited ? $"Unlimited ammo {activeUntil - Time.time:F1}s" :
                reloadUntil > 0 ? "Reloading" :
                Time.time < cooldownUntil ? $"Q cooldown {cooldownUntil - Time.time:F1}s" : "Q unlimited ammo";
            GUI.Box(new Rect(10, 10, 610, 70),
                $"WASD move   ·   Shift sprint   ·   RMB aim   ·   Hold LMB fire   ·   E cargo\n" +
                $"R reload   ·   T turn   ·   V zoom   ·   H hit   ·   X death   ·   Backspace reset\n" +
                $"Rifle {Magazine}/{Reserve}   ·   {status}");
        }
    }
}
