using FreeFill.Data;
using UnityEngine;

namespace FreeFill.Render
{
    /// <summary>Hooks the fills into the game's render loop.</summary>
    public class FreeFillRenderManager : IRenderableManager
    {
        // True once registered with the render manager; frame counter for the draw budget.
        private bool registered;
        private static int frameCounter;

        /// <summary>Registers this manager with the game's renderer once.</summary>
        public void EnsureRegistered()
        {
            if (registered)
                return;
            RenderManager.RegisterRenderableManager(this);
            registered = true;
            Log.Message("render manager registered.");
        }

        /// <summary>Name shown in render diagnostics.</summary>
        public string GetName() => "FreeFill";

        /// <summary>Reports no draw call data (everything is drawn directly).</summary>
        public DrawCallData GetDrawCallData() => default;

        /// <summary>Draws all fills for the current camera.</summary>
        public void BeginRendering(RenderManager.CameraInfo cameraInfo)
        {
            if (!DecalRenderer.EnsureReady())
            {
                DecalRenderer.Load();
                if (!DecalRenderer.EnsureReady())
                    return;
            }

            frameCounter++;
            if (frameCounter == 1)
                Log.Message("BeginRendering is being called (render hook OK).");

            RegionManager.RenderAll(cameraInfo);
        }

        /// <summary>Unused render callback.</summary>
        public void EndRendering(RenderManager.CameraInfo cameraInfo) { }

        /// <summary>Unused render callback.</summary>
        public void BeginOverlay(RenderManager.CameraInfo cameraInfo) { }

        /// <summary>Unused render callback.</summary>
        public void EndOverlay(RenderManager.CameraInfo cameraInfo) { }

        /// <summary>Unused render callback.</summary>
        public void UndergroundOverlay(RenderManager.CameraInfo cameraInfo) { }

        /// <summary>Unused render callback.</summary>
        public void CheckReferences() { }

        /// <summary>Unused render callback.</summary>
        public void InitRenderData() { }

        /// <summary>Unused: fills add no group render data.</summary>
        public bool CalculateGroupData(int groupX, int groupZ, int layer, ref int vertexCount, ref int triangleCount, ref int objectCount, ref RenderGroup.VertexArrays vertexArrays)
        {
            return false;
        }

        /// <summary>Unused: fills add no group render data.</summary>
        public void PopulateGroupData(int groupX, int groupZ, int layer, ref int vertexIndex, ref int triangleIndex, Vector3 groupPosition, RenderGroup.MeshData data, ref Vector3 min, ref Vector3 max, ref float maxRenderDistance, ref float maxInstanceDistance, ref bool requireSurfaceMaps)
        {
        }
    }
}
