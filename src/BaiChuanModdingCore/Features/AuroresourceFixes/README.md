# AuroresourceFixes（已并入核心）

针对 `ReikaKalseki.Auroresource` 的两个真实热点，运行时 Harmony 补丁，不修改原 Mod DLL。

- `GeyserMaterialSpawner.Update`：把每 Geyser 每帧的 `PrivateAccess.GetField(geyser, "erupting")`
  反射查找替换为 `AccessTools.FieldRefAccess<Geyser, bool>`，保留原逻辑。
- `FallingMaterialSystem.tick`：把 countdown 为空时每帧 `Object.FindObjectOfType<uGUI_SunbeamCountdown>()`
  替换为 `uGUI_SunbeamCountdown.main` 优先、0.5 秒回退搜索的缓存。

不新增 Update/LateUpdate/FixedUpdate，不改变物品/配方/生成行为。原独立插件保留在
`_backups/AuroresourceFixes_MergedCore_20261202/`，核心加载时不要再同时加载独立版。
