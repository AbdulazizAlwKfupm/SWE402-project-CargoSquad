using System;
using CargoSquad.Cargo;
using CargoSquad.Player;
using CargoSquad.Visuals;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CargoSquad.Combat
{
    [DisallowMultipleComponent, RequireComponent(typeof(Health), typeof(CargoInteractor))]
    public sealed class PlayerWeapon : MonoBehaviour
    {
        [SerializeField] private WeaponDefinition heavyWeapon, medicWeapon, scoutWeapon, navyWeapon;
        [SerializeField] private AimingConeIndicator conePrefab;
        [SerializeField] private Material feedbackMaterial;
        [SerializeField] private LayerMask hitMask = ~0;
        [SerializeField] private Camera aimCamera;
        [SerializeField] private float groundHeight;
        [SerializeField] private float groundOffset = .035f;
        [SerializeField] private int spreadSeed = 402;
        private Health health;
        private CargoInteractor carrier;
        private CharacterAbility ability;
        private PlayerController movement;
        private PlayerStamina stamina;
        private CargoSquad.Missions.CargoExtraction mission;
        private SurvivorVisual visual;
        private ScoutReconVisual genericVisual;
        private AimingConeIndicator cone;
        private WeaponFeedback feedback;
        private ReviewMuzzleFlash muzzleFlash;
        private TacticalSurfaceImpact surfaceImpact;
        private AudioSource audioSource;
        private AudioSource shellReloadSource;
        private bool finishingShellReload;
        private System.Random random;
        private float nextShot, reloadEnds, facingUntil, noticeUntil;
        private string notice;
        private bool waitForRelease;
        private bool aimArmed;
        private bool lastGamepad;
        private int burstRemaining;
        private bool hasFocus = true;
        private bool productionPixelWeapon;
        private int equipFrame;
        public WeaponDefinition Definition { get; private set; }
        public int Magazine { get; private set; }
        public int Reserve { get; private set; }
        public bool Reloading { get; private set; }
        public Vector3 AimDirection { get; private set; } = Vector3.forward;
        public bool IsAiming { get; private set; }
        public Transform ActiveWeaponVisual => visual ? visual.Weapon : null;
        public bool ControlsFacing => CanUse && (IsAiming || Time.time < facingUntil);
        public float EffectiveRange => genericVisual && ability.Kind == SurvivorKind.Medic ? 4f :
            genericVisual && ability.Kind == SurvivorKind.Scout ? 4.5f : stamina && stamina.Definition && stamina.Definition.ShootingRange>0 ? stamina.Definition.ShootingRange : Definition?Definition.range:0;
        public Vector3 ShotOrigin => genericVisual && genericVisual.MuzzlePoint ? genericVisual.MuzzlePoint.position : GetComponent<CapsuleCollider>().bounds.center+Vector3.up*(stamina && stamina.Definition?stamina.Definition.ShotHeightOffset:0);
        public bool UsesPixelMuzzle => muzzleFlash;
        public bool ConeVisible => cone && cone.Visible;
        public bool CanUse => isActiveAndEnabled && Definition && visual && visual.gameObject.activeInHierarchy &&
            (!genericVisual || genericVisual.Phase==ScoutReconVisual.LoadPhase.Ready) && movement && movement.enabled && hasFocus && !health.IsDead && Time.timeScale > 0 && !ability.IsCharging &&
            (!mission || !mission.IsComplete) &&
            (!carrier.CarriedCargo || Definition.supportsCarrying);
        public float EffectiveConeAngle => genericVisual && ability.Kind == SurvivorKind.Medic ? 45f :
            genericVisual && ability.Kind == SurvivorKind.Scout ? 20f :
            genericVisual && ability.Kind == SurvivorKind.Navy ? 0f : Definition ? Mathf.Min(160, Definition.coneAngle *
            (carrier.CarriedCargo ? Definition.carryingSpreadMultiplier : 1) *
            (((Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed) || (PlayerInputContext.GamepadInUse && Gamepad.current.leftTrigger.ReadValue()>=PlayerInputContext.TriggerThreshold)) &&
             GetComponent<Rigidbody>().linearVelocity.sqrMagnitude > .1f ? Definition.sprintSpreadMultiplier : 1)) : 0;
        public string HudText => !Definition ? "" : $"{Definition.displayName}  {Magazine} / {Reserve}" +
            (Reloading ? "   RELOADING" : Time.time < noticeUntil ? "   " + notice : "");
        public event Action Changed;
        public event Action Fired;
        public event Action<Transform> ShotgunFired;
        public event Action<Vector3, Transform> StunShotResolved;
        // Audible reload cues only; never forwarded to AI GameplayNoise.
        public event Action<AudioClip> ReloadCuePlayed;

        private void Awake()
        {
            health = GetComponent<Health>(); carrier = GetComponent<CargoInteractor>();
            ability = GetComponent<CharacterAbility>(); movement = GetComponent<PlayerController>(); stamina = GetComponent<PlayerStamina>();
            mission = FindFirstObjectByType<CargoSquad.Missions.CargoExtraction>();
            if (!aimCamera) aimCamera = Camera.main;
            random = new System.Random(spreadSeed);
            if (conePrefab) { cone = Instantiate(conePrefab); cone.Hide(); }
            var obj = new GameObject("Weapon feedback"); obj.transform.SetParent(transform, false);
            feedback = obj.AddComponent<WeaponFeedback>(); feedback.Initialize(feedbackMaterial);
            audioSource = gameObject.AddComponent<AudioSource>(); audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0;
            shellReloadSource = gameObject.AddComponent<AudioSource>();
            shellReloadSource.playOnAwake = false; shellReloadSource.spatialBlend = 0;
        }
        private void OnEnable() { if (health) health.Died += CancelReload; }
        public bool RestoringState {get;private set;}
        public WeaponDefinition GetDefinition(SurvivorKind kind)=>kind switch {SurvivorKind.Heavy=>heavyWeapon,SurvivorKind.Medic=>medicWeapon,SurvivorKind.Scout=>scoutWeapon,_=>navyWeapon};
        public void RestoreAmmo(int magazine,int reserve)
        {
            RestoringState=true;Magazine=Mathf.Clamp(magazine,0,Definition?Definition.magazineCapacity:0);Reserve=Mathf.Max(0,reserve);Changed?.Invoke();RestoringState=false;
        }
        public void AddReserve(int amount) {if(amount<=0)return;Reserve+=amount;Changed?.Invoke();}
        public void Equip(SurvivorKind kind, SurvivorVisual activeVisual, bool useApprovedPresentation = false)
        {
            burstRemaining=0;CancelReload();
            Definition = GetDefinition(kind); visual = activeVisual;genericVisual=activeVisual?activeVisual.GetComponent<ScoutReconVisual>():null;
            productionPixelWeapon = useApprovedPresentation && genericVisual;
            muzzleFlash = productionPixelWeapon ? activeVisual.GetComponent<ReviewMuzzleFlash>() : null;
            surfaceImpact = productionPixelWeapon ? activeVisual.GetComponent<TacticalSurfaceImpact>() : null;
            if (activeVisual) AimDirection = activeVisual.transform.forward;
            Magazine = Definition ? Definition.magazineCapacity : 0; Reserve = Definition ? Definition.reserveAmmunition : 0;
            Reloading = false; nextShot = 0; facingUntil = 0; noticeUntil = 0;
            random = new System.Random(spreadSeed); waitForRelease = true; equipFrame = Time.frameCount;
            CancelAim(false);
            if (cone) cone.Hide(); feedback.Clear(); Changed?.Invoke();
        }
        public bool AimAtScreen(Vector2 cursor)
        {
            if (!aimCamera) return false;
            var plane = new Plane(Vector3.up, new Vector3(0, groundHeight, 0));
            var ray = aimCamera.ScreenPointToRay(cursor);
            if (!plane.Raycast(ray, out float distance)) return false;
            Vector3 direction = ray.GetPoint(distance) - transform.position; direction.y = 0;
            if (direction.sqrMagnitude < .12f * .12f) return true;
            AimDirection = direction.normalized; return true;
        }
        private void Update()
        {
            var mouse = Mouse.current;
            if (waitForRelease && Time.frameCount > equipFrame + 1 && (mouse == null || !mouse.leftButton.isPressed) && !PlayerInputContext.ShootHeld) waitForRelease = false;
            if (!CanUse)
            {
                burstRemaining=0;CancelAim(true); CancelReload(); return;
            }
            bool pad=PlayerInputContext.GamepadInUse;
            if(pad!=lastGamepad){CancelAim(false);lastGamepad=pad;}
            bool overUI = ability.PointerOverUI();
            if(overUI || Reloading)burstRemaining=0;
            if(burstRemaining>0 && Time.time>=nextShot)
            {
                if(TryFire()){burstRemaining--;if(burstRemaining>0)nextShot=Time.time+Definition.burstInterval;}else burstRemaining=0;
            }
            bool validAim;
            if(pad)
            {
                Vector2 stick=PlayerInputContext.Look;
                if(stick.sqrMagnitude>.001f)AimDirection=new Vector3(stick.x,0,stick.y).normalized;
                validAim=true;
            }
            else validAim = mouse != null && AimAtScreen(mouse.position.ReadValue());
            if (Reloading && Definition.type == WeaponType.Shotgun && Magazine > 0 && !overUI && validAim &&
                !waitForRelease && (pad?PlayerInputContext.ShootPressed:mouse.leftButton.wasPressedThisFrame)) CancelReload();
            if (Reloading && Time.time >= reloadEnds) AdvanceReload();
            if ((Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) || (Gamepad.current!=null && Gamepad.current.buttonNorth.wasPressedThisFrame)) TryReload();
            if (overUI || !validAim || Reloading)
            {
                bool shellReload = Reloading && Definition.type == WeaponType.Shotgun;
                CancelAim(overUI || (!shellReload && Reloading) || (!validAim && mouse!=null && mouse.leftButton.isPressed)); return;
            }
            if(pad)
            {
                IsAiming=PlayerInputContext.Look.sqrMagnitude>.001f || (!waitForRelease && PlayerInputContext.ShootHeld);
                if(!waitForRelease && (Definition.automatic?PlayerInputContext.ShootHeld:PlayerInputContext.ShootPressed))RequestFire();
            }
            else
            {
                if (mouse.leftButton.wasPressedThisFrame && !waitForRelease) aimArmed = true;
                // Only a gesture that began in the world may fire. Cancelled/UI-held gestures stay cancelled.
                bool navyAutomatic=ability.Kind==SurvivorKind.Navy && Definition.automatic;
                if (aimArmed && ((navyAutomatic && mouse.leftButton.isPressed) ||
                    (productionPixelWeapon && !navyAutomatic && mouse.leftButton.wasPressedThisFrame))) RequestFire();
                if (aimArmed && mouse.leftButton.wasReleasedThisFrame)
                {
                    CancelAim(false);
                    if (!productionPixelWeapon && !navyAutomatic) RequestFire();
                }
                IsAiming = (aimArmed && mouse.leftButton.isPressed) || burstRemaining>0;
            }
        }

        private void LateUpdate()
        {
            if (cone)
            {
                Vector3 origin = ShotOrigin;
                if (!productionPixelWeapon) origin.y = groundHeight + groundOffset;
                if (IsAiming && CanUse) cone.Show(origin, AimDirection, EffectiveRange, EffectiveConeAngle);
                else cone.Hide();
            }
        }
        private void CancelAim(bool requireRelease)
        {
            aimArmed = false; IsAiming = false;
            if (requireRelease) waitForRelease = true;
            if (cone) cone.Hide();
        }
        private void OnApplicationFocus(bool focused)
        {
            hasFocus = focused;
            if (!focused) { burstRemaining=0;CancelAim(true); if (Definition && Definition.type == WeaponType.Shotgun) CancelReload(); }
        }
        private void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            burstRemaining=0;CancelAim(true); if (Definition && Definition.type == WeaponType.Shotgun) CancelReload();
        }
        public bool TryReload()
        {
            if(ability && ability.UnlimitedAmmo)return false;
            if (!CanUse || Reloading || Magazine >= Definition.magazineCapacity || Reserve <= 0) return false;
            burstRemaining=0;CancelAim(true);
            Reloading = true; finishingShellReload = false;
            if (Definition.type == WeaponType.Shotgun)
                reloadEnds = Time.time + ShellInterval;
            else
            {
                reloadEnds = Time.time + Definition.reloadDuration;
                Play(Definition.reloadClip);
                if (Definition.reloadClip) ReloadCuePlayed?.Invoke(Definition.reloadClip);
            }
            Changed?.Invoke(); return true;
        }
        private float ShellInterval => Mathf.Max(.05f, Definition.shellInsertInterval,
            Definition.shellInsertClip ? Definition.shellInsertClip.length : 0f);

        private void AdvanceReload()
        {
            if (Definition.type != WeaponType.Shotgun)
            {
                int amount = Mathf.Min(Definition.magazineCapacity - Magazine, Reserve);
                Magazine += amount; Reserve -= amount; Reloading = false; Changed?.Invoke();
                return;
            }
            if (finishingShellReload)
            {
                Reloading = false; finishingShellReload = false; Changed?.Invoke();
                return;
            }
            if (Magazine >= Definition.magazineCapacity || Reserve <= 0)
            {
                // Waited for the final insertion cue to finish before playing the rack once.
                finishingShellReload = true;
                reloadEnds = Time.time + (Definition.reloadFinishClip ? Definition.reloadFinishClip.length : .05f);
                PlayShellReload(Definition.reloadFinishClip);
                return;
            }
            // One committed shell and one insertion cue, in the same frame. Never catch up
            // multiple shells in a stalled frame, which would stack sounds and grant extra ammo.
            Magazine++; Reserve--;
            reloadEnds = Time.time + ShellInterval;
            PlayShellReload(Definition.shellInsertClip);
            Changed?.Invoke();
        }

        private void PlayShellReload(AudioClip clip)
        {
            if (!clip) return;
            shellReloadSource.clip = clip; shellReloadSource.volume = Definition.volume;
            shellReloadSource.Play();
            ReloadCuePlayed?.Invoke(clip);
        }

        public void CancelReload()
        {
            bool wasReloading = Reloading;
            Reloading = false; finishingShellReload = false;
            if (shellReloadSource) shellReloadSource.Stop();
            if (wasReloading) Changed?.Invoke();
        }
        private void RequestFire()
        {
            if(burstRemaining>0 || !TryFire())return;
            burstRemaining=Mathf.Max(0,Definition.burstCount-1);
            if(burstRemaining>0)nextShot=Time.time+Definition.burstInterval;
        }
        public bool TryFire()
        {
            if (!CanUse || waitForRelease || ability.PointerOverUI() || Time.time < nextShot) return false;
            if (Reloading)
            {
                if (Definition.type != WeaponType.Shotgun || Magazine <= 0) return false;
                CancelReload();
            }
            if (Magazine <= 0 && !ability.UnlimitedAmmo)
            {
                nextShot = Time.time + .2f; notice = PlayerInputContext.GamepadInUse?"EMPTY / TRIANGLE TO RELOAD":"EMPTY / R TO RELOAD"; noticeUntil = Time.time + 1;
                Play(Definition.emptyClip); Changed?.Invoke(); return false;
            }
            if(!ability.UnlimitedAmmo) Magazine--; nextShot = Time.time + 1 / Mathf.Max(.1f, Definition.shotsPerSecond);
            facingUntil = Time.time + .18f; Changed?.Invoke(); Fired?.Invoke(); Play(Definition.fireClip);
            Vector3 origin = ShotOrigin;
            carrier.EmitNoise(new GameplayNoise(origin, Definition.noiseRadius));
            Color color = Definition.effectColor;
            var stunVisual = Definition.type == WeaponType.Stun ? StunShotResolved : null;
            if (muzzleFlash) muzzleFlash.Fire();
            if (Definition.type == WeaponType.Shotgun && ShotgunFired != null)
                ShotgunFired.Invoke(visual.Weapon);
            else if (!muzzleFlash && stunVisual == null)
                feedback.Spark(origin + AimDirection * .5f, color, .14f);
            if (surfaceImpact) surfaceImpact.BeginVolley();
            for (int i = 0; i < Definition.pelletCount; i++)
            {
                float yaw = WeaponDefinition.SampleYaw(i, Definition.pelletCount, EffectiveConeAngle,
                    Definition.spreadPattern, (float)random.NextDouble());
                Vector3 direction = Quaternion.Euler(0, yaw, 0) * AimDirection;
                Vector3 end = origin + direction * EffectiveRange;
                Transform stunnedTarget = null;
                // All hits are sorted by distance through nearest selection; self/carry sockets are ignored.
                // RaycastAll avoids silently missing a wall when a fixed non-alloc buffer overflows.
                var hits = Physics.RaycastAll(origin, direction, EffectiveRange, hitMask, QueryTriggerInteraction.Ignore);
                RaycastHit? nearest = null;
                foreach (var hit in hits)
                {
                    if (hit.collider.transform.IsChildOf(transform)) continue;
                    if (!nearest.HasValue || hit.distance < nearest.Value.distance) nearest = hit;
                }
                if (nearest.HasValue)
                {
                    var hit = nearest.Value; end = hit.point;
                    var target = hit.collider.GetComponentInParent<IDamageable>();
                    float strength = stamina && stamina.Definition ? stamina.Definition.DamageStrength : 1f;
                    float damage = Definition.damage * strength * Mathf.Lerp(1, Definition.endRangeDamageMultiplier, hit.distance / Mathf.Max(.1f,EffectiveRange));
                    var healthTarget = target as Health;
                    bool hasDamageFeedback = healthTarget && healthTarget.HasDamageFeedback;
                    if (healthTarget) healthTarget.ApplyDamage(damage, hit.point, hit.normal);
                    else target?.ApplyDamage(damage);
                    if (Definition.stunDuration > 0)
                        hit.collider.GetComponentInParent<IStunnable>()?.TryStun(Definition.stunDuration);
                    if (stunVisual == null && !hasDamageFeedback &&
                        (!surfaceImpact || !surfaceImpact.PlaySurfaceHit(hit)))
                        feedback.Spark(end, color, target != null ? .18f : .08f);
                    else if (stunVisual != null && target != null)
                        stunnedTarget = hit.collider.transform;
                }
                if (stunVisual != null) stunVisual.Invoke(end, stunnedTarget);
                else if (Definition.type == WeaponType.Stun) feedback.Electric(origin, end, color);
                else feedback.Segment(origin, end, color);
            }
            return true;
        }
        private void Play(AudioClip clip) { if (clip) audioSource.PlayOneShot(clip, Definition.volume); }
        private void OnDisable()
        {
            if (health) health.Died -= CancelReload;
            CancelAim(true); CancelReload(); if (feedback) feedback.Clear();
        }
        private void OnDestroy() { if (cone) Destroy(cone.gameObject); }
    }
}
