using System;
using System.Collections;
using ParametricVR.Core;
using ParametricVR.Net;
using UnityEngine;

namespace ParametricVR.Parametric
{
    /// <summary>
    /// A model instance in the workspace. Local template models regenerate their
    /// mesh instantly when a parameter changes; AI/backend models debounce and
    /// round-trip to the CAD kernel for re-tessellation.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class ParametricModel : MonoBehaviour
    {
        public ParameterSet Params { get; private set; } = new ParameterSet();
        public string DisplayName { get; set; } = "Model";
        public bool IsRemote { get; private set; }
        /// <summary>Backend model id for remote (AI-generated) models.</summary>
        public string RemoteId { get; private set; }

        public event Action Regenerated;

        IModelGenerator _localGenerator;
        MeshFilter _meshFilter;
        MeshCollider _collider;
        Coroutine _remoteRegen;
        static Material _sharedMaterial;

        public static ParametricModel Selected { get; private set; }
        public static event Action<ParametricModel> SelectionChanged;

        void Awake()
        {
            _meshFilter = GetComponent<MeshFilter>();
            var renderer = GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GetSharedMaterial();
            _collider = gameObject.AddComponent<MeshCollider>();
            _collider.convex = false;
            gameObject.layer = 0;
        }

        static Material GetSharedMaterial()
        {
            if (_sharedMaterial == null)
            {
                var shader = Shader.Find("Standard");
                _sharedMaterial = new Material(shader)
                {
                    color = new Color(0.75f, 0.78f, 0.82f)
                };
                _sharedMaterial.SetFloat("_Metallic", 0.35f);
                _sharedMaterial.SetFloat("_Glossiness", 0.6f);
            }
            return _sharedMaterial;
        }

        // ---------- creation ----------

        public static ParametricModel CreateLocal(string templateId, Vector3 position)
        {
            var gen = LocalTemplates.Create(templateId);
            if (gen == null)
            {
                Debug.LogError($"Unknown template '{templateId}'");
                return null;
            }
            var go = new GameObject($"Model_{templateId}");
            go.transform.position = position;
            var model = go.AddComponent<ParametricModel>();
            model._localGenerator = gen;
            model.DisplayName = templateId.Replace('_', ' ');
            model.Params = gen.CreateDefaultParameters();
            model.RegenerateLocal();
            model.Select();
            return model;
        }

        public static ParametricModel CreateRemote(string remoteId, string displayName,
            ParameterSet parameters, GameObject loadedGltfRoot, Vector3 position)
        {
            var go = new GameObject($"Model_{displayName}");
            go.transform.position = position;
            var model = go.AddComponent<ParametricModel>();
            model.IsRemote = true;
            model.RemoteId = remoteId;
            model.DisplayName = displayName;
            model.Params = parameters ?? new ParameterSet();
            model.AdoptGltf(loadedGltfRoot);
            model.Select();
            return model;
        }

        // ---------- parameter editing ----------

        public void SetParameter(string name, double value)
        {
            var p = Params.Get(name);
            if (p == null) return;
            p.value = p.Clamp(value);

            if (!IsRemote)
            {
                RegenerateLocal();
            }
            else
            {
                if (_remoteRegen != null) StopCoroutine(_remoteRegen);
                _remoteRegen = StartCoroutine(DebouncedRemoteRegen());
            }
        }

        void RegenerateLocal()
        {
            var mesh = _localGenerator.Generate(Params);
            _meshFilter.sharedMesh = mesh;
            _collider.sharedMesh = mesh;
            Regenerated?.Invoke();
        }

        IEnumerator DebouncedRemoteRegen()
        {
            yield return new WaitForSeconds(0.4f);
            AppStatus.Set($"Regenerating {DisplayName}...");
            var client = BackendClient.Instance;
            if (client == null) yield break;
            yield return client.RegenerateModel(this);
            _remoteRegen = null;
        }

        /// <summary>Replace visual children with a newly loaded glTF hierarchy.</summary>
        public void AdoptGltf(GameObject gltfRoot)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);

            if (gltfRoot != null)
            {
                gltfRoot.transform.SetParent(transform, false);
                // Backend exports Z-up millimeter models converted to glTF (Y-up, meters).
                // Combine child meshes into the collider so grabbing works.
                var combined = CombineChildMeshes(gltfRoot);
                if (combined != null)
                {
                    _meshFilter.sharedMesh = null; // visuals come from children
                    _collider.sharedMesh = combined;
                }
            }
            Regenerated?.Invoke();
        }

        static Mesh CombineChildMeshes(GameObject root)
        {
            var filters = root.GetComponentsInChildren<MeshFilter>();
            if (filters.Length == 0) return null;
            var combine = new CombineInstance[filters.Length];
            for (int i = 0; i < filters.Length; i++)
            {
                combine[i].mesh = filters[i].sharedMesh;
                combine[i].transform = root.transform.worldToLocalMatrix * filters[i].transform.localToWorldMatrix;
            }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(combine, true, true);
            return mesh;
        }

        // ---------- selection ----------

        public void Select()
        {
            if (Selected == this) return;
            Selected = this;
            SelectionChanged?.Invoke(this);
        }

        public static void ClearSelection()
        {
            Selected = null;
            SelectionChanged?.Invoke(null);
        }

        void OnDestroy()
        {
            if (Selected == this) ClearSelection();
        }

        /// <summary>World-space bounds of the rendered model.</summary>
        public Bounds GetWorldBounds()
        {
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(transform.position, Vector3.one * 0.1f);
            var b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }
    }
}
