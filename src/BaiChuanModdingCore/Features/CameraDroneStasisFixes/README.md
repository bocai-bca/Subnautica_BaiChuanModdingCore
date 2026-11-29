# CameraDroneStasisFixes（核心功能）

对应独立模组：

```text
QMods\CameraDroneStasisUpgrade
```

## 修复内容

```text
拦截 StasisFunctionality.SetUp
不再执行原版 SetUp
独立 Activate / Deactivate
Deactivate 不再发射第二发
SetUp 不重复叠加回调
0.5 秒冷却
camera 空值检查
sphere 获取失败直接返回
生存模式要求 charge >= 3
注册名改为 DroneStasisUpgrade
```

按预期保留：

```text
UnEquip 空方法
StasisRifle.sphere 全局静态
StasisBubblePatch 全局免疫
```

## 合并

已合并进 BaiChuanModdingCore：

```text
Features\CameraDroneStasisFixes
```

独立 QMods 目录已移入备份，不再随游戏加载。
