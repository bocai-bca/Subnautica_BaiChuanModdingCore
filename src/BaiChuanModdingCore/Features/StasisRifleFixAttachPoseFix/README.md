# StasisRifleFixAttachPoseFix

由独立 BepInEx 插件 `StasisRifleFixAttachPoseFix` 合并而来，用于修复：

- `StasisRifleFix` 的 `StasisFreezeFixMod+Creature_Patch.ScheduledUpdate_Postfix`
  只按 `Rigidbody.isKinematic` 判断凝滞冻结；
- LavaLarva 在 `AttachToVehicle.SetAttached()` 后也被设为 kinematic，被误判为凝滞目标；
- 结果 `Animator.enabled = false`，吸附后保持游泳姿态、贴附动画停止。

## 行为

- 只处理同时拥有 `AttachToVehicle` 的生物；
- 如果该 Rigidbody 确实在 `StasisRifle.sphere.targets` 中，保留原 `StasisRifleFix` 逻辑；
- 如果不在真实凝滞中、但 `AttachToVehicle.IsAttached()` 为 true，则恢复 Animator 并跳过误冻结；
- 其它情况放行；
- 不修改 `StasisRifleFix.dll`、LavaLarva 或 AttachToVehicle 本体，不新增帧方法。

## 依赖

- `StasisRifleFix`（混合 QMod 版本，包含 `StasisRifleFix_Component` / `Creature_Patch`）。
- 核心未加载到该类型时只记录 warning，不影响其它功能。
