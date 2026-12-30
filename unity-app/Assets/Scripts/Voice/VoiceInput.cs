using System;
using System.IO;
using ParametricVR.Core;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.UI;
using UnityEngine;

namespace ParametricVR.Voice
{
    /// <summary>
    /// Speech to the workbench. Tap the microphone button beside the left controller (or Talk on the Ask AI panel),
    /// speak, and it sends by itself after a short pause; tap again to send at once. Holding A on the right controller
    /// (V on desktop) still records until release. A clip is WAV-encoded and transcribed on the backend; a local voice
    /// command runs directly, anything else goes to the AI assistant (any question, or something to build).
    /// Owner, Quest 2026-12-08: "press A doesn't really mean anything on the quest - I can't see the button names";
    /// a tap on "Describe" + A produced a too-short clip the speech service rejected (shown as a 502), and a near-silent
    /// clip came back as "Thank you." and was sent to the AI. Taps and silence are now caught before upload.
    /// </summary>
    public class VoiceInput : MonoBehaviour
    {
        public static VoiceInput Instance { get; private set; }
        const int SampleRate = 16000;
        const int MaxSeconds = 30;
        const float MinSeconds = .4f;          // shorter is a tap, not speech
        const float SilentRms = .003f;         // quieter than this holds no speech
        const float SpeechRms = .012f;         // louder than this counts as talking, for the auto-send pause
        const float PauseToSend = 1.6f;        // seconds of quiet after speech before a tap-started clip sends

        AudioClip _clip;
        string _device;
        bool _recording, _held, _heardSpeech;
        float _startedAt, _lastSpeechAt;
        readonly float[] _window = new float[SampleRate / 8];

        /// <summary>True while the microphone is recording.</summary>
        public bool Listening => _recording;
        /// <summary>Loudness of the last eighth of a second (RMS, 0..1), for a level meter.</summary>
        public float Level { get; private set; }
        public static event Action<bool> ListeningChanged;

        void Awake() { Instance = this; }

        bool PressedDown =>
            (RigRefs.IsXR && OVRInput.GetDown(OVRInput.Button.One, OVRInput.Controller.RTouch))
            || (!RigRefs.IsXR && Input.GetKeyDown(KeyCode.V));

        bool Released =>
            (RigRefs.IsXR && OVRInput.GetUp(OVRInput.Button.One, OVRInput.Controller.RTouch))
            || (!RigRefs.IsXR && Input.GetKeyUp(KeyCode.V));

        void Update()
        {
            if (PressedDown && !_recording) { _held = true; StartRecording(); }
            if (Released && _recording && _held) StopAndSend();
            if (!_recording) return;
            MeasureLevel();
            float now = Time.unscaledTime;
            if (Level > SpeechRms) { _heardSpeech = true; _lastSpeechAt = now; }
            if (!_held && _heardSpeech && now - _lastSpeechAt > PauseToSend) StopAndSend();
            else if (now - _startedAt > MaxSeconds - .2f) StopAndSend();
        }

        /// <summary>Tap to start listening; tap again to send what was said.</summary>
        public void Toggle()
        {
            if (_recording) StopAndSend();
            else { _held = false; StartRecording(); }
        }

        void StartRecording()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
            {
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
                AppStatus.Set("Allow microphone access, then tap the mic again");
                return;
            }
#endif
            if (Microphone.devices.Length == 0)
            {
                AppStatus.Set("No microphone found");
                return;
            }
            _device = Microphone.devices[0];
            ReleaseClip();
            _clip = Microphone.Start(_device, false, MaxSeconds, SampleRate);
            if (_clip == null)
            {
                AppStatus.Set("Microphone could not start");
                return;
            }
            _recording = true; _heardSpeech = false; _startedAt = _lastSpeechAt = Time.unscaledTime; Level = 0;
            ListeningChanged?.Invoke(true);
            Haptics.Pulse(.3f, .03f, true);
            AppStatus.Set(_held ? "Listening… release A to send" : "Listening… speak, then pause (or tap the mic to send)");
        }

        void MeasureLevel()
        {
            if (_clip == null) return;
            int end = Microphone.GetPosition(_device);
            if (end < _window.Length) { Level = 0; return; }
            _clip.GetData(_window, end - _window.Length);
            double sum = 0; foreach (var v in _window) sum += v * v;
            Level = (float)Math.Sqrt(sum / _window.Length);
        }

        void StopAndSend()
        {
            _recording = false;
            ListeningChanged?.Invoke(false);
            // A non-looping clip stops at MaxSeconds and then reports position 0;
            // in that case the whole clip holds the recording.
            bool stillRecording = Microphone.IsRecording(_device);
            int endSample = Microphone.GetPosition(_device);
            Microphone.End(_device);
            if (!stillRecording && endSample <= 0 && _clip != null) endSample = _clip.samples;

            if (_clip == null || endSample <= 0)
            {
                AppStatus.Set("Nothing recorded");
                ReleaseClip();
                return;
            }

            var samples = new float[endSample * _clip.channels];
            _clip.GetData(samples, 0);
            int channels = _clip.channels;
            ReleaseClip();
            float seconds = endSample / (float)SampleRate;
            if (seconds < MinSeconds) { AppStatus.Set("That was too short · tap the mic, speak, and it sends when you pause"); return; }
            double sum = 0; foreach (var v in samples) sum += v * v;
            if (Math.Sqrt(sum / samples.Length) < SilentRms) { AppStatus.Set("Didn't hear anything · tap the mic and speak a little closer"); return; }
            var wav = EncodeWav(samples, channels, SampleRate);

            var client = BackendClient.Instance;
            if (client == null) return;
            StartCoroutine(client.Transcribe(wav, Heard));
        }

        /// <summary>A transcript: a local voice command runs at once; anything else goes to the AI assistant.</summary>
        public static void Heard(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) { AppStatus.Set("Heard nothing clear · tap the mic and try again"); return; }
            AppStatus.Set($"Heard: \"{text}\"");
            if (VoiceCommands.TryExecute(text)) return;
            if (AssistantPanel.Instance != null) AssistantPanel.Instance.Ask(text);
            else if (BackendClient.Instance != null) BackendClient.Instance.StartCoroutine(BackendClient.Instance.GenerateFromPrompt(text));
        }

        // Microphone.Start allocates a new AudioClip every press; destroy it once read.
        void ReleaseClip()
        {
            if (_clip != null) Destroy(_clip);
            _clip = null;
        }

        void OnDisable()
        {
            if (_recording && _device != null) Microphone.End(_device);
            if (_recording) ListeningChanged?.Invoke(false);
            _recording = false;
            ReleaseClip();
        }

        static byte[] EncodeWav(float[] samples, int channels, int sampleRate)
        {
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            int byteCount = samples.Length * 2;

            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + byteCount);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            w.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            w.Write(16);
            w.Write((short)1);           // PCM
            w.Write((short)channels);
            w.Write(sampleRate);
            w.Write(sampleRate * channels * 2);
            w.Write((short)(channels * 2));
            w.Write((short)16);          // bits per sample
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            w.Write(byteCount);

            foreach (var s in samples)
                w.Write((short)(Mathf.Clamp(s, -1f, 1f) * short.MaxValue));

            w.Flush();
            return ms.ToArray();
        }
    }
}
