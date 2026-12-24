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
            { "opt_remember_search", new[] { "记住搜索内容", "Remember searches", "検索内容を記憶" } },
            { "btn_invert", new[] { "反转", "Invert", "反転" } },
            { "tt_invert", new[] { "反转网络方向", "Draw the network the other way round", "ネットワークの向きを反転" } },
            { "opt_select_after_draw", new[] { "绘制后选中填充", "Select fills after drawing", "描画後に塗りつぶしを選択" } },
            { "lbl_grid", new[] { "网格", "Grid", "グリッド" } },
            { "lbl_count_x", new[] { "数量 X", "Count X", "数 X" } },
            { "lbl_count_z", new[] { "数量 Z", "Count Z", "数 Z" } },
            { "lbl_size_x", new[] { "尺寸 X", "Size X", "サイズ X" } },
            { "lbl_size_z", new[] { "尺寸 Z", "Size Z", "サイズ Z" } },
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
            { "tt_snap_zoning", new[] { "吸附地块网格（中心、角与边中点）", "Snap to zoning cells (centres, corners, edge midpoints)", "地区グリッドにスナップ（中心・角・辺の中点）" } },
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
            { "opt_tiles", new[] { "遵循已购地块", "Respect owned tiles", "所有タイルを尊重" } },
            { "tt_reset", new[] { "重置", "Reset", "リセット" } },
            { "browse_none", new[] { "没有匹配的贴花", "No decals match", "一致するデカールがありません" } },
            { "browse_more", new[] { "…输入文字缩小范围", "... type to narrow the list", "…入力して絞り込み" } },
            { "snap_straight", new[] { "吸附直线", "Snap straight lines", "直線にスナップ" } },
            { "snap_curves", new[] { "吸附曲线", "Snap curves", "曲線にスナップ" } },
            { "snap_net", new[] { "吸附路网", "Snap networks", "ネットワークにスナップ" } },
            { "snap_bld", new[] { "吸附建筑", "Snap buildings", "建物にスナップ" } },
            { "snap_decals", new[] { "吸附其他贴花", "Snap other decals", "他のデカールにスナップ" } },
            { "snap_zoning", new[] { "吸附地块", "Snap zoning", "地区にスナップ" } },
            { "auto_open", new[] { "选择贴花时自动打开", "Auto-open on decal select", "デカール選択時に自動で開く" } },
            { "click_edit", new[] { "点击填充时编辑", "Edit when a fill is clicked", "クリックで編集" } },
            { "opt_group", new[] { "FreeFill OSS Continued 设置", "FreeFill OSS Continued Settings", "FreeFill OSS Continued 設定" } },
            { "opt_lang", new[] { "语言", "Language", "言語" } },
            { "opt_lang_auto", new[] { "自动（跟随系统）", "Auto (system)", "自動（システム）" } },
            { "opt_dist", new[] { "渲染距离（米）", "Render distance (m)", "描画距離 (m)" } },
            { "opt_max", new[] { "最大渲染区域数", "Max rendered regions", "最大描画領域数" } },
            { "opt_debug", new[] { "调试日志", "Debug logging", "デバッグログ" } },
            { "opt_maint", new[] { "维护", "Maintenance", "メンテナンス" } },
            { "btn_test", new[] { "贴花自检", "Decal self-test", "デカール自己テスト" } },
            { "btn_import", new[] { "导入恢复", "Import recovery", "復旧ファイル読み込み" } },
            { "btn_clear", new[] { "清空全部", "Clear all", "すべて削除" } },
            { "btn_clear_confirm", new[] { "再次点击以清除", "Click again to clear", "もう一度クリックで削除" } },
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
