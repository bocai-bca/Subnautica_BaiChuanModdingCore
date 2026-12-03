# CustomBatteriesFixes

CustomBatteries 的性能补丁，已并入 BaiChuanModdingCore，不修改原 Mod DLL。

## 优化内容

- 跳过 `CustomBatteries.Patches.EnergyMixinPatcher.AddCustomModels` 的预克隆：
  原版会在每个 `EnergyMixin` 上，为 47 个自定义 Battery 和 47 个自定义 PowerCell
  各创建一个隐藏模型（约 94 个/对象）。
- 改为在 `EnergyMixin.NotifyHasBattery` 真正装备自定义电池/动力电池时，只为当前
  TechType 创建一个模型，并追加到 `batteryModels`；原版随后按 TechType 激活。
- 兼容列表、电量、配方、CC2、原 Mod 的物品逻辑均不变；首次装备某自定义电池会有
  一次与原版相同的模型创建，之后复用。

## 前置

- BepInEx 5.4.15（游戏现有）
- HarmonyX / 0Harmony
- CustomBatteries 原 Mod（QMods）

## 安装

核心已包含本功能，不再加载独立 `CustomBatteriesFixes.dll`。独立版保留在
`_backups/CustomBatteriesFixes_MergedCore_20261203/`，不能与核心同时加载。

## 说明

- 原 `AddCustomModels` 被 Prefix 跳过，因此不会再为每个 EnergyMixin 预克隆
  47+47 个模型。
- `NotifyHasBattery` 在首次装备自定义电池/动力电池时创建对应模型；之后复用。
- 若目标 EnergyMixin 缺少普通/离子基础模型，与原版一样不会创建，也不影响装备逻辑。
- 本功能不新增 `Update`/`LateUpdate`/`FixedUpdate`，不进行全场景查询。
