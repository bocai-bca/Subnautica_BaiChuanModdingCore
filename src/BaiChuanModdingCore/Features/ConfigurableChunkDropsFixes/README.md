# ConfigurableChunkDropsFixes

并入核心的 ConfigurableChunkDrops 性能修复，独立版保留在
`_backups/ConfigurableChunkDropsFixes_MergedCore_20261203/`。

## 修复内容

原 Mod 的 `ConfigurableChunkDrops.Patches.Player_Awake_Patch.Postfix` 会为每个配置组合启动一个协程。默认 33 条组合会产生 33 个协程，并且 `GetPrefabForList` 在检查缓存之前就调用 `CraftData.GetPrefabForTechTypeAsync`，导致同一个 prefab 被重复加载。

本 Feature：

- Prefix 跳过原 33 协程 Postfix；
- 只启动一个协程，按 TechType 去重加载 22 个 prefab；
- 跳过加载失败的 prefab，避免原版 `ChooseRandomResource` 在空列表上 `GetLast()`；
- 按配置顺序写回原 `prefabs` 缓存，`chance` 数值和条目数不变。

不新增 `Update`/`LateUpdate`/`FixedUpdate`，也不修改 `Player.Update` 或 `CraftData`。

## 兼容

- 需要原 `ConfigurableChunkDrops`，核心只做延迟检测和 Patch。
- 独立版不能与核心同时加载，否则会重复 Patch。
- 原版 33 个协程的完成顺序本来不确定；本实现按配置顺序写入，因此列表顺序/default 可能与某次原版运行不同，但权重数值不变。
