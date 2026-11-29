using System;
using CitiesHarmony.API;
using ColossalFramework;
using ICities;
using UnityEngine;

namespace FreeFill
{
    /// <summary>
    /// Entry point the game loads (IUserMod): name, description, enable/disable and the options
    /// page.
    /// </summary>
    public class FreeFillMod : IUserMod
    {
        // Mod name and version; the version is shown in the options page and in the panel title.
        public const string ModName = "FreeFill OSS Continued";
        public const string ModVersion = "0.25.2";

        /// <summary>Name shown in the content manager.</summary>
        public string Name => ModName + " " + ModVersion;

        /// <summary>Description shown in the content manager.</summary>
        public string Description => L.Get("mod_desc");

        /// <summary>Requires CitiesHarmony and applies the patches as soon as Harmony is ready.</summary>
        public void OnEnabled()
        {
            if (!HarmonyHelper.IsHarmonyInstalled)
            {
                SubscriptionPrompt.ShowOnce();
                throw new Exception(
                    "FreeFill OSS Continued requires CitiesHarmony (Steam Workshop 2040656402). " +
                    "Subscribe to and enable CitiesHarmony first, then enable FreeFill OSS Continued again.");
            }
            HarmonyHelper.DoOnHarmonyReady(() => FreeFillPatcher.Patch());
        }

        /// <summary>Removes the patches again.</summary>
        public void OnDisabled()
        {
            if (HarmonyHelper.IsHarmonyInstalled)
                FreeFillPatcher.Unpatch();
        }

        /// <summary>
        /// Builds the options page: language, render distance, maximum fill count and similar
        /// settings.
        /// </summary>
        public void OnSettingsUI(UIHelperBase helper)
        {
            UIHelperBase group = helper.AddGroup(L.Get("opt_group"));

            group.AddDropdown(
                L.Get("opt_lang"),
                new[] { L.Get("opt_lang_auto"), "简体中文", "English", "日本語", "English (US)" },
                ModSettings.LanguageSetting.value,
                (int v) =>
                {
                    if (v >= 0 && v <= 4)
                    {
                        ModSettings.LanguageSetting.value = v;
                        L.Rebuild();
                    }
                });

            group.AddSlider(
                L.Get("opt_dist"),
                500f, 20000f, 500f,
                ModSettings.RenderDistance.value,
                (float v) => ModSettings.RenderDistance.value = Mathf.RoundToInt(v));

            group.AddSlider(
                L.Get("opt_max"),
                50f, 2000f, 50f,
                ModSettings.MaxRenderCount.value,
                (float v) => ModSettings.MaxRenderCount.value = Mathf.RoundToInt(v));

            group.AddCheckbox(
                L.Get("opt_debug"),
                ModSettings.DebugLogging.value,
                (bool v) => ModSettings.DebugLogging.value = v);

            group.AddCheckbox(
                L.Get("opt_tiles"),
                ModSettings.RespectOwnedTiles.value,
                (bool v) => ModSettings.RespectOwnedTiles.value = v);
            group.AddCheckbox(
                L.Get("auto_open"),
                ModSettings.AutoOpenOnDecal.value,
                (bool v) => ModSettings.AutoOpenOnDecal.value = v);
            group.AddCheckbox(
                L.Get("click_edit"),
                ModSettings.ClickToEdit.value,
                (bool v) => ModSettings.ClickToEdit.value = v);

            FixOptionsLayout(group);

            UIHelperBase maint = helper.AddGroup(L.Get("opt_maint"));
            maint.AddButton(L.Get("btn_test"), FreeFillModController.TestRegion);
            maint.AddButton(L.Get("btn_import"), () => Persistence.RecoveryImport.ImportLatest());

            bool armed = false;
            ColossalFramework.UI.UIButton clearBtn = null;
            clearBtn = maint.AddButton(L.Get("btn_clear"), () =>
            {
                if (!armed)
                {
                    armed = true;
                    if (clearBtn != null)
                        clearBtn.text = L.Get("btn_clear_confirm");
                }
                else
                {
                    FreeFillModController.ClearAll();
                    armed = false;
                    if (clearBtn != null)
                        clearBtn.text = L.Get("btn_clear");
                }
            }) as ColossalFramework.UI.UIButton;
            FixOptionsLayout(maint);
        }

        /// <summary>
        /// Keeps the controls of an options group from overlapping vertically: wrapped checkbox labels get the
        /// height they need, every control a minimum height, and the stack some space between its items.
        /// </summary>
        private static void FixOptionsLayout(UIHelperBase helper)
        {
            try
            {
                // The helper's panel is its "self" (looked up by reflection: the helper type is not always visible to the compiler).
                object self = null;
                System.Reflection.PropertyInfo prop = helper.GetType().GetProperty("self");
                if (prop != null)
                    self = prop.GetValue(helper, null);
                else
                {
                    System.Reflection.FieldInfo field = helper.GetType().GetField("self");
                    if (field != null)
                        self = field.GetValue(helper);
                }
                var panel = self as ColossalFramework.UI.UIPanel;
                if (panel == null)
                    return;

                panel.autoLayoutPadding = new UnityEngine.RectOffset(0, 0, 0, 10);
                for (int i = 0; i < panel.components.Count; i++)
                {
                    ColossalFramework.UI.UIComponent c = panel.components[i];
                    var box = c as ColossalFramework.UI.UICheckBox;
                    if (box != null)
                    {
                        if (box.label != null)
                        {
                            box.label.wordWrap = true;
                            box.label.autoHeight = true;
                            box.label.width = Mathf.Max(100f, panel.width - 60f);
                            box.height = Mathf.Max(box.height, box.label.height + 6f);
                        }
                        continue;
                    }
                    if (c is ColossalFramework.UI.UIButton)
                        c.height = Mathf.Max(c.height, 36f);
                    else if (c is ColossalFramework.UI.UIPanel)
                        c.height = Mathf.Max(c.height, 62f);
                }
                panel.PerformLayout();
            }
            catch (System.Exception e)
            {
                Log.Warning("options layout fix failed: " + e.Message);
            }
        }
    }
}
