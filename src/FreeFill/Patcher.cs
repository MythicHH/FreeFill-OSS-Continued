using System;
using CitiesHarmony.API;
using ColossalFramework;
using FreeFill.Tool;
using HarmonyLib;
using UnityEngine;

namespace FreeFill
{
    /// <summary>
    /// Harmony patches that stop the game from using scroll-wheel and keyboard input while the
    /// pointer is over the panel.
    /// </summary>
    public static class FreeFillPatcher
    {
        // Harmony instance id.
        private const string HarmonyId = "com.freefill";

        // Harmony instance, created on first patch.
        private static Harmony harmony;

        // True while the patches are applied.
        public static bool Patched { get; private set; }

        /// <summary>
        /// Creates the Harmony instance and applies the patches. Returns false when Harmony cannot
        /// be created.
        /// </summary>
        public static bool Patch()
        {
            if (Patched)
                return true;

            try
            {
                harmony = new Harmony(HarmonyId);
            }
            catch (Exception e)
            {
                Log.Error("harmony unavailable: " + e.Message);
                Log.Exception(e);
                return false;
            }

            TryPatch(
                AccessTools.Method(typeof(CameraController), "HandleScrollWheelEvent"),
                null,
                new HarmonyMethod(typeof(FreeFillPatcher), nameof(HandleScrollWheelEventPrefix)),
                "CameraController.HandleScrollWheelEvent");

            Patched = true;
            Log.Message($"harmony ready ({HarmonyId}).");
            return true;
        }

        /// <summary>Applies one patch and logs a warning instead of failing the whole mod.</summary>
        private static void TryPatch(System.Reflection.MethodBase target, HarmonyMethod postfix, HarmonyMethod prefix, string label)
        {
            if (target == null)
            {
                Log.Warning("harmony patch skipped, method not found: " + label);
                return;
            }
            try
            {
                harmony.Patch(target, prefix: prefix, postfix: postfix);
            }
            catch (Exception e)
            {
                Log.Warning("harmony patch failed (" + label + "): " + e.Message);
            }
        }

        /// <summary>Removes every patch made by this mod.</summary>
        public static void Unpatch()
        {
            if (!Patched)
                return;
            try
            {
                harmony.UnpatchAll(HarmonyId);
                Patched = false;
                Log.Message("harmony unpatched.");
            }
            catch (Exception e)
            {
                Log.Error("harmony unpatch failed: " + e.Message);
            }
        }

        /// <summary>Skips the game's scroll handling while the pointer is over the panel.</summary>
        private static bool HandleScrollWheelEventPrefix()
        {
            return !FreeFillUI.PointerOverUI();
        }
    }
}
