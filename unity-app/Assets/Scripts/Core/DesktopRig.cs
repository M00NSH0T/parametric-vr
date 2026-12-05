using UnityEngine;

namespace ParametricVR.Core
{
    /// <summary>
    /// Headset-free play-mode rig: WASD + QE to move, hold right mouse to look.
    /// Stands at typical eye height so the spatial UI panels line up.
    /// </summary>
    public class DesktopRig : MonoBehaviour
    {
        public Transform CameraTransform { get; private set; }

        float _yaw;
        float _pitch;

        void Awake()
        {
            var camGo = new GameObject("DesktopCamera");
            camGo.transform.SetParent(transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 70;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.015f, 0.035f, 0.055f);
            camGo.AddComponent<AudioListener>();
            CameraTransform = camGo.transform;
        }

        void Update()
        {
            if (Input.GetMouseButton(1))
            {
                _yaw += Input.GetAxis("Mouse X") * 2.5f;
                _pitch = Mathf.Clamp(_pitch - Input.GetAxis("Mouse Y") * 2.5f, -85f, 85f);
                CameraTransform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
            }

            var move = Vector3.zero;
            if (Input.GetKey(KeyCode.W)) move += Vector3.forward;
            if (Input.GetKey(KeyCode.S)) move += Vector3.back;
            if (Input.GetKey(KeyCode.A)) move += Vector3.left;
            if (Input.GetKey(KeyCode.D)) move += Vector3.right;
            if (Input.GetKey(KeyCode.E)) move += Vector3.up;
            if (Input.GetKey(KeyCode.Q)) move += Vector3.down;

            if (move != Vector3.zero)
            {
                float speed = Input.GetKey(KeyCode.LeftShift) ? 2.5f : 1.0f;
                var flat = Quaternion.Euler(0f, _yaw, 0f);
                transform.position += flat * move * (speed * Time.deltaTime);
            }
        }
    }
}
