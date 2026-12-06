using System;
using System.IO;
using ParametricVR.Core;
using ParametricVR.Net;
using UnityEngine;

namespace ParametricVR.Voice
{
    /// <summary>
    /// Push-to-talk: hold the A button (XR) or the V key (desktop) to record
    /// from the microphone; on release the clip is WAV-encoded, transcribed by
    /// the backend, and the text is fed straight into AI model generation.
    /// </summary>
    public class VoiceInput : MonoBehaviour
    {
        const int SampleRate = 16000;
        const int MaxSeconds = 30;

        AudioClip _clip;
        string _device;
        bool _recording;

        bool PressedDown =>
            (RigRefs.IsXR && OVRInput.GetDown(OVRInput.Button.One, OVRInput.Controller.RTouch))
            || (!RigRefs.IsXR && Input.GetKeyDown(KeyCode.V));

        bool Released =>
            (RigRefs.IsXR && OVRInput.GetUp(OVRInput.Button.One, OVRInput.Controller.RTouch))
            || (!RigRefs.IsXR && Input.GetKeyUp(KeyCode.V));

        void Update()
        {
            if (PressedDown && !_recording) StartRecording();
            if (Released && _recording) StopAndSend();
        }

        void StartRecording()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
            {
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone);
                AppStatus.Set("Allow microphone access, then hold A again");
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
            _recording = true;
            AppStatus.Set("Listening... (release to generate)");
        }

        void StopAndSend()
        {
            _recording = false;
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
            var wav = EncodeWav(samples, _clip.channels, SampleRate);
            ReleaseClip();

            var client = BackendClient.Instance;
            if (client == null) return;
            StartCoroutine(client.Transcribe(wav, text =>
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    AppStatus.Set("Heard nothing intelligible");
                    return;
                }
                AppStatus.Set($"Heard: \"{text}\"");
                if(VoiceCommands.TryExecute(text))return;
                StartCoroutine(client.GenerateFromPrompt(text));
            }));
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
