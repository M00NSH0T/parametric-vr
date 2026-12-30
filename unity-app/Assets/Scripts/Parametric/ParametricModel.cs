using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
        /// <summary>Parts-library family this part was built from ("" for other parts).</summary>
        public string LibraryKind = "";
        public string ComponentRole = "part";
        public Vector3 JointAxis = Vector3.up;
        public Vector3 JointPivot;
        public string GroupId="";
        public float DensityKgM3=1250;
        /// <summary>Physics contact shape: "auto" (convex for round parts, voxels otherwise), "convex" or "voxel".</summary>
        public string CollisionShape="auto";
        /// <summary>Library motor/servo output data (assumed ratings; 0 = unknown).</summary>
        public float RatedRpm,RatedTorqueNm,ShaftDiameterMm;public string OutputType;
        /// <summary>Servo no-load speed rating (s per 60 deg); 0 = unknown.</summary>
        public float SecondsPer60Deg;
        /// <summary>Camera horizontal field of view (deg) for library cameras; 0 = unknown.</summary>
        public float CameraFovDeg;
        public bool ScaleCalibrated;
        bool _regenRequested;

        public event Action Regenerated;

        IModelGenerator _localGenerator;
        MeshFilter _meshFilter;
        MeshCollider _collider;
        Coroutine _remoteRegen;
        // Meshes this model created (generated, combined, imported or rescaled) and
        // must destroy when replaced; glTF visual assets are freed by GltfAssetOwner.
        Mesh _ownedVisual, _ownedCollider;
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

        /// <summary>The blue material parts are drawn in unless painted or coloured by their file.</summary>
        public static Material PartMaterial => GetSharedMaterial();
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
            model.TemplateId = gen.TemplateId; // canonical id; lookups are case-insensitive
            model.ScaleCalibrated=true;
            model.DisplayName = gen.TemplateId.Replace('_', ' ');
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
            if (!model.AdoptGltf(loadedGltfRoot))
            {
                // No usable geometry: never leave an empty part that breaks undo/export.
                go.SetActive(false);
                Destroy(go);
                AppStatus.Set($"{displayName}: backend returned no displayable geometry");
                return null;
            }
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
            if (IsRemote && IsCurrent) RememberBuilt();
            p.value = value;
            ApplyTemplateConstraints();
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

        /// <summary>
        /// Keep dependent dimensions inside what both the on-device mesh and the
        /// backend exact solid accept (mirrors backend/app/local_cad.py), so the
        /// value shown is the value built and "Exact solid" does not reject it.
        /// </summary>
        void ApplyTemplateConstraints()
        {
            void Limit(string name, double max)
            {
                var item = Params.Get(name);
                if (item != null) item.value = Math.Max(item.min, Math.Min(item.value, max));
            }
            double V(string name) => Params.Get(name)?.value ?? 0;
            switch (TemplateId)
            {
                case "tube":
                    Limit("inner_diameter", V("outer_diameter") - 1);
                    break;
                case "torus":
                    Limit("tube_diameter", V("ring_diameter") - 1);
                    break;
                case "spur_gear":
                    Limit("bore_diameter", V("module") * (V("teeth") - 2.5) - .5);
                    break;
                case "wine_glass":
                    double foot = Math.Max(3, V("total_height") * .02);
                    Limit("stem_height", V("total_height") - foot - 20.1);
                    Limit("stem_diameter", Math.Min(V("base_diameter") * .96 / 1.6, V("bowl_diameter") * .85 / 2.2) - .1);
                    Limit("wall_thickness", Math.Min(V("rim_diameter"), V("bowl_diameter")) / 2 - 1.1);
                    break;
            }
        }

        // The values and place of a backend part when its shape last matched them, so a value its code cannot build can
        // be undone cleanly: the part shifts while a grip resizes it, and without this it stayed shifted with the old shape.
        Dictionary<string,double> _builtValues;Vector3 _builtLocalPosition;Quaternion _builtLocalRotation;
        void RememberBuilt()
        {
            _builtValues=new Dictionary<string,double>();foreach(var p in Params.parameters)_builtValues[p.name]=p.value;
            _builtLocalPosition=transform.localPosition;_builtLocalRotation=transform.localRotation;
        }
        /// <summary>The backend could not build the current values: put back the last values that built (and where the part
        /// stood then) and say why. Returns false if there is nothing to go back to or a grip is still holding the part.</summary>
        public bool RevertUnbuildable(string reason)
        {
            if(_builtValues==null||Interaction.DirectDimensionHandle.Dragging&&ParametricModel.Selected==this)return false;
            var changed=Params.parameters.Where(p=>_builtValues.TryGetValue(p.name,out var v)&&Math.Abs(v-p.value)>1e-10).ToList();
            string what=changed.Count==1?changed[0].label+" "+UnitsUtil.Format(changed[0].value,changed[0].unit):changed.Count+" dimensions";
            foreach(var p in Params.parameters)if(_builtValues.TryGetValue(p.name,out var v))p.value=v;
            transform.localPosition=_builtLocalPosition;transform.localRotation=_builtLocalRotation;
            // The shown shape already is the one these values built.
            Revision++;SyncedRevision=Revision;Regenerated?.Invoke();
            AppStatus.Set(DisplayName+": "+what+" cannot be built ("+reason+") · put back "+
                (changed.Count==1?UnitsUtil.Format(changed[0].value,changed[0].unit):"the last sizes that built")+" · ask the AI to fix that limit");
            return true;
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
            var mesh = _localGenerator.Generate(Params);
            SetGeometry(mesh, mesh);
            Regenerated?.Invoke();
        }

        /// <summary>Swap displayed/collision meshes, destroying owned meshes no longer used.</summary>
        void SetGeometry(Mesh visual, Mesh collider)
        {
            var oldVisual = _ownedVisual;
            var oldCollider = _ownedCollider;
            _meshFilter.sharedMesh = visual;
            _collider.sharedMesh = collider;
            _ownedVisual = visual;
            _ownedCollider = collider;
            DestroyIfReleased(oldVisual);
            DestroyIfReleased(oldCollider);
        }

        void DestroyIfReleased(Mesh mesh)
        {
            if (mesh != null && mesh != _ownedVisual && mesh != _ownedCollider) Destroy(mesh);
        }

        static readonly float[] RetryDelays = { 1f, 3f, 8f };

        IEnumerator DebouncedRemoteRegen()
        {
            int failures = 0;
            while (_regenRequested)
            {
                int revision = Revision;
                yield return new WaitForSeconds(0.4f);
                if (revision != Revision) continue;
                _regenRequested = false;
                var client = BackendClient.Instance;
                if (client == null) break;
                AppStatus.Set($"Regenerating {DisplayName}...");
                bool succeeded = false, retryable = false;
                yield return client.RegenerateModel(this, revision, (ok, retry) => { succeeded = ok; retryable = retry; });
                if (succeeded || revision != Revision) { failures = 0; continue; }
                if (client.LastUnbuildable != null && !_regenRequested) { RevertUnbuildable(client.LastUnbuildable); continue; }
                if (retryable && failures < RetryDelays.Length && !_regenRequested)
                {
                    // Transient (network/5xx): back off and try the same revision again.
                    yield return new WaitForSeconds(RetryDelays[failures++]);
                    _regenRequested = true;
                }
            }
            _remoteRegen = null;
        }

        /// <summary>True when the result was for the current revision and had geometry.</summary>
        public bool AcceptRemote(GameObject root, int revision)
        {
            if (revision != Revision) { Destroy(root); return false; }
            if (!AdoptGltf(root)) return false;
            SyncedRevision = revision;
            return true;
        }

        public Mesh GeometryMesh()
        {
            return _collider.sharedMesh;
        }
        /// <summary>The part's own (template or CAD) shape, under any clay layer.</summary>
        public Mesh BaseMesh => _ownedCollider;
        /// <summary>Show a clay mesh in place of the part's own shape (selection, picking, physics and export then use it);
        /// null shows the part's own shape again.</summary>
        public void ShowClay(Mesh clay)
        {
            if (_collider == null) return;
            _collider.sharedMesh = clay != null ? clay : _ownedCollider;
            bool own = clay == null;
            var renderer = GetComponent<MeshRenderer>(); if (renderer != null) renderer.enabled = own;
            foreach (Transform child in transform)
                if (IsGltfVisual(child)) foreach (var r in child.GetComponentsInChildren<Renderer>()) r.enabled = own;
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
            model.LibraryKind = snapshot.kind ?? "";
            Interaction.Appearance.Load(model, snapshot.paint);
            model.ComponentRole=string.IsNullOrEmpty(snapshot.role)?"part":snapshot.role;
            model.JointAxis=snapshot.axis.sqrMagnitude>.001f?snapshot.axis:Vector3.up;
            model.JointPivot=snapshot.pivot;
            model.GroupId=snapshot.group;
            model.DensityKgM3=snapshot.density>0?snapshot.density:1250;model.ScaleCalibrated=snapshot.calibrated;
            model.CollisionShape=string.IsNullOrEmpty(snapshot.collision)?"auto":snapshot.collision;
            model.OutputType=snapshot.outputType;model.ShaftDiameterMm=snapshot.shaftMm;model.RatedRpm=snapshot.ratedRpm;model.RatedTorqueNm=snapshot.ratedTorque;model.SecondsPer60Deg=snapshot.secondsPer60;model.CameraFovDeg=snapshot.cameraFov;
            model.Params = JsonUtility.FromJson<ParameterSet>(snapshot.parameters) ?? new ParameterSet();
            model._localGenerator = string.IsNullOrEmpty(snapshot.template) ? null : LocalTemplates.Create(snapshot.template);
            if (model._localGenerator != null) model.TemplateId = model._localGenerator.TemplateId;
            // A clay part keeps its own shape under the clay: the clay data carries it, the saved mesh is the finished clay.
            var clay = Sculpt.SculptBody.Parse(snapshot.sculpt);
            if (model._localGenerator != null) model.RegenerateLocal();
            else model.SetImportedMesh(clay != null ? clay.baseMesh.ToMesh() : snapshot.mesh.ToMesh());
            if (clay != null) Sculpt.SculptBody.Attach(model, clay, snapshot.sculpt);
            // The saved tessellation already matches the saved parameters, so a
            // restored backend part is current: undo, load and export work offline.
            // Only a part captured mid-rebuild asks the backend again.
            if (model.IsRemote && snapshot.stale) { model.Revision = 1; model.RequestRegeneration(); }
            return model;
        }

        /// <summary>Use a mesh this model now owns (fresh import, snapshot or segmentation result).</summary>
        public void SetImportedMesh(Mesh mesh)
        {
            DestroyGltfVisuals(null);
            SetGeometry(mesh, mesh);
            Regenerated?.Invoke();
        }
        /// <param name="interrupting">False only for a part that is not yet in the
        /// assembly (e.g. a fitted fabrication pickup), so a running physics
        /// preview of other parts keeps going.</param>
        public void CalibrateHeight(float millimeters, bool interrupting = true)
        {
            if(IsRemote||_localGenerator!=null){AppStatus.Set("Use CAD parameters to resize this model");return;}
            var source=GeometryMesh();if(source==null||source.bounds.size.y<.000001f)return;
            if(!float.IsFinite(millimeters)||millimeters<=0||millimeters>10000){AppStatus.Set("Enter a positive measured height up to 10000 mm");return;}
            if(interrupting){Interaction.AssemblySystem.StopSimulation();WorkspaceHistory.Record();}
            float factor=millimeters*.001f/source.bounds.size.y;
            var mesh=Instantiate(source);var points=mesh.vertices;for(int i=0;i<points.Length;i++)points[i]*=factor;mesh.vertices=points;mesh.RecalculateBounds();
            if(_meshFilter.sharedMesh!=null)SetGeometry(mesh,mesh);
            else
            {
                foreach(Transform child in transform)if(IsGltfVisual(child))child.localScale*=factor;
                SetGeometry(null,mesh);
            }
            JointPivot*=factor;Revision++;ScaleCalibrated=true;
            Interaction.AssemblySystem.Invalidate(this);Regenerated?.Invoke();
            AppStatus.Set("Reference scaled to user-entered height "+millimeters.ToString("0.###")+" mm; affected mates cleared");
        }

        // The tint last given, so a rebuilt part's new renderers get it too (owner, Quest 2026-12-14: a generated part
        // turned from blue to grey after a dimension grip rebuilt it).
        bool? _tint;
        public void SetHighlight(bool highlight)
        {
            _tint = highlight;
            var block = new MaterialPropertyBlock();
            foreach (var renderer in GetComponentsInChildren<Renderer>())
            {
                block.SetColor("_Color", highlight ? new Color(.35f,.8f,1f) : new Color(.28f,.57f,.65f));
                renderer.SetPropertyBlock(block);
            }
        }

        /// <summary>
        /// Replace the glTF visuals with a newly loaded hierarchy. Returns false (and
        /// destroys <paramref name="gltfRoot"/>) when it carries no triangles, so callers
        /// never keep a part without selectable/exportable geometry.
        /// </summary>
        public bool AdoptGltf(GameObject gltfRoot)
        {
            if (gltfRoot == null) return false;
            // Backend exports Z-up millimeter models converted to glTF (Y-up, meters).
            // Combine child meshes into the collider so grabbing works.
            var combined = CombineChildMeshes(gltfRoot);
            if (combined == null || combined.vertexCount < 3 || combined.GetIndexCount(0) < 3)
            {
                if (combined != null) Destroy(combined);
                Destroy(gltfRoot);
                return false;
            }
            DestroyGltfVisuals(gltfRoot);
            gltfRoot.transform.SetParent(transform, false);
            gltfRoot.transform.localPosition = Vector3.zero;
            gltfRoot.transform.localRotation = Quaternion.identity;
            gltfRoot.transform.localScale = Vector3.one;
            SetGeometry(null, combined); // visuals come from the glTF children
            if (_tint.HasValue) SetHighlight(_tint.Value);
            Regenerated?.Invoke();
            return true;
        }

        static bool IsGltfVisual(Transform child) =>
            child.GetComponent<IO.GltfAssetOwner>() != null || child.name == "gltf";

        /// <summary>Remove previous glTF visual roots only; other children (e.g. contact voxels) stay.</summary>
        void DestroyGltfVisuals(GameObject keep)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child.gameObject != keep && IsGltfVisual(child))
                {
                    child.gameObject.SetActive(false);
                    Destroy(child.gameObject);
                }
            }
        }

        /// <summary>All triangles of a glTF hierarchy in the hierarchy root's local space.</summary>
        static Mesh CombineChildMeshes(GameObject root)
        {
            var filters = root.GetComponentsInChildren<MeshFilter>();
            if (filters.Length == 0) return null;
            var combine = new System.Collections.Generic.List<CombineInstance>();
            var rootFromWorld = root.transform.worldToLocalMatrix;
            for (int i = 0; i < filters.Length; i++)
            {
                var source=filters[i].sharedMesh;if(source==null)continue;
                // CAD exporters can put each solid face in its own glTF primitive.
                // CombineInstance defaults to submesh 0, which silently kept only
                // the first face of those solids in selection/export/physics.
                for(int submesh=0;submesh<source.subMeshCount;submesh++)
                    combine.Add(new CombineInstance{mesh=source,subMeshIndex=submesh,
                        transform=rootFromWorld*filters[i].transform.localToWorldMatrix});
            }
            if (combine.Count == 0) return null;
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(combine.ToArray(), true, true);
            return mesh;
        }

        // ---------- selection ----------

        /// <param name="toggle">True only for an explicit user touch: in multi-select it
        /// removes an already selected part from the set.</param>
        public void Select(bool toggle = false)
        {
            SpatialSelection.Touch(this, toggle);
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
            if (_ownedVisual != null) Destroy(_ownedVisual);
            if (_ownedCollider != null && _ownedCollider != _ownedVisual) Destroy(_ownedCollider);
            _ownedVisual = _ownedCollider = null;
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
