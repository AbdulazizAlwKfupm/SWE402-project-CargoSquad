using CargoSquad.Combat;
using CargoSquad.Player;
using UnityEngine;

namespace CargoSquad.Visuals
{
    // The gameplay weapon owns ammunition, sounds and timing. This component follows its events.
    [DefaultExecutionOrder(85)]
    [RequireComponent(typeof(ScoutReconVisual))]
    public sealed class HeavySoldierHandling : MonoBehaviour
    {
        [SerializeField] Transform supportGrip;
        [SerializeField] TacticalShotgunFlash flashPrefab;
        ScoutReconVisual visual;
        PlayerWeapon weapon;
        CharacterAbility ability;
        TacticalShotgunFlash flash;
        ReviewMuzzleFlash reviewFlash;
        Vector3 restGrip;
        string gesture;
        bool forwardRecoil;
        bool shotPending;
        Vector3 sampledAim;
        WeaponFeedback reviewFeedback;
        LineRenderer[] pelletLines;
        PlayerStamina stamina;
        TacticalSurfaceImpact impacts;

        void Awake()
        {
            visual = GetComponent<ScoutReconVisual>();
            impacts = GetComponent<TacticalSurfaceImpact>();
            reviewFlash = GetComponent<ReviewMuzzleFlash>();
            restGrip = supportGrip.localPosition;
        }

        void Start()
        {
            var source = GetComponentInParent<PlayerWeapon>();
            if (!weapon && source) Bind(source, source.GetComponent<CharacterAbility>(), false);
        }

        public void Bind(PlayerWeapon source, CharacterAbility bash, bool forwardShot = true, WeaponFeedback feedback = null)
        {
            if (weapon) weapon.ShotgunFired -= OnShot;
            weapon = source;
            ability = bash;
            forwardRecoil = forwardShot;
            reviewFeedback = feedback;
            pelletLines = feedback ? feedback.GetComponentsInChildren<LineRenderer>() : null;
            stamina = source ? source.GetComponent<PlayerStamina>() : null;
            if (weapon) weapon.ShotgunFired += OnShot;
        }

        void OnDestroy()
        {
            if (weapon) weapon.ShotgunFired -= OnShot;
        }

        void OnShot(Transform shotgun)
        {
            if (weapon.UsesPixelMuzzle) return;
            if (forwardRecoil) visual.Shoot();
            sampledAim = weapon.AimDirection;
            shotPending = true;
        }

        void LateUpdate()
        {
            if (!shotPending) return;
            shotPending = false;
            var muzzle = visual.MuzzlePoint;
            if (reviewFeedback)
            {
                ResolveReviewPellets(muzzle);
                if (reviewFlash)
                {
                    reviewFlash.Fire();
                    return;
                }
            }
            if (!flash) flash = Instantiate(flashPrefab, muzzle, false);
            flash.Burst(muzzle.forward);
        }

        // In the isolated review scene PlayerWeapon samples its normal spread with an empty
        // hit mask. Resolve those same samples once from the barrel after weapon IK and recoil.
        void ResolveReviewPellets(Transform muzzle)
        {
            var definition = weapon.Definition;
            if (impacts) impacts.BeginVolley();
            var toBore = Quaternion.FromToRotation(sampledAim, muzzle.forward);
            foreach (var line in pelletLines)
            {
                // Impact crosses use a different width and can also occupy this feedback pool.
                if (!line.enabled || !Mathf.Approximately(line.widthMultiplier, .025f)) continue;
                var direction = toBore * (line.GetPosition(1) - line.GetPosition(0)).normalized;
                var origin = muzzle.position;
                var end = origin + direction * definition.range;
                RaycastHit? nearest = null;
                foreach (var hit in Physics.RaycastAll(origin, direction, definition.range, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.transform.IsChildOf(weapon.transform)) continue;
                    if (!nearest.HasValue || hit.distance < nearest.Value.distance) nearest = hit;
                }
                if (nearest.HasValue)
                {
                    var hit = nearest.Value;
                    end = hit.point;
                    var target = hit.collider.GetComponentInParent<IDamageable>();
                    var health = target as Health;
                    float strength = stamina && stamina.Definition ? stamina.Definition.DamageStrength : 1f;
                    float damage = definition.damage * strength *
                        Mathf.Lerp(1f, definition.endRangeDamageMultiplier, hit.distance / definition.range);
                    if (health) health.ApplyDamage(damage, end, hit.normal);
                    else target?.ApplyDamage(damage);
                    bool surfaceHandled = target == null && impacts && impacts.PlaySurfaceHit(hit);
                    if (!surfaceHandled && (!health || !health.HasDamageFeedback))
                        reviewFeedback.Spark(end, definition.effectColor, target != null ? .18f : .08f);
                }
                line.SetPosition(0, origin);
                line.SetPosition(1, end);
            }
        }

        void Update()
        {
            if (!weapon) return;
            var animator = visual.Animator;
            string next = null;
            if (visual.Phase == ScoutReconVisual.LoadPhase.Ready && weapon.enabled)
            {
                if (ability && ability.IsCharging) next = "Bash";
                else if (weapon.Reloading && weapon.Magazine < weapon.Definition.magazineCapacity) next = "Reload";
            }
            if (next != gesture && next != null)
            {
                float duration = next == "Bash" ? ability.ChargeDistance / ability.ChargeSpeed + .08f :
                    Mathf.Max(weapon.Definition.shellInsertInterval, weapon.Definition.shellInsertClip ? weapon.Definition.shellInsertClip.length : 0);
                animator.SetFloat("HandlingSpeed", (16f/24f) / Mathf.Max(.05f, duration));
                animator.Play("Handling." + next, 2, 0);
            }
            gesture = next;
            animator.SetLayerWeight(2, Mathf.MoveTowards(animator.GetLayerWeight(2), gesture == null ? 0 : 1, Time.deltaTime * 14));
            // Move the existing IK target along the underside of the receiver for each shell.
            float reach = gesture == "Reload" ? Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Repeat(animator.GetCurrentAnimatorStateInfo(2).normalizedTime, 1)), 2) : 0;
            supportGrip.localPosition = restGrip + new Vector3(.018f,.108f,-.026f) * reach;
        }
    }
}
