# CameraDroneSpeedFixes（核心功能）

对应独立模组：

```text
QMods\CameraDroneSpeedUpgrade
```

## 修复内容

```text
拦截 SpeedFunctionality.SetUp
不再使用原版 deactivate = Activate
每台 MapRoomCamera 独立 SpeedBoostBehaviour
FixedUpdate 施力，避免帧率相关加速
能量不足自动停止
退出/失去控制/模块移除自动停止
每相机独立 loop 音效
```

## 合并

已合并进 BaiChuanModdingCore：

```text
Features\CameraDroneSpeedFixes
```

独立 QMods 目录已移入备份，不再随游戏加载。
