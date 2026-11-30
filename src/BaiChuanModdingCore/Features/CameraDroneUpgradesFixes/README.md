# CameraDroneUpgradesFixes

并入核心的 CameraDroneUpgrades 扫描性能/图标修复。

## 修复内容

- `ScanFunctionality.UpdateScanIcon` 每 0.1 秒才执行一次完整 `Targeting.GetTarget`。
- 非扫描帧复用缓存目标，跳过射线/球形检测。
- 缓存并重放 `ScannerIconFunction` 的 alpha/颜色，保持扫描图标动画。
- 不再比较 `Targeting.GetTarget` 返回对象与 `PDAScanner.scanTarget.gameObject`。
  摄像机返回的可能是子物体 collider，而扫描目标保存的是 root；
  旧比较会在海藻/碎片不同形态下反复失败，导致图标抽搐。

## 延迟安装

`CameraDroneUpgrades` 由 QModManager 延迟加载，核心启动时其类型可能尚未出现。
Feature 通过协程每 0.5 秒检测 `CameraDroneUpgrades.DroneScanning.ScanFunctionality`，
最多等待 60 秒，然后安装 Harmony 补丁。

## 验证

旧独立版最终 DLL：

```text
CameraDroneUpgradesFixes.dll
6,656 B
8B12347C0DCE2A52420F99EF1E5A3A1CDCF6DEBB77F5B2CBAC3781B3C984218A
```

用户已确认海藻/碎片不同形态下图标抽搐修复。

