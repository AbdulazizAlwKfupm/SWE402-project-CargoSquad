using UnityEngine;
namespace CargoSquad.Maps
{
    /// <summary>Authored opt-in: only room wall pieces may be faded by the gameplay camera.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(MeshRenderer))]
    public sealed class FadeableWall : MonoBehaviour { }
}
