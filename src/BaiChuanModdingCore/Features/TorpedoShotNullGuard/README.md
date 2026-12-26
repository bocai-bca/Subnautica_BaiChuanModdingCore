# TorpedoShotNullGuard

本功能已并入 `BaiChuanModdingCore`，不再需要独立的 `TorpedoShotNullGuard` BepInEx 插件或探针。

## 解决的问题

`TorpedoImprovements` 的 `SeaMoth_OnUpgradeModuleUse_Patch.Prefix` 在找不到匹配鱼雷时会把 `torpedoType` 置为 null，再调用 `Vehicle.TorpedoShot`。原版方法能处理 null；`Tweaks and Fixes` 的 `Tweaks_Fixes.Vehicle_patch.TorpedoShotPrefix` 在判空前访问 `torpedoType.techType`，导致 `NullReferenceException`。

## 合并后的做法

- 由核心等待 `Tweaks and Fixes` 程序集加载，最多 60 秒。
- 校验 `Tweaks_Fixes.Vehicle_patch.TorpedoShotPrefix` 的 5 参数签名后，只给它加一个 Harmony Prefix。
- null 时将 `__result` 设为 true 并返回 false，跳过 Tweaks 前缀 body，让原版 `Vehicle.TorpedoShot` 接手；非 null 时原样放行。
- 不再补丁 `TorpedoShotPostfix`：它不使用 `torpedoType`，实际日志显示 null 调用不会进入它。1.0.0 独立插件中的后缀守卫属于不必要的额外补丁。
- 移除探针计数器与每秒日志；核心只输出安装/失败/签名不符三类日志。

## 性能

- 没有 `Update`/`LateUpdate`/`FixedUpdate`，也没有全场景树查询。
- 启动阶段最多 120 次、每次间隔 0.5 秒的程序集名称扫描；找到并补丁后协程结束。
- 每次 `Vehicle.TorpedoShot` 只多一次 `torpedoType == null` 判断；不在帧循环里，只有发射鱼雷时触发。

## 日志

- 成功：`[TSNG] installed; targetVersion=0.0.0.0 prefix=TorpedoShotPrefix`
- Tweaks 类型存在但签名不符：`[TSNG] Tweaks_Fixes.Vehicle_patch.TorpedoShotPrefix signature mismatch; no patch applied.`
- 60 秒内完全找不到目标：`[TSNG] Tweaks_Fixes.Vehicle_patch.TorpedoShotPrefix not found after 60s; no patch applied.`

## 验证与回退

- 独立插件版在 2026-12-26 01:27 的 Steam 日志中验证：`calls=11 nulls=3 prefixErrors=0 postfixCalls=8`，无 `TorpedoShotPrefix` NRE；合并后移除了后缀补丁与探针，需要由后续实际发射日志确认 null 路径仍不再抛出。
- 回退合并版本时，把 `BaiChuanModdingCore` 换回合并前备份即可；本功能没有独立 DLL，也不需要恢复独立插件。
