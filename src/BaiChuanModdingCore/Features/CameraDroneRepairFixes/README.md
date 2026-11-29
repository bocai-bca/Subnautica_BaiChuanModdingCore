# CameraDroneRepairFixes（核心功能）

对应独立模组：

```text
QMods\CameraDroneRepairUpgrade
```

本功能只修 CameraDroneRepairUpgrade，不重写原升级。

## 修复内容

```text
upgrade / camera / energyMixin 空值检查
无电量不维修
按实际治疗量扣电
无目标不播放维修音效
目标 / LiveMixin / WeldablePoint 检查
图标 alpha/color 缓存
uGUI_RepairUpgradeIcon.main 清理
图标未创建时跳过原方法
EquippedUpdate 0.2 秒目标扫描节流
SetUp 防重复
```

## 性能

```text
原版：每帧 Targeting.GetTarget
修复后：每 0.2 秒一次完整扫描
非扫描帧只保持图标 Show
```

没有全场景查询。

## 已知限制

```text
SetUp 防重复后，多个 MapRoomCamera 只初始化一次
维修目标和电量跟随 upgrade.camera
音效 emitter 可能仍绑定第一次相机
```

## 合并

已合并进 BaiChuanModdingCore：

```text
Features\CameraDroneRepairFixes
```

独立 QMods 目录已移除，避免重复 Patch。
