using UnityEngine;
namespace CargoSquad.Maps
{
    /// <summary>Authored opt-in: only authored room wall and roof pieces may be faded by the gameplay camera.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(MeshRenderer))]
    public sealed class FadeableWall : MonoBehaviour
    {
        [Tooltip("Room-local bounds follow the seeded module pose without adding triggers or changing collision.")]
        public Transform room;
        public Bounds interior;
        public bool roof;
        public bool Contains(Vector3 position) => room && interior.Contains(room.InverseTransformPoint(position));
    }
}
