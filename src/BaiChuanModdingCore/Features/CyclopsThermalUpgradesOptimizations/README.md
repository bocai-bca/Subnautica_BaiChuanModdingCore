# CyclopsThermalUpgradesOptimizations

将 `CyclopsThermalUpgrades` 的环境温度采样从每个 MCU 充电回调一次，限制为最多每 0.5 秒一次；不修改原 Mod。

## 行为

- Patch `CyclopsThermalUpgrades.Management.ThermalCharger.HasAmbientEnergy`。
- 缓存有效时写入原 Mod 私有 `temperature` 字段和 `ambientEnergyStatus`，跳过 `WaterTemperatureSimulation.GetTemperature` 的 EcoRegion 空间查询。
- 缓存过期时执行原方法，Postfix 仅在 `__runOriginal == true` 时刷新缓存。
- 没有安装热反应堆模块时，原 MCU 逻辑仍在进入 `HasAmbientEnergy` 前提前返回。
- 不修改 `WaterTemperatureSimulation`、`EcoRegionManager`、`SubRoot.Update` 或 MCU。

## 日志

```text
[CTUOpt] installed: thermal temperature sampled at most every 0.5s.
```

## 限制

- 温度最多有 0.5 秒滞后；原 Mod 在 0.5 秒内跨越 35°C 阈值时，状态切换会延后到下个采样。
- 独立插件与本核心 Feature 不能同时加载，否则会出现双重 Prefix。
