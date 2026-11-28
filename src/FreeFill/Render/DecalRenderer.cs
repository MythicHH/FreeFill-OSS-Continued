using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace FreeFill.Render
{
    /// <summary>
    /// Supplies the mesh and materials used to draw decal cubes. It adopts the ones of Intersection
    /// Marking Tool when that mod is loaded and otherwise loads its own embedded copy.
    /// </summary>
    public static class DecalRenderer
    {
        /// <summary>Where the renderer resources come from.</summary>
        public enum RendererSource
        {
            None,
            ImtShared,
            EmbeddedBundle,
            FallbackShader
        }

        // Names used to find Intersection Marking Tool and the embedded bundle.
        private const string ImtAssemblyName = "IntersectionMarkingTool";
        private const string ImtRenderHelperType = "IMT.Utilities.RenderHelper";
        private const string EmbeddedResourceName = "FreeFill.Resources.imt-win";

        // Mesh and material names inside the asset bundle.
        private const string BundleMeshName = "Cube.fbx";
        private static readonly string[] BundleMaterialNames =
        {
            "FillerZero.mat",
            "FillerUpTo4.mat",
            "FillerUpTo8.mat",
            "FillerUpTo12.mat",
            "FillerUpTo16.mat",
        };

        // IMT filler material type names, indexed by vertex count class.
        private static readonly string[] MaterialTypeNames =
        {
            "FillerZero",
            "FillerUpTo4",
            "FillerUpTo8",
            "FillerUpTo12",
            "FillerUpTo16",
        };

        // Shader property ids of the filler shader.
        internal static readonly int TilingId = Shader.PropertyToID("_Tiling");
        internal static readonly int PointsId = Shader.PropertyToID("_Points");
        internal static readonly int SizeId = Shader.PropertyToID("_Size");
        internal static readonly int CracksDensityId = Shader.PropertyToID("_CracksDensity");
        internal static readonly int CracksTilingId = Shader.PropertyToID("_CracksTiling");
        internal static readonly int VoidDensityId = Shader.PropertyToID("_VoidDensity");
        internal static readonly int VoidTilingId = Shader.PropertyToID("_VoidTiling");
        internal static readonly int TextureDensityId = Shader.PropertyToID("_TextureDensity");

        // Shared cube mesh, filler materials, flat fallback material, own bundle and the property
        // block used for drawing.
        private static Mesh sharedMesh;
        private static Material[] sharedFillerMats;
        private static Material fallbackMaterial;
        private static AssetBundle ownBundle;
        private static MaterialPropertyBlock materialBlock;

        // Current source and whether adoption of IMT is still pending.
        private static RendererSource source = RendererSource.None;

        /// <summary>Current source of the resources.</summary>
        public static RendererSource CurrentSource { get { return source; } }
        private static bool pendingImt;

        /// <summary>Layer the decals are drawn on (the road layer).</summary>
        public static int RoadLayer => 9;

        /// <summary>True when the shared mesh and filler materials can be used.</summary>
        public static bool UseSharedMaterial => sharedMesh != null && sharedFillerMats != null;

        /// <summary>The shared cube mesh.</summary>
        public static Mesh SharedMesh => sharedMesh;

        // Copy of the cube with huge bounds. The shader stretches the cube to the size of a piece, but Unity culls
        // by the bounds of the unit cube at the piece centre: when that centre left the view (close to a large fill,
        // at a low angle) the whole piece was culled although most of it was visible.
        private static Mesh cullMesh;
        private static Mesh cullSource;

        /// <summary>The cube mesh to draw pieces with (same shape, bounds that never cull a visible piece).</summary>
        public static Mesh DrawMesh
        {
            get
            {
                if (sharedMesh == null)
                    return null;
                if (cullMesh == null || cullSource != sharedMesh)
                {
                    if (cullMesh != null)
                        UnityEngine.Object.Destroy(cullMesh);
                    cullMesh = UnityEngine.Object.Instantiate(sharedMesh);
                    cullMesh.name = "FreeFill_cube";
                    cullMesh.bounds = new Bounds(Vector3.zero, new Vector3(6000f, 6000f, 6000f));
                    cullSource = sharedMesh;
                }
                return cullMesh;
            }
        }

        /// <summary>Filler material for a piece with the given number of vertices.</summary>
        public static Material GetFillerMaterial(int vertexCount)
        {
            if (sharedFillerMats == null)
                return null;
            int tier = (vertexCount + 3) / 4;
            if (tier < 0) tier = 0;
            if (tier > 4) tier = 4;
            return sharedFillerMats[tier];
        }

        public static Material Material
        {
            get
            {
                EnsureFallback();
                return fallbackMaterial;
            }
        }

        /// <summary>Starts loading the renderer resources (IMT first, own bundle as the fallback).</summary>
        public static void Load()
        {
            Assembly imt = FindImtAssembly();

            if (imt != null)
            {
                UnloadOwnBundle();
                pendingImt = true;
                TryAdoptImt(imt);
            }
            else
            {
                pendingImt = false;
                if (ownBundle == null || sharedMesh == null || sharedFillerMats == null)
                    LoadOwnBundle();
            }

            if (UseSharedMaterial)
            {
                source = imt != null ? RendererSource.ImtShared : RendererSource.EmbeddedBundle;
                Log.Message($"decal renderer ready (source={source}).");
            }
            else if (pendingImt)
            {
                source = RendererSource.None;
                Log.Message("IMT present but bundle not loaded yet; will adopt when ready.");
            }
            else
            {
                EnsureFallback();
                source = RendererSource.FallbackShader;
                Log.Message($"decal renderer ready (source=FallbackShader, shader={fallbackMaterial.shader.name}).");
            }
        }

        /// <summary>Releases the resources.</summary>
        public static void Reset()
        {
            if (source == RendererSource.ImtShared)
            {
                sharedMesh = null;
                sharedFillerMats = null;
            }
            source = RendererSource.None;
            pendingImt = false;
        }

        /// <summary>Makes sure resources are available, retrying the adoption of IMT when needed.</summary>
        public static bool EnsureReady()
        {
            if (source == RendererSource.ImtShared)
                return UseSharedMaterial;

            if (source == RendererSource.None && pendingImt)
            {
                Assembly imt = FindImtAssembly();
                if (imt == null)
                {
                    pendingImt = false;
                    if (ownBundle == null || sharedMesh == null || sharedFillerMats == null)
                        LoadOwnBundle();
                    if (UseSharedMaterial)
                    {
                        source = RendererSource.EmbeddedBundle;
                        Log.Message("decal renderer switched to embedded bundle (IMT gone).");
                        return true;
                    }
                    EnsureFallback();
                    source = RendererSource.FallbackShader;
                    return true;
                }

                TryAdoptImt(imt);
                if (UseSharedMaterial)
                {
                    source = RendererSource.ImtShared;
                    Log.Message("adopted IMT bundle materials (late).");
                    return true;
                }
                return false;
            }

            return source != RendererSource.None;
        }

        /// <summary>Takes the mesh and filler materials from the Intersection Marking Tool assembly.</summary>
        private static void TryAdoptImt(Assembly imt)
        {
            try
            {
                Type helper = imt.GetType(ImtRenderHelperType);
                if (helper == null)
                {
                    Log.Message("IMT RenderHelper type not found; falling back.");
                    pendingImt = false;
                    return;
                }

                PropertyInfo bundleProp = helper.GetProperty("Bundle", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                object bundleRaw = bundleProp != null ? bundleProp.GetValue(null, null) : null;
                AssetBundle bundle = bundleRaw as AssetBundle;
                if (bundle == null)
                    return;

                PropertyInfo meshProp = helper.GetProperty("DecalMesh", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                Mesh mesh = meshProp != null ? meshProp.GetValue(null, null) as Mesh : null;

                PropertyInfo libProp = helper.GetProperty("MaterialLib", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                IDictionary lib = libProp != null ? libProp.GetValue(null, null) as IDictionary : null;

                if (mesh == null || lib == null)
                {
                    Log.Message("IMT DecalMesh/MaterialLib not accessible; falling back.");
                    pendingImt = false;
                    return;
                }

                Material[] mats = new Material[MaterialTypeNames.Length];
                foreach (DictionaryEntry entry in lib)
                {
                    string key = Convert.ToString(entry.Key);
                    for (int i = 0; i < MaterialTypeNames.Length; i++)
                    {
                        if (string.Equals(key, MaterialTypeNames[i], StringComparison.Ordinal))
                        {
                            mats[i] = entry.Value as Material;
                            break;
                        }
                    }
                }

                if (mats[0] == null || mats[4] == null)
                {
                    Log.Message("IMT Filler materials incomplete; falling back.");
                    pendingImt = false;
                    return;
                }

                sharedMesh = mesh;
                sharedFillerMats = mats;
                pendingImt = false;
            }
            catch (Exception e)
            {
                Log.Error($"adopt IMT materials failed: {e.Message}");
                pendingImt = false;
            }
        }

        /// <summary>Finds the loaded IMT assembly.</summary>
        private static Assembly FindImtAssembly()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.GetName().Name == ImtAssemblyName)
                    return a;
            }
            return null;
        }

        /// <summary>Loads the embedded asset bundle.</summary>
        private static void LoadOwnBundle()
        {
            try
            {
                if (ownBundle == null)
                {
                    Assembly asm = Assembly.GetExecutingAssembly();
                    using (Stream stream = asm.GetManifestResourceStream(EmbeddedResourceName))
                    {
                        if (stream == null)
                        {
                            Log.Error("embedded bundle resource missing.");
                            return;
                        }
                        byte[] buffer = new byte[stream.Length];
                        int read, offset = 0;
                        while (offset < buffer.Length && (read = stream.Read(buffer, offset, buffer.Length - offset)) > 0)
                            offset += read;
                        ownBundle = AssetBundle.LoadFromMemory(buffer);
                    }
                }

                if (ownBundle != null)
                {
                    sharedMesh = ownBundle.LoadAsset<Mesh>(BundleMeshName);
                    sharedFillerMats = new Material[BundleMaterialNames.Length];
                    for (int i = 0; i < BundleMaterialNames.Length; i++)
                        sharedFillerMats[i] = ownBundle.LoadAsset<Material>(BundleMaterialNames[i]);

                    if (sharedMesh != null && sharedFillerMats[0] != null && sharedFillerMats[4] != null)
                    {
                        Mesh m = sharedMesh;
                        Bounds b = m.bounds;
                        m.bounds = new Bounds(b.center, Vector3.one * 100f);
                        Log.Message($"embedded bundle ready ({BundleMeshName} + {BundleMaterialNames.Length} filler materials).");
                    }
                    else
                    {
                        Log.Error("embedded bundle loaded but assets missing.");
                        sharedMesh = null;
                        sharedFillerMats = null;
                    }
                }
            }
            catch (Exception e)
            {
                Log.Error($"embedded bundle load failed: {e.Message}");
                ownBundle = null;
                sharedMesh = null;
                sharedFillerMats = null;
            }
        }

        /// <summary>Unloads the embedded asset bundle.</summary>
        private static void UnloadOwnBundle()
        {
            if (ownBundle == null)
                return;
            try
            {
                ownBundle.Unload(true);
            }
            catch (Exception e)
            {
                Log.Error($"embedded bundle unload failed: {e.Message}");
            }
            ownBundle = null;
            sharedMesh = null;
            sharedFillerMats = null;
        }

        /// <summary>Creates the flat fallback material.</summary>
        private static void EnsureFallback()
        {
            if (fallbackMaterial != null)
                return;
            Shader shader = Shader.Find("Unlit/Transparent");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                shader = Shader.Find("Diffuse");
            fallbackMaterial = new Material(shader);
        }

        public static MaterialPropertyBlock MaterialBlock
        {
            get
            {
                if (materialBlock == null)
                    materialBlock = new MaterialPropertyBlock();
                return materialBlock;
            }
        }
    }
}
