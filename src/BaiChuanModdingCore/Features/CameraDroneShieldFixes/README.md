# CameraDroneShieldFixes（核心功能）

对应独立模组：

```text
QMods\CameraDroneShieldUpgrade
```

本功能只修 CameraDroneShieldUpgrade，不重写原升级。

## 修复内容

```text
SetUp 防重复
Update 未激活时跳过 material 写入
Activate / Deactivate / UnEquip 空值检查
UnEquip 停止音效并保留 shieldFX
退出摄像头再进入时复用 shieldFX
OnSubPrefabLoaded 检查 camera / SubRoot / shieldFX
二号无人机开盾时把视觉重新挂到当前 camera
移除 CDSProbe 调试日志
```

## 性能

```text
护盾未激活时不再每帧写 material
护盾激活时保留原版必要更新
没有全场景查询
```

## 已知限制

```text
护盾视觉跟随当前 camera
sfx 音效仍绑定第一次 SetUp 的相机
```

## 合并

已合并进 BaiChuanModdingCore：

```text
Features\CameraDroneShieldFixes
```

独立 QMods 目录已移除，避免重复 Patch。
