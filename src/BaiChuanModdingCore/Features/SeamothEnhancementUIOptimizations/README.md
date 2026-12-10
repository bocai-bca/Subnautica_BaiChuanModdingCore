# SeamothEnhancementUIOptimizations

合并自独立插件 `SeamothEnhancementUIOptimizations` 0.1.2，目标 Mod 仍是
`QMods\SeamothEnhancementSystem`；不修改原 DLL。

只处理它的每帧 UI 重写：

1. `ManageAllGUIElements.ManageAllGuiElements` 增加 HUD 守卫：
   `ManageAllGUIElements.gameObject` 为空或已销毁时重新 `GameObject.Find("HUD")`，
   仍为空则跳过本帧，避免 `PrepareGUIObject` 解引用 null。
2. `PrepareGUISprite.PrepareGuiElement`：`Image.sprite` 已初始化时直接返回原
   `thisGameObject`，不再每帧 `GetComponent<Sprite>()`、`AssetBundle.LoadAsset`、
   RectTransform 布局。
3. `PrepareGUITxt.PrepareTxtElement`：`Text.font`/`fontSize` 已初始化时跳过
   `SetParent`、字体查找、`GameObject.Find("GearTextUI")` 和布局，只保留字号与
   颜色更新。
4. 两个返回 `GameObject` 的 Prefix 在跳过原方法时都会写
   `__result = thisGameObject`，避免把原 Mod 的静态 UI 字段置空。

不新增 `Update`/`FixedUpdate`，不修改原 Mod，不含探针。

安装要求：原 `QMods\SeamothEnhancementSystem` 仍需安装；不要再安装旧独立插件
`SeamothEnhancementUIOptimizations` 或 `SeamothEnhancementUIProbe`。

日志标记：

```text
[SEUIOpt] HUD null guard installed on ManageAllGuiElements.
[SEUIOpt] patched PrepareGuiElement/PrepareTxtElement; per-frame layout/asset reload disabled.
```

验证：海蛾 HUD 图标、字号、档位颜色正常，且日志不再出现
`PrepareGUIObject` / `ManageGearText` 的 `NullReferenceException`。
