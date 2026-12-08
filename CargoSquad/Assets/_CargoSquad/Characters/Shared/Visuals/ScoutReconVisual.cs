using CargoSquad.Cargo;
using CargoSquad.Combat;
using CargoSquad.Player;
using UnityEngine;

namespace CargoSquad.Visuals
{
    /// <summary>Visual-only generic rig. WeaponDriver carries the animated pose, and WeaponPivot adds live aim.</summary>
    [DefaultExecutionOrder(80)]
    public sealed class ScoutReconVisual : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] Transform chest, weaponPivot, muzzle, rightGrip, leftGrip;
        [SerializeField] Transform rightArm, rightForearm, rightHand, leftArm, leftForearm, leftHand;
        [SerializeField] CargoCarrySocket cargoSocket;
        public Transform WeaponPivot => weaponPivot;
        public Transform MuzzlePoint => muzzle;
        public CargoCarrySocket CargoSocket => cargoSocket;
        public Animator Animator => animator;
        public Transform DamageRecoilChest => chest;
        [SerializeField] CharacterDefinition definition;
        public CharacterDefinition Definition => definition;

        [SerializeField] Transform rightBoot, leftBoot;
        Vector3 rightAnkleRest, leftAnkleRest;
        Quaternion rightBootFlat, leftBootFlat;
        // Metres per second at 1x clip speed, from contact travel / stance fraction and model scale.
        [SerializeField, Min(0f), Tooltip("Speed in m/s at 1x playback for a walk with baked sole contacts. Zero uses the recon foot solver.")]
        float authoredWalkRate;
        const float WalkTravel = .628f, WalkContact = .32f;
        public const float WalkRate = WalkTravel / WalkContact * 1.016f;
        public const float RunRate = .755f / .222f * (24f / 16f) * 1.016f;
        public const float CarryRate = .45f; // Authored reference and review scene travel speed.
        [SerializeField, Range(.7f, 1f)] float carryCadence = .80f;
        [SerializeField, Min(1f)] float carryMaxCyclesPerSecond = 2.75f;
        const float CarryHalfStride = .12f * 1.016f;
        const float GaitSignBlend = 18f;
        [SerializeField] Transform backWeaponSocket;
        public enum LoadPhase { Ready, Holster, Pickup, Carry, Drop, Unholster }
        public LoadPhase Phase { get; private set; }
        public float LoadProgress
        {
            get
            {
                if (Phase == LoadPhase.Carry) return 1;
                if (Phase != LoadPhase.Pickup && Phase != LoadPhase.Drop) return 0;
                var info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
                float t = Mathf.Clamp01(info.normalizedTime);
                return Phase == LoadPhase.Pickup ? t : 1-t;
            }
        }
        bool InTransfer => Phase != LoadPhase.Ready && Phase != LoadPhase.Carry;
        public bool CanTravel => !dead && !InTransfer && carrying == (cargo != null) && Time.time >= busyUntil;

        Rigidbody body;
        PlayerWeapon combat;
        CargoInteractor carrier;
        Health health;
        Vector3 velocity, aim;
        Transform cargo;
        Vector3 cargoSize;
        bool armed, carrying, dead;
        float busyUntil, shotUntil;
        const float RapidKickRise = .028f, RapidKickDuration = .19f;
        readonly float[] recoilTimes = new float[3];
        int recoilCursor, recoilCount;
        float recoilDistance, recoilPitch;
        Vector3 appliedRecoilOffset;
        string baseState, armsState;
        Quaternion pivotRest;
        Transform driverSocket;
        bool reverseStride;
        float signedGaitRate = 1f, carryStrideScale = 1f;
        float walkClipSeconds = 1f, carryClipSeconds = 26f / 24f;
        float torsoYaw, pivotYaw;
        Quaternion transferGripRotation;
        float transferStarted;
        CargoItem liftingCargo;
        Vector3 cargoGroundPosition, cargoCarryPosition;
        Transform head, flinchBone;
        Quaternion flinchRest;
        Vector3 flinchAxis;
        float flinchStarted, flinchDegrees;
        const float FlinchDuration = .22f;

        // Standing turn presentation. The root still turns at the gameplay rate; the soles stay
        // planted in world space and catch up with short alternating steps. Visual only.
        struct FootPlant
        {
            public Vector3 position, from;
            public float yaw, fromYaw, started;
            public bool stepping;
        }
        FootPlant rightPlant, leftPlant;
        bool standingPose, plantsValid;
        float standWeight, lastRootYaw, settleTimer;
        float stepDuration = .19f, stepLift = .045f, stepAngle = 36f;
        const float SettleAngle = 20f, MaxFootLag = 62f, MaxFootDrift = .2f, TrailOverlap = .55f;
        public int RightTurnSteps { get; private set; }
        public int LeftTurnSteps { get; private set; }
        public bool TurnStepping => rightPlant.stepping || leftPlant.stepping;
        public float StandWeight => standWeight;
        /// <summary>Largest yaw between a planted sole and the body, in degrees. Zero when feet follow the clip.</summary>
        public float StandingFootLag => !plantsValid ? 0f : Mathf.Max(
            Mathf.Abs(Mathf.DeltaAngle(rightPlant.yaw, transform.eulerAngles.y)),
            Mathf.Abs(Mathf.DeltaAngle(leftPlant.yaw, transform.eulerAngles.y)));

        // Medic and Scout handling: procedural reload and Q gestures layered on the existing hand
        // IK. Timing follows gameplay; the gestures never change ammo, stamina or scanning.
        // The "Restore" names below are the shared Q-gesture slot (Medic restore, Scout scan).
        bool pistolGestures, scoutGestures, navyGestures;
        public const float OverdriveGestureDuration = .5f;
        public const float ScanGestureDuration = .5f;
        public float QGestureDuration => scoutGestures ? ScanGestureDuration : navyGestures ? OverdriveGestureDuration : RestoreGestureDuration;
        CharacterAbility ability;
        bool wasReloading;
        float reloadGestureStarted = -1f, reloadGestureDuration, reloadGestureEnded = -1f;
        float restoreGestureStarted = -1f;
        public const float RestoreGestureDuration = .55f;
        const float GestureRelease = .12f;
        public bool ReloadGestureActive => reloadGestureStarted >= 0f;
        public bool RestoreGestureActive => restoreGestureStarted >= 0f;
        public bool IsDeadPose => dead;
        public int ReloadGestures { get; private set; }
        public int RestoreGestures { get; private set; }

        void Awake()
        {
            // Subtle per-survivor feel: Heavy plants longer, Scout adjusts sooner and quicker.
            string who = definition ? definition.DisplayName : "";
            scoutGestures = who.StartsWith("Scout");
            navyGestures = who.StartsWith("Navy");
            pistolGestures = who.StartsWith("Medic") || scoutGestures || navyGestures;
            ability = GetComponentInParent<CharacterAbility>();
            if (who.StartsWith("Heavy")) { stepDuration = .26f; stepLift = .040f; stepAngle = 42f; }
            else if (who.StartsWith("Medic")) { stepDuration = .22f; stepLift = .038f; stepAngle = 38f; }
            else if (who.StartsWith("Scout")) { stepDuration = .15f; stepLift = .050f; stepAngle = 32f; }
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                if (clip.name == "Walk") walkClipSeconds = clip.length;
                if (clip.name == "CarryWalk") carryClipSeconds = clip.length;
            }
            pivotRest = weaponPivot.localRotation;
            driverSocket = weaponPivot.parent;
            rightAnkleRest = transform.InverseTransformPoint(rightBoot.position);
            leftAnkleRest = transform.InverseTransformPoint(leftBoot.position);
            rightBootFlat = Quaternion.Inverse(transform.rotation) * rightBoot.rotation;
            leftBootFlat = Quaternion.Inverse(transform.rotation) * leftBoot.rotation;
            aim = transform.forward;
            body = GetComponentInParent<Rigidbody>();
            combat = GetComponentInParent<PlayerWeapon>();
            carrier = GetComponentInParent<CargoInteractor>();
            health = GetComponentInParent<Health>();
            foreach (var joint in chest.GetComponentsInChildren<Transform>(true))
            {
                if (!string.Equals(joint.name, "Head", System.StringComparison.OrdinalIgnoreCase) ||
                    joint.GetComponent<Renderer>()) continue;
                head = joint;
                break;
            }
        }

        void OnEnable()
        {
            if (driverSocket) ResetPose();
            if (health) { health.HitReceived += HitReceived; health.Died += Die; }
            if (combat)
            {
                combat.Fired += Shoot;
                if (carrier) carrier.CargoPickedUp += BeginCargoLift;
            }
            if (ability && pistolGestures)
            {
                if (scoutGestures) ability.ScoutScanActivated += BeginRestoreGesture;
                else if (navyGestures) ability.NavyOverdriveActivated += BeginRestoreGesture;
                else ability.MedicRestoreActivated += BeginRestoreGesture;
            }
        }

        void OnDisable()
        {
            RestoreFlinch();
            ClearRecoil();
            if (health) { health.HitReceived -= HitReceived; health.Died -= Die; }
            if (combat)
            {
                combat.Fired -= Shoot;
                if (carrier) carrier.CargoPickedUp -= BeginCargoLift;
            }
            if (ability)
            {
                ability.MedicRestoreActivated -= BeginRestoreGesture;
                ability.ScoutScanActivated -= BeginRestoreGesture;
                ability.NavyOverdriveActivated -= BeginRestoreGesture;
            }
            ClearGestures();
            if (liftingCargo && liftingCargo.IsCarried) liftingCargo.transform.localPosition = cargoCarryPosition;
            liftingCargo = null;
        }

        public void SetMotion(Vector3 worldVelocity, bool aiming, Vector3 worldAim)
        {
            velocity = Vector3.ProjectOnPlane(worldVelocity, Vector3.up);
            var flat = Vector3.ProjectOnPlane(worldAim, Vector3.up);
            if (flat.sqrMagnitude >= .12f * .12f) aim = flat.normalized;
            armed = aiming;
        }

        public void SetCargo(Transform held, Vector3 size)
        {
            cargo = held;
            cargoSize = size;
        }

        void BeginCargoLift(Bounds originalBounds)
        {
            liftingCargo = carrier.CarriedCargo;
            if (!liftingCargo || liftingCargo.transform.parent != cargoSocket.transform)
            {
                liftingCargo = null;
                return;
            }

            // The carry socket already owns the physics box. Animate only the held crate,
            // whose own collider is disabled during the lift.
            var crate = liftingCargo.transform;
            cargoCarryPosition = crate.localPosition;
            cargoGroundPosition = originalBounds.center - crate.TransformVector(liftingCargo.Collider.center);
            crate.position = cargoGroundPosition;
        }

        void PresentCargoLift()
        {
            if (!liftingCargo || !liftingCargo.IsCarried) { liftingCargo = null; return; }
            var crate = liftingCargo.transform;
            if (Phase == LoadPhase.Carry)
            {
                crate.localPosition = cargoCarryPosition;
                liftingCargo = null;
            }
            else
            {
                float progress = Phase == LoadPhase.Pickup ? LoadProgress : 0f;
                crate.position = Vector3.Lerp(cargoGroundPosition, cargoSocket.transform.TransformPoint(cargoCarryPosition),
                    Mathf.SmoothStep(0, 1, progress));
            }
        }

        void Attach(Transform socket)
        {
            if (weaponPivot.parent != socket) weaponPivot.SetParent(socket, false);
            weaponPivot.localPosition = Vector3.zero;
            weaponPivot.localRotation = pivotRest;
        }

        void BeginTransfer(LoadPhase next)
        {
            Phase = next;
            ClearGestures();
            ClearRecoil();
            armsState = null;
            if (next == LoadPhase.Holster || next == LoadPhase.Unholster)
            {
                weaponPivot.SetParent(rightHand, true);
                transferGripRotation = weaponPivot.localRotation;
                transferStarted = Time.time;
            }
            baseState = next.ToString();
            animator.CrossFadeInFixedTime("Locomotion." + baseState, next == LoadPhase.Holster ? .16f : .10f, 0, 0);
        }

        // Finish at a known grip or latch before honoring the latest pickup/drop request.
        void UpdateTransfer()
        {
            bool wantCargo = cargo != null;
            if (InTransfer)
            {
                var clip = animator.GetCurrentAnimatorStateInfo(0);
                if (animator.IsInTransition(0) || !clip.IsName(baseState) || clip.normalizedTime < 1) return;
            }
            switch (Phase)
            {
                case LoadPhase.Ready:
                    if (wantCargo) BeginTransfer(LoadPhase.Holster);
                    break;
                case LoadPhase.Holster:
                    Attach(backWeaponSocket);
                    if (wantCargo) BeginTransfer(LoadPhase.Pickup);
                    else BeginTransfer(LoadPhase.Unholster);
                    break;
                case LoadPhase.Pickup:
                    carrying = true;
                    Phase = LoadPhase.Carry;
                    if (!wantCargo) BeginTransfer(LoadPhase.Drop);
                    break;
                case LoadPhase.Carry:
                    if (!wantCargo) BeginTransfer(LoadPhase.Drop);
                    break;
                case LoadPhase.Drop:
                    carrying = false;
                    BeginTransfer(wantCargo ? LoadPhase.Pickup : LoadPhase.Unholster);
                    break;
                case LoadPhase.Unholster:
                    Attach(driverSocket);
                    Phase = LoadPhase.Ready;
                    if (wantCargo) BeginTransfer(LoadPhase.Holster);
                    break;
            }

        }
        void HitReceived(Vector3? direction, bool powerful) => PresentHit(direction, powerful);

        // Presentation hooks for review audio only; they fire exactly when the reaction is shown.
        public event System.Action HitPresented, DeathPresented;

        public void Hit() => PresentHit(null, false);

        void PresentHit(Vector3? towardSource, bool powerful)
        {
            if (dead) return;
            if (InTransfer || carrying || cargo || (carrier && carrier.CarriedCargo))
            {
                Vector3 incoming = Vector3.ProjectOnPlane(towardSource ?? transform.forward, Vector3.up);
                flinchAxis = incoming.sqrMagnitude > .001f
                    ? Vector3.Cross(incoming.normalized, Vector3.up) : -transform.right;
                flinchDegrees = powerful ? 4.5f : 2.8f;
                flinchStarted = Time.time;
            }
            else OneShot("Hit", 13f/24);
            HitPresented?.Invoke();
        }

        void ApplyFlinch(Transform bone, float strength)
        {
            float progress = (Time.time - flinchStarted) / FlinchDuration;
            if (!bone || flinchDegrees <= 0f || progress >= 1f) return;
            float weight = Mathf.SmoothStep(0f, 1f, progress / .18f) *
                (1f - Mathf.SmoothStep(0f, 1f, (progress - .18f) / .82f));
            flinchBone = bone;
            flinchRest = bone.localRotation;
            bone.Rotate(flinchAxis, flinchDegrees * weight * strength, Space.World);
        }

        void RestoreFlinch()
        {
            if (flinchBone) flinchBone.localRotation = flinchRest;
            flinchBone = null;
        }

        public void Die()
        {
            if (dead) return;
            RestoreFlinch();
            ClearRecoil();
            flinchDegrees = 0f;
            ClearGestures();
            if (InTransfer) weaponPivot.SetParent(chest, true);
            dead = true;
            OneShot("Death", float.PositiveInfinity);
            DeathPresented?.Invoke();
        }

        public void ResetPose()
        {
            RestoreFlinch();
            ClearRecoil();
            flinchDegrees = 0f;
            dead = carrying = armed = reverseStride = false;
            cargo = null;
            Phase = LoadPhase.Ready;
            Attach(driverSocket);
            aim = transform.forward;
            torsoYaw = pivotYaw = 0;
            ReleasePlants();
            ClearGestures();
            signedGaitRate = carryStrideScale = 1f;
            if (animator.isActiveAndEnabled) animator.SetLayerWeight(1, 0);
            busyUntil = shotUntil = 0;
            baseState = armsState = null;
        }

        bool CanPresentShot => Phase == LoadPhase.Ready && !cargo && !dead &&
            (!carrier || !carrier.CarriedCargo) && Time.time >= busyUntil;

        public void Shoot()
        {
            if (!CanPresentShot) return;
            var weapon = combat ? combat.Definition : null;
            if (weapon && (weapon.automatic || weapon.burstCount > 1))
            {
                ShootRapid(weapon.type == WeaponType.Rifle);
                return;
            }
            shotUntil = Time.time + 8f/24;
            animator.SetLayerWeight(1, 1);
            animator.Play("Upper body.Shoot", 1, 0);
            armsState = "Shoot";
        }

        public void ShootRapid(bool rifle)
        {
            if (!CanPresentShot) return;
            float now = Time.time;
            recoilTimes[recoilCursor] = now;
            recoilCursor = (recoilCursor + 1) % recoilTimes.Length;
            recoilCount = Mathf.Min(recoilCount + 1, recoilTimes.Length);
            recoilDistance = rifle ? .041f : .026f;
            recoilPitch = rifle ? 3.2f : 2.2f;
            shotUntil = now + RapidKickDuration;
        }

        void RemoveRecoilOffset()
        {
            weaponPivot.localPosition -= appliedRecoilOffset;
            appliedRecoilOffset = Vector3.zero;
        }

        void ClearRecoil()
        {
            RemoveRecoilOffset();
            recoilCount = recoilCursor = 0;
            shotUntil = 0f;
        }

        void ApplyRapidRecoil()
        {
            if (recoilCount == 0) return;
            float pulse = 0f;
            for (int i = 0; i < recoilCount; i++)
            {
                float age = Time.time - recoilTimes[i];
                if (age >= RapidKickDuration) continue;
                pulse += age < RapidKickRise ? Mathf.SmoothStep(0f, 1f, age / RapidKickRise) :
                    1f - Mathf.SmoothStep(0f, 1f, (age - RapidKickRise) / (RapidKickDuration - RapidKickRise));
            }
            pulse = Mathf.Min(pulse, 1.35f);
            appliedRecoilOffset = weaponPivot.parent.InverseTransformVector(-muzzle.forward * (recoilDistance * pulse));
            weaponPivot.localPosition += appliedRecoilOffset;
            weaponPivot.Rotate(muzzle.right, -recoilPitch * pulse, Space.World);
        }

        void OneShot(string state, float duration)
        {
            ClearRecoil();
            busyUntil = Time.time + duration;
            animator.SetFloat("GaitRate", 1);
            animator.SetLayerWeight(1, 0);
            animator.CrossFadeInFixedTime("Locomotion." + state, .055f, 0);
            baseState = state;
        }

        void Update()
        {
            RemoveRecoilOffset();
            RemoveGestureOffset();
            RestoreFlinch();
            standingPose = false;
            if (body) SetMotion(body.linearVelocity, combat && combat.ControlsFacing,
                                combat ? combat.AimDirection : transform.forward);
            if (carrier)
            {
                var item = carrier.CarriedCargo;
                SetCargo(item ? item.transform : null, item ? item.Size : Vector3.zero);
            }
            if (pistolGestures) TrackReloadGesture();
            if (dead || Time.time < busyUntil) return;
            UpdateTransfer();
            if (InTransfer)
            {
                animator.SetLayerWeight(1, Mathf.MoveTowards(animator.GetLayerWeight(1), 0, Time.deltaTime * 6));
                return;
            }
            float speed = velocity.magnitude;
            bool moving = speed > .035f;
            bool aiming = !carrying && (armed || Time.time < shotUntil);
            Vector3 facing = moving ? velocity.normalized : aiming ? aim : transform.forward;
            float alignment = Vector3.Dot(facing, aim);
            reverseStride = moving && aiming && (reverseStride ? alignment < .18f : alignment < -.18f);
            if (reverseStride) facing = -facing;
            bool turned = false;
            float remainingTurn = 0f;
            if (facing.sqrMagnitude > .5f)
            {
                var goal = Quaternion.LookRotation(facing);
                var next = Quaternion.RotateTowards(transform.rotation, goal, 420 * Time.deltaTime);
                if (!carrying || !body || cargoSocket.CanTurnTo(transform, next))
                {
                    turned = Quaternion.Angle(transform.rotation, next) > .01f;
                    transform.rotation = next;
                }
                remainingTurn = Quaternion.Angle(transform.rotation, goal);
            }

            bool run = !reverseStride && speed > (definition.WalkSpeed + definition.RunSpeed) * .5f;
            string state = carrying ? (moving ? "CarryWalk" : "CarryIdle") :
                !moving ? "Idle" : run ? "Run" : "Walk";
            // A loaded survivor only turns while travelling. Treat a large, actually-rotating carry
            // reversal as a pivot so the soles step around instead of spinning with the body.
            // Hold the pivot until a lifted sole has landed, so loaded steps never vanish mid-air.
            standingPose = !moving || carrying && (turned && remainingTurn > 45f || TurnStepping);
            float reference = carrying ? CarryRate : run ? RunRate : (authoredWalkRate > 0 ? authoredWalkRate : WalkRate);
            var load = carrier && carrier.CarriedCargo ? carrier.CarriedCargo.Definition : null;
            float cadence = carryCadence * (load && load.Weight == CargoWeight.Heavy ? .96f : 1f);
            float unscaledCarryRate = speed / CarryRate;
            float carryRateLimit = carryMaxCyclesPerSecond * carryClipSeconds *
                Mathf.Max(1f, speed / definition.WalkSpeed) * (load && load.Weight == CargoWeight.Heavy ? .96f : 1f);
            float loadedRate = Mathf.Min(unscaledCarryRate * cadence, carryRateLimit);
            carryStrideScale = loadedRate > .001f ? unscaledCarryRate / loadedRate : 1f;
            // Backpedal on the walk cycle even at sprint speed. Preserve physics speed,
            // mouse aim and the current phase as the playback direction eases across zero.
            float gaitSpeed = reverseStride ? Mathf.Min(speed, definition.WalkSpeed * 1.25f) : speed;
            float desiredRate = !moving ? 1f : carrying ? loadedRate :
                gaitSpeed / reference * (reverseStride ? -1f : 1f);
            signedGaitRate = desiredRate < 0f || signedGaitRate < 0f
                ? Mathf.MoveTowards(signedGaitRate, desiredRate, Time.deltaTime * GaitSignBlend) : desiredRate;
            animator.SetFloat("GaitRate", signedGaitRate);
            if (state != baseState)
            {
                string destination = "Locomotion." + state;
                if (IsTravelGait(state) && IsTravelGait(baseState))
                {
                    var current = animator.GetCurrentAnimatorStateInfo(0);
                    var next = animator.GetNextAnimatorStateInfo(0);
                    if (animator.IsInTransition(0) && next.IsName(baseState)) current = next;
                    float phase = Mathf.Repeat(current.normalizedTime, 1f);
                    animator.CrossFade(destination, .13f / Mathf.Max(.35f, current.length), 0, phase);
                }
                else
                {
                    float offset = reverseStride ? .45f * walkClipSeconds : 0f;
                    animator.CrossFadeInFixedTime(destination, carrying ? .16f : .09f, 0, offset);
                }
                baseState = state;
            }
            if (aiming && armsState != "Aim" && (armsState != "Shoot" || Time.time >= shotUntil))
            {
                animator.CrossFadeInFixedTime("Upper body.Aim", .07f, 1);
                armsState = "Aim";
            }
            if (!aiming) armsState = null;
            animator.SetLayerWeight(1, Mathf.MoveTowards(animator.GetLayerWeight(1), aiming ? 1 : 0, Time.deltaTime * 12));
        }

        void LateUpdate()
        {
            if (dead) { ReleasePlants(); return; }
            if (liftingCargo) PresentCargoLift();
            if (weaponPivot.parent != rightHand) weaponPivot.localRotation = pivotRest;
            if (Time.time < busyUntil) { ReleasePlants(); return; }
            if (InTransfer)
            {
                ReleasePlants();
                if (Phase == LoadPhase.Holster || Phase == LoadPhase.Unholster)
                {
                    // The hand transports the prop. The keyed driver supplies the grip angle;
                    // the wrist remains the position constraint throughout the layer crossfade.
                    torsoYaw = Mathf.MoveTowards(torsoYaw, 0, 360 * Time.deltaTime);
                    chest.Rotate(Vector3.up, torsoYaw, Space.World);
                    pivotYaw = 0;
                    float blend = Mathf.SmoothStep(0, 1, (Time.time-transferStarted) / .18f);
                    weaponPivot.rotation = Quaternion.Slerp(rightHand.rotation * transferGripRotation,
                        driverSocket.rotation * pivotRest, blend);
                    weaponPivot.position += rightHand.position - rightGrip.position;
                }
                // Transfer clips own both arms and the weapon handoff. Flinch at the head
                // only, so neither the authored hand path nor the cargo lift is changed.
                ApplyFlinch(head, 1f);
                return;
            }
            AlignBoots();
            UpdateStandingFeet();
            if (carrying && cargo)
            {
                // The crate/socket stay fixed. Solve both original grips after the chest flinch.
                ApplyFlinch(chest, .72f);
                Vector3 near = new Vector3(cargoSize.x / 2 + .008f, -.015f, -cargoSize.z / 2 + .07f);
                PlaceLimb(rightArm, rightForearm, rightHand, cargo.position + cargo.rotation * near);
                near.x *= -1;
                PlaceLimb(leftArm, leftForearm, leftHand, cargo.position + cargo.rotation * near);
                return;
            }
            if (!carrying && (armed || Time.time < shotUntil) && aim.sqrMagnitude > .5f)
            {
                float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(muzzle.forward, Vector3.up), aim, Vector3.up);
                float torso = Mathf.Clamp(yaw * .82f, -73, 73);
                torsoYaw = Mathf.MoveTowards(torsoYaw, torso, 330 * Time.deltaTime);
                pivotYaw = Mathf.MoveTowards(pivotYaw, Mathf.Clamp(yaw-torso, -26, 26), 270 * Time.deltaTime);
            }
            else
            {
                torsoYaw = Mathf.MoveTowards(torsoYaw, 0, 330 * Time.deltaTime);
                pivotYaw = Mathf.MoveTowards(pivotYaw, 0, 270 * Time.deltaTime);
            }
            if (!carrying)
            {
                chest.Rotate(Vector3.up, torsoYaw, Space.World);
                weaponPivot.Rotate(Vector3.up, pivotYaw, Space.World);
                ApplyRapidRecoil();
                Vector3 support = pistolGestures ? ApplyPistolGestures() : leftGrip.position;
                PlaceLimb(rightArm, rightForearm, rightHand, rightGrip.position);
                PlaceLimb(leftArm, leftForearm, leftHand, support);
            }
        }

        static bool IsTravelGait(string state) => state == "Walk" || state == "Run";

        Vector3 appliedGestureOffset;
        bool CanGesture => Phase == LoadPhase.Ready && !cargo && !carrying && !dead && Time.time >= busyUntil;

        void BeginRestoreGesture()
        {
            if (!pistolGestures || !CanGesture) return;
            restoreGestureStarted = Time.time;
            RestoreGestures++;
        }

        // Follows the authoritative magazine reload: starts on its rising edge, eases out when
        // it completes or is cancelled. Shell (shotgun) reloads are never presented here.
        void TrackReloadGesture()
        {
            bool reloading = combat && combat.Reloading && combat.Definition &&
                combat.Definition.type != WeaponType.Shotgun;
            if (reloading && !wasReloading && CanGesture)
            {
                reloadGestureStarted = Time.time;
                reloadGestureEnded = -1f;
                reloadGestureDuration = Mathf.Max(.3f, combat.Definition.reloadDuration);
                ReloadGestures++;
            }
            else if (!reloading && wasReloading && ReloadGestureActive && reloadGestureEnded < 0f)
                reloadGestureEnded = Time.time;
            wasReloading = reloading;
        }

        void ClearGestures()
        {
            RemoveGestureOffset();
            reloadGestureStarted = reloadGestureEnded = restoreGestureStarted = -1f;
        }

        void RemoveGestureOffset()
        {
            if (weaponPivot) weaponPivot.localPosition -= appliedGestureOffset;
            appliedGestureOffset = Vector3.zero;
        }

        static float Window(float u, float rise, float fall) =>
            Mathf.SmoothStep(0f, 1f, u / rise) * Mathf.SmoothStep(0f, 1f, (1f - u) / fall);

        static Vector3 Path(float u, Vector3[] points, float[] times)
        {
            if (u <= times[0]) return points[0];
            for (int i = 1; i < times.Length; i++)
                if (u <= times[i])
                    return Vector3.Lerp(points[i - 1], points[i], Mathf.SmoothStep(0f, 1f, (u - times[i - 1]) / (times[i] - times[i - 1])));
            return points[points.Length - 1];
        }

        readonly Vector3[] reloadPath = new Vector3[8];
        static readonly float[] ReloadTimes = { .14f, .30f, .46f, .60f, .70f, .76f, .88f, 1f };
        readonly Vector3[] restorePath = new Vector3[4];
        static readonly float[] RestoreTimes = { 0f, .30f, .62f, 1f };

        // Applied after torso aim and recoil, before hand IK. Returns the support-hand target.
        Vector3 ApplyPistolGestures()
        {
            float now = Time.time;
            if (!CanGesture) { ClearGestures(); return leftGrip.position; }
            if (ReloadGestureActive && (now - reloadGestureStarted >= reloadGestureDuration ||
                reloadGestureEnded >= 0f && now - reloadGestureEnded >= GestureRelease))
                reloadGestureStarted = reloadGestureEnded = -1f;
            if (RestoreGestureActive && now - restoreGestureStarted >= QGestureDuration)
                restoreGestureStarted = -1f;
            if (!ReloadGestureActive && !RestoreGestureActive) return leftGrip.position;

            Vector3 before = weaponPivot.localPosition;
            Vector3 support;
            Vector3 down = Vector3.down, back = -transform.forward, inward = -transform.right;
            if (scoutGestures)
                support = ReloadGestureActive ? ScoutReload(now, down, back, inward) : ScoutScan(now, down, inward);
            else if (navyGestures)
                support = ReloadGestureActive ? NavyReload(now, down, back, inward) : NavyOverdrive(now, down, back);
            else if (ReloadGestureActive)
            {
                float u = Mathf.Clamp01((now - reloadGestureStarted) / reloadGestureDuration);
                float release = reloadGestureEnded < 0f ? 1f : 1f - Mathf.Clamp01((now - reloadGestureEnded) / GestureRelease);
                // 1. Lower and cant the pistol toward the body.
                float lower = Window(u, .14f, .12f) * release;
                // 4. A short upward seat as the new cell clicks home.
                float seat = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .70f) / .08f)) * release;
                weaponPivot.RotateAround(rightGrip.position, transform.right, 26f * lower - 5f * seat);
                weaponPivot.RotateAround(rightGrip.position, muzzle.forward, -18f * lower);
                weaponPivot.position += (back * .05f + down * .06f + inward * .03f) * lower;
                // 2-3. Support hand: grip, cell base, pull to the belt pouch, back, seat, regrip.
                Vector3 grip = leftGrip.position;
                Vector3 well = rightGrip.position + down * .075f + back * .01f;
                Vector3 pouch = chest.position + down * .34f + inward * .13f + back * .02f;
                reloadPath[0] = grip; reloadPath[1] = well; reloadPath[2] = pouch; reloadPath[3] = pouch + down * .02f;
                reloadPath[4] = well + down * .02f; reloadPath[5] = well; reloadPath[6] = grip; reloadPath[7] = grip;
                support = Vector3.Lerp(grip, Path(u, reloadPath, ReloadTimes), release);
            }
            else
            {
                // Medic raises the left wrist unit, presses it once, and returns to the grip.
                float u = Mathf.Clamp01((now - restoreGestureStarted) / RestoreGestureDuration);
                float lift = Window(u, .22f, .30f);
                float press = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .38f) / .2f));
                weaponPivot.RotateAround(rightGrip.position, transform.right, 16f * lift);
                weaponPivot.position += (down * .03f + transform.right * .025f) * lift;
                chest.Rotate(transform.right, 4f * press, Space.World);
                Vector3 grip = leftGrip.position;
                Vector3 wrist = chest.position + transform.forward * .21f + down * .09f + inward * .05f;
                restorePath[0] = grip; restorePath[1] = wrist; restorePath[2] = wrist + back * .025f + down * .01f;
                restorePath[3] = grip;
                support = Path(u, restorePath, RestoreTimes);
            }
            appliedGestureOffset = weaponPivot.localPosition - before;
            return support;
        }

        static readonly float[] ScoutReloadTimes = { .12f, .26f, .40f, .52f, .66f, .74f, .86f, 1f };
        static readonly float[] ScanTimes = { 0f, .34f, .58f, 1f };

        // Quick SMG magazine change: a slight dip, the support hand strips the magazine between
        // the grips, indexes a fresh one from the chest rig, seats it and regrips.
        Vector3 ScoutReload(float now, Vector3 down, Vector3 back, Vector3 inward)
        {
            float u = Mathf.Clamp01((now - reloadGestureStarted) / reloadGestureDuration);
            float release = reloadGestureEnded < 0f ? 1f : 1f - Mathf.Clamp01((now - reloadGestureEnded) / GestureRelease);
            float lower = Window(u, .12f, .14f) * release;
            float seat = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .66f) / .08f)) * release;
            weaponPivot.RotateAround(rightGrip.position, transform.right, 14f * lower - 4f * seat);
            weaponPivot.RotateAround(rightGrip.position, muzzle.forward, -12f * lower);
            weaponPivot.position += (back * .03f + down * .035f + inward * .02f) * lower;
            Vector3 grip = leftGrip.position;
            Vector3 well = Vector3.Lerp(rightGrip.position, grip, .45f) + down * .07f;
            Vector3 stripped = well + down * .12f + inward * .04f;
            Vector3 pouch = chest.position + down * .18f + transform.forward * .08f + inward * .06f;
            reloadPath[0] = grip; reloadPath[1] = well; reloadPath[2] = stripped; reloadPath[3] = pouch;
            reloadPath[4] = well + down * .03f; reloadPath[5] = well; reloadPath[6] = grip; reloadPath[7] = grip;
            return Vector3.Lerp(grip, Path(u, reloadPath, ScoutReloadTimes), release);
        }

        // Support hand to the left headset cup, a quick press-and-hold to start the scan, regrip.
        Vector3 ScoutScan(float now, Vector3 down, Vector3 inward)
        {
            float u = Mathf.Clamp01((now - restoreGestureStarted) / ScanGestureDuration);
            float lift = Window(u, .25f, .30f);
            float press = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .34f) / .24f));
            weaponPivot.RotateAround(rightGrip.position, transform.right, 10f * lift);
            weaponPivot.position += down * .02f * lift;
            chest.Rotate(transform.forward, 3f * press, Space.World);
            Vector3 grip = leftGrip.position;
            Vector3 top = head ? head.position : chest.position + Vector3.up * .25f;
            Vector3 ear = top + inward * .1f + down * .03f + transform.forward * .02f;
            restorePath[0] = grip; restorePath[1] = ear; restorePath[2] = ear - inward * .015f;
            restorePath[3] = grip;
            return Path(u, restorePath, ScanTimes);
        }

        readonly Vector3[] navyReloadPath = new Vector3[9];
        static readonly float[] NavyReloadTimes = { .10f, .22f, .34f, .46f, .58f, .64f, .72f, .80f, .92f };

        // Tactical rifle reload: lower and cant, support hand leaves the foregrip, strips the
        // magazine, indexes a fresh one from the chest rig, seats it, racks the charging handle, regrips.
        Vector3 NavyReload(float now, Vector3 down, Vector3 back, Vector3 inward)
        {
            float u = Mathf.Clamp01((now - reloadGestureStarted) / reloadGestureDuration);
            float release = reloadGestureEnded < 0f ? 1f : 1f - Mathf.Clamp01((now - reloadGestureEnded) / GestureRelease);
            float lower = Window(u, .10f, .12f) * release;
            float seat = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .58f) / .07f)) * release;
            float rack = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .72f) / .08f)) * release;
            weaponPivot.RotateAround(rightGrip.position, transform.right, 18f * lower - 4f * seat);
            weaponPivot.RotateAround(rightGrip.position, muzzle.forward, -14f * lower);
            weaponPivot.position += (back * .04f + down * .045f + inward * .025f + back * .012f * rack) * lower;
            Vector3 grip = leftGrip.position;
            Vector3 well = Vector3.Lerp(rightGrip.position, grip, .35f) + down * .08f;
            Vector3 stripped = well + down * .13f + inward * .03f;
            Vector3 pouch = chest.position + down * .2f + transform.forward * .1f + inward * .07f;
            Vector3 handle = Vector3.Lerp(rightGrip.position, grip, .2f) + Vector3.up * .06f + inward * .035f;
            navyReloadPath[0] = grip; navyReloadPath[1] = well; navyReloadPath[2] = stripped; navyReloadPath[3] = pouch;
            navyReloadPath[4] = well + down * .03f; navyReloadPath[5] = well; navyReloadPath[6] = handle;
            navyReloadPath[7] = handle + back * .06f; navyReloadPath[8] = grip;
            return Vector3.Lerp(grip, Path(u, navyReloadPath, NavyReloadTimes), release);
        }

        static readonly float[] OverdriveTimes = { 0f, .32f, .58f, 1f };

        // Unlimited-ammo activation: rifle drawn toward the chest, support hand presses the
        // receiver control once, then returns to the foregrip.
        Vector3 NavyOverdrive(float now, Vector3 down, Vector3 back)
        {
            float u = Mathf.Clamp01((now - restoreGestureStarted) / OverdriveGestureDuration);
            float pull = Window(u, .24f, .30f);
            float press = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - .32f) / .26f));
            weaponPivot.RotateAround(rightGrip.position, transform.right, 8f * pull);
            weaponPivot.position += (back * .05f + down * .015f) * pull;
            Vector3 grip = leftGrip.position;
            Vector3 control = Vector3.Lerp(rightGrip.position, grip, .45f) + Vector3.up * .055f;
            restorePath[0] = grip; restorePath[1] = control; restorePath[2] = control + down * .018f;
            restorePath[3] = grip;
            return Path(u, restorePath, OverdriveTimes);
        }

        void ReleasePlants()
        {
            standWeight = 0f;
            plantsValid = false;
            rightPlant.stepping = leftPlant.stepping = false;
        }

        // Idle/CarryIdle only. Each sole holds its world position and heading while the body
        // turns. Past the survivor's step angle, the foot on the turning side lifts and lands
        // under the body; the trailing foot follows. Small turns stay planted.
        void UpdateStandingFeet()
        {
            standWeight = Mathf.MoveTowards(standWeight, standingPose ? 1f : 0f, Time.deltaTime * (standingPose && !carrying ? 6f : 10f));
            if (standWeight <= 0f) { plantsValid = false; rightPlant.stepping = leftPlant.stepping = false; return; }
            float rootYaw = transform.eulerAngles.y;
            Vector3 rightHome = rightBoot.position, leftHome = leftBoot.position;
            if (!plantsValid)
            {
                rightPlant = new FootPlant { position = rightHome, yaw = rootYaw };
                leftPlant = new FootPlant { position = leftHome, yaw = rootYaw };
                plantsValid = true;
                lastRootYaw = rootYaw;
                settleTimer = 0f;
            }
            float turnRate = Mathf.Abs(Mathf.DeltaAngle(lastRootYaw, rootYaw)) / Mathf.Max(Time.deltaTime, .0001f);
            lastRootYaw = rootYaw;
            settleTimer = turnRate < 20f ? settleTimer + Time.deltaTime : 0f;
            float rightError = Mathf.DeltaAngle(rightPlant.yaw, rootYaw);
            float leftError = Mathf.DeltaAngle(leftPlant.yaw, rootYaw);
            if (!rightPlant.stepping && !leftPlant.stepping)
            {
                float worst = Mathf.Max(Mathf.Abs(rightError), Mathf.Abs(leftError));
                bool settle = settleTimer > .12f && worst > SettleAngle;
                if (worst > stepAngle || settle)
                {
                    // Positive yaw is a clockwise (rightward) turn, led by the right foot.
                    float error = Mathf.Abs(rightError) >= Mathf.Abs(leftError) ? rightError : leftError;
                    bool right = error > 0f ? Mathf.Abs(rightError) > 4f : Mathf.Abs(leftError) <= 4f;
                    if (right) BeginStep(ref rightPlant, rootYaw); else BeginStep(ref leftPlant, rootYaw);
                }
            }
            else if (rightPlant.stepping != leftPlant.stepping)
            {
                if (rightPlant.stepping)
                {
                    if (StepProgress(rightPlant) > TrailOverlap && Mathf.Abs(leftError) > 10f) BeginStep(ref leftPlant, rootYaw);
                }
                else if (StepProgress(leftPlant) > TrailOverlap && Mathf.Abs(rightError) > 10f) BeginStep(ref rightPlant, rootYaw);
            }
            if (SolveFoot(rightBoot, ref rightPlant, rightHome, rootYaw)) RightTurnSteps++;
            if (SolveFoot(leftBoot, ref leftPlant, leftHome, rootYaw)) LeftTurnSteps++;
        }

        float StepDuration => carrying ? stepDuration * 1.2f : stepDuration;
        float StepProgress(in FootPlant plant) => Mathf.Clamp01((Time.time - plant.started) / StepDuration);

        void BeginStep(ref FootPlant plant, float rootYaw)
        {
            plant.stepping = true;
            plant.from = plant.position;
            plant.fromYaw = plant.yaw;
            plant.started = Time.time;
        }

        // Returns true on the frame a step lands.
        bool SolveFoot(Transform boot, ref FootPlant plant, Vector3 home, float rootYaw)
        {
            bool landed = false;
            Vector3 target;
            float yawOffset;
            if (plant.stepping)
            {
                float t = StepProgress(plant);
                float eased = Mathf.SmoothStep(0f, 1f, t);
                // Land on the live home so the step finishes under the still-turning body.
                target = Vector3.Lerp(plant.from, home, eased) +
                    Vector3.up * (Mathf.Sin(Mathf.PI * t) * stepLift * (carrying ? .7f : 1f));
                float startLag = Mathf.DeltaAngle(rootYaw, plant.fromYaw);
                if (Mathf.Abs(startLag) > MaxFootLag) plant.fromYaw = rootYaw + Mathf.Sign(startLag) * MaxFootLag;
                yawOffset = Mathf.DeltaAngle(rootYaw, plant.fromYaw) * (1f - eased);
                plant.yaw = rootYaw + yawOffset;
                if (t >= 1f)
                {
                    plant.stepping = false;
                    plant.position = home;
                    plant.yaw = rootYaw;
                    landed = true;
                }
            }
            else
            {
                // Pivot on the planted sole rather than twisting the leg past a natural limit.
                float lag = Mathf.DeltaAngle(rootYaw, plant.yaw);
                if (Mathf.Abs(lag) > MaxFootLag) plant.yaw = rootYaw + Mathf.Sign(lag) * MaxFootLag;
                Vector3 drift = plant.position - home;
                if (drift.sqrMagnitude > MaxFootDrift * MaxFootDrift) plant.position = home + drift.normalized * MaxFootDrift;
                target = plant.position;
                yawOffset = Mathf.DeltaAngle(rootYaw, plant.yaw);
            }
            var sole = Quaternion.AngleAxis(yawOffset * standWeight, Vector3.up) * boot.rotation;
            PlaceLimb(boot.parent.parent, boot.parent, boot, Vector3.Lerp(home, target, standWeight));
            boot.rotation = sole;
            return landed;
        }

        void AlignBoots()
        {
            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (carrying)
            {
                var carryState = state;
                float blend = state.IsName("CarryWalk") ? 1f : 0f;
                if (animator.IsInTransition(0))
                {
                    var next = animator.GetNextAnimatorStateInfo(0);
                    float progress = Mathf.Clamp01(animator.GetAnimatorTransitionInfo(0).normalizedTime);
                    if (next.IsName("CarryWalk")) { carryState = next; blend = progress; }
                    else blend *= 1f - progress;
                }
                if (blend > 0f)
                {
                    float phase = carryState.normalizedTime;
                    ExtendCarryStep(rightBoot, phase, blend);
                    ExtendCarryStep(leftBoot, phase + .5f, blend);
                }
                return;
            }
            bool run = state.IsName("Run");
            bool gait = run || state.IsName("Walk");
            bool blending = animator.IsInTransition(0);
            if (!gait && !blending) return;
            // A fitted clip already rolls about its heel and toe. A flat ankle lock would undo it.
            if (authoredWalkRate > 0 && state.IsName("Walk") && !blending) return;
            float contact = run ? .222f : WalkContact;
            float travel = run ? .755f : WalkTravel;
            float lockWeight = gait ? 1f : 0f;
            float gaitPhase = state.normalizedTime;
            if (blending)
            {
                var next = animator.GetNextAnimatorStateInfo(0);
                float progress = Mathf.Clamp01(animator.GetAnimatorTransitionInfo(0).normalizedTime);
                bool nextRun = next.IsName("Run");
                bool nextWalk = next.IsName("Walk");
                float sourceLock = gait && !(state.IsName("Walk") && authoredWalkRate > 0f) ? 1f : 0f;
                float targetLock = nextRun || nextWalk && authoredWalkRate <= 0f ? 1f : 0f;
                lockWeight = Mathf.Lerp(sourceLock, targetLock, progress);
                if (nextRun || nextWalk)
                {
                    if (!gait) gaitPhase = next.normalizedTime;
                    else gaitPhase += Mathf.DeltaAngle(gaitPhase * 360f, next.normalizedTime * 360f) / 360f * progress;
                    contact = Mathf.Lerp(contact, nextRun ? .222f : WalkContact, progress);
                    travel = Mathf.Lerp(travel, nextRun ? .755f : WalkTravel, progress);
                }
            }
            AlignBoot(rightBoot, rightAnkleRest, rightBootFlat, Mathf.Repeat(gaitPhase, 1f), contact, travel, lockWeight);
            AlignBoot(leftBoot, leftAnkleRest, leftBootFlat, Mathf.Repeat(gaitPhase + .5f, 1f), contact, travel, lockWeight);
        }

        void ExtendCarryStep(Transform boot, float normalizedTime, float blend)
        {
            float phase = Mathf.Repeat(normalizedTime, 1f);
            // The original carry clip travels linearly during support and uses a cosine
            // return. Recover the lost distance per cycle without moving the cargo socket.
            float stride = phase < .5f ? 1f - 4f * phase : -Mathf.Cos(2f * Mathf.PI * (phase - .5f));
            Vector3 target = boot.position + transform.forward * (stride * CarryHalfStride * (carryStrideScale - 1f) * blend);
            PlaceLimb(boot.parent.parent, boot.parent, boot, target);
        }

        // The FBX stores rotations sampled at 24 Hz. Evaluate the linear stance segment at
        // the current playback phase so the soles stay planted between imported samples.
        void AlignBoot(Transform boot, Vector3 rest, Quaternion flat, float phase, float contact, float travel, float lockWeight)
        {
            Quaternion level = transform.rotation * flat;
            Vector3 target = boot.position;
            bool planted = lockWeight > 0f && phase < contact;
            if (planted)
            {
                float u = phase / contact;
                rest.z += 1.016f * travel * (.5f-u);
                target = Vector3.Lerp(target, transform.TransformPoint(rest), lockWeight);
            }
            else
            {
                Quaternion tilt = boot.rotation * Quaternion.Inverse(level);
                Vector3 centre = target - tilt * (transform.up * rest.y);
                Vector3 forward = tilt * transform.forward;
                Vector3 side = tilt * transform.right;
                // Front, heel and lateral extents of the Scout outsole about the ankle.
                float sole = centre.y + Mathf.Min(.159f*forward.y,-.055f*forward.y) - .048f*Mathf.Abs(side.y);
                if (sole >= transform.position.y) return;
                target.y += transform.position.y-sole;
            }
            PlaceLimb(boot.parent.parent, boot.parent, boot, target);
            if (planted) boot.rotation = Quaternion.Slerp(boot.rotation, level, lockWeight);
        }

        // Solve in the animated bend plane, retaining the end effector orientation.
        static void PlaceLimb(Transform upper, Transform lower, Transform hand, Vector3 target)
        {
            Vector3 a = upper.position, b = lower.position, c = hand.position;
            Vector3 to = target - a;
            if (to.sqrMagnitude < .000001f) return;
            Vector3 dir = to.normalized, pole = Vector3.ProjectOnPlane(b - a, dir);
            if (pole.sqrMagnitude < .000001f) pole = Vector3.ProjectOnPlane(Vector3.down, dir);
            float u = Vector3.Distance(a, b), v = Vector3.Distance(b, c);
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(u-v) + .0001f, u+v-.0001f);
            float along = (u*u + d*d - v*v)/(2*d);
            Vector3 elbow = a + dir*along + pole.normalized * Mathf.Sqrt(Mathf.Max(0, u*u - along*along));
            Quaternion wrist = hand.rotation;
            upper.rotation = Quaternion.FromToRotation(b-a, elbow-a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position-lower.position, a+dir*d-lower.position) * lower.rotation;
            hand.rotation = wrist;
        }
    }
}

