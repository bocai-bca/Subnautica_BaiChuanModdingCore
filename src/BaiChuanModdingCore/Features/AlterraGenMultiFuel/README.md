# AlterraGenMultiFuel

让 FCS_EnergySolutions 的 AlterraGen 多个燃料并行消耗。

## 作用

FCS 原版 `ProducePower` 使用累计阈值，  
一次可能连续移除多个燃料，且没有按燃料分别记录剩余能量。

本功能：

```text
为每个 AlterraGen 维护燃料剩余能量
每帧让容器内所有燃料同时消耗
燃料耗尽后才从容器移除
```

分配公式参考 BetterBioReactor：

```text
perItem = requested / MaxSlots * 2
cap = itemMultiplier * perItem
```

## 缓存

```text
charges 字典
TechType → multiplier
MaxSlots
OnContainerUpdate
container 引用
remove 列表
```

`SyncState` 保留全量比较，  
因为玩家可以随时添加或取出燃料，  
索引必须和容器保持一致。

## 配置

```text
[AlterraGenMultiFuel.General]
Enable = true
```

## 依赖

可选依赖：

```text
FCS_EnergySolutions
```

通过反射接入，  
没有 FCS 时核心不会报错，只会在启动后超时退出。

## 合并与独立

本功能已合并进 BaiChuanModdingCore。

补丁包中保留独立版：

```text
可选独立插件\AlterraGenMultiFuel\
```

独立版用于不安装核心的环境。

不要同时加载：

```text
BaiChuanModdingCore
可选独立插件\AlterraGenMultiFuel
```

否则 `ProducePower` 会被两个 Prefix 同时 Patch。
