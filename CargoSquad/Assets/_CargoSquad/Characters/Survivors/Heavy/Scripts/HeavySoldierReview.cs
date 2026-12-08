using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CargoSquad.Visuals
{
    // The physical parcel is authoritative. Scout's stand-in renders the lift and release.
    [DefaultExecutionOrder(60)]
    public sealed class HeavySoldierReview : MonoBehaviour
    {
        [SerializeField] ScoutReconPreview preview;
        [SerializeField] PlayerWeapon shotgun;
        [SerializeField] CargoItem crate;
        [SerializeField] Transform parcelMesh;
        ScoutReconVisual visual;
        CharacterAbility ability;
        ReviewAbilityEffects effects;
        PlayerController movement;
        Rigidbody body;
        CargoInteractor carrier;
        Health health;
        Vector3 lastAim;
        Vector3 groundParcel;

        void Awake() => preview.CaptureMode = true;

        void Start()
        {
            visual = preview.Scout;
            effects = visual.GetComponent<ReviewAbilityEffects>();
            body = shotgun.GetComponent<Rigidbody>();
            movement = shotgun.GetComponent<PlayerController>();
            ability = shotgun.GetComponent<CharacterAbility>();
            carrier = shotgun.GetComponent<CargoInteractor>();
            health = shotgun.GetComponent<Health>();
            visual.transform.SetParent(body.transform, true);
            var adapter = visual.GetComponent<SurvivorVisual>();
            shotgun.GetComponent<PlayerStamina>().SetDefinition(visual.Definition);
            health.ResetMaximum(visual.Definition.MaxHealth);
            shotgun.Equip(SurvivorKind.Heavy, adapter);
            ability.Configure(SurvivorKind.Heavy, adapter);
            visual.GetComponent<HeavySoldierHandling>().Bind(shotgun, ability, true, shotgun.GetComponentInChildren<WeaponFeedback>());
            carrier.SetCarrySocket(visual.CargoSocket);
            carrier.CarriedCargoChanged += CargoChanged;
            health.Died += visual.Die;
            health.HitReceived += Hit;
            lastAim = visual.transform.forward;
            groundParcel = crate.transform.position;
        }

        void Hit(Vector3? source, bool powerful) => visual.Hit();
        void CargoChanged(CargoItem item)
        {
            groundParcel = item ? parcelMesh.position : crate.transform.position;
            preview.Hold(item != null);
        }

        void LateUpdate()
        {
            if (!visual) return;
            if (effects) effects.ObserveBash(ability.IsCharging, ability.isActiveAndEnabled && !health.IsDead);
            var phase = visual.Phase;
            if (phase == ScoutReconVisual.LoadPhase.Holster || phase == ScoutReconVisual.LoadPhase.Unholster)
                parcelMesh.position = groundParcel;
            else if (phase == ScoutReconVisual.LoadPhase.Pickup || phase == ScoutReconVisual.LoadPhase.Drop)
            {
                Vector3 target = visual.CargoSocket.transform.TransformPoint(visual.CargoSocket.LocalCenterFor(crate.Size));
                parcelMesh.position = Vector3.Lerp(groundParcel, target, Mathf.SmoothStep(0, 1, visual.LoadProgress));
            }
        }

        void Update()
        {
            if (!visual) return;
            var keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.vKey.wasPressedThisFrame) preview.View.orthographicSize = preview.View.orthographicSize > 3 ? 1.55f : 6;
                if (keys.tKey.wasPressedThisFrame) visual.transform.Rotate(0,45,0);
                if (keys.hKey.wasPressedThisFrame) health.ApplyDamage(1);
                if (keys.xKey.wasPressedThisFrame) health.ApplyDamage(health.Maximum);
                if (keys.backspaceKey.wasPressedThisFrame && health.IsDead)
                {
                    health.ResetMaximum(visual.Definition.MaxHealth);
                    visual.ResetPose();
                    preview.Hold(carrier.CarriedCargo != null);
                }
            }
            bool ready = !health.IsDead && !carrier.CarriedCargo && visual.Phase == ScoutReconVisual.LoadPhase.Ready;
            ability.enabled = shotgun.enabled = ready;
            movement.enabled = visual.CanTravel && !health.IsDead;
            if (!movement.enabled) body.linearVelocity = Vector3.zero;
            var cam = preview.View;
            cam.transform.position = visual.transform.position + Vector3.up * .98f - cam.transform.forward * 8;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector3 direction = preview.CursorDirection(mouse.position.ReadValue());
                if (direction.sqrMagnitude > .0144f) lastAim = direction.normalized;
            }
            visual.SetMotion(body.linearVelocity, ready && (shotgun.ControlsFacing || (mouse != null && mouse.rightButton.isPressed)), lastAim);
            if (!carrier.CarriedCargo && visual.Phase == ScoutReconVisual.LoadPhase.Ready)
                parcelMesh.position = crate.transform.position;
        }

        void OnDestroy()
        {
            if (carrier) carrier.CarriedCargoChanged -= CargoChanged;
            if (health && visual) { health.Died -= visual.Die; health.HitReceived -= Hit; }
        }

        void OnGUI()
        {
            GUI.Box(new Rect(10,10,620,54),
                "WASD move   ·   Shift sprint   ·   Hold / release LMB to shoot   ·   RMB aim   ·   R reload\nQ bash   ·   E cargo   ·   T turn   ·   V zoom   ·   H hit   ·   X down   ·   Backspace revive");
        }
    }
}
