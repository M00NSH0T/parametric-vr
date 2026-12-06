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
        public string InstanceId = Guid.NewGuid().ToString("N");
        public string TemplateId { get; private set; }
        public int Revision { get; private set; }
        public int SyncedRevision { get; private set; }
        public bool IsCurrent => !IsRemote || Revision == SyncedRevision;
        public bool IsLocked;
        public string Provenance = "";
        public string HardwareId = "";
        public string ComponentRole = "part";
        public Vector3 JointAxis = Vector3.up;
        public Vector3 JointPivot;
        public string GroupId="";
        public float DensityKgM3=1250;
        public bool ScaleCalibrated;
        bool _regenRequested;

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
                    color = new Color(0.28f, 0.57f, 0.65f)
                };
                _sharedMaterial.SetFloat("_Metallic", 0.35f);
                _sharedMaterial.SetFloat("_Glossiness", 0.6f);
                _sharedMaterial.EnableKeyword("_EMISSION");
                _sharedMaterial.SetColor("_EmissionColor",new Color(.015f,.10f,.14f));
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
            WorkspaceHistory.Record();
            var go = new GameObject($"Model_{templateId}");
            if (WorkspaceState.Models != null) go.transform.SetParent(WorkspaceState.Models, false);
            go.transform.position = position;
            var model = go.AddComponent<ParametricModel>();
            model._localGenerator = gen;
            model.TemplateId = templateId;
            model.ScaleCalibrated=true;
            model.DisplayName = templateId.Replace('_', ' ');
            model.Params = gen.CreateDefaultParameters();
            model.RegenerateLocal();
            model.Select();
            return model;
        }

        public static ParametricModel CreateRemote(string remoteId, string displayName,
            ParameterSet parameters, GameObject loadedGltfRoot, Vector3 position)
        {
            WorkspaceHistory.Record();
            var go = new GameObject($"Model_{displayName}");
            if (WorkspaceState.Models != null) go.transform.SetParent(WorkspaceState.Models, false);
            go.transform.position = position;
            var model = go.AddComponent<ParametricModel>();
            model.IsRemote = true;
            model.ScaleCalibrated=true;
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
            if (IsLocked || Interaction.AssemblySystem.IsSimulating) return;
            var p = Params.Get(name);
            if (p == null) return;
            value = p.Clamp(value);
            if(TemplateId=="spur_gear"&&name=="teeth")value=Math.Round(value);
            if (Math.Abs(value - p.value) < 1e-10) return;
            p.value = value;
            if(TemplateId=="tube")Params.Get("inner_diameter").value=Math.Min(Params.Get("inner_diameter").value,Params.Get("outer_diameter").value-1);
            if(TemplateId=="spur_gear")Params.Get("bore_diameter").value=Math.Min(Params.Get("bore_diameter").value,Params.Get("module").value*(Params.Get("teeth").value-2.5)-.5);
            Revision++;
            Interaction.AssemblySystem.Invalidate(this);

            if (!IsRemote)
            {
                RegenerateLocal();
            }
            else
            {
                RequestRegeneration();
            }
        }

        public void RequestRegeneration()
        {
            if (!IsRemote) { RegenerateLocal(); return; }
            _regenRequested = true;
            if (_remoteRegen == null) _remoteRegen = StartCoroutine(DebouncedRemoteRegen());
        }

        void RegenerateLocal()
        {
            if (_localGenerator == null) return;
            var oldMesh=_meshFilter.sharedMesh;
            var mesh = _localGenerator.Generate(Params);
            _meshFilter.sharedMesh = mesh;
            _collider.sharedMesh = mesh;
            if(oldMesh!=null&&oldMesh!=mesh)Destroy(oldMesh);
            Regenerated?.Invoke();
        }

        IEnumerator DebouncedRemoteRegen()
        {
            while (_regenRequested)
            {
                int revision = Revision;
                yield return new WaitForSeconds(0.4f);
                if (revision != Revision) continue;
                _regenRequested = false;
                var client = BackendClient.Instance;
                if (client == null) break;
                AppStatus.Set($"Regenerating {DisplayName}...");
                yield return client.RegenerateModel(this, revision);
            }
            _remoteRegen = null;
        }

        public void AcceptRemote(GameObject root, int revision)
        {
            if (revision != Revision) { Destroy(root); return; }
            AdoptGltf(root);
            SyncedRevision = revision;
        }

        public Mesh GeometryMesh()
        {
            return _collider.sharedMesh;
        }

        public static ParametricModel Restore(ModelSnapshot snapshot)
        {
            var go = new GameObject("Model_" + snapshot.name);
            if (WorkspaceState.Models != null) go.transform.SetParent(WorkspaceState.Models, false);
            go.transform.localPosition = snapshot.position; go.transform.localRotation = snapshot.rotation;
            var model = go.AddComponent<ParametricModel>();
            model.InstanceId = snapshot.id; model.DisplayName = snapshot.name;
            model.TemplateId = snapshot.template; model.RemoteId = snapshot.remote;
            model.IsRemote = !string.IsNullOrEmpty(snapshot.remote); model.IsLocked = snapshot.locked;
            model.Provenance = snapshot.provenance;
            model.HardwareId = snapshot.hardware;
            model.ComponentRole=string.IsNullOrEmpty(snapshot.role)?"part":snapshot.role;
            model.JointAxis=snapshot.axis.sqrMagnitude>.001f?snapshot.axis:Vector3.up;
            model.JointPivot=snapshot.pivot;
            model.GroupId=snapshot.group;
            model.DensityKgM3=snapshot.density>0?snapshot.density:1250;model.ScaleCalibrated=snapshot.calibrated;
            model.Params = JsonUtility.FromJson<ParameterSet>(snapshot.parameters) ?? new ParameterSet();
            model._localGenerator = string.IsNullOrEmpty(snapshot.template) ? null : LocalTemplates.Create(snapshot.template);
            if (model._localGenerator != null) model.RegenerateLocal();
            else model.SetImportedMesh(snapshot.mesh.ToMesh());
            if (model.IsRemote) { model.Revision = 1; model.RequestRegeneration(); }
            return model;
        }

        public void SetImportedMesh(Mesh mesh)
        {
            _meshFilter.sharedMesh = mesh; _collider.sharedMesh = mesh;
            Regenerated?.Invoke();
        }
        public void CalibrateHeight(float millimeters)
        {
            if(IsRemote||_localGenerator!=null){AppStatus.Set("Use CAD parameters to resize this model");return;}
            var source=GeometryMesh();if(source==null||source.bounds.size.y<.000001f)return;
            if(!float.IsFinite(millimeters)||millimeters<=0||millimeters>10000){AppStatus.Set("Enter a positive measured height up to 10000 mm");return;}
            Interaction.AssemblySystem.StopSimulation();WorkspaceHistory.Record();
            float factor=millimeters*.001f/source.bounds.size.y;
            var mesh=Instantiate(source);var points=mesh.vertices;for(int i=0;i<points.Length;i++)points[i]*=factor;mesh.vertices=points;mesh.RecalculateBounds();
            if(_meshFilter.sharedMesh!=null)_meshFilter.sharedMesh=mesh;
            else foreach(Transform child in transform)child.localScale*=factor;
            _collider.sharedMesh=mesh;JointPivot*=factor;Revision++;ScaleCalibrated=true;
            Interaction.AssemblySystem.Invalidate(this);Regenerated?.Invoke();
            AppStatus.Set("Reference scaled to user-entered height "+millimeters.ToString("0.###")+" mm; affected mates cleared");
        }

        public void SetHighlight(bool highlight)
        {
            var block = new MaterialPropertyBlock();
            foreach (var renderer in GetComponentsInChildren<Renderer>())
            {
                block.SetColor("_Color", highlight ? new Color(.35f,.8f,1f) : new Color(.28f,.57f,.65f));
                renderer.SetPropertyBlock(block);
            }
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
            var combine = new System.Collections.Generic.List<CombineInstance>();
            for (int i = 0; i < filters.Length; i++)
            {
                var source=filters[i].sharedMesh;if(source==null)continue;
                // CAD exporters can put each solid face in its own glTF primitive.
                // CombineInstance defaults to submesh 0, which silently kept only
                // the first face of those solids in selection/export/physics.
                for(int submesh=0;submesh<source.subMeshCount;submesh++)
                    combine.Add(new CombineInstance{mesh=source,subMeshIndex=submesh,
                        transform=root.transform.worldToLocalMatrix*filters[i].transform.localToWorldMatrix});
            }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(combine.ToArray(), true, true);
            return mesh;
        }

        // ---------- selection ----------

        public void Select()
        {
            SpatialSelection.Touch(this);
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
