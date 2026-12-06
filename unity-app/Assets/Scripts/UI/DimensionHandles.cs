using System.Collections.Generic;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.UI
{
    /// <summary>
    /// Grabbable dimension knobs floating beside the selected model — one per
    /// parameter. Dragging a knob along its rail sweeps the parameter through
    /// its min..max range and the model regenerates live.
    /// </summary>
    public class DimensionHandles : MonoBehaviour
    {
        static DimensionHandles _current;
        public static bool ShowRails;

        ParametricModel _model;
        readonly List<GameObject> _handles = new List<GameObject>();

        public static void AttachTo(ParametricModel model)
        {
            if (_current != null) Destroy(_current.gameObject);
            _current = null;
            if (model == null || !ShowRails) return;

            var go = new GameObject("DimensionHandles");
            _current = go.AddComponent<DimensionHandles>();
            _current._model = model;
            _current.Build();
        }

        void Build()
        {
            var bounds = _model.GetWorldBounds();
            float railLen = Mathf.Max(0.25f, bounds.size.magnitude * 0.9f);
            var right = RigRefs.Head != null
                ? Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(RigRefs.Head.forward, Vector3.up)).normalized * -1f
                : Vector3.right;
            Vector3 basePos = bounds.center + right * (bounds.extents.magnitude + 0.12f);

            int i = 0;
            foreach (var p in _model.Params.parameters)
            {
                var handle = new GameObject("Handle_" + p.name);
                handle.layer=5;
                handle.transform.SetParent(transform, false);
                handle.transform.position = basePos + Vector3.down * (i * 0.06f);
                handle.transform.rotation = Quaternion.LookRotation(
                    RigRefs.Head != null ? Vector3.ProjectOnPlane(RigRefs.Head.forward, Vector3.up) : Vector3.forward);

                var h = handle.AddComponent<DimensionHandle>();
                h.Init(_model, p, railLen);
                _handles.Add(handle);
                i++;
            }
        }

        void LateUpdate()
        {
            if (_model == null) { Destroy(gameObject); return; }
        }
    }

    public class DimensionHandle : MonoBehaviour, Interaction.IPointerDraggable
    {
        ParametricModel _model;
        ParameterDef _param;
        float _railLen;
        Transform _knob;
        TextMesh _label;
        static Material _knobMaterial;

        public void Init(ParametricModel model, ParameterDef param, float railLen)
        {
            _model = model;
            _param = param;
            _railLen = railLen;

            UI3D.Quad(transform, Vector3.zero, new Vector2(railLen, 0.003f),
                new Color(0.5f, 0.55f, 0.6f, 0.6f), "rail");

            var knobGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            knobGo.name = "knob";
            Destroy(knobGo.GetComponent<Collider>());
            knobGo.transform.SetParent(transform, false);
            knobGo.transform.localScale = Vector3.one * 0.025f;
            // Rails are rebuilt on every selection change; .material cloned a material
            // per knob that destroying the GameObject never released.
            if (_knobMaterial == null)
                _knobMaterial = new Material(knobGo.GetComponent<MeshRenderer>().sharedMaterial) { color = new Color(1f, 0.72f, 0.2f) };
            knobGo.GetComponent<MeshRenderer>().sharedMaterial = _knobMaterial;
            _knob = knobGo.transform;

            _label = UI3D.Label(transform, new Vector3(-_railLen / 2f, 0.028f, 0),
                LabelText(), 6.5f);

            var col = gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(railLen, 0.05f, 0.02f);
            SyncKnob();
        }

        string LabelText() => $"{_param.label}: {UnitsUtil.Format(_param.value, _param.unit)}";

        void SyncKnob()
        {
            float t = Mathf.InverseLerp((float)_param.min, (float)_param.max, (float)_param.value);
            _knob.localPosition = new Vector3((t - 0.5f) * _railLen, 0, -0.005f);
            _label.text = LabelText();
        }

        public void OnDragStart(Vector3 worldPoint) {WorkspaceHistory.Record();Apply(worldPoint);}

        public void OnDrag(Vector3 projectedPoint, Ray pointerRay)
        {
            var plane = new Plane(-transform.forward, transform.position);
            Apply(plane.Raycast(pointerRay, out float enter) ? pointerRay.GetPoint(enter) : projectedPoint);
        }

        public void OnDragEnd() { }

        void Apply(Vector3 worldPoint)
        {
            float localX = transform.InverseTransformPoint(worldPoint).x;
            float t = Mathf.Clamp01(localX / _railLen + 0.5f);
            double v = _param.min + t * (_param.max - _param.min);
            double step = _param.EffectiveStep;
            v = System.Math.Round(v / step) * step;
            _model.SetParameter(_param.name, v);
            SyncKnob();
        }
    }
}
