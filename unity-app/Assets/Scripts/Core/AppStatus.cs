using System;

namespace ParametricVR.Core
{
    /// <summary>Lightweight global status line shown on the main menu panel.</summary>
    public static class AppStatus
    {
        public static string Current { get; private set; } = "Ready";
        public static event Action<string> Changed;

        public static void Set(string message)
        {
            Current = message;
            Changed?.Invoke(message);
        }
    }
}
