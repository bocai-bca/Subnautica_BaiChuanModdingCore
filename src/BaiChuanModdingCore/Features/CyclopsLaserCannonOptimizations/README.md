# CyclopsLaserCannonOptimizations

合并自独立插件 `CyclopsLaserCannonOptimizations`，只对 `CyclopsLaserCannonModule` 做三件事：

1. `CannonControl.get_powerRelay` 按实例缓存 `PowerRelay`（root 变化时重取；无电力模式返回 null）。
2. `CannonCamera.SetPowerText` / `SetDepthText` 在源文本和目标文本都没变化时跳过原方法。
3. `CannonControl.AddDamageToTarget` 改为每个 0.8 秒射击窗口只结算一次固定 `56250` 伤害；
   光束、瞄准、`AddForceToTarget` 和原 Mod 的目标选择都保留。

不新增 `Update`/`FixedUpdate`，不修改原 Mod DLL，不手动操作 `InputHandlerStack`。

安装要求：原 `QMods\CyclopsLaserCannonModule` 仍需安装；不要再安装旧独立插件或探针。

日志标记：`[CLCOpt] installed: PowerRelay cached; HUD text cached; fixed 56250 damage per shot.`
