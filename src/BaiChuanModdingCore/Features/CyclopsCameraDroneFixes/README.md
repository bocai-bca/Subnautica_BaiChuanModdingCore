# CyclopsCameraDroneFixes

`CyclopsCameraDroneMod` 的运行时性能补丁，已并入百川核心；独立版备份在
`_backups/CyclopsCameraDroneFixes_MergedCore_20261205/`。

只处理三个真实热点：

- Mining 无人机不再执行无用的 5m `CheckTarget` 查询；
- `CheckTarget` / `ScanFunctionality` / `RepairFunctionality` 的
  `Targeting.GetTarget` 按相机缓存 0.15 秒，同帧和相邻帧复用；
- `TractorBeamFunctionality` / `BeaconFunctionality` / `ItemsToCyclops`
  的 `CyclopsLocker` 数组与 `StorageContainer` 查找按对象缓存 0.5 秒。

同时修复原 Mod 两个空引用：

- B1：`RepairFunctionality` 在无目标时直接 `FindAncestor`；
- B2：`TractorBeamFunctionality` 的 `SupplyCrate` 分支错误读取
  `StarshipDoor` 的局部变量。

不新增 `Update` / `LateUpdate` / `FixedUpdate`，不 Patch 游戏全局
`Targeting.GetTarget`。

## 已知限制

- 目标缓存 TTL 0.15 秒，切换目标最多延迟 0.15 秒；
- 负结果也缓存 0.15 秒，目标刚出现时最多延迟 0.15 秒；
- Locker/Storage 缓存 TTL 0.5 秒，新建/移除储物柜后最多延迟 0.5 秒；
- 当前三个 `GetTarget` 调用都使用 `null` FilterRaycast；若以后有不同 filter，
  缓存 key 需要加入 filter 身份。
