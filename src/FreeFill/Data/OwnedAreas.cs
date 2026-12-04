using System;
using System.Collections.Generic;
using System.Reflection;
using ColossalFramework;
using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>
    /// Decides whether a fill may be placed at a position with respect to the owned tiles. The
    /// game's own area ownership is used (81 Tiles 2 patches it for its 9x9 grid). The option of 81 Tiles 2
    /// that allows building outside owned tiles, and the Network Anarchy switch, are read by reflection:
    /// when either is on, fills may be placed anywhere.
    /// </summary>
    public static class OwnedAreas
    {
        // Cached answer of the mod options and the time of the next check.
        private static bool cachedAnywhere;
        private static float nextCheck;
        private static bool loggedAnarchy;
        private static bool loggedTiles;

        /// <summary>True when a fill may be placed at the position.</summary>
        public static bool IsAllowed(Vector3 p)
        {
            if (!ModSettings.RespectOwnedTiles.value || AnywhereAllowed())
                return true;
            if (!Singleton<GameAreaManager>.exists)
                return true;
            return !OutOfOwnedArea(Singleton<GameAreaManager>.instance, p);
        }

        // The vanilla map: 5 x 5 tiles of 1920 m around the centre.
        private const float TileSize = 1920f;
        private const int VanillaTiles = 5;

        /// <summary>
        /// True when the position is on a tile that is not owned. With 81 Tiles 2 the game's own check is used (the mod
        /// patches it for its 9 x 9 grid); without it the tile is looked up in the 5 x 5 grid of the vanilla map.
        /// </summary>
        private static bool OutOfOwnedArea(GameAreaManager areas, Vector3 p)
        {
            if (eightyOne)
                return areas.PointOutOfArea(p);

            int x = Mathf.FloorToInt(p.x / TileSize + VanillaTiles * 0.5f);
            int z = Mathf.FloorToInt(p.z / TileSize + VanillaTiles * 0.5f);
            if (x < 0 || z < 0 || x >= VanillaTiles || z >= VanillaTiles)
                return true;
            return !areas.IsUnlocked(x, z);
        }

        // Whether 81 Tiles 2 is loaded (re-read with the other mod options).
        private static bool eightyOne;

        private static bool EightyOneLoaded()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetName().Name == "EightyOne2")
                    return true;
            }
            return false;
        }

        /// <summary>True when every point, and the middle of every edge, may be used.</summary>
        public static bool IsAllowed(IList<Vector3> points)
        {
            if (!ModSettings.RespectOwnedTiles.value || AnywhereAllowed())
                return true;
            int n = points.Count;
            for (int i = 0; i < n; i++)
            {
                if (!IsAllowed(points[i]))
                    return false;
                if (n > 1 && !IsAllowed((points[i] + points[(i + 1) % n]) * 0.5f))
                    return false;
            }
            return true;
        }

        /// <summary>True while Network Anarchy or 81 Tiles 2 lifts the restriction (re-read twice a second).</summary>
        private static bool AnywhereAllowed()
        {
            if (Time.unscaledTime < nextCheck)
                return cachedAnywhere;
            nextCheck = Time.unscaledTime + 0.5f;

            // Network Anarchy: NetworkAnarchy.NetworkAnarchy.Anarchy (public static bool).
            bool anarchy = ReadStaticBool("NetworkAnarchy", "NetworkAnarchy.NetworkAnarchy", "Anarchy", ref loggedAnarchy);

            // 81 Tiles 2: EightyOne2.Patches.GameAreaManagerPatches.CrossTheLine ("build outside of owned tiles").
            bool crossTheLine = ReadStaticBool("EightyOne2", "EightyOne2.Patches.GameAreaManagerPatches", "CrossTheLine", ref loggedTiles);

            eightyOne = EightyOneLoaded();
            cachedAnywhere = anarchy || crossTheLine;
            return cachedAnywhere;
        }

        /// <summary>
        /// Reads a static bool property of a type of another mod, if that mod is loaded (false otherwise).
        /// The mods are optional, so they are used by reflection; what was found is logged once.
        /// </summary>
        private static bool ReadStaticBool(string assemblyName, string typeName, string memberName, ref bool logged)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetName().Name != assemblyName)
                    continue;
                Type type = asm.GetType(typeName, false);
                PropertyInfo property = type != null ? type.GetProperty(memberName, flags) : null;
                if (property == null || property.PropertyType != typeof(bool) || !property.CanRead)
                    continue;
                bool value = (bool)property.GetValue(null, null);
                if (!logged)
                {
                    logged = true;
                    Log.Message(typeName + "." + memberName + " found (currently " + value + ").");
                }
                return value;
            }
            return false;
        }
    }
}
