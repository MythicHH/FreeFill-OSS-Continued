using System;
using UnityEngine;

namespace FreeFill
{
    /// <summary>Thin wrapper around the game's debug log that prefixes every message.</summary>
    public static class Log
    {
        // Prefix that makes the mod's lines easy to find in the log.
        private const string Prefix = "[FreeFill] ";

        /// <summary>Writes an informational line.</summary>
        public static void Message(string msg)
        {
            // Informational lines only with "Enable debug logging" (off by default); warnings and errors always.
            if (ModSettings.DebugLogging.value)
                Debug.Log(Prefix + msg);
        }

        /// <summary>Writes a warning.</summary>
        public static void Warning(string msg) => Debug.LogWarning(Prefix + msg);

        /// <summary>Writes an error.</summary>
        public static void Error(string msg) => Debug.LogError(Prefix + msg);

        /// <summary>Writes an exception with its stack trace.</summary>
        public static void Exception(Exception e) => Debug.LogException(e);
    }
}
