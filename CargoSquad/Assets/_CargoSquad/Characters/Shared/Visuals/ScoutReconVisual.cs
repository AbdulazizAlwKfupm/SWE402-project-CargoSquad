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
        public const float CarryRate = .45f;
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
        string baseState, armsState;
        Quaternion pivotRest;
        Transform driverSocket;
        bool reverseStride;
        float torsoYaw, pivotYaw;
        Quaternion transferGripRotation;
        float transferStarted;
        CargoItem liftingCargo;
        Vector3 cargoGroundPosition, cargoCarryPosition;

        void Awake()
        {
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
        }

        void OnDisable()
        {
            if (health) { health.HitReceived -= HitReceived; health.Died -= Die; }
            if (combat)
            {
                combat.Fired -= Shoot;
                if (carrier) carrier.CargoPickedUp -= BeginCargoLift;
            }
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
            shotUntil = 0;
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
        void HitReceived(Vector3? direction, bool powerful) => Hit();

        // Presentation hooks for review audio only; they fire exactly when the reaction is shown.
        public event System.Action HitPresented, DeathPresented;

        public void Hit()
        {
            if (dead || InTransfer) return;
            OneShot("Hit", 13f/24);
            HitPresented?.Invoke();
        }

        public void Die()
        {
            if (dead) return;
            if (InTransfer) weaponPivot.SetParent(chest, true);
            dead = true;
            OneShot("Death", float.PositiveInfinity);
            DeathPresented?.Invoke();
        }

        public void ResetPose()
        {
            dead = carrying = armed = reverseStride = false;
            cargo = null;
            Phase = LoadPhase.Ready;
            Attach(driverSocket);
            aim = transform.forward;
            torsoYaw = pivotYaw = 0;
            if (animator.isActiveAndEnabled) animator.SetLayerWeight(1, 0);
            busyUntil = shotUntil = 0;
            baseState = armsState = null;
        }

        public void Shoot()
        {
            if (Phase != LoadPhase.Ready || cargo || dead || Time.time < busyUntil) return;
            shotUntil = Time.time + 8f/24;
            animator.SetLayerWeight(1, 1);
            animator.Play("Upper body.Shoot", 1, 0);
            armsState = "Shoot";
        }

        void OneShot(string state, float duration)
        {
            busyUntil = Time.time + duration;
            animator.SetFloat("GaitRate", 1);
            animator.SetLayerWeight(1, 0);
            animator.CrossFadeInFixedTime("Locomotion." + state, .055f, 0);
            baseState = state;
        }

        void Update()
        {
            if (body) SetMotion(body.linearVelocity, combat && combat.ControlsFacing,
                                combat ? combat.AimDirection : transform.forward);
            if (carrier)
            {
                var item = carrier.CarriedCargo;
                SetCargo(item ? item.transform : null, item ? item.Size : Vector3.zero);
            }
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
            if (facing.sqrMagnitude > .5f)
            {
                var next = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(facing), 420 * Time.deltaTime);
                if (!carrying || !body || cargoSocket.CanTurnTo(transform, next)) transform.rotation = next;
            }

            bool run = speed > (definition.WalkSpeed + definition.RunSpeed) * .5f;
            string state = carrying ? (moving ? "CarryWalk" : "CarryIdle") :
                !moving ? "Idle" : run ? "Run" : "Walk";
            float reference = carrying ? CarryRate : run ? RunRate : (authoredWalkRate > 0 ? authoredWalkRate : WalkRate);
            animator.SetFloat("GaitRate", moving ? speed / reference * (reverseStride ? -1 : 1) : 1);
            if (state != baseState)
            {
                float offset = reverseStride ? .45f : 0;
                if ((state == "Walk" || state == "Run") && (baseState == "Walk" || baseState == "Run"))
                    offset = Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, 1) * (run ? 16f / 24f : 1f);
                animator.CrossFadeInFixedTime("Locomotion." + state, .09f, 0, offset);
                baseState = state;
            }
            if (Time.time >= shotUntil && aiming && armsState != "Aim")
            {
                animator.CrossFadeInFixedTime("Upper body.Aim", .07f, 1);
                armsState = "Aim";
            }
            if (!aiming) armsState = null;
            animator.SetLayerWeight(1, Mathf.MoveTowards(animator.GetLayerWeight(1), aiming ? 1 : 0, Time.deltaTime * 12));
        }

        void LateUpdate()
        {
            if (dead) return;
            if (liftingCargo) PresentCargoLift();
            if (weaponPivot.parent != rightHand) weaponPivot.localRotation = pivotRest;
            if (Time.time < busyUntil) return;
            if (InTransfer)
            {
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
                return;
            }
            AlignBoots();
            if (carrying && cargo)
            {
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
                PlaceLimb(rightArm, rightForearm, rightHand, rightGrip.position);
                PlaceLimb(leftArm, leftForearm, leftHand, leftGrip.position);
            }
        }

        void AlignBoots()
        {
            var state = animator.GetCurrentAnimatorStateInfo(0);
            bool run = state.IsName("Run");
            bool gait = run || state.IsName("Walk");
            bool blending = animator.IsInTransition(0);
            if (!gait && !blending) return;
            // A fitted clip already rolls about its heel and toe. A flat ankle lock would undo it.
            if (authoredWalkRate > 0 && state.IsName("Walk") && !blending) return;
            float contact = run ? .222f : WalkContact;
            float travel = run ? .755f : WalkTravel;
            AlignBoot(rightBoot, rightAnkleRest, rightBootFlat, Mathf.Repeat(state.normalizedTime,1), contact, travel, gait && !blending);
            AlignBoot(leftBoot, leftAnkleRest, leftBootFlat, Mathf.Repeat(state.normalizedTime+.5f,1), contact, travel, gait && !blending);
        }

        // The FBX stores rotations sampled at 24 Hz. Evaluate the linear stance segment at
        // the current playback phase so the soles stay planted between imported samples.
        void AlignBoot(Transform boot, Vector3 rest, Quaternion flat, float phase, float contact, float travel, bool gait)
        {
            Quaternion level = transform.rotation * flat;
            Vector3 target = boot.position;
            bool planted = gait && phase < contact;
            if (planted)
            {
                float u = phase / contact;
                rest.z += 1.016f * travel * (.5f-u);
                target = transform.TransformPoint(rest);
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
            if (planted) boot.rotation = level;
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

