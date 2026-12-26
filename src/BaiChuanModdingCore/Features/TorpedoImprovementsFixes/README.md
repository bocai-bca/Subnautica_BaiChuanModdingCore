# TorpedoImprovementsFixes

本功能已并入 `BaiChuanModdingCore`，不再需要独立的 `TorpedoImprovementsFixes` BepInEx 插件或探针。

## 解决的问题

- `TorpedoImprovements` 的 `SeaMoth_OnDockedChanged_Patch.Postfix` 对四个鱼雷舱节点直接 `Find` / `GetComponent<Collider>`，缺失节点或 Collider 会产生 NRE。
- `TorpedoHud.Reset` 按 `torpedoTypes.Length` 遍历图标；HUD 尚未创建图标或数量不一致时越界。

## 合并后的做法

- 等待 `TorpedoImprovements` 程序集最多 60 秒。
- 校验 `SeaMoth_OnDockedChanged_Patch.Postfix(SeaMoth, bool, Vehicle.DockType)` 和 `TorpedoHud.Reset(SeaMoth)` 签名后，给它们加 Prefix。
- 停靠路径：跳过会 NRE 的原 Postfix，按原逻辑更新四个节点/NULL 检查后的 Collider，缺少节点或 Collider 时跳过。
- Reset 路径：图标数量不一致时跳过原方法，交由 HUD 的 `Update` 重建；数量正常时完整执行原版 `Reset`。
- 不补丁 `CreateIcons` / `onToggle`：1.0.0 的重复订阅修复曾导致中央鱼雷型号显示消失，已在独立 1.0.1 中回退；合并版保持回退后的行为。
- 不修改原 `TorpedoImprovements.dll`，不增加性能补丁。

## 性能

- 没有 `Update`/`LateUpdate`/`FixedUpdate`；没有全场景树查询。
- 启动期最多 120 次、每次 0.5 秒的程序集扫描，成功补丁后停止。
- 只在停靠事件和 `TorpedoHud.Reset` 调用时执行守卫和必要的节点检查。

## 日志

- 成功：`[TIPFix] installed; dock=Postfix guard, reset=Reset mismatch guard only, icons=original; mod=...`
- 类型/签名不符：`[TIPFix] TorpedoImprovements target signature mismatch; no patches applied.`
- 60 秒内未找到目标：`[TIPFix] TorpedoImprovements target methods not found within 60s; no patches applied.`
- Harmony 失败：`[TIPFix] patch failed: ...`

## 验证与回退

- 独立 1.0.1 已验证：`patched=True dock=True reset=True icons=False dockErrors=0 resetErrors=0`，用户确认中央鱼雷型号显示恢复。
- 合并后没有探针计数；下次进入游戏查看上述 `[TIPFix] installed` 或 `patch failed`，并实测停靠/解缆与切换鱼雷。
- 合并时核心为 270,336 B、SHA256 `D7EB1AD3322868C8AE8CC21036EB08FA278638212ADE9C7CDFBEDB4F8177D0DE`；旧核心 262,656 B `218A2AD7...` 已备份到 `rotabuild\_backups\TorpedoImprovementsExplosiveFixes_core_merge_20261226\old_core\BaiChuanModdingCore.dll`。回退时将其复制回 `BepInEx\plugins\BaiChuanModdingCore\BaiChuanModdingCore.dll`；本功能没有独立 DLL。
