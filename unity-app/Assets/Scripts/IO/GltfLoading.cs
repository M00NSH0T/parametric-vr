using System;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;

namespace ParametricVR.IO
{
    /// <summary>
    /// Keeps the <see cref="GltfImport"/> that created a glTF hierarchy alive for
    /// exactly as long as that hierarchy exists. glTFast owns the meshes,
    /// materials and textures it creates and frees them only on Dispose, so
    /// destroying the GameObjects alone leaked every regenerated preview.
    /// </summary>
    public sealed class GltfAssetOwner : MonoBehaviour
    {
        GltfImport _import;

        public static GltfAssetOwner Attach(GameObject root, GltfImport import)
        {
            var owner = root.AddComponent<GltfAssetOwner>();
            owner._import = import;
            return owner;
        }

        void OnDestroy()
        {
            _import?.Dispose();
            _import = null;
        }
    }

    /// <summary>Single path for turning glTF/GLB data into an owned scene hierarchy.</summary>
    public static class GltfLoading
    {
        public static Task<GameObject> FromBinary(byte[] glb) =>
            Load(glb == null || glb.Length < 12 ? null : (Func<GltfImport, Task<bool>>)(import => import.Load(glb)));

        public static Task<GameObject> FromFile(string path) =>
            Load(import => import.Load(new Uri(System.IO.Path.GetFullPath(path))));

        static async Task<GameObject> Load(Func<GltfImport, Task<bool>> load)
        {
            if (load == null) return null;
            var import = new GltfImport();
            GameObject root = null;
            try
            {
                if (!await load(import)) { import.Dispose(); return null; }
                root = new GameObject("gltf");
                if (!await import.InstantiateMainSceneAsync(root.transform))
                {
                    UnityEngine.Object.Destroy(root);
                    import.Dispose();
                    return null;
                }
                if (root.GetComponentInChildren<MeshFilter>() == null)
                {
                    // Nothing to select, grab, export or simulate.
                    UnityEngine.Object.Destroy(root);
                    import.Dispose();
                    return null;
                }
                // Owner, Quest 2026-12-14: an AI part turned from blue to grey after a dimension change. The backend's GLB
                // has no material for an uncoloured part, so glTFast drew it in its plain default grey, while the same
                // part reopened from a project or brought back by undo is drawn from its saved mesh in the app's blue
                // part material. Uncoloured GLBs now get that part material, so a part looks the same however it arrives;
                // GLBs that carry colours (catalog hardware, coloured AI parts) keep them.
                if (import.MaterialCount == 0)
                    foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                        renderer.sharedMaterials = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Repeat(ParametricVR.Parametric.ParametricModel.PartMaterial, Mathf.Max(1, renderer.sharedMaterials.Length)));
                GltfAssetOwner.Attach(root, import);
                return root;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (root != null) UnityEngine.Object.Destroy(root);
                import.Dispose();
                return null;
            }
        }
    }
}
