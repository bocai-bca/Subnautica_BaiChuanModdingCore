# CustomBeaconsFixes

把 CustomBeacons 的 `uGUI_Pings_OnWillRenderCanvases_Patch.Postfix` 每帧刷新改为变化缓存。

## 优化内容

- 在 CustomBeacons 的静态 `Postfix(uGUI_Pings)` 前加 Prefix；
- 按信标 id 缓存 `colorIndex`、`PingType`，只对变化项调用 `SetColor`/`SetIcon`；
- 缓存 `PingType` 对应的图标，避免每帧 `Enum.GetName` + `SpriteManager.Get`；
- 不新增 `Update`/`LateUpdate`/`FixedUpdate`；
- 不修改 CustomBeacons 本体，不 Patch 游戏 `uGUI_Pings`/`PingManager`/`Enum`。

## 运行时日志

成功：

```text
[BaiChuanModdingCore] [CBFix] installed: cached ping color/icon updates; original per-frame Postfix skipped.
```

如果找不到 CustomBeacons 类型，最多等待 60 秒后跳过，不影响原 Mod。

## 独立版

独立版与探针已备份到工作区：

```text
_backups/CustomBeaconsFixes_MergedCore_20261204/
```

不要同时加载核心和独立版，否则会重复 Patch。
