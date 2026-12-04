using UnityEngine;
using UnityEngine.InputSystem;

namespace CargoSquad.Visuals
{
    /// <summary>Input and a stand-in parcel for the isolated art review scene.</summary>
    public sealed class ScoutReconPreview : MonoBehaviour
    {
        [SerializeField] ScoutReconVisual scout;
        [SerializeField] Camera view;
        [SerializeField] Transform parcel;
        [SerializeField] ScoutCargoScanner scanner;
        [SerializeField] ScoutReviewBurstWeapon burstWeapon;
        bool held, frozen;
        public bool IsHolding => held;
        Vector3 parcelPickupPosition;
        public bool IsDown => frozen;
        public bool IsPresenting(Transform item) => item == parcel && (held || presentingCargo);

        static readonly Vector3 ParcelSize = new Vector3(.33f,.25f,.26f);
        Vector3 groundPosition;
        bool presentingCargo;
        public bool CaptureMode { get; set; }
        public ScoutReconVisual Scout => scout;
        public Camera View => view;

        void Update()
        {
            if (CaptureMode) return;
            var k = Keyboard.current;
            var mouse = Mouse.current;
            if (k == null) return;
            if (k.rKey.wasPressedThisFrame)
            {
                frozen = false;
                scout.ResetPose();
                scout.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0,155,0));
                bool restoreParcel = held || presentingCargo;
                held = presentingCargo = false;
                parcel.SetParent(transform, true);
                if (!scanner || restoreParcel) parcel.position = scanner ? parcelPickupPosition : GroundPosition();
            }
            if (k.vKey.wasPressedThisFrame) view.orthographicSize = view.orthographicSize > 3 ? 1.35f : 6;
            if (!scanner && k.qKey.wasPressedThisFrame) scout.transform.Rotate(0,-45,0);
            if (k.eKey.wasPressedThisFrame) scout.transform.Rotate(0,45,0);
            if (k.xKey.wasPressedThisFrame) { scout.Die(); frozen = true; }
            if (k.hKey.wasPressedThisFrame) scout.Hit();
            if (!frozen && k.cKey.wasPressedThisFrame)
            {
                if (held || !scanner) Hold(!held);
                else if (scout.Phase == ScoutReconVisual.LoadPhase.Ready && scanner.ClosestParcel() is Transform selected && selected)
                {
                    parcel = selected;
                    parcelPickupPosition = parcel.position;
                    Hold(true);
                }
            }
            var dir = new Vector3((k.dKey.isPressed ? 1 : 0)-(k.aKey.isPressed ? 1 : 0), 0,
                                  (k.wKey.isPressed ? 1 : 0)-(k.sKey.isPressed ? 1 : 0)).normalized;
            float speed = held ? ScoutReconVisual.CarryRate :
                k.leftShiftKey.isPressed ? scout.Definition.RunSpeed : scout.Definition.WalkSpeed;
            Vector3 motion = frozen || !scout.CanTravel ? Vector3.zero : dir * speed;
            scout.transform.position += motion * Time.deltaTime;
            view.transform.position = scout.transform.position + Vector3.up * .85f - view.transform.forward * 8;
            Vector3 aim = mouse != null ? CursorDirection(mouse.position.ReadValue()) : Vector3.zero;
            bool firing = mouse != null && mouse.leftButton.wasPressedThisFrame;
            scout.SetMotion(motion, mouse != null && (mouse.rightButton.isPressed || firing || (burstWeapon && (mouse.leftButton.isPressed || burstWeapon.InBurst))), aim);
            if (firing && !burstWeapon) scout.Shoot();
        }

        // Screen-space capsule covers both the feet and chest at any inspection zoom.
        // Recoil and weapon yaw never move the origin of the pointing ray.
        public Vector3 CursorDirection(Vector2 cursor)
        {
            Vector3 root = scout.transform.position;
            Vector3 origin = root + Vector3.up * 1.15f;
            Vector2 foot = view.WorldToScreenPoint(root);
            Vector2 top = view.WorldToScreenPoint(root + Vector3.up * 1.65f);
            Vector2 axis = top-foot;
            float along = Mathf.Clamp01(Vector2.Dot(cursor-foot,axis) / Mathf.Max(.001f,axis.sqrMagnitude));
            float radius = Vector2.Distance(foot,view.WorldToScreenPoint(root+view.transform.right*.32f));
            if ((cursor-foot-axis*along).sqrMagnitude <= radius*radius) return Vector3.zero;
            Ray ray = view.ScreenPointToRay(cursor);
            var plane = new Plane(Vector3.up, origin);
            return plane.Raycast(ray,out float d) ? ray.GetPoint(d)-origin : Vector3.zero;
        }

        Vector3 GroundPosition()
        {
            Vector3 p = scout.CargoSocket.transform.TransformPoint(scout.CargoSocket.LocalCenterFor(ParcelSize));
            p.y = scout.transform.position.y + ParcelSize.y/2;
            return p;
        }

        public void Hold(bool value)
        {
            held = value;
            scout.SetCargo(held ? parcel : null, ParcelSize);
        }

        void LateUpdate()
        {
            if (frozen) return;
            var phase = scout.Phase;
            bool interacting = phase == ScoutReconVisual.LoadPhase.Pickup ||
                phase == ScoutReconVisual.LoadPhase.Carry || phase == ScoutReconVisual.LoadPhase.Drop;
            if (interacting)
            {
                if (!presentingCargo)
                {
                    groundPosition = scanner ? parcelPickupPosition : GroundPosition();
                    parcel.SetParent(scout.CargoSocket.transform,true);
                    parcel.localRotation = Quaternion.identity;
                    presentingCargo = true;
                }
                if (phase == ScoutReconVisual.LoadPhase.Carry) groundPosition = GroundPosition();
                var raised = scout.CargoSocket.transform.TransformPoint(scout.CargoSocket.LocalCenterFor(ParcelSize));
                parcel.position = Vector3.Lerp(groundPosition,raised,Mathf.SmoothStep(0,1,scout.LoadProgress));
            }
            else if (presentingCargo)
            {
                parcel.SetParent(transform,true);
                parcel.position = groundPosition;
                presentingCargo = false;
            }
        }
        void OnGUI()
        {
            if (!CaptureMode) GUI.Box(new Rect(10,10,760,52),
                "WASD move   ·   Shift run   ·   RMB aim   ·   LMB shoot   ·   C cargo\nQ / E turn   ·   V camera scale   ·   H hit   ·   X death   ·   R reset" + (burstWeapon ? $"   ·   F reload   ·   {burstWeapon.Status}" : ""));
        }
    }
}
