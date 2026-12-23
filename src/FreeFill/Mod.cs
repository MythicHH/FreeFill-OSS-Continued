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
        public const string ModVersion = "0.28.2";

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

            AddValueLabel(
                group.AddSlider(
                    L.Get("opt_dist"),
                    500f, 20000f, 500f,
                    ModSettings.RenderDistance.value,
                    (float v) => ModSettings.RenderDistance.value = Mathf.RoundToInt(v)),
                v => Mathf.RoundToInt(v) + " m");

            AddValueLabel(
                group.AddSlider(
                    L.Get("opt_max"),
                    50f, 2000f, 50f,
                    ModSettings.MaxRenderCount.value,
                    (float v) => ModSettings.MaxRenderCount.value = Mathf.RoundToInt(v)),
                v => Mathf.RoundToInt(v).ToString());

            group.AddCheckbox(
                L.Get("opt_debug"),
                ModSettings.DebugLogging.value,
                (bool v) => ModSettings.DebugLogging.value = v);

            group.AddCheckbox(
                L.Get("opt_tiles"),
                ModSettings.RespectOwnedTiles.value,
                (bool v) => ModSettings.RespectOwnedTiles.value = v);
            group.AddCheckbox(
                L.Get("opt_remember_search"),
                ModSettings.RememberSearch.value,
                (bool v) => ModSettings.RememberSearch.value = v);
            group.AddCheckbox(
                L.Get("opt_select_after_draw"),
                ModSettings.SelectAfterDraw.value,
                (bool v) => ModSettings.SelectAfterDraw.value = v);
            group.AddCheckbox(
                L.Get("auto_open"),
                ModSettings.AutoOpenOnDecal.value,
                (bool v) => ModSettings.AutoOpenOnDecal.value = v);
            group.AddCheckbox(
                L.Get("click_edit"),
                ModSettings.ClickToEdit.value,
                (bool v) => ModSettings.ClickToEdit.value = v);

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
        }

        /// <summary>Shows the exact value of an options slider to the right of it (the helper's slider has no value display).</summary>
        private static void AddValueLabel(object sliderObject, Func<float, string> format)
        {
            var slider = sliderObject as ColossalFramework.UI.UISlider;
            if (slider == null || slider.parent == null)
                return;

            // Make room to the right of the slider for the value.
            slider.width = Mathf.Max(120f, slider.width - 90f);

            // A child of the slider: its position is relative to the slider, so the layout of the options panel (which
            // stacks the children of the slider's parent) cannot move it below the slider.
            ColossalFramework.UI.UILabel label = slider.AddUIComponent<ColossalFramework.UI.UILabel>();
            label.isInteractive = false;
            label.textScale = 0.9f;
            label.text = format(slider.value);
            label.relativePosition = new Vector3(slider.width + 12f, -4f);
            slider.eventValueChanged += (c, v) => label.text = format(v);
        }
    }
}
