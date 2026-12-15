# EquivalentExchangeOptimizations

合并自独立插件 `EquivalentExchangeOptimizations`，仅缓存 `EquivalentExchange` 两处重复 UI 写入。

## 目标

- `EquivalentExchange.Monobehaviours.EasyConversionAntenna.Update`
- `EquivalentExchange.Monobehaviours.ExchangeMenu.UpdateToolbarNotificationNumbers`

`EasyConversionAntenna.Update` 每帧根据 `ECMAvailable` 与电源状态设置 `Text.text`/颜色；只有状态变化时才重复写。通知方法每帧读取 6 个标签的列表数量；数量不变时跳过原方法。

## 入口与实现

- `EquivalentExchangeOptimizationsFeature.Initialize(harmony, Logger, this)` 由 `BaiChuanModdingCore.Awake` 调用。
- 最多等待 `120 × 0.5s` 寻找 `EquivalentExchange` 程序集；按实际 `EquivalentExchange.Monobehaviours` 命名空间解析类型。
- 使用 `ConditionalWeakTable` 按实例缓存天线 Text/PowerRelay/模式和 6 个通知计数。
- 不修改原 Mod DLL、配置或资源；不涉及 `Start` 空值、生命周期、`GetCost`、转换器或全场景查询。

## 行为保持

- 天线路径保留 `GameModeUtils.RequiresPower`、`PowerRelay.GetPower`、`PowerSystem.ConsumeEnergy`（`out float`）和 `Active` 切换；`text` 为空时返回 `true` 交回原方法。
- 通知路径首次调用和数量变化时执行原方法；数量相同时跳过。

## 日志与验证

- 成功：`[EEOpt] installed: antenna UI writes cached and notification updates deduplicated. Original DLL not modified.`
- 失败：`[EEOpt] expected fields not found; no patches applied.` 或 `target methods not found`。
- 独立插件/探针实机日志（2026-12-15 19:16）：`patched=True`；末次 `antennaCalls=3031 antennaTextWrites=41 antennaFallbacks=0 notificationCalls=2297 notificationSkipped=2296`。无 `[EEOpt]` 异常；无帧时间 A/B，不宣称 FPS 提升。

## 回退

删除核心中本 Feature 的注册，或回退 `BaiChuanModdingCore.dll`。原 `EquivalentExchange` 未被修改。
