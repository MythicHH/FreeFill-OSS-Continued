using System.Collections.Generic;
using UnityEngine;

namespace FreeFill
{
    /// <summary>UI texts in Chinese, English and Japanese. Each key maps to one string per language.</summary>
    public static class L
    {
        // Index of the active language in the text arrays.
        public static int Index { get; private set; }

        // True for the American English spelling (Color).
        public static bool UsEnglish { get; private set; }

        // True once the language has been resolved.
        private static bool resolved;

        // All texts: key -> { Chinese, English, Japanese }.
        private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
        {
            { "mod_name", new[] { "自由贴花填充", "Free Decal Filler", "自由デカール塗りつぶし" } },
            { "mod_desc", new[] { "在任意区域绘制多边形或矩形并铺满创意工坊贴花。贴地渲染、随存档保存。支持曲线、吸附、智能检测、颜色与透明度调整。", "Draw polygons or rectangles anywhere and fill them with workshop decals. Renders flat and saves with the game. Curves, snapping, smart detection, colour and alpha included.", "任意の領域に多角形や四角形を描き、デカールで塗りつぶします。セーブデータに保存されます。曲線・スナップ・スマート検出・色と透明度に対応。" } },
            { "lbl_decor", new[] { "装饰", "Decorations", "装飾" } },
            { "tt_decor", new[] { "选择边缘装饰", "Choose decoration", "縁の装飾を選択" } },
            { "tt_decor_clear", new[] { "移除装饰", "Remove decoration", "装飾を削除" } },
            { "no_decor", new[] { "无装饰", "No decoration", "装飾なし" } },
            { "lbl_decor_gap", new[] { "间距", "Gap", "間隔" } },
            { "lbl_decor_offset", new[] { "偏移", "Offset", "オフセット" } },
            { "lbl_decor_angle", new[] { "角度", "Angle", "角度" } },
            { "tab_props", new[] { "道具", "Props", "プロップ" } },
            { "tab_trees", new[] { "树木", "Trees", "木" } },
            { "tab_nets", new[] { "网络", "Networks", "ネットワーク" } },
            { "browse_none_decor", new[] { "没有匹配项", "Nothing matches", "一致なし" } },
            { "zone_edge", new[] { "边缘", "Edge", "縁" } },
            { "zone_fill", new[] { "内部", "Fill", "内部" } },
            { "tt_zone_edge", new[] { "沿边缘装饰", "Decorate the edge", "縁を装飾" } },
            { "tt_zone_fill", new[] { "装饰内部", "Decorate the inside", "内部を装飾" } },
            { "btn_add_decor", new[] { "添加装饰", "Add decoration", "装飾を追加" } },
            { "lbl_decor_jitter", new[] { "随机", "Jitter", "ランダム" } },
            { "tt_pane", new[] { "显示或隐藏设置", "Show or hide settings", "設定の表示/非表示" } },
            { "tt_close", new[] { "关闭", "Close", "閉じる" } },
            { "tt_draw", new[] { "绘制", "Draw fills", "描画" } },
            { "tt_edit", new[] { "编辑", "Edit fills", "編集" } },
            { "btn_undo", new[] { "撤销 Ctrl+Z", "Undo (Ctrl+Z)", "元に戻す Ctrl+Z" } },
            { "btn_redo", new[] { "重做 Ctrl+Y", "Redo (Ctrl+Y)", "やり直し Ctrl+Y" } },
            { "btn_delete_sel", new[] { "删除选中", "Delete selected fill", "選択を削除" } },
            { "sec_snap", new[] { "吸附", "Snapping", "スナップ" } },
            { "tt_snap_straight", new[] { "吸附直线", "Snap to straight lines", "直線にスナップ" } },
            { "tt_snap_curves", new[] { "吸附曲线", "Snap to curves", "曲線にスナップ" } },
            { "tt_snap_networks", new[] { "吸附路网", "Snap to roads", "ネットワークにスナップ" } },
            { "tt_snap_buildings", new[] { "吸附建筑", "Snap to buildings", "建物にスナップ" } },
            { "tt_snap_decals", new[] { "吸附其他贴花", "Snap to other decals", "他のデカールにスナップ" } },
            { "sec_options", new[] { "选项", "Options", "オプション" } },
            { "tt_smart", new[] { "智能检测", "Smart detection", "スマート検出" } },
            { "tt_override", new[] { "覆盖纹理", "Override textures", "テクスチャを上書き" } },
            { "sec_decal", new[] { "贴花", "Decal", "デカール" } },
            { "tt_decal", new[] { "选择贴花", "Choose decal", "デカールを選択" } },
            { "no_decal", new[] { "未选择贴花", "No decal selected", "デカール未選択" } },
            { "lbl_distance", new[] { "间距", "Distance", "間隔" } },
            { "lbl_color", new[] { "颜色", "Colour", "色" } },
            { "lbl_color_us", new[] { "颜色", "Color", "色" } },
            { "lbl_scaling", new[] { "缩放", "Scaling", "スケーリング" } },
            { "lbl_spacing", new[] { "间距", "Spacing", "間隔" } },
            { "lbl_random_on", new[] { "随机间距", "Random spacing", "ランダム間隔" } },
            { "lbl_sx", new[] { "X", "X", "X" } },
            { "tt_guides", new[] { "参考线（延长线）", "Snap to guidelines", "ガイドライン" } },
            { "lbl_scale", new[] { "比例", "Scale", "スケール" } },
            { "lbl_random", new[] { "随机间距", "Random spacing", "ランダム間隔" } },
            { "opt_tiles", new[] { "不在未购买的地块放置（兼容 81 Tiles 2 / Network Anarchy）", "Respect owned tiles (81 Tiles 2 / Network Anarchy aware)", "未購入タイルへの配置を禁止（81 Tiles 2 / Network Anarchy 対応）" } },
            { "tt_reset", new[] { "重置", "Reset", "リセット" } },
            { "browse_none", new[] { "没有匹配的贴花", "No decals match", "一致するデカールがありません" } },
            { "browse_more", new[] { "…输入文字缩小范围", "... type to narrow the list", "…入力して絞り込み" } },
            { "snap_straight", new[] { "吸附直线", "Snap straight lines", "直線にスナップ" } },
            { "snap_curves", new[] { "吸附曲线", "Snap curves", "曲線にスナップ" } },
            { "snap_net", new[] { "吸附路网", "Snap networks", "ネットワークにスナップ" } },
            { "snap_bld", new[] { "吸附建筑", "Snap buildings", "建物にスナップ" } },
            { "snap_decals", new[] { "吸附其他贴花", "Snap other decals", "他のデカールにスナップ" } },
            { "auto_open", new[] { "选贴花时自动打开", "Auto-open on decal select", "デカール選択で自動起動" } },
            { "click_edit", new[] { "点击填充区域时打开编辑", "Open editing when a fill is clicked", "塗りをクリックで編集を開く" } },
            { "opt_group", new[] { "FreeFill 设置", "FreeFill Settings", "FreeFill 設定" } },
            { "opt_lang", new[] { "语言（重新打开后模组名/描述也会切换）", "Language (mod name/description refresh after reopening)", "言語（Mod名/説明は再読み込み後に切り替わります）" } },
            { "opt_lang_auto", new[] { "自动（跟随系统）", "Auto (system)", "自動（システム）" } },
            { "opt_dist", new[] { "渲染距离（米；12000 = 默认）", "Render distance (m; 12000 = default)", "描画距離（m；既定 12000）" } },
            { "opt_max", new[] { "最大同时渲染区域数（500 = 默认）", "Max rendered regions (500 = default)", "最大描画領域数（既定 500）" } },
            { "opt_debug", new[] { "启用调试日志", "Enable debug logging", "デバッグログを有効化" } },
            { "opt_maint", new[] { "维护", "Maintenance", "メンテナンス" } },
            { "btn_test", new[] { "自检贴花（在准星处放一个测试区域）", "Decal self-test (place a test region at the crosshair)", "デカールの自己テスト（照準位置にテスト領域を配置）" } },
            { "btn_import", new[] { "导入恢复", "Import recovery", "復旧ファイル読み込み" } },
            { "btn_clear", new[] { "清空全部", "Clear all", "すべて削除" } },
            { "btn_clear_confirm", new[] { "确认清空？再点一次", "Sure? Click again to clear", "確認：もう一度クリックで全削除" } },
        };

        /// <summary>Text for a key in the active language (the key itself when missing).</summary>
        public static string Get(string key)
        {
            Ensure();
            string[] v;
            if (UsEnglish && Index == 1 && Table.TryGetValue(key + "_us", out v))
                return v[1];
            return Table.TryGetValue(key, out v) && Index < v.Length ? v[Index] : key;
        }

        /// <summary>Text for a key with string.Format arguments applied.</summary>
        public static string Format(string key, params object[] args)
        {
            try
            {
                return string.Format(Get(key), args);
            }
            catch
            {
                return Get(key);
            }
        }

        /// <summary>Forgets the resolved language so it is detected again.</summary>
        public static void Rebuild()
        {
            resolved = false;
            Ensure();
        }

        /// <summary>Resolves the active language from the mod setting or the game language.</summary>
        private static void Ensure()
        {
            if (resolved)
                return;
            resolved = true;

            int s = ModSettings.LanguageSetting.value;
            UsEnglish = false;
            if (s >= 1 && s <= 4)
            {
                Index = s == 4 ? 1 : s - 1;
                UsEnglish = s == 4;
                Log.Message("language: forced -> " + Code);
                return;
            }

            switch (Application.systemLanguage)
            {
                case SystemLanguage.ChineseSimplified:
                case SystemLanguage.ChineseTraditional:
                    Index = 0;
                    break;
                case SystemLanguage.Japanese:
                    Index = 2;
                    break;
                default:
                    Index = 1;
                    UsEnglish = System.Globalization.CultureInfo.CurrentCulture.Name == "en-US";
                    break;
            }
            Log.Message("language: auto -> " + Code);
        }

        private static string Code
        {
            get { return Index == 0 ? "zh" : Index == 1 ? "en" : "ja"; }
        }
    }
}
