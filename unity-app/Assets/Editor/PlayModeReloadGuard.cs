using System;
using UnityEditor;
using UnityEngine;

namespace ParametricVR.EditorTools
{
    /// <summary>
    /// Holds script compilation and assembly reloads until Play mode has fully ended.
    ///
    /// On 2026-12-05 the editor crashed natively twice after scripts were refreshed
    /// while Play mode was running or still shutting down with the Meta XR
    /// Simulator: the domain reloaded under a live OpenXR session ("Subsystem
    /// OpenXR Display already instantiated"), and the process died while
    /// destroying or recreating the XR eye textures. Keeping the reload lock from
    /// EnteredPlayMode until EnteredEditMode keeps the XR session and the script
    /// domain in step. Changed scripts compile and load as soon as edit mode resumes.
    /// Verified live on 2026-12-05: exit Play + immediate refresh no longer reloads
    /// before the OpenXR session is destroyed.
    /// </summary>
    [InitializeOnLoad]
    static class PlayModeReloadGuard
    {
        static bool _locked;
        static bool _announced;

        static PlayModeReloadGuard()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (EditorApplication.isPlaying) Lock();
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode) Lock();
            else if (change == PlayModeStateChange.EnteredEditMode) Unlock();
        }

        internal static void NoteScriptChange()
        {
            if (!_locked || _announced) return;
            _announced = true;
            Debug.Log("[ParametricVR] Script changes detected during Play mode. They will compile and load when Play mode ends (held to protect the XR session).");
        }

        static void Lock()
        {
            if (_locked) return;
            EditorApplication.LockReloadAssemblies();
            _locked = true;
            _announced = false;
        }

        static void Unlock()
        {
            if (!_locked) return;
            _locked = false;
            EditorApplication.UnlockReloadAssemblies();
        }

        sealed class ScriptChangeWatcher : AssetPostprocessor
        {
            static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
            {
                foreach (var path in imported)
                    if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase))
                    {
                        NoteScriptChange();
                        return;
                    }
            }
        }
    }
}
