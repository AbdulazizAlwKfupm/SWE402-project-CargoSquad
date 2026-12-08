using UnityEngine;

namespace CargoSquad.Combat
{
    /// Runs after the procedural survivor rig (order 80) so the laser starts at the final, recoiled muzzle.
    [DefaultExecutionOrder(90)]
    public sealed class LaserSightDriver : MonoBehaviour
    {
        internal PlayerWeapon Weapon;
        void LateUpdate() { if (Weapon) Weapon.UpdateLaser(); }
    }
}
