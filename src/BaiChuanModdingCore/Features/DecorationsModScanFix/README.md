# DecorationsModScanFix（已并入 BaiChuanModdingCore）

## 作用

`DecorationsMod.Fixers.PlayerFixer.CalculateBiome_Postfix` 在 Deep Grand Reef 中会每 20 秒调用
`PrefabsHelper.HideDegasiBase()`，后者执行 `GameObject.FindObjectsOfType<GameObject>()` 全场景扫描。
本 Feature 在配置 `ConfigSwitcher.HideDeepGrandReefDegasiBase = false` 时直接跳过该 Postfix，
从而完全避开这次扫描；配置为 `true` 时放行原方法，行为和 DecorationsMod 原版一致。

原 `DecorationsMod.dll`、配置文件和资源包均不修改。

## 合并位置

- 源码：`src/BaiChuanModdingCore/Features/DecorationsModScanFix/DecorationsModScanFixFeature.cs`
- 初始化：`BaiChuanModdingCore.cs` 中 `DecorationsModScanFixFeature.Initialize(harmony, Logger, this);`
- 工程：`BaiChuanModdingCore.csproj` 的 Compile 列表

## 延迟加载

DecorationsMod 加载较晚，因此 Feature 使用 `WaitAndPatch` 协程：

- 每 0.5 秒查找一次 `DecorationsMod.Fixers.PlayerFixer` 和 `DecorationsMod.ConfigSwitcher`；
- 最多 120 次（约 60 秒）；
- 找到后 Patch `CalculateBiome_Postfix` 的 Prefix；
- 超时输出 `[DMSkip] DecorationsMod types not found after 60s; no patch applied.`。

## 行为

- 配置 false：Prefix 返回 false，原 Postfix 不执行，`HideDegasiBase()` 不调用；
- 配置 true：Prefix 返回 true，原 Postfix 照常执行；
- 字段缺失/读取异常：返回 true，保留原行为并输出 warning；
- 不修改配置值，不负责恢复/隐藏 Degasi 基地；配置切换仍由 DecorationsMod 自己的逻辑处理。

## 日志

安装成功：

```text
[DMSkip] installed; when HideDeepGrandReefDegasiBase=false the PlayerFixer scan is skipped.
```

类型缺失：

```text
[DMSkip] DecorationsMod types not found after 60s; no patch applied.
```

## 限制

- 仅当 DecorationsMod 实际加载且配置为 false 时才有收益；未进入 Deep Grand Reef 时原 Postfix 本来也很轻。
- 配置为 true 时没有性能收益，这是刻意保留原行为的退路。
- 不处理植物生长 `Update`、画框、放置工具等局部帧方法；这些不属于本 Feature 的范围。

## 验证

- Deep Grand Reef 内配合独立探针可观察 `hideCalls` 不再增长；
- 关闭 Feature（配置 true）后原扫描恢复；
- 合并进核心后不再需要独立 `DecorationsModScanFix` 插件。
