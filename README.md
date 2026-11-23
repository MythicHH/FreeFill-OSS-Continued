# FreeFill 自由贴花填充（Cities: Skylines 1 模组）

**Decal-only**：在**任意自由区域**绘制多边形，并铺满创意工坊订阅的**贴花资产（Decal Prop）**——
像刷油漆一样把贴花图案铺进你画的任何形状，间距/角度/颜色随手可调，贴地、持久、不占用游戏对象上限。
贴花 `Size` / `Tile` 语义遵循 https://cslmodding.info/shader/decal/ ：间距默认取资产原生尺寸以求无缝。

## 功能（仅贴花填充）

### 简化主面板（工具激活时自动显示，多语言）

面板用 Unity IMGUI（OnGUI）绘制——不依赖任何游戏图集/字体，任何环境都保证可见可用。
单页四段式：**形状 / 贴花与间距 / 吸附 / 操作**；**任意模式按 E 进入编辑模式**。
**多语言**：简体中文 / English / 日本語，在模组设置里切换（默认跟随系统语言，即时生效）。

### 形状（多边形/矩形/曲线填充）

| 操作 | 说明 |
|---|---|
| 多边形 | 左键依次放点（数量不限） → 回车闭合 → 生成填充；Backspace 撤销上一个点；C 切换曲线 |
| 矩形 | 左键拖出矩形 → 松开生成（R 键切换） |

填充样式 6 种：**贴花资产**（搜索/缩略图/收藏）、**纯色 / 条纹 / 网格 / 人字纹 / 沥青**。

### 摆件（沿路径，IMT 式，不占 49164 prop 上限）

- 左键放点连成路径 → 回车确认，绘制中有实时分布预览（P 键）
- 任意非 marker prop 皆可选（搜索/缩略图/收藏）
- **分布**：固定间距 / 固定+端点 / 均分 / 均分+端点；步长可自动、概率 1%~100%、起终点裁剪
- **位姿**：横移 / 转角 / 抬升 / 侧倾 / 坡度（默认随路径坡度）/ 缩放，全部支持「固定 / 随机 / 沿路径渐变」区间模式
- **颜色**：变体随机 / C1~C4 / 自定义；**随机种子**存档，加载后分布确定不漂移
- 平滑曲线（Catmull-Rom）或直连折线；**三档 LOD**（移植自 IMT），摆件多也不掉帧

### PO（Procedural Objects 表面贴花，O 键）

三个子模式：

- **单张贴花**：点击 PO 物体表面放置贴片；贴花**绑定物体局部空间**，PO 移动/旋转时自动跟随；编辑页可沿表面拖拽重贴
- **选区贴图**：与地面多边形同款交互——在 PO 表面**逐点点击圈出任意多边形**（顺逆时针皆可），回车确认（Backspace 撤销上一点），
  区域按三角化+细分**逐点贴合曲面**（网格顶点存局部偏移，重载/移动物体后无需重算）；贴图大小两轴可调（相对资产原始尺寸）
- **多选**：点击贴花加入/移出选择，空白处拖动框选；Delete 批量删除（一条撤销），面板参数批量应用到所有选中

- PO 物体被删除时贴花隐藏但数据保留（编辑页显示缺失数，不静默丢档）
- 需要 [Procedural Objects](https://steamcommunity.com/sharedfiles/filedetails/?id=1094334744) 模组；未安装时功能自动隐藏

### 编辑模式（任意模式按 E 进入/退出）

- 点击区域选中（青色轮廓 + 顶点手柄）
- 拖动顶点改形（吸附到模组/路网/建筑）；**点击边线在点击位置插入新节点**
- Delete 删除选中对象；底部有撤销/重做/删除选中与计数

### 其他

- **撤销/重做**：Ctrl+Z / Ctrl+Y 或面板按钮（覆盖新建/删除/拖点/加节点/改样式；拖滑块自动合并）
- **贴花搜索收藏**：按名称即时过滤；星标收藏跨会话持久保存，列表收藏优先；「只看收藏」开关
- **维护**：模组设置里提供自检贴花、导入恢复、清空全部（两段确认）
- **持久化**：随存档保存（XML），重开不丢；贴花资产退订后重订自动恢复
- **性能保护**：渲染距离剔除 + 最大渲染数上限（选项里可调），百级区域无压力
- **崩溃恢复**：存档写入失败时自动落盘 `FreeFill\Recovery.*.xml`，模组设置可一键导入找回

## 安装

把 `FreeFill.dll` 放入
`%LOCALAPPDATA%\Colossal Order\Cities_Skylines\Addons\Mods\FreeFill\`。

前置依赖（必需）：[CitiesHarmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2040656402)
（创意工坊免费订阅，Harmony 2.x 的 Cities: Skylines 标准发行版，社区各大模组共用同一份，
避免 Harmony 版本冲突）。用于两个输入拦截补丁：面板悬停时屏蔽相机滚轮缩放、
IMGUI 文本框打字时向游戏声明键盘焦点（详见「开发说明」）。
未安装 CitiesHarmony 时本模组拒绝启用（启用时会弹订阅提示）。
不影响游戏对象上限。与 Intersection Marking Tool 可同时使用，互不冲突。

### 与 IMT 的渲染资源共享（智能三路解析）

Unity 禁止两份内容相同的 AssetBundle 同时加载，因此本模组按以下优先级解析渲染资源，
保证无论 IMT 是否启用都互不冲突：

1. **IMT 在场** → 直接复用 IMT 已加载的 `FillerTexture` 材质（零额外内存，视觉 100% 一致）；
   本模组绝不加载自己的 bundle 副本，不会挤掉 IMT。
2. **IMT 不在场** → 加载内嵌的 `imt-win` 副本（MIT 许可），渲染效果与 IMT 完全一致。
3. **两者都不可用**（如非 Windows 平台）→ 降级为 Unity 内置 `Unlit/Transparent` shader（UV 烘焙平铺）。

IMT 退关卡卸载 bundle、中途启用/禁用等场景均自动切换，日志中会标明当前使用的来源。

## 已知限制

- 大多边形自动分块渲染（绕开 Unity 65k 顶点上限，视觉一致）；节点数仅受内存限制
- 贴花不随 Move It 移动（自由区域无宿主对象，见开发说明）

## 开发说明 / 归属

- 输入拦截使用 [CitiesHarmony](https://github.com/boformer/CitiesHarmony)（Harmony 2.x，
  MIT）的两个游戏方法补丁：`CameraController.HandleScrollWheelEvent` prefix（面板悬停
  屏蔽滚轮缩放，替代旧的脚本执行顺序 + 反射时序方案，外部模组打乱脚本顺序也不再失效）与
  `UIView.HasInputFocus` postfix（IMGUI 文本框焦点声明，打字不再误触游戏全局快捷键）。
  PO 集成的每帧字段读取亦走 Harmony `AccessTools.FieldRefAccess` 强类型快路径（无装箱）。
- 渲染使用的 decal 网格/材质/着色器来自 [MacSergey/NodeMarkup](https://github.com/MacSergey/NodeMarkup)
  （Intersection Marking Tool，**MIT License**, Copyright (c) 2020 MacSergey），
  通过 git submodule 引用其仓库构建 AssetBundle（不再内嵌二进制副本），特此致谢。
  当前界面为 IMGUI 程序化绘制，早期版本内嵌的 IMT UI 贴图已随 UGUI 面板一并移除。
- 工具栏按钮可选集成 [kianzarrin/UnifiedUI](https://github.com/kianzarrin/UnifiedUI)
  （**MIT License**, Copyright (c) 2022 UnifiedUI）。本模组通过反射动态探测 UnifiedUI，
  仅在其已安装时注册工具栏按钮，不构成硬依赖、也不随模组分发其 DLL；未安装时回退到内置悬浮按钮。

## License

MIT License. Copyright (c) 2026 FreeFill contributors.
（内嵌的 IMT 资源遵循其原始 MIT 许可，见上节。）

## License

MIT, see [LICENSE](LICENSE). Built releases embed the IMT decal resources (NodeMarkup, MIT) and ship CitiesHarmony.API.dll (MIT); their notices are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). The repository does not contain game files or any Workshop decal assets.
