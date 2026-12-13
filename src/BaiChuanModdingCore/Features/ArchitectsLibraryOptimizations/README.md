# ArchitectsLibraryOptimizations（已并入 BaiChuanModdingCore）

合并自独立插件 `ArchitectsLibraryOptimizations` 1.2.1，目标 Mod 仍是
`QMods\ArchitectsLibrary`；不修改原 DLL，也不要求额外加载独立优化插件。

## 入口

```text
BaiChuanModdingCore.Awake()
  → ArchitectsLibraryOptimizationsFeature.Initialize(harmony, Logger, this)
  → WaitAndPatch() 每 0.5 秒查找一次，最多 60 秒
```

ArchitectsLibrary 不是核心依赖，缺失时只写一条警告：

```text
[ALOpt] ArchitectsLibrary.BuilderPatches not found; skip.
```

## 优化内容

### 1. BuilderPatches.Txt 缓存

原版在可缩放建造提示路径中反复拼接本地化字符串：

```text
BuilderPatches.Txt
```

现在首次访问后缓存结果，`Builder.End` / `Builder.TryPlace` 后清空缓存，下一次重新取。
只缓存文本，不改变提示触发频率，也不改变翻译内容。

### 2. UpdateAllowedPostfix 的障碍 List 复用

原版在可缩放/可吸附建造时每帧执行：

```text
new List<GameObject>()
Builder.GetObstacles(...)
```

Transpiler 把 `new List<GameObject>()` 替换为共享的
`ArchitectsLibraryOptimizationsFeature.ReusableObstacles`，减少每帧 List 分配。
原逻辑仍负责填充、判断和清空；模式匹配失败时保留原版逻辑并写警告。

### 3. OxygenFieldVolume.GenerateLights 限灯

原版按 3 米网格给大型氧气场生成点光源，超大基地可产生数千个 Light。
现在保留原场的颜色/强度/范围字段，但：

```text
最多 32 盏
按 bounds 自动增大 step
range 至少为 step * 0.75，避免灯之间出现黑缝
LightShadows.None
LightRenderMode.ForceVertex
```

大型氧气场会明显减少灯光数量，属于画质/性能取舍；普通房间通常达不到上限，
外观基本不变。若反射字段缺失或创建过程异常，自动回退原版并写警告。

### 4. GenerateOxygenField.OnDisable 生命周期保护

原版 `OnDisable` 销毁氧气场对象后，`InvokeRepeating("UpdateState")` 仍可能继续触发。
Prefix 在 `OnDisable` 前执行：

```text
CancelInvoke("UpdateState")
```

只取消重复调用，不改变氧气场正常启用逻辑。

## 未处理

```text
B1：BuilderPatches.UpdateAllowedPostfix 的原有吸附判断/性能结构未重写
B5：其他 ArchitectsLibrary 帧方法未做缓存或降频
不改原 Mod 的 DLL、配置和资源
不包含探针、独立插件或每帧新增 Update
```

## 日志

正常：

```text
[ALOpt] installed: BuilderPatches.Txt cached; obstacle list reused.
[ALOpt] oxygen field light cap installed.
[ALOpt] oxygen field lifecycle guard installed.
[ALOpt] oxygen lights capped: 30 (requested=30, step=8, range=6.0, size=20x15x39, instance=...)
[ALOpt] oxygen field lifecycle guard fired: ...
```

异常/回退：

```text
[ALOpt] BuilderPatches.Txt or UpdateAllowedPostfix not found; skip.
[ALOpt] OxygenFieldVolume.GenerateLights not found; light cap skipped.
[ALOpt] GenerateOxygenField.OnDisable not found; lifecycle guard skipped.
[ALOpt] OxygenLightPatch failed, original runs: ...
```

## 安装要求

```text
原 QMods\ArchitectsLibrary 仍需安装
只保留 BepInEx\plugins\BaiChuanModdingCore
不要再安装 ArchitectsLibraryOptimizations 或 ArchitectsLibraryOptimizationsProbe
```

## 回退

合并前的核心备份：

```text
rotabuild\_backups\ArchitectsLibraryMerge_20261213\
  BaiChuanModdingCore_236544_82BA.dll
```

旧独立插件与探针也从 `BepInEx\plugins` 移到了同一备份目录。
