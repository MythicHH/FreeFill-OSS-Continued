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
