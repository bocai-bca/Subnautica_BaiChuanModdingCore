# DADTankSubPackOptimizations

`DADTankSubPack` 的局部性能补丁，已并入百川核心；独立版备份在
`_backups/DADTankSubPackOptimizations_MergedCore_20261206/`。

只处理一个真实热点：

- 原 `Socksfor1Subs.Mono.CameraManager.PlayerViewGameObject` 每次访问都会执行
  `Player.main.transform.Find("body/player_view")`，而 `CameraManager.Update`
  在 Dad 潜艇存活期间会反复读取它。
- Prefix 缓存 `Player` 与 `body/player_view` 的 `GameObject`；同一玩家后续访问
  直接返回缓存，不再走 `Transform.Find`。
- `Player.main` 变化或缓存的 `GameObject` 被销毁时自动重取；取不到时回退原 getter。
- 不新增 `Update` / `LateUpdate` / `FixedUpdate`，不 Patch 游戏全局
  `Transform.Find`，不修改原 Mod DLL。

安装要求：原 `QMods\DADTankSubPack` 仍需安装；不要再安装旧独立插件
`BepInEx\plugins\DADTankSubPackOptimizations`。

日志标记：

```text
[DADTankOpt] installed: CameraManager.PlayerViewGameObject cached.
```

## 已知限制

- 缓存以 `Player` 实例和 `body/player_view` 对象为 key；若原 Mod 在同一个
  `Player` 下替换/重建 `player_view`，而旧对象仍未被销毁，缓存会继续返回旧对象。
  正常游戏生命周期中该节点稳定存在。
- 原 Mod 加载较晚时，核心最多等待 60 秒；超时只记录 skip，不阻断其他核心功能。
- 独立插件与本核心 Feature 不能同时加载，否则会出现双重 Prefix。
