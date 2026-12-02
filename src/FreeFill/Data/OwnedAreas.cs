using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using ColossalFramework;
using UnityEngine;

namespace FreeFill.Data
{
    /// <summary>
    /// Decides whether a fill may be placed at a position with respect to the owned tiles. The
    /// game's own area ownership is used (81 Tiles 2 patches it for its 9x9 grid), and the toggles of
    /// 81 Tiles 2 and Network Anarchy are read by reflection: when either one lifts the restriction,
    /// fills may be placed anywhere. The reflection is best effort; what it found is logged once.
    /// </summary>
    public static class OwnedAreas
    {
        // Cached answer of the mod toggles and the time of the next check.
        private static bool cachedAnywhere;
        private static float nextCheck;
        private static bool loggedAnarchy;
        private static bool loggedTiles;

        // Whether 81 Tiles 2 is loaded (re-read with the other mod options).
        private static bool eightyOne;

        private static readonly Regex TilesNames = new Regex(
            "unlock.*all|all.*unlock|outside|anywhere|everywhere|ignore.*(tile|area|owned)|unlimited|buildany|unowned|notowned|allow.*build|build.*(any|outside)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly string[] AnarchyNames =
        {
            "AnarchyEnabled", "anarchyEnabled", "IsAnarchy", "isAnarchy", "Anarchy", "anarchy", "AnarchyOn", "m_anarchy", "Enabled"
        };

        /// <summary>True when a fill may be placed at the position.</summary>
        public static bool IsAllowed(Vector3 p)
        {
            if (!ModSettings.RespectOwnedTiles.value || AnywhereAllowed())
                return true;
            try
            {
                if (!Singleton<GameAreaManager>.exists)
                    return true;
                return !OutOfOwnedArea(Singleton<GameAreaManager>.instance, p);
            }
            catch (Exception)
            {
                return true;
            }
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

        /// <summary>True while Network Anarchy or an 81 Tiles 2 toggle lifts the restriction (re-read twice a second).</summary>
        private static bool AnywhereAllowed()
        {
            if (Time.unscaledTime < nextCheck)
                return cachedAnywhere;
            nextCheck = Time.unscaledTime + 0.5f;
            bool result = false;
            try
            {
                eightyOne = EightyOneLoaded();
                result = ReadAnarchy() || ReadTiles();
            }
            catch (Exception e)
            {
                Log.Warning("owned-tile compatibility check failed: " + e.Message);
            }
            cachedAnywhere = result;
            return result;
        }

        private static Type[] SafeTypes(Assembly asm)
        {
            try
            {
                return asm.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                var list = new List<Type>();
                for (int i = 0; i < e.Types.Length; i++)
                {
                    if (e.Types[i] != null)
                        list.Add(e.Types[i]);
                }
                return list.ToArray();
            }
            catch (Exception)
            {
                return new Type[0];
            }
        }

        /// <summary>True for bool members and for the game's SavedBool settings (most mods keep their options as SavedBool).</summary>
        private static bool IsBoolLike(Type t)
        {
            return t == typeof(bool) || t == typeof(SavedBool);
        }

        private static bool ToBool(object raw)
        {
            SavedBool saved = raw as SavedBool;
            return saved != null ? saved.value : (bool)raw;
        }

        /// <summary>Reads a bool from a static field or property; returns false when it is missing or not a bool.</summary>
        private static bool TryReadStatic(Type type, string name, out bool value)
        {
            value = false;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                FieldInfo f = type.GetField(name, flags);
                if (f != null && IsBoolLike(f.FieldType))
                {
                    value = ToBool(f.GetValue(null));
                    return true;
                }
                PropertyInfo p = type.GetProperty(name, flags);
                if (p != null && IsBoolLike(p.PropertyType) && p.GetIndexParameters().Length == 0 && p.CanRead)
                {
                    value = ToBool(p.GetValue(null, null));
                    return true;
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        /// <summary>Reads a bool from a member of the static instance of a type (singleton style).</summary>
        private static bool TryReadInstance(Type type, string name, out bool value)
        {
            value = false;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                object inst = null;
                FieldInfo fi = type.GetField("instance", flags) ?? type.GetField("Instance", flags);
                if (fi != null && fi.IsStatic)
                    inst = fi.GetValue(null);
                if (inst == null)
                {
                    PropertyInfo pi = type.GetProperty("instance", flags) ?? type.GetProperty("Instance", flags);
                    if (pi != null && pi.GetGetMethod(true) != null && pi.GetGetMethod(true).IsStatic)
                        inst = pi.GetValue(null, null);
                }
                if (inst == null)
                    return false;
                FieldInfo f = type.GetField(name, flags);
                if (f != null && !f.IsStatic && IsBoolLike(f.FieldType))
                {
                    value = ToBool(f.GetValue(inst));
                    return true;
                }
                PropertyInfo p = type.GetProperty(name, flags);
                if (p != null && IsBoolLike(p.PropertyType) && p.GetIndexParameters().Length == 0 && p.CanRead)
                {
                    value = ToBool(p.GetValue(inst, null));
                    return true;
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        // Network Anarchy: any bool named like an anarchy switch on a type of its assembly.
        private static bool ReadAnarchy()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string an = asm.GetName().Name;
                if (an.IndexOf("Anarchy", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                foreach (Type t in SafeTypes(asm))
                {
                    if (t.Name.IndexOf("Anarchy", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    for (int i = 0; i < AnarchyNames.Length; i++)
                    {
                        bool v;
                        if (TryReadStatic(t, AnarchyNames[i], out v) || TryReadInstance(t, AnarchyNames[i], out v))
                        {
                            if (!loggedAnarchy)
                            {
                                loggedAnarchy = true;
                                Log.Message("Network Anarchy switch found: " + t.FullName + "." + AnarchyNames[i] + " (currently " + v + ").");
                            }
                            if (v)
                                return true;
                        }
                    }
                }
            }
            return false;
        }

        // 81 Tiles 2: static bools whose names look like "unlock all tiles" or "build outside".
        private static bool ReadTiles()
        {
            bool any = false;
            var seen = new System.Text.StringBuilder();
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string an = asm.GetName().Name;
                if (an.IndexOf("EightyOne", StringComparison.OrdinalIgnoreCase) < 0 && !an.StartsWith("81", StringComparison.Ordinal))
                    continue;
                foreach (Type t in SafeTypes(asm))
                {
                    const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                    FieldInfo[] fields;
                    PropertyInfo[] props;
                    try
                    {
                        fields = t.GetFields(flags);
                        props = t.GetProperties(flags);
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    for (int i = 0; i < fields.Length; i++)
                    {
                        bool v;
                        if (IsBoolLike(fields[i].FieldType) && TilesNames.IsMatch(fields[i].Name) && TryReadStatic(t, fields[i].Name, out v))
                        {
                            seen.Append(t.Name).Append('.').Append(fields[i].Name).Append('=').Append(v).Append(' ');
                            any |= v;
                        }
                    }
                    for (int i = 0; i < props.Length; i++)
                    {
                        bool v;
                        if (IsBoolLike(props[i].PropertyType) && TilesNames.IsMatch(props[i].Name) && TryReadStatic(t, props[i].Name, out v))
                        {
                            seen.Append(t.Name).Append('.').Append(props[i].Name).Append('=').Append(v).Append(' ');
                            any |= v;
                        }
                    }
                }
            }
            if (!loggedTiles && seen.Length > 0)
            {
                loggedTiles = true;
                Log.Message("81 Tiles toggles considered: " + seen);
            }
            return any;
        }
    }
}
