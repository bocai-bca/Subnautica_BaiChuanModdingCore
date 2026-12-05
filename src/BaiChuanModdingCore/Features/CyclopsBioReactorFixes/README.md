# CyclopsBioReactorFixes

并入百川核心的 CyclopsBioReactor 显示缓存。

## 优化内容

只给 `CyclopsBioReactor.Management.CyBioReactorDisplayHandler` 的三个方法加缓存：

- `SetActive(int charge, int capacity, bool draining)`
- `SetInActivating(int charge, int capacity, bool draining)`
- `SetInactive()`

原 Mod 的 `CyBioReactorMono.Update` 每反应堆每帧调用这些方法，即使显示内容没有变化也会执行 `Language.main.Get`、`string.Format`、`Text.text` 和 `Graphic.color` 写入。

缓存按 display handler 实例保存：

- 当前状态（Active/InActivating/Inactive）
- charge / capacity / draining
- 当前语言

完全一致时跳过原显示方法；变化时照常执行。缓存只在原方法成功执行后更新。

## 不处理

- 不修改 MCU 每帧充电回调的委托分配。
- 不修改音频资源加载。
- 不修改 `CyBioReactorMono.Update` 或游戏 `SubRoot.Update`。
- 不修改原 `CyclopsBioReactor.dll`。

## 独立版

独立插件备份在 `_backups/CyclopsBioReactorFixes_MergedCore_20261205/`，不要与核心同时加载。

## 已知限制

- `CyBioConfig.EnergyOnDisplay` 是静态配置，缓存键不包含它；运行中热改配置不会立即刷新。当前 Mod 没有运行时热改。
- 如果其它代码绕过 display handler 直接改 `_status`，缓存不会感知；本 Mod 内没有这种写入。
