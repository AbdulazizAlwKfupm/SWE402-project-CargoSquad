using UnityEngine;
using UnityEngine.Rendering;

namespace CargoSquad.Visuals
{
    // The isolated art scene has no combat targets. Show the electrical discharge
    // at the animated emitter during the contact frames of the stun shot.
    [RequireComponent(typeof(ScoutReconVisual))]
    [DefaultExecutionOrder(100)]
    public sealed class FieldMedicReviewDischarge : MonoBehaviour
    {
        [SerializeField] Material arcMaterial;
        ScoutReconVisual visual;
        LineRenderer arc;

        void Awake()
        {
            visual = GetComponent<ScoutReconVisual>();
            var effect = new GameObject("Stun discharge");
            effect.transform.SetParent(visual.MuzzlePoint, false);
            arc = effect.AddComponent<LineRenderer>();
            arc.sharedMaterial = arcMaterial;
            arc.useWorldSpace = true;
            arc.positionCount = 6;
            arc.startWidth = .014f;
            arc.endWidth = .004f;
            arc.startColor = new Color(.34f,1f,1f);
            arc.endColor = new Color(.15f,.83f,1f);
            arc.shadowCastingMode = ShadowCastingMode.Off;
            arc.receiveShadows = false;
            arc.enabled = false;
        }

        void LateUpdate()
        {
            var animator = visual.Animator;
            var shot = animator.GetCurrentAnimatorStateInfo(1);
            arc.enabled = visual.Phase == ScoutReconVisual.LoadPhase.Ready &&
                animator.GetLayerWeight(1) > .5f && shot.IsName("Shoot") && shot.normalizedTime < .42f;
            if (!arc.enabled) return;
            var tip = visual.MuzzlePoint;
            arc.SetPosition(0, tip.position);
            int beat = Mathf.FloorToInt(shot.normalizedTime * 12);
            for (int i=1; i<arc.positionCount; i++)
            {
                float u = i / (arc.positionCount-1f);
                float bend = i==arc.positionCount-1 ? 0 : ((i+beat)%2==0 ? .037f : -.037f);
                arc.SetPosition(i,tip.position + tip.forward*(.52f*u) + tip.right*bend + tip.up*(bend*.44f));
            }
        }

        void OnDisable()
        {
            if (arc) arc.enabled = false;
        }
    }
}
