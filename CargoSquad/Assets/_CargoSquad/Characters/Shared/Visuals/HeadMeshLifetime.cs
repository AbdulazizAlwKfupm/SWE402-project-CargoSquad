using System.Collections.Generic;
using UnityEngine;
namespace CargoSquad.Visuals
{
    public sealed class HeadMeshLifetime:MonoBehaviour
    {
        public readonly List<Mesh> Meshes=new List<Mesh>();
        void OnDestroy(){foreach(var mesh in Meshes)if(mesh)Destroy(mesh);}
    }
}
