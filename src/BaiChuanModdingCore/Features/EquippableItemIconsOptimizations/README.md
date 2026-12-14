# EquippableItemIconsOptimizations

合并自独立插件 `EquippableItemIconsOptimizations`，用于减少 `EquippableItemIcons` 在满电状态下对图标材质的重复写入。

## 目标

- `EquippableItemIcons.API.ActivatedEquippableItem.UpdateFill`
- `EquippableItemIcons.API.ChargableEquippableItem.UpdateFill`

原 `UpdateFill` 在图标已装备且 `AutoIconFade` 开启时每帧执行，包含 `SetProgress` / 材质 `_FillValue` 写入。满电时填充值不再变化，因此首次写入后可以跳过重复写入；非满电、图标切换、淡入属性或填充范围改变时继续执行原方法。

## 入口

- `EquippableItemIconsOptimizationsFeature.Initialize(harmony, Logger, this)` 由 `BaiChuanModdingCore.Awake` 调用。
- 最多等待 `120 × 0.5s` 让 `EquippableItemIcons` 程序集加载；加载后通过 `AccessTools.TypeByName` 解析类型，不直接引用目标 DLL。
- 使用 `ConditionalWeakTable<object, FillState>` 按图标实例缓存状态。

## 行为

- 仅在 `charge >= MaxCharge`、`MaxCharge > 0`、图标对象存在且缓存状态未变化时，Prefix 返回 `false` 跳过原 `UpdateFill`。
- 首次满电调用、非满电调用、`itemIcon`/`fadeBackground`/`MinIconFill`/`MaxIconFill`/`MaxCharge` 变化时返回 `true`。
- 不修改 `HudItemIconManager.Update`、`Registries.UpdatePositions`、`CanActivateDefault` 或原 Mod DLL。

## 日志

- 成功：`[EIIOpt] installed: full-charge UpdateFill material writes are cached; no other methods patched.`
- 未找到目标或字段：`[EIIOpt] EquippableItemIcons not found; patch not applied.` / `expected UpdateFill fields not found; patch not applied.`

## 合并前验证

独立插件与探针实机日志：`installed=True fillCalls=76262 skipped=50364`；首次跳过以后约 84.1% 的 `UpdateFill` 调用被跳过，无 `[EIIOpt]` 异常。原独立插件与探针在合并后已移出游戏插件目录，源码保留于 `rotabuild`。

## 回退

删除核心中本 Feature 的注册或回退 `BaiChuanModdingCore.dll` 即可；原 `EquippableItemIcons` 未被修改，无需改其配置或资源。
