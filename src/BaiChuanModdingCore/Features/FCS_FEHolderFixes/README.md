# FCS_FEHolderFixes

本功能已并入 `BaiChuanModdingCore`，替换此前独立探针/源码重建版的部署方式。**它仍然需要原版 `FCS_FEHolder` 模组提供 prefab、资源、语言和存档结构**；本功能不替代 `FCS_FEHolder`，只给原版模组的方法打最小修复补丁。

当前原版 `FireExtinguisherHolder.dll` 已恢复为 67,584 B（SHA256 `738C980EA7F0AC10D33D0591B97689FCD0F744E6C249EDC38C7ABF366DE4BC76`），独立探针 `FCS_FEHolderFixesProbe` 已从活动目录移除。

## 合并了什么

目标程序集：`FireExtinguisherHolder`，已在源码级验证版本 1.0.1。

- **取灭火器修复（`FEHolderController.TakeTank`）**  
  原版先调用异步 `CraftData.AddToInventory`，随后对支架根对象 `GetComponent<FireExtinguisher>()` 写 fuel；当前 prefab 根没有 `FireExtinguisher`，会抛空引用且写错对象。合并后的 Prefix 用 `AddToInventorySync`，从返回的物品组件写 fuel，成功后清 `_hasTank`、隐藏 `_tankMesh`；背包满或物品无法创建时不改状态。原方法被跳过。
- **交互入口保护（`FEHolderController.OnHandClick`）**  
  首次交互若 `_initialized == false` 先调用 `Setup()`；随后 `_tankMesh` 为空就输出 `[FEHFix] Tank Mesh Not Found` 并返回，不再进入 `TakeTank`/`TryStoreTank`。这样处理了历史日志中 `TryStoreTank` 的 `_tankMesh` 空引用路径。
- **重复 JSON 解析缓存（`Mod.LoadData`）**  
  原版每次 `GetSaveData(id)` 都会先同步读取 `FEHolderSaveData.json`；多个支架会重复解析。Prefix 在当前存档目录相同且 `_fEHolderSaveData` 非空时跳过 `LoadData`；Postfix 记录当前目录。首个支架仍正常读取全量 JSON。

## 性能

- 没有新增 `Update`/`LateUpdate`/`FixedUpdate`，没有全场景树查询。
- 仅在玩家点击支架时进入 `OnHandClickPrefix`、取物时进入 `TakeTankPrefix`；使用反射读写字段，但不在帧循环中。
- 存档读取只在 `Mod.LoadData` 调用时检查目录；同一存档首次加载后，其余支架跳过重复 JSON/反序列化。
- 启动阶段最多 120 次、每次 0.5 秒的程序集名称扫描（最长 60 秒）；找到目标并完成签名检查后协程立即结束。

## 日志

成功安装：

```text
[FEHFix] installed; targetVersion=1.0.1.0 methods=TakeTank,OnHandClick,LoadData
```

成功跳过一次重复读档：

```text
[FEHFix] save data cache hit; skipping repeated LoadData.
```

目标缺失/签名不符：

```text
[FEHFix] FCS FEHolder target not found after 60s; no patch applied.
[FEHFix] FCS FEHolder signature mismatch; no patch applied.
```

交互保护与异常信息：

```text
[FEHFix] Tank Mesh Not Found
[FEHFix] InventoryFull
[FEHFix] Inventory.main is null; TakeTank skipped.
[FEHFix] OnHandClick guard error: ...
[FEHFix] TakeTank replacement error: ...
```

## 验证状态与限制

- 合并后的核心产物为 273,920 B，SHA256 `ECF3B090D85E61D152A677ED793237D6F0925A0B2332E9198F9A74314BE61045`，已安装到 Steam 的 `BepInEx\plugins\BaiChuanModdingCore\BaiChuanModdingCore.dll`；构建 0 错误、245 个既有警告。
- 合并后的 **核心版尚未实机验证**；上面的日志/计数来自 2026-12-28 源码修复版和探针 1.2.0。合并前最后有效结果：`TakeTank` 34 次全部成功；`TryStoreTank` 37 次成功、11 次无变化，无 FEH 异常；`_tankMesh` 为空分支没有被触发。
- 已做构建验证（0 错误、245 个既有警告）和二进制符号检查；未启动游戏。重启后先确认安装日志和原版模组加载，再至少测试一次取物、一次存入，以及读档保存。
- 只覆盖 1.0.1 的原版 `FEHolderController`/`Mod` 签名；若签名不一致，核心会拒绝补丁并输出警告，而不是猜测。任意模组更新、游戏更新、旧存档内物品和返回主菜单后重新进入存档不在本次保证范围。
- 未修改 `mod.json`、prefab、资源和原版模组源码。

## 回退

- 合并前备份目录：`C:\Users\one\Documents\deepseek-harness\default-workspace\rotabuild\_backups\FCS_FEHolder_core_merge_20270102\`
  - `BaiChuanModdingCore_before.dll`：旧核心 268,800 B（SHA256 `99037838EF7575C4DCC86F8675082326736E1F527C30B06EA9D1D90637315E6E`）
  - `FCS_FEHolder_sourcefixed_74240\`：合并前源码修复版模组
  - `FCS_FEHolderFixesProbe_1.2.0\`：旧独立探针
- 当前 `QMods\FCS_FEHolder` 已还原为原始 67,584 B 版本。若要回退核心合并，用旧核心 DLL 覆盖 `BepInEx\plugins\BaiChuanModdingCore\BaiChuanModdingCore.dll`；若希望回到源码修复版，从上述备份复制 `FireExtinguisherHolder.dll`，不要同时保留核心补丁，以免重复处理。
