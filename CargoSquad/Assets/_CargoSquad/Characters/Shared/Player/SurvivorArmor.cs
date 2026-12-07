using System;
using CargoSquad.Bunker;
using UnityEngine;
namespace CargoSquad.Player
{
    [DisallowMultipleComponent]
    public sealed class SurvivorArmor : MonoBehaviour
    {
        public float Current {get;private set;}
        public const float Maximum=100;
        public event Action Changed;
        public void RestoreState(float value) {Current=Mathf.Clamp(value,0,Maximum);Changed?.Invoke();}
        public float Absorb(float damage) {float absorbed=Mathf.Min(Current,damage);if(absorbed>0){Current-=absorbed;Changed?.Invoke();}return damage-absorbed;}
    }
}
