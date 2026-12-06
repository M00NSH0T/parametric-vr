using System.Collections.Generic;
using System.Linq;
using ParametricVR.Core;
using ParametricVR.Parametric;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Interaction
{
    /// <summary>
    /// Copy along a path (survey S19, Rhino ArrayCrv, Fusion "pattern on path"): with a part selected,
    /// hold the right trigger and draw the path in the air; the path starts at the part wherever the
    /// stroke begins. Let go, set the number of copies with − / + (or push the right stick left or
    /// right), choose whether copies turn with the path, and Place. Copies are spaced evenly to the
    /// end of the path; one undo step removes them all. B cancels.
    /// </summary>
    [DefaultExecutionOrder(-40)] // before PointerManager, so CapturesPointer is current when it reads the trigger
    public class PathCopy : MonoBehaviour
    {
        public static PathCopy Instance { get; private set; }
        enum State { Off, Waiting, Drawing, Choosing }
        State _state; ParametricModel _model; int _count = 4; bool _align = true; float _stickReady = 0;
        readonly List<Vector3> _path = new List<Vector3>(); Vector3 _offset;
        LineRenderer _line; GameObject _chip; TextMesh _label; readonly List<GameObject> _ghosts = new List<GameObject>();
        public static bool Active => Instance != null && Instance._state != State.Off;
        /// <summary>True while waiting for or drawing the stroke: the trigger draws instead of selecting.</summary>
        public static bool CapturesPointer => Instance != null && (Instance._state == State.Waiting || Instance._state == State.Drawing);

        public static void Begin()
        {
            var model = ParametricModel.Selected;
            if (model == null) { AppStatus.Set("Select a part, then Path copy"); return; }
            if (!RigRefs.IsXR) { AppStatus.Set("Path copy draws with a controller"); return; }
            MeasureTool.Cancel(); FastenTool.Cancel(); CombineTool.Cancel();
            if (Instance == null) Instance = new GameObject("Path copy").AddComponent<PathCopy>();
            Instance.Clear(); Instance._model = model; Instance._state = State.Waiting;
            AppStatus.Set("Path copy · hold the right trigger and draw the path · B cancels");
        }
        public static void Cancel() { if (Active) { Instance.Clear(); AppStatus.Set("Path copy cancelled"); } }

        void Clear()
        {
            _state = State.Off; _path.Clear(); if (_line != null) _line.positionCount = 0;
            foreach (var g in _ghosts) if (g != null) Destroy(g); _ghosts.Clear();
            if (_chip != null) Destroy(_chip); _chip = null;
        }

        void Start()
        {
            _line = gameObject.AddComponent<LineRenderer>(); _line.useWorldSpace = true; _line.widthMultiplier = .002f; _line.positionCount = 0;
            _line.sharedMaterial = UI3D.ColorMaterial(new Color(.4f, .8f, 1f, 1));
        }

        void Update()
        {
            if (_state == State.Off) return;
            if (_model == null || AssemblySystem.IsSimulating) { Clear(); return; }
            var hand = RigRefs.RightHand; if (hand == null) return;
            if (OVRInput.GetDown(OVRInput.Button.Two, OVRInput.Controller.RTouch)) { Cancel(); return; }
            var tip = hand.position + hand.forward * .03f;
            bool trigger = OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch);
            if (_state == State.Waiting && OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch))
            {
                // The path starts at the part's centre wherever the stroke begins.
                var centre = _model.GetWorldBounds().center; _offset = centre - tip;
                _path.Clear(); _path.Add(centre); _state = State.Drawing;
            }
            else if (_state == State.Drawing)
            {
                var p = tip + _offset;
                if (Vector3.Distance(p, _path[_path.Count - 1]) > .004f) _path.Add(p);
                if (!trigger)
                {
                    if (Length(_path) < .02f) { _path.Clear(); _state = State.Waiting; AppStatus.Set("Draw a longer path (hold the trigger while moving)"); }
                    else
                    {
                        Smooth(_path);
                        var size = _model.GetWorldBounds().size; float spacing = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) * 1.25f;
                        _count = Mathf.Clamp(Mathf.RoundToInt(Length(_path) / Mathf.Max(spacing, .005f)), 1, 50);
                        _state = State.Choosing; BuildChip(); Preview();
                        AppStatus.Set("Path copy · − / + or the right stick set how many · Place");
                    }
                }
            }
            else if (_state == State.Choosing)
            {
                float x = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, OVRInput.Controller.RTouch).x;
                if (Mathf.Abs(x) < .3f) _stickReady = 0;
                else if (Time.time >= _stickReady) { SetCount(_count + (x > 0 ? 1 : -1)); _stickReady = Time.time + (_stickReady == 0 ? .35f : .12f); }
            }
            _line.positionCount = _path.Count; if (_path.Count > 0) _line.SetPositions(_path.ToArray());
        }

        void SetCount(int count) { _count = Mathf.Clamp(count, 1, 50); if (_label != null) _label.text = _count + (_count == 1 ? " copy" : " copies"); Preview(); }

        void BuildChip()
        {
            if (_chip != null) Destroy(_chip);
            _chip = new GameObject("Path copy choices"); _chip.transform.SetParent(transform, false);
            var end = _path[_path.Count - 1]; var head = RigRefs.Head != null ? RigRefs.Head.position : end - Vector3.forward;
            _chip.transform.position = end + Vector3.up * .08f;
            _chip.transform.rotation = Quaternion.LookRotation(_chip.transform.position - head, Vector3.up);
            UI3D.Quad(_chip.transform, new Vector3(0, 0, .002f), new Vector2(.37f, .07f), UI3D.PanelColor);
            var size = new Vector2(.05f, .05f);
            UI3D.IconButton(_chip.transform, new Vector3(-.155f, 0, -.002f), size, "minus", "", () => SetCount(_count - 1), UI3D.EditTint);
            _label = UI3D.Label(_chip.transform, new Vector3(-.085f, 0, -.003f), "", 7, TextAnchor.MiddleCenter, UI3D.TextColor);
            UI3D.IconButton(_chip.transform, new Vector3(-.015f, 0, -.002f), size, "plus", "", () => SetCount(_count + 1), UI3D.EditTint);
            UI3D.IconButton(_chip.transform, new Vector3(.045f, 0, -.002f), size, "sweep", "Turn", () => { _align = !_align; Preview(); AppStatus.Set(_align ? "Copies turn with the path" : "Copies keep the part's orientation"); }, UI3D.ViewTint);
            UI3D.IconButton(_chip.transform, new Vector3(.1f, 0, -.002f), size, "check", "Place", Place, UI3D.RunTint);
            UI3D.IconButton(_chip.transform, new Vector3(.155f, 0, -.002f), size, "cancel", "", Cancel, UI3D.DangerTint);
            SetCount(_count);
        }

        void Preview()
        {
            foreach (var g in _ghosts) if (g != null) Destroy(g); _ghosts.Clear();
            if (_model == null || _path.Count < 2) return;
            var mesh = _model.GeometryMesh(); var material = UI3D.ColorMaterial(new Color(.45f, .75f, 1f, 1));
            foreach (var (position, rotation) in Poses(_model, _path, _count, _align))
            {
                var ghost = new GameObject("Path copy preview"); ghost.transform.SetParent(transform, false);
                ghost.transform.SetPositionAndRotation(position, rotation); ghost.transform.localScale = _model.transform.lossyScale;
                ghost.AddComponent<MeshFilter>().sharedMesh = mesh; ghost.AddComponent<MeshRenderer>().sharedMaterial = material;
                _ghosts.Add(ghost);
            }
        }

        void Place()
        {
            if (_model == null || _path.Count < 2) { Clear(); return; }
            var poses = Poses(_model, _path, _count, _align); var model = _model;
            Clear();
            WorkbenchPanel.CopyToPoses(model, poses);
        }

        static float Length(IList<Vector3> path) { float l = 0; for (int i = 1; i < path.Count; i++) l += Vector3.Distance(path[i - 1], path[i]); return l; }

        /// <summary>Moving average over five points (hand jitter), keeping the ends.</summary>
        static void Smooth(List<Vector3> path)
        {
            if (path.Count < 5) return;
            var copy = path.ToArray();
            for (int i = 1; i < path.Count - 1; i++)
            {
                int a = Mathf.Max(0, i - 2), b = Mathf.Min(path.Count - 1, i + 2); var sum = Vector3.zero;
                for (int j = a; j <= b; j++) sum += copy[j];
                path[i] = sum / (b - a + 1);
            }
        }

        static Vector3 At(IList<Vector3> path, float[] cumulative, float s)
        {
            s = Mathf.Clamp(s, 0, cumulative[cumulative.Length - 1]);
            int i = 1; while (i < path.Count - 1 && cumulative[i] < s) i++;
            float seg = cumulative[i] - cumulative[i - 1];
            return seg < 1e-7f ? path[i] : Vector3.Lerp(path[i - 1], path[i], (s - cumulative[i - 1]) / seg);
        }

        /// <summary>Where the copies go: evenly to the path's end, the part's offset from the path start kept
        /// (turned with the path's direction when <paramref name="align"/>). The path starts at the part's centre.</summary>
        public static List<(Vector3 position, Quaternion rotation)> Poses(ParametricModel model, IList<Vector3> path, int count, bool align)
        {
            var poses = new List<(Vector3, Quaternion)>();
            if (model == null || path == null || path.Count < 2 || count < 1) return poses;
            var cumulative = new float[path.Count];
            for (int i = 1; i < path.Count; i++) cumulative[i] = cumulative[i - 1] + Vector3.Distance(path[i - 1], path[i]);
            float total = cumulative[path.Count - 1]; if (total < 1e-5f) return poses;
            float window = Mathf.Min(.01f, total * .05f);
            Vector3 Tangent(float s) { var t = At(path, cumulative, s + window) - At(path, cumulative, s - window); return t.sqrMagnitude < 1e-12f ? Vector3.forward : t.normalized; }
            var t0 = Tangent(0); var offset = model.transform.position - path[0];
            for (int k = 1; k <= count; k++)
            {
                float s = total * k / count;
                var turn = align ? Quaternion.FromToRotation(t0, Tangent(s)) : Quaternion.identity;
                poses.Add((At(path, cumulative, s) + turn * offset, turn * model.transform.rotation));
            }
            return poses;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }
    }
}
