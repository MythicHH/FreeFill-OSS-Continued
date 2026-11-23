using System.Collections.Generic;
using System.IO;
using ColossalFramework.UI;
using UnityEngine;

namespace FreeFill.UI
{
    /// <summary>Look of an icon: normal, highlighted (toggled on) or greyed out.</summary>
    internal enum IconState
    {
        Normal,
        Active,
        Disabled
    }

    /// <summary>Access to the game's UI atlas (the same sprites the game's own option bars use) and to the mod's icon textures.</summary>
    internal static class UiAtlas
    {
        private static UITextureAtlas gameAtlas;
        private static readonly Dictionary<string, Texture2D> baseIcons = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Texture2D> tinted = new Dictionary<string, Texture2D>();

        /// <summary>The game's main in-game UI atlas ("Ingame").</summary>
        public static UITextureAtlas Game
        {
            get
            {
                if (gameAtlas == null)
                {
                    foreach (UITextureAtlas atlas in Resources.FindObjectsOfTypeAll<UITextureAtlas>())
                    {
                        if (atlas.name == "Ingame")
                        {
                            gameAtlas = atlas;
                            break;
                        }
                    }
                    if (gameAtlas == null)
                        gameAtlas = UIView.GetAView().defaultAtlas;
                }
                return gameAtlas;
            }
        }

        /// <summary>The embedded white icon with the given name, tinted for a state. Null when the icon does not exist.</summary>
        public static Texture2D Icon(string name, IconState state)
        {
            string key = name + "|" + state;
            Texture2D cached;
            if (tinted.TryGetValue(key, out cached))
                return cached;

            Texture2D source = LoadBase(name);
            if (source == null)
                return null;

            Color32 tint = state == IconState.Active ? new Color32(255, 255, 255, 255)
                : state == IconState.Disabled ? new Color32(105, 110, 118, 255)
                : new Color32(206, 211, 219, 255);

            Texture2D copy = new Texture2D(source.width, source.height, TextureFormat.ARGB32, false);
            Color32[] pixels = source.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                p.r = (byte)(p.r * tint.r / 255);
                p.g = (byte)(p.g * tint.g / 255);
                p.b = (byte)(p.b * tint.b / 255);
                pixels[i] = p;
            }
            copy.SetPixels32(pixels);
            copy.Apply(false);
            copy.name = "FreeFill_" + key;
            tinted[key] = copy;
            return copy;
        }

        private static Texture2D LoadBase(string name)
        {
            Texture2D tex;
            if (baseIcons.TryGetValue(name, out tex))
                return tex;

            try
            {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (Stream stream = asm.GetManifestResourceStream("FreeFill.Icons." + name + ".png"))
                {
                    if (stream != null)
                    {
                        var bytes = new byte[stream.Length];
                        int read = 0;
                        while (read < bytes.Length)
                        {
                            int n = stream.Read(bytes, read, bytes.Length - read);
                            if (n <= 0)
                                break;
                            read += n;
                        }
                        tex = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                        if (!tex.LoadImage(bytes))
                            tex = null;
                    }
                }
            }
            catch (System.Exception e)
            {
                Log.Warning("icon '" + name + "' failed to load: " + e.Message);
                tex = null;
            }
            baseIcons[name] = tex;
            return tex;
        }

        /// <summary>Destroys the generated textures (called when the level unloads).</summary>
        public static void Clear()
        {
            foreach (Texture2D t in tinted.Values)
            {
                if (t != null)
                    Object.Destroy(t);
            }
            foreach (Texture2D t in baseIcons.Values)
            {
                if (t != null)
                    Object.Destroy(t);
            }
            tinted.Clear();
            baseIcons.Clear();
            gameAtlas = null;
        }
    }
}
