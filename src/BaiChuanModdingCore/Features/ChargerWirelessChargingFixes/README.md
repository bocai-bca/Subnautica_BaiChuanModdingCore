# ChargerWirelessChargingFixes（核心功能）

对应原模组：

```text
QMods\ChargerWirelessCharging
```

本功能不修改原 `ChargerWirelessCharging.dll`，只给它的两个方法打补丁。

## 修复内容

```text
Player_FixedUpdate_Patch.PostFix：50Hz 全背包扫描 → 10Hz
WirelessChargerMonoObject.Update：protected Charger.allowedTech 的非法 callvirt
  → IL Transpiler 替换为反射缓存 helper，避免 MethodAccessException
```

## 性能

```text
原版：每个物理帧（约 50Hz）重建一次全部电池列表
核心：每 0.1 秒重建一次，扫描次数约为原来的 1/5
非扫描帧不再分配 List，也不再遍历背包或查询 EnergyMixin/Battery
```

没有新增帧方法，没有全场景树查询。

## 已知限制

```text
节流后 Player_BatteryStorage.batteries 最多有 100ms 的刷新延迟
allowedTech 按 Charger 实际类型缓存一次；原版 BatteryCharger /
PowerCellCharger 的集合是静态的，符合该假设
原 ChargerWirelessCharging 必须安装，否则本功能等待 60 秒后放弃
```

## 合并

已合并进 BaiChuanModdingCore：

```text
Features\ChargerWirelessChargingFixes
```

独立 BepInEx 插件已移除，避免两套 Prefix 同时生效。
