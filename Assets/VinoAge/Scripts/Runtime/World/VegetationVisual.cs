using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.World
{
    /// <summary>
    /// How one vegetation layer looks and collides, taken from its prefab:
    ///  • every MeshRenderer (LOD0 only if the prefab has a LODGroup) becomes an instanced draw part
    ///    (mesh + sub-mesh + material + offset inside the prefab)
    ///  • the prefab's colliders become a stripped "collision proxy" template, pooled near the player
    /// Without a prefab it falls back to the built-in placeholder mesh + a capsule collider.
    /// Swap the prefab in the WorldSettings and the whole world uses your model.
    /// </summary>
    public sealed class VegetationVisual
    {
        public struct Part
        {
            public Mesh mesh;
            public int subMesh;
            public Material material;
            public Matrix4x4 local;
            public bool identity;
        }

        public Part[] parts;
        /// <summary>Inactive copy of the prefab with only Transforms + Colliders left. Null = use a capsule.</summary>
        public GameObject colliderTemplate;

        public static VegetationVisual From(VegetationLayer layer, Material fallbackMaterial, Transform templateParent, HideFlags flags)
        {
            var v = new VegetationVisual();
            var parts = new List<Part>();
            if (layer.prefab != null)
            {
                var root = layer.prefab.transform;
                var toRoot = root.worldToLocalMatrix;
                IEnumerable<Renderer> renderers = layer.prefab.GetComponentsInChildren<MeshRenderer>(true);
                var lodGroup = layer.prefab.GetComponentInChildren<LODGroup>();
                if (lodGroup != null && lodGroup.lodCount > 0) renderers = lodGroup.GetLODs()[0].renderers;
                foreach (var r in renderers)
                {
                    if (r == null || !(r is MeshRenderer)) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var mats = r.sharedMaterials;
                    var local = toRoot * r.transform.localToWorldMatrix;
                    for (int sm = 0; sm < mf.sharedMesh.subMeshCount; sm++)
                    {
                        var mat = mats.Length > 0 ? mats[Mathf.Min(sm, mats.Length - 1)] : fallbackMaterial;
                        if (mat == null) mat = fallbackMaterial;
                        if (mat != null && !mat.enableInstancing) mat.enableInstancing = true; // required for RenderMeshInstanced
                        parts.Add(new Part { mesh = mf.sharedMesh, subMesh = sm, material = mat, local = local, identity = local.isIdentity });
                    }
                }
                if (Application.isPlaying && layer.collider && layer.prefab.GetComponentInChildren<Collider>(true) != null)
                    v.colliderTemplate = MakeColliderTemplate(layer.prefab, templateParent, flags);
            }
            if (parts.Count == 0)
            {
                var mesh = layer.shape == VegetationShape.Custom && layer.customMesh != null
                    ? layer.customMesh
                    : ProceduralVegetationMeshes.Get(layer.shape);
                parts.Add(new Part { mesh = mesh, subMesh = 0, material = fallbackMaterial, local = Matrix4x4.identity, identity = true });
            }
            v.parts = parts.ToArray();
            return v;
        }

        static GameObject MakeColliderTemplate(GameObject prefab, Transform parent, HideFlags flags)
        {
            var t = Object.Instantiate(prefab, parent);
            t.name = prefab.name + " (collision proxy)";
            t.SetActive(false);
            t.hideFlags = flags;
            // Strip everything but Transforms and Colliders (scripts first: they may require renderers).
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (var c in t.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform || c is Collider) continue;
                    if (pass == 0 && !(c is MonoBehaviour)) continue;
                    if (pass == 1 && c is MeshFilter) continue; // after renderers
                    Object.DestroyImmediate(c);
                }
            }
            return t;
        }

        public void Destroy()
        {
            if (colliderTemplate == null) return;
            if (Application.isPlaying) Object.Destroy(colliderTemplate);
            else Object.DestroyImmediate(colliderTemplate);
            colliderTemplate = null;
        }
    }
}
