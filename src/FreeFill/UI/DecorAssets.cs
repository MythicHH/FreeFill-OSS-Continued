using System;
using System.Collections.Generic;
using FreeFill.Data;

namespace FreeFill.UI
{
    /// <summary>The props, trees and networks that can decorate the edge of a fill.</summary>
    internal static class DecorAssets
    {
        /// <summary>One selectable asset.</summary>
        public sealed class Entry
        {
            public string Name;
            public ColossalFramework.UI.UITextureAtlas Atlas;
            public string Thumb;
        }

        /// <summary>All loaded assets of a kind, sorted by name (decals and markers are left out of the props).</summary>
        public static List<Entry> List(DecorKind kind)
        {
            var list = new List<Entry>();
            if (kind == DecorKind.Prop)
            {
                int count = PrefabCollection<PropInfo>.LoadedCount();
                for (uint i = 0; i < count; i++)
                {
                    PropInfo p = PrefabCollection<PropInfo>.GetLoaded(i);
                    if (p != null && !p.m_isDecal && !p.m_isMarker)
                        list.Add(new Entry { Name = p.name, Atlas = p.m_Atlas, Thumb = p.m_Thumbnail });
                }
            }
            else if (kind == DecorKind.Tree)
            {
                int count = PrefabCollection<TreeInfo>.LoadedCount();
                for (uint i = 0; i < count; i++)
                {
                    TreeInfo t = PrefabCollection<TreeInfo>.GetLoaded(i);
                    if (t != null)
                        list.Add(new Entry { Name = t.name, Atlas = t.m_Atlas, Thumb = t.m_Thumbnail });
                }
            }
            else if (kind == DecorKind.Network)
            {
                int count = PrefabCollection<NetInfo>.LoadedCount();
                for (uint i = 0; i < count; i++)
                {
                    NetInfo n = PrefabCollection<NetInfo>.GetLoaded(i);
                    if (Decorations.IsValidNetwork(n))
                        list.Add(new Entry { Name = n.name, Atlas = n.m_Atlas, Thumb = n.m_Thumbnail });
                }
            }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
            return list;
        }

        /// <summary>The entry of one asset, or null when it does not exist.</summary>
        public static Entry Find(DecorKind kind, string name)
        {
            if (kind == DecorKind.None || string.IsNullOrEmpty(name))
                return null;
            if (kind == DecorKind.Prop)
            {
                PropInfo p = PrefabCollection<PropInfo>.FindLoaded(name);
                return p == null ? null : new Entry { Name = p.name, Atlas = p.m_Atlas, Thumb = p.m_Thumbnail };
            }
            if (kind == DecorKind.Tree)
            {
                TreeInfo t = PrefabCollection<TreeInfo>.FindLoaded(name);
                return t == null ? null : new Entry { Name = t.name, Atlas = t.m_Atlas, Thumb = t.m_Thumbnail };
            }
            NetInfo n = PrefabCollection<NetInfo>.FindLoaded(name);
            return n == null ? null : new Entry { Name = n.name, Atlas = n.m_Atlas, Thumb = n.m_Thumbnail };
        }
    }
}
