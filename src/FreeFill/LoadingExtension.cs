using System;
using FreeFill.Data;
using FreeFill.Render;
using ICities;
using UnityEngine;

namespace FreeFill
{
    /// <summary>Hooks the mod into the game's level lifecycle.</summary>
    public class FreeFillLoadingExtension : LoadingExtensionBase
    {
        // Registers the fills with the render pipeline.
        private FreeFillRenderManager renderManager;

        // Host object of the panel controller.
        private GameObject controllerObject;

        /// <summary>
        /// Applies the Harmony patches (CitiesHarmony is required) and loads the decal renderer.
        /// </summary>
        public override void OnCreated(ILoading loading)
        {
            base.OnCreated(loading);
            Log.Message($"v{FreeFillMod.ModVersion} loading extension created.");

            if (!FreeFillPatcher.Patch())
            {
                throw new Exception(
                    "FreeFill OSS Continued requires CitiesHarmony (Steam Workshop 2040656402) to run. " +
                    "Subscribe to it and enable it in Content Manager, then load again.");
            }

            DecalRenderer.Load();
        }

        /// <summary>
        /// Registers the render manager, creates the panel controller and
        /// registers the UUI button.
        /// </summary>
        public override void OnLevelLoaded(LoadMode mode)
        {
            base.OnLevelLoaded(mode);
            Log.Message($"level loaded (mode={mode}).");

            DecalRenderer.Load();

            if (renderManager == null)
            {
                renderManager = new FreeFillRenderManager();
                renderManager.EnsureRegistered();
            }

            RegionManager.InvalidateDecalCache();

            Tool.UndoStack.Clear();

            if (controllerObject == null)
            {
                controllerObject = new GameObject("FreeFillController");
                controllerObject.AddComponent<FreeFillModController>();
            }

            UI.UuiIntegration.TryRegister();
        }

        /// <summary>
        /// Resets the renderer, the fills and the baked textures of the level that is being
        /// unloaded.
        /// </summary>
        public override void OnLevelUnloading()
        {
            base.OnLevelUnloading();
            Render.DecalRenderer.Reset();
            RegionManager.Reset();
            DecalSpacing.Clear();
        }

        /// <summary>
        /// Resets the renderer, the fills and the baked textures when the extension is released.
        /// </summary>
        public override void OnReleased()
        {
            base.OnReleased();
            Render.DecalRenderer.Reset();
            RegionManager.Reset();
            DecalSpacing.Clear();

            if (controllerObject != null)
            {
                UnityEngine.Object.Destroy(controllerObject);
                controllerObject = null;
            }

            Log.Message("loading extension released.");
        }
    }
}
