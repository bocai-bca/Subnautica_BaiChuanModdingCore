# DockedVehicleStorageAccessOptimizations（已并入 BaiChuanModdingCore）

合并自独立插件 `DockedVehicleStorageAccessOptimizations`，目标 Mod 仍是
`QMods\DockedVehicleStorageAccessSML`；不修改原 DLL、配置或资源，也不要求额外加载独立优化插件。

## 入口

```text
BaiChuanModdingCore.Awake()
  → DockedVehicleStorageAccessOptimizationsFeature.Initialize(harmony, Logger, this)
  → WaitAndPatch() 每 0.5 秒查找一次，最多 60 秒
```

目标 Mod 是延迟加载的，所以 Feature 只通过 `AccessTools.TypeByName` 解析类型/方法，不直接引用程序集。
目标不存在时只写一条警告：

```text
[DVSAOpt] DockedVehicleStorageAccessSML not found; patch not applied.
```

## 优化内容

### VehicleStorageAccess.UpdateText 节流

原版每个已建造终端每帧调用 `VehicleStorageAccess.UpdateText()`，其中包含字符串拼接、数量统计和 UI 写入。

现在用 Harmony Prefix 包住私有方法 `UpdateText`：

```text
ConditionalWeakTable<object, TextState>
每个终端独立保存 NextUpdate
首次调用必执行
0.2 秒内再次调用直接跳过
超过 0.2 秒后重新执行
```

不改写 `UpdateText` 的内容、字段、事件或初始化流程；最坏文本延迟为 0.2 秒。
没有新增 Update、LateUpdate 或每帧轮询，只增加一次 Prefix 调用和一次字典查找。

源码：

```text
src/BaiChuanModdingCore/Features/DockedVehicleStorageAccessOptimizations/
  DockedVehicleStorageAccessOptimizationsFeature.cs
```

## 未处理

```text
CheckboxButton.Update 未打补丁
```

原因：它的单次操作只是两次 `Graphic.color` 赋值和一次 `sprite` 赋值，Unity UI 对相同值通常会提前返回。
若再加每帧 Prefix 和状态缓存，状态不变时可能持平或略省，状态变化时反而多一层调用；
按“优化后不能更慢”的规则，不把它和 B2 混在一起。若实测复选框数量很多，再单独做 A/B 对比。

其余未处理项：

```text
B1：MoonpoolTerminalController.SetPosition 的 index 条件错误（正常 0..3 路径不触发）
B5：配置间隔无范围校验（设为 0 会每帧循环）
其他 CreateConsole/OnDisable 空值与生命周期风险
不改原 Mod 的 DLL、配置和资源
不包含探针、独立插件或每帧新增 Update
```

## 验证

合并前独立插件 + 探针在 Steam 环境实测：

```text
[DVSAOpt] installed
patched=True target=True invariant=True
textTotal=7246 textAllowed=714 textSkipped=6532
```

约 90% 的重复文本刷新被跳过；没有本插件异常。
合并进核心后尚未重新启动游戏，预期日志：

```text
[DVSAOpt] installed: VehicleStorageAccess.UpdateText throttled to 0.20s. CheckboxButton.Update not patched.
```

如果 60 秒内仍没有这条日志，检查目标 Mod 是否被加载，以及 `Player.log`/QModManager 日志中是否有 `[DVSAOpt]` 警告。

## 安装要求

```text
原 QMods\DockedVehicleStorageAccessSML 仍需安装
只保留 BepInEx\plugins\BaiChuanModdingCore
不要再安装 DockedVehicleStorageAccessOptimizations 或 DockedVehicleStorageAccessProbe
```

核心构建：247,808 B，SHA256 `CFF1394325809484ECC016665CE9308F0D6A65BDFD4B85CCF71241D2E1ACB7F8`。

## 回退

合并前的核心备份：

```text
rotabuild\_backups\BaiChuanModdingCore_20261213_1818\
  BaiChuanModdingCore.dll   (245,760 B, 78042B8B...)
```

旧独立插件与探针：

```text
rotabuild\_backups\DockedVehicleStorageAccessOptimizations_20261213_1818\
rotabuild\_backups\DockedVehicleStorageAccessProbe_20261213_1818\
```

回退时恢复旧核心 DLL，或删除核心内对应 Feature 后重新编译；原 Mod 始终未被修改。
`1.15.5` / `1.15.6` 包暂未同步，等后续统一处理。
