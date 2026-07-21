using System.Collections.Generic;
using ParametricVR.Core;
using ParametricVR.Parametric;
using UnityEngine;

namespace ParametricVR.UI
{
    /// <summary>
    /// Floating panel listing the selected model's parameters, each with
    /// -/+ steppers and a draggable slider. Rebuilds when selection changes.
    /// </summary>
    public class ParameterPanel : MonoBehaviour
    {
        const float Width = 0.36f;
        const float RowH = 0.05f;

        readonly List<GameObject> _rows = new List<GameObject>();
        GameObject _bg;
        TextMesh _title;
        ParametricModel _model;

        void Start()
        {
            ParametricModel.SelectionChanged += Rebuild;
            Rebuild(ParametricModel.Selected);
        }

        void OnDestroy() => ParametricModel.SelectionChanged -= Rebuild;

        void Rebuild(ParametricModel model)
        {
            _model = model;
            foreach (var row in _rows) Destroy(row);
            _rows.Clear();
            if (_bg != null) Destroy(_bg);
            if (_title != null) Destroy(_title.gameObject);

            int count = model?.Params.parameters.Count ?? 0;
            float panelH = 0.07f + count * RowH;
            _bg = UI3D.Quad(transform, Vector3.zero, new Vector2(Width, panelH), UI3D.PanelColor, "bg");
            _title = UI3D.Label(transform,
                new Vector3(-Width / 2f + 0.02f, panelH / 2f - 0.03f, -0.002f),
                model == null ? "No model selected" : $"Parameters — {model.DisplayName}", 10f);

            if (model == null) return;

            float y = panelH / 2f - 0.07f;
            foreach (var p in model.Params.parameters)
            {
                var row = BuildRow(p, y);
                _rows.Add(row);
                y -= RowH;
            }

            DimensionHandles.AttachTo(model);
        }

        GameObject BuildRow(ParameterDef p, float y)
        {
            var row = new GameObject("Row_" + p.name);
            row.transform.SetParent(transform, false);
            row.transform.localPosition = new Vector3(0, y, -0.003f);

            UI3D.Label(row.transform, new Vector3(-Width / 2f + 0.02f, 0.008f, 0), p.label, 7f);
            var valueLabel = UI3D.Label(row.transform, new Vector3(Width / 2f - 0.105f, 0.008f, 0),
                UnitsUtil.Format(p.value, p.unit), 7f, TextAnchor.MiddleRight,
                new Color(0.65f, 0.85f, 1f));

            UI3D.Button(row.transform, new Vector3(Width / 2f - 0.075f, 0.008f, 0), new Vector2(0.028f, 0.028f),
                "-", () => Nudge(p, -1, valueLabel));
            UI3D.Button(row.transform, new Vector3(Width / 2f - 0.04f, 0.008f, 0), new Vector2(0.028f, 0.028f),
                "+", () => Nudge(p, +1, valueLabel));

            // slider rail
            var slider = new GameObject("Slider");
            slider.transform.SetParent(row.transform, false);
            slider.transform.localPosition = new Vector3(0, -0.014f, 0);
            var s = slider.AddComponent<ParamSlider>();
            s.Init(p, Width - 0.06f, v =>
            {
                _model.SetParameter(p.name, v);
                valueLabel.text = UnitsUtil.Format(p.value, p.unit);
            });
            return row;
        }

        void Nudge(ParameterDef p, int dir, TextMesh valueLabel)
        {
            if (_model == null) return;
            _model.SetParameter(p.name, p.value + dir * p.EffectiveStep);
            valueLabel.text = UnitsUtil.Format(p.value, p.unit);
            // refresh slider knob
            GetComponentInChildren<ParamSlider>()?.SyncAll();
        }
    }

    /// <summary>A draggable slider rail bound to one parameter.</summary>
    public class ParamSlider : MonoBehaviour, Interaction.IPointerDraggable
    {
        ParameterDef _param;
        float _width;
        System.Action<double> _onChanged;
        Transform _knob;

        public void Init(ParameterDef param, float width, System.Action<double> onChanged)
        {
            _param = param;
            _width = width;
            _onChanged = onChanged;

            UI3D.Quad(transform, Vector3.zero, new Vector2(width, 0.004f),
                new Color(0.35f, 0.38f, 0.44f), "rail");

            var knobGo = UI3D.Quad(transform, Vector3.zero, new Vector2(0.012f, 0.018f),
                new Color(0.55f, 0.75f, 1f), "knob");
            _knob = knobGo.transform;
            SyncKnob();

            var col = gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(width, 0.025f, 0.01f);
        }

        void SyncKnob()
        {
            float t = Mathf.InverseLerp((float)_param.min, (float)_param.max, (float)_param.value);
            _knob.localPosition = new Vector3((t - 0.5f) * _width, 0, -0.001f);
        }

        public void SyncAll() => SyncKnob();

        public void OnDragStart(Vector3 worldPoint) => ApplyFromWorld(worldPoint);

        public void OnDrag(Vector3 projectedPoint, Ray pointerRay)
        {
            // Intersect the pointer ray with the slider's plane for stable dragging.
            var plane = new Plane(-transform.forward, transform.position);
            if (plane.Raycast(pointerRay, out float enter))
                ApplyFromWorld(pointerRay.GetPoint(enter));
            else
                ApplyFromWorld(projectedPoint);
        }

        public void OnDragEnd() { }

        void ApplyFromWorld(Vector3 worldPoint)
        {
            float localX = transform.InverseTransformPoint(worldPoint).x;
            float t = Mathf.Clamp01(localX / _width + 0.5f);
            double v = _param.min + t * (_param.max - _param.min);
            // snap to step
            double step = _param.EffectiveStep;
            v = System.Math.Round(v / step) * step;
            _onChanged?.Invoke(v);
            SyncKnob();
        }
    }
}
