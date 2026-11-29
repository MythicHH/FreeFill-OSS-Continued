using System;
using System.Reflection;
using ColossalFramework;
using FreeFill.Tool;
using UnityEngine;

namespace FreeFill.UI
{
    /// <summary>
    /// Optional integration with Unified UI (found through reflection, so the mod works without
    /// it).
    /// </summary>
    public static class UuiIntegration
    {
        /// <summary>True once the tool button was registered with Unified UI.</summary>
        public static bool Registered { get; private set; }

        /// <summary>
        /// Registers the tool button and the F5 hotkey with Unified UI. False when Unified UI is
        /// missing or the tool is not ready yet.
        /// </summary>
        public static bool TryRegister()
        {
            if (Registered)
                return true;

            try
            {
                Type uuiHelpers = FindUuiType("UnifiedUI.Helpers.UUIHelpers");
                if (uuiHelpers == null)
                {
                    Log.Message("UUI not present; fallback button will be used.");
                    return false;
                }

                MethodInfo register = uuiHelpers.GetMethod(
                    "RegisterToolButton",
                    new[] { typeof(string), typeof(string), typeof(string), typeof(ToolBase), typeof(Texture2D), FindUuiType("UnifiedUI.Helpers.UUIHotKeys") });

                if (register == null)
                {
                    Log.Warning("UUI RegisterToolButton signature not found.");
                    return false;
                }

                var tool = FreeFillTool.EnsureCreated();
                if (tool == null)
                {
                    Log.Warning("UUI register: tool not ready yet.");
                    return false;
                }

                var savedKey = new SavedInputKey("FreeFillActivationKey", "FreeFill", SavedInputKey.Encode(KeyCode.F5, false, false, false), true);

                Type hotkeysType = FindUuiType("UnifiedUI.Helpers.UUIHotKeys");
                object hotkeys = Activator.CreateInstance(hotkeysType);
                hotkeysType.GetField("ActivationKey")?.SetValue(hotkeys, savedKey);

                Texture2D icon = ModIcon.LoadEmbedded("icon40.png") ?? CreateIcon();

                object result = register.Invoke(null, new object[]
                {
                    FreeFillMod.ModName,
                    FreeFillMod.ModName,
                    FreeFillMod.ModName + " (F5)",
                    tool,
                    icon,
                    hotkeys,
                });

                if (result != null)
                {
                    Registered = true;
                    Log.Message("UUI tool button registered.");
                    return true;
                }

                return false;
            }
            catch (Exception e)
            {
                Log.Exception(e);
                Log.Warning("UUI registration failed; fallback button will be used.");
                return false;
            }
        }

        /// <summary>Finds a Unified UI type by its full name in the loaded assemblies.</summary>
        private static Type FindUuiType(string fullName)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    if (asm.GetName().Name != "UnifiedUILib")
                        continue;
                    Type t = asm.GetType(fullName, false);
                    if (t != null)
                        return t;
                }
                catch
                {
                }
            }
            return null;
        }

        /// <summary>Draws a fallback icon when the embedded one is missing.</summary>
        private static Texture2D CreateIcon()
        {
            const int size = 40;
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Color32 c = new Color32(45, 50, 56, 255);

                    if (x >= 8 && x <= 32 && y >= 10 && y <= 30)
                    {
                        int skew = (y - 10) / 3;
                        if (x >= 8 + skew && x <= 28 + skew)
                            c = new Color32(96, 160, 220, 255);
                    }

                    bool edge = IsNearEdge(x, y, size);
                    if (edge)
                        c = new Color32(245, 245, 245, 255);

                    pixels[y * size + x] = c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            tex.name = "FreeFillIcon";
            return tex;
        }

        /// <summary>True when a pixel lies close to the border of the icon shape.</summary>
        private static bool IsNearEdge(int x, int y, int size)
        {
            var pts = new[]
            {
                new Vector2(20f, 5f),
                new Vector2(35f, 17f),
                new Vector2(29f, 35f),
                new Vector2(11f, 35f),
                new Vector2(5f, 17f),
            };

            const float width = 1.6f;
            for (int i = 0; i < pts.Length; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[(i + 1) % pts.Length];
                Vector2 ab = b - a;
                Vector2 ap = new Vector2(x, y) - a;
                float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / ab.sqrMagnitude);
                float dist = Vector2.Distance(ap, ab * t);
                if (dist <= width)
                    return true;
            }
            return false;
        }
    }
}
