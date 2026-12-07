using System;
using UnityEngine;

namespace CargoSquad.Maps
{
    /// <summary>Authored placement contract only. No generation, random state or gameplay behavior.</summary>
    [DisallowMultipleComponent]
    public sealed class EnvironmentModule : MonoBehaviour
    {
        [Serializable]
        public struct Socket
        {
            public string id;
            public Vector3 position;
            public Vector3 outward;
            public float clearance;
        }

        [SerializeField] private string moduleId;
        [SerializeField] private Bounds footprint;
        [SerializeField] private int[] allowedYaw = { 0, 90, 180, 270 };
        [SerializeField] private Socket[] sockets = Array.Empty<Socket>();
        [SerializeField] private bool presentationOnly;
        [SerializeField, Min(0)] private float placementClearance = .25f;
        [SerializeField, Min(0)] private float minimumHeadroom;
        [SerializeField] private bool boundaryJoin;
        public float PlacementClearance => placementClearance;
        public float MinimumHeadroom => minimumHeadroom;
        public bool BoundaryJoin => boundaryJoin;
        public string ModuleId => moduleId;
        public Bounds Footprint => footprint;
        public int[] AllowedYaw => (int[])allowedYaw.Clone();
        public Socket[] Sockets => (Socket[])sockets.Clone();
        public bool PresentationOnly => presentationOnly;

#if UNITY_EDITOR
        public void ConfigureClearance(float edgeClearance, float headroom, bool joinsBoundary)
        {
            placementClearance = edgeClearance;
            minimumHeadroom = headroom;
            boundaryJoin = joinsBoundary;
        }
        public void Configure(string id, Bounds localBounds, bool visualOnly, params Socket[] connections)
        {
            moduleId = id;
            footprint = localBounds;
            presentationOnly = visualOnly;
            sockets = connections;
        }
#endif
    }
}
