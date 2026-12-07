using System;
using UnityEngine;

namespace CargoSquad.Maps
{
    /// <summary>Fixed review layout manifest. Reservations are metadata, never physics triggers.</summary>
    public sealed class LargePrototypeLayout : MonoBehaviour
    {
        public enum ReservationKind { Deployment, Cargo, Extraction, Corridor, Encounter }
        [Serializable]
        public struct Reservation
        {
            public string id;
            public ReservationKind kind;
            public Bounds bounds;
        }
        [Serializable]
        public struct Zone
        {
            public string id;
            public string label;
            public Vector3 reviewFocus;
        }
        [SerializeField] private Zone[] zones = Array.Empty<Zone>();
        public Zone[] Zones => (Zone[])zones.Clone();
        [SerializeField] private Vector2 playableSize = new Vector2(60, 48);
        [SerializeField] private Reservation[] reservations = Array.Empty<Reservation>();
        [SerializeField] private Vector3[] cargoRoute = Array.Empty<Vector3>();
        public Vector2 PlayableSize => playableSize;
        public Reservation[] Reservations => (Reservation[])reservations.Clone();
        public Vector3[] CargoRoute => (Vector3[])cargoRoute.Clone();
#if UNITY_EDITOR
        public void ConfigureZones(Zone[] authoredZones) => zones = authoredZones;
        public void Configure(Reservation[] areas, Vector3[] route)
        {
            reservations = areas;
            cargoRoute = route;
        }
#endif
    }
}
