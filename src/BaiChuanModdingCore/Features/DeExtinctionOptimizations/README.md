# DeExtinctionOptimizations

`DeExtinction` 的局部性能/行为修复，已并入百川核心；独立版备份在
`_backups/DeExtinctionOptimizations_MergedCore_20261206/`。

只处理三个真实路径，不重写 AI，不修改原 Mod DLL：

- `ClownPincherNibble.StopNibbling` 在无食物时会被 `Update` 每帧调用一次；
  原方法每次都执行 `swimBehaviour.LookAt(null)` 和 `eatingSound.Stop()`。
  Prefix 仅在“未啃食、没有食物目标、没有缓存记录”时跳过，其余照常执行。
- 原 `StartNibbling` 会把食物 `Rigidbody.isKinematic` 设为 `true`，但
  `StopNibbling` 不恢复。Prefix 在原方法执行前记录原始值；同一食物被多只
  ClownPincher 同时啃食时按 Rigidbody 引用计数，最后一个释放时恢复原值。
  `NibbleCleanup` 会在 nibbler 被禁用/销毁时兜底释放。
- `GulperBehaviour.Update` 每帧写入 `sub_attack` / `exo_attack` 两个 Animator
  bool；Transpiler 只把这两次 `SafeAnimator.SetBool` 替换成按 Animator 缓存的
  `SetBoolCached`，值未变化时不写 Animator。其他参数仍原样转发。

不新增 `Update` / `LateUpdate` / `FixedUpdate`，不 Patch 游戏全局 Animator，
不修改 `DeExtinctionMod.dll`。

安装要求：原 `QMods\DeExtinction` 仍需安装；不要再安装旧独立插件
`BepInEx\plugins\DeExtinctionOptimizations` 或
`BepInEx\plugins\DeExtinctionOptimizationsProbe`，否则会与核心双重 Patch。

日志标记：

```text
[DeExtOpt] installed: nibble stop guard + kinematic restore + Gulper animator cache.
```

## 已知限制

- Start 的“同一食物重复跳过”只在 `nibbling == true` 且缓存食物仍是同一对象时
  生效；目前没有核心探针计数，独立探针阶段也尚未观察到 `startSkips` 增长。
- `StopPrefix` 的跳过只适用于原 Mod 自身 `Update` 的空调用路径；其他外部调用
  仍走原方法。
- 食物取不到 `Rigidbody` 时不记录、不改变原行为；`rigidbody` 在啃食期间被销毁
  时由引用计数/清理兜底，但极端销毁顺序下仍以原 Mod 行为为准。
- 原 Mod 加载较晚时，核心最多等待 60 秒；超时只记录 skip，不阻断其他核心功能。
- 独立插件与本核心 Feature 不能同时加载，否则会出现双重 Prefix/Transpiler。
