using System;
using ParametricVR.Interaction;
using UnityEngine;

namespace ParametricVR.UI
{
    /// <summary>
    /// Minimal world-space UI toolkit built from quads, TextMesh and colliders,
    /// driven by PointerManager raycasts. Avoids uGUI/EventSystem so the same
    /// code path works for XR laser and desktop mouse with zero setup.
    /// </summary>
    public static class UI3D
    {
        public static readonly Color PanelColor = new Color(0.025f, 0.065f, 0.09f, 0.94f);
        public static readonly Color ButtonColor = new Color(0.06f, 0.16f, 0.21f, 1f);
        public static readonly Color ButtonHot = new Color(0.06f, 0.40f, 0.50f, 1f);
        public static readonly Color TextColor = new Color(0.92f, 0.94f, 0.97f, 1f);

        public static GameObject Quad(Transform parent, Vector3 localPos, Vector2 size, Color color, string name = "Quad")
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.layer=5;
            go.name = name;
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = go.GetComponent<MeshRenderer>();
            // Unlit/Color must be in Always Included Shaders (ProjectConfigurator does this).
            r.material = new Material(Shader.Find("Unlit/Color")) { color = color };
            return go;
        }

        public static TextMesh Label(Transform parent, Vector3 localPos, string text,
            float charSizeMm = 10f, TextAnchor anchor = TextAnchor.MiddleLeft, Color? color = null)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = anchor;
            tm.alignment = anchor switch
            {
                TextAnchor.MiddleCenter => TextAlignment.Center,
                TextAnchor.MiddleRight => TextAlignment.Right,
                _ => TextAlignment.Left,
            };
            tm.color = color ?? TextColor;
            tm.fontSize = 64;
            // rendered glyph height ~= characterSize * fontSize / 10, so solve
            // for characterSize given a target height in millimeters
            tm.characterSize = charSizeMm * 0.001f * 15f / 64f;
            return tm;
        }

        public static UIButton Button(Transform parent, Vector3 localPos, Vector2 size,
            string caption, Action onClick)
        {
            var go = new GameObject("Button_" + caption);
            go.layer=5;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var bg = Quad(go.transform, Vector3.zero, size, ButtonColor, "bg");
            var label = Label(go.transform, new Vector3(0, 0, -0.002f), caption, 9f, TextAnchor.MiddleCenter);

            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(size.x, size.y, 0.01f);

            var btn = go.AddComponent<UIButton>();
            btn.Init(bg.GetComponent<MeshRenderer>(), label, onClick);
            return btn;
        }
    }

    public class UIButton : MonoBehaviour, IPointerClickable
    {
        MeshRenderer _bg;
        TextMesh _label;
        Action _onClick;

        public void Init(MeshRenderer bg, TextMesh label, Action onClick)
        {
            _bg = bg;
            _label = label;
            _onClick = onClick;
        }

        public string Caption
        {
            get => _label.text;
            set => _label.text = value;
        }
        public void SetHover(bool hovered){if(_bg!=null)_bg.material.color=hovered?UI3D.ButtonHot:UI3D.ButtonColor;}

        public void OnPointerClick(Vector3 worldPoint)
        {
            _onClick?.Invoke();
            StopAllCoroutines();
            StartCoroutine(Flash());
        }

        System.Collections.IEnumerator Flash()
        {
            _bg.material.color = UI3D.ButtonHot;
            yield return new WaitForSeconds(0.12f);
            _bg.material.color = UI3D.ButtonColor;
        }
    }
}
