# EcoceanPerf（已并入 BaiChuanModdingCore）

原有两个独立 QMod（EcoceanShieldGuard、EcoceanFinalTargetCache）曾统一整合进核心。现已移除目标缓存，只保留护盾空引用保护。

代码独立放在：

```text
Features/EcoceanPerf/
```

## 入口

```text
BaiChuanModdingCore.Awake()
  → EcoceanPerfFeature.Initialize(harmony, Logger)
```

## 功能

### SubRoot 护盾空引用保护

Patch：

```text
SubRoot.StartSubShielded
SubRoot.EndSubShielded
```

只有当前实例非空、能够获取 `SubRoot.live` 字段且其值非空时，才允许执行原方法；否则跳过，避免 Ecocean 在无 LiveMixin 的 SubRoot 上启停护盾时发生空引用。

## 边界

```text
不修改 Ecocean 源码
不修改护盾数值
不再缓存 VoidTongueTag.getPriorityTarget，保留实时抓取判定
无每帧 Update
```

## 日志

```text
[EcoceanPerf] shield guards only
```

这是启动摘要，不代表两个护盾方法均已找到并成功打补丁。如果找不到某个方法，会分别记录：

```text
[EcoceanPerf] SubRoot.StartSubShielded not found
[EcoceanPerf] SubRoot.EndSubShielded not found
```
