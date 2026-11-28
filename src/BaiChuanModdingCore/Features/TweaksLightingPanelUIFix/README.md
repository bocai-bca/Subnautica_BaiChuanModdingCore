# TweaksLightingPanelUIFix

只保留 Tweaks and Fixes 原本在 Cyclops 断电时隐藏灯光面板 UI 的效果，不接管整个 `CyclopsLightingPanel.Update`。

## 行为

原版 `Update` 继续负责：

```text
电源检查
外部灯开关
prevPowerRelayState 维护
```

本功能仅 Postfix 监听：

```text
上次有电 → 本次没电
```

这时执行：

```text
uiPanel.SetBool("PanelActive", false)
Invoke("ButtonsOff", 0f)
```

## 性能

```text
一个 Harmony Postfix
每个 CyclopsLightingPanel 每帧一次
ConditionalWeakTable 查询
只在断电瞬间操作 UI
```

无 Update，无配置，无持续分配。

## 合并与独立

本功能已合并进 BaiChuanModdingCore。

补丁包中保留独立版：

```text
可选独立插件\TweaksLightingPanelUIFix\
```

独立版用于不安装核心的环境。

不要在核心已安装时再加载独立版，  
否则同一个 `CyclopsLightingPanel.Update` 会有两个 Postfix。
