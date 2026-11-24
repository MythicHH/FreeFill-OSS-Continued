using ColossalFramework.UI;
using UnityEngine;

namespace FreeFill.UI
{
    /// <summary>Shows the thumbnail of a decal asset: its catalogue sprite, or its texture when it has none.</summary>
    internal sealed class ThumbView
    {
        private readonly UISprite sprite;
        private readonly UITextureSprite textureSprite;

        public ThumbView(UIComponent parent, Vector2 size, Vector2 position)
        {
            sprite = parent.AddUIComponent<UISprite>();
            sprite.isInteractive = false;
            sprite.size = size;
            sprite.relativePosition = position;
            sprite.isVisible = false;

            textureSprite = parent.AddUIComponent<UITextureSprite>();
            textureSprite.isInteractive = false;
            textureSprite.size = size;
            textureSprite.relativePosition = position;
            textureSprite.isVisible = false;
        }

        /// <summary>Shows a catalogue sprite of any asset (null atlas or name hides it).</summary>
        public void Show(UITextureAtlas atlas, string thumbnail)
        {
            bool has = atlas != null && !string.IsNullOrEmpty(thumbnail) && atlas[thumbnail] != null;
            textureSprite.isVisible = false;
            sprite.isVisible = has;
            if (has)
            {
                sprite.atlas = atlas;
                sprite.spriteName = thumbnail;
            }
        }

        public void Show(DecorAssets.Entry entry)
        {
            if (entry == null)
                Show(null, null);
            else
                Show(entry.Atlas, entry.Thumb);
        }

        public void Show(PropInfo info)
        {
            bool hasSprite = info != null && info.m_Atlas != null && !string.IsNullOrEmpty(info.m_Thumbnail)
                && info.m_Atlas[info.m_Thumbnail] != null;
            sprite.isVisible = hasSprite;
            if (hasSprite)
            {
                sprite.atlas = info.m_Atlas;
                sprite.spriteName = info.m_Thumbnail;
            }

            Texture2D tex = null;
            if (!hasSprite && info != null && info.m_material != null)
                tex = info.m_material.mainTexture as Texture2D;
            textureSprite.isVisible = tex != null;
            if (tex != null)
                textureSprite.texture = tex;
        }
    }
}
