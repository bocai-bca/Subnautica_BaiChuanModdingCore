# CyclopsAutoZapperLavaLarvaFix

由 `CyclopsLavaLarvaFix` 1.1.0 合并并改名而来。

## 行为

1. **LavaLarva 附着后分离**
   - 在原 `CyclopsAutoZapper.Managers.ShieldPulser.PulseShield` 执行后延迟一帧；
   - 对 Cyclops 下所有 `AttachToVehicle` 调用 `SetDetached()` 并清空 parent；
   - 保留原脉冲的盾电消耗、冷却和原版 1 点伤害。

2. **DistanceCheck 优化**
   - Prefix 替换原 `CyclopsSonarDisplay_DistanceCheck_Patcher.Postfix`；
   - `AuxCyclopsManager` 只在循环外查一次；
   - 非 aggressive 目标 `continue`，首个 aggressive 目标 `Zap()` 后结束；
   - 没有 AutoDefenser/AutoDefenserMk2 时直接跳过，不产生每 ping 的警告/电量检查；
   - 不新增帧方法，不 Patch 游戏全局。

## 依赖

- `CyclopsAutoZapper`
- 可选 `MoreCyclopsUpgrades`（DistanceCheck 优化）
- `CyclopsLavaLarvaFix` 独立插件必须移除，避免双重 Prefix。
