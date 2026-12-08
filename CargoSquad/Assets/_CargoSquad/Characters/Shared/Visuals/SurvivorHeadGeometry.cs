using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace CargoSquad.Visuals
{
    /// <summary>Extracts actual head geometry from rigid joints or a generic skinned rig without cloning gameplay.</summary>
    public static class SurvivorHeadGeometry
    {
        public static string FindHead(Transform root) => ResolveHead(root).name;

        static Transform ResolveHead(Transform root)
        {
            bool NamedHead(Transform joint) => joint && (joint.name == "HV4_J_HEAD" ||
                joint.name == "MR1_J_HEAD" || joint.name.Equals("Head", StringComparison.OrdinalIgnoreCase));

            // An imported render mesh can share the name of its head joint.
            // Prefer a transform the skin actually uses as a bone.
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var joint = skin.bones.FirstOrDefault(NamedHead);
                if (joint) return joint;
            }
            var head = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(NamedHead);
            if (!head) throw new InvalidOperationException("No head joint in " + root.name);
            return head;
        }

        public static GameObject Create(SurvivorVisual visual)
        {
            var head = ResolveHead(visual.transform);
            string name = head.name;
            if(head.GetComponentsInChildren<Renderer>(true).Length>0)
            {
                var clone=UnityEngine.Object.Instantiate(head.gameObject);clone.SetActive(true);clone.transform.SetPositionAndRotation(head.position,head.rotation);clone.transform.localScale=head.lossyScale;return clone;
            }
            var result=new GameObject(name+" Geometry");
            var lifetime=result.AddComponent<HeadMeshLifetime>();
            foreach(var skin in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var original=skin.sharedMesh;var weights=original.boneWeights;var bones=skin.bones;
                if(weights.Length!=original.vertexCount)continue;
                var baked=new Mesh();skin.BakeMesh(baked);
                var vertices=baked.vertices;var normals=baked.normals;var uv=baked.uv;
                bool[] include=new bool[vertices.Length];
                for(int i=0;i<include.Length;i++)
                {
                    var w=weights[i];float value=Weight(w.boneIndex0,w.weight0)+Weight(w.boneIndex1,w.weight1)+Weight(w.boneIndex2,w.weight2)+Weight(w.boneIndex3,w.weight3);include[i]=value>.45f;
                }
                float Weight(int index,float amount)=>index<bones.Length && bones[index] && (bones[index]==head || bones[index].IsChildOf(head))?amount:0;
                var map=new Dictionary<int,int>();var points=new List<Vector3>();var n=new List<Vector3>();var u=new List<Vector2>();var submeshes=new List<int[]>();
                for(int sub=0;sub<original.subMeshCount;sub++)
                {
                    var tris=baked.GetTriangles(sub);var kept=new List<int>();
                    for(int j=0;j<tris.Length;j+=3)
                    {
                        if(!include[tris[j]] || !include[tris[j+1]] || !include[tris[j+2]])continue;
                        for(int k=0;k<3;k++)
                        {
                            int index=tris[j+k];if(!map.TryGetValue(index,out int mapped))
                            {mapped=points.Count;map.Add(index,mapped);points.Add(vertices[index]);n.Add(normals.Length==vertices.Length?normals[index]:Vector3.up);u.Add(uv.Length==vertices.Length?uv[index]:Vector2.zero);}kept.Add(mapped);
                        }
                    }
                    submeshes.Add(kept.ToArray());
                }
                UnityEngine.Object.Destroy(baked);if(points.Count==0)continue;
                var mesh=new Mesh {name=original.name+"_HeadOnly"};mesh.SetVertices(points);mesh.SetNormals(n);mesh.SetUVs(0,u);mesh.subMeshCount=submeshes.Count;
                for(int sub=0;sub<submeshes.Count;sub++)mesh.SetTriangles(submeshes[sub],sub);mesh.RecalculateBounds();lifetime.Meshes.Add(mesh);
                var obj=new GameObject(skin.name+" Head",typeof(MeshFilter),typeof(MeshRenderer));obj.transform.SetParent(result.transform,false);
                obj.transform.SetPositionAndRotation(skin.transform.position,skin.transform.rotation);obj.transform.localScale=skin.transform.lossyScale;
                obj.GetComponent<MeshFilter>().sharedMesh=mesh;obj.GetComponent<MeshRenderer>().sharedMaterials=skin.sharedMaterials;
            }
            if(result.GetComponentsInChildren<Renderer>().Length==0){UnityEngine.Object.Destroy(result);throw new InvalidOperationException("Head geometry could not be extracted for "+visual.name);}
            return result;
        }
    }
}
