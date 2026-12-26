# ExplosiveTorpedoFixes

本功能已并入 `BaiChuanModdingCore`，不再需要独立的 `ExplosiveTorpedoFixes` BepInEx 插件或探针。

## 解决的问题

1. `SeamothTorpedo_Awake_Patch` 将自定义鱼雷的 `explosionPrefab` 替换成空 GameObject；原版 `SeamothTorpedo.Explode` 每次克隆空对象却不销毁，造成泄漏。
2. 自定义 `TorpedoExplode` 只在碰撞 `OnHit` 时触发伤害；寿命耗尽、落水等路径仍走空对象。
3. `TorpedoExplode.Explosion` 在每个带 `LiveMixin` 的 collider 循环内调用 `WorldForces.AddExplosion`，多目标/多碰撞体时重复施加爆炸力。

## 合并后的做法

- 等待 `ExplosiveTorpedo.TorpedoExplode` 最多 60 秒。
- 对带 `TorpedoExplode` 的自定义鱼雷接管 `SeamothTorpedo.Explode`：不再实例化空对象，保留原版 `trailGO` 脱离/停止处理，销毁鱼雷并取消 Invoke。
- 在 `TorpedoExplode.OnHit` 前添加 `TorpedoExplosionMarker`；非命中 `Explode` 路径调用一次 `OnHit`，命中路径由原模组触发，用标记避免重复。
- 用相同 `Physics.OverlapSphere(..., 1)` 语义执行爆炸，但只把 `WorldForces.AddExplosion` 合并为每次爆炸最多一次；**不按 LiveMixin 去重伤害**，每个带 `LiveMixin` 的 collider 仍调用一次 `TakeDamage`。
- 不处理用户明确排除的全局鱼雷速度 ×2、配置数值不一致，也不改 `QPatch`、配方解析、寻的层级语义。
- 不修改原 `ExplosiveTorpedo.dll`。

## 性能

- 没有 `Update`/`LateUpdate`/`FixedUpdate`；没有全场景树查询。
- 启动期最多 120 次、每次 0.5 秒的程序集扫描，成功后停止。
- 运行期只在命中、爆炸和发射事件路径执行；每次爆炸保留物理查询，但没有新增逐帧开销。

## 日志

- 成功：`[ETFix] installed for ExplosiveTorpedo.TorpedoExplode`
- 类型/签名不符：`[ETFix] ExplosiveTorpedo/SeamothTorpedo signature mismatch; no patches applied.`
- 60 秒内未找到目标：`[ETFix] ExplosiveTorpedo.TorpedoExplode was not found within 60 seconds; no patches applied.`
- Harmony 失败：`[ETFix] Patch setup failed: ...`

## 验证与回退

- 独立版日志曾确认 `patched=True patchErrors=0`，命中/爆炸/标记计数实际增长，且移除伤害去重；合并版没有探针计数。
- 下次进入游戏查看上述 `[ETFix] installed` 或失败日志，并实测碰撞、寿命耗尽、落水三条路径。
- 合并时核心为 270,336 B、SHA256 `D7EB1AD3322868C8AE8CC21036EB08FA278638212ADE9C7CDFBEDB4F8177D0DE`；旧核心 262,656 B `218A2AD7...` 已备份到 `rotabuild\_backups\TorpedoImprovementsExplosiveFixes_core_merge_20261226\old_core\BaiChuanModdingCore.dll`。回退时将其复制回 `BepInEx\plugins\BaiChuanModdingCore\BaiChuanModdingCore.dll`；本功能没有独立 DLL。
