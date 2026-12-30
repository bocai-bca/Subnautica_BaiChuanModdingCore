# AutoCpuAffinity（已并入 BaiChuanModdingCore）

原独立 BepInEx 插件已整合进核心，代码独立放在：

```text
Features/AutoCpuAffinity/
```

## 入口

```text
BaiChuanModdingCore.Awake()
  → AutoCpuAffinityFeature.Initialize(Config, Logger)
  → Apply(OverrideCores)
```

启动时执行一次，核心 `Update()` 不参与本功能，不再使用协程等待 PerformanceBooster。

## 配置

```ini
; BepInEx/config/net.bcasoft.baichuanmoddingcore.cfg
[AutoCpuAffinity]
AutoDetect = true
OverrideCores = 0
```

旧独立插件的 `com.baichuan.autocpuaffinity.cfg` 不再读取。修改配置后需要重启游戏。

- `AutoDetect = true`、`OverrideCores = 0`：自动选择当前允许使用的最高性能等级物理核心，每个物理核心使用一个逻辑处理器；该等级只有一个可用物理核心时不修改。
- `OverrideCores > 0`：优先于自动模式，按性能等级从高到低选择指定数量的可用物理核心，每核仍使用一个逻辑处理器。
- `AutoDetect = false` 且 `OverrideCores = 0`：关闭本功能，不设置进程亲和性。
- 核心数量无效（包括负数、大于 64 或超过可用物理核心数）或拓扑无法识别时，不修改亲和性。

## 它做什么

```text
读取当前进程允许使用的 CPU 亲和性掩码
→ 检测物理核心与性能等级
→ 从原有允许范围内选择逻辑处理器
→ 直接设置游戏进程 CPU 亲和性
→ 读回掩码并验证
```

不再依赖、等待或调用 PerformanceBooster，也不再修改其配置或安装防覆盖 guard。

## 边界

- 仅支持 Windows 64 位、单处理器组环境；不支持的环境保持原状。
- 不扩大进程原有允许使用的逻辑处理器范围。
- 只在启动时进行设置；不持续监控亲和性。其他插件之后仍可能修改它。
- 不直接修改游戏、载具、制造或其他核心功能。

## 验证与回退

启动游戏后查看 BepInEx 日志中带有 `[AutoCpuAffinity]` 的记录：

- `verified original=... mask=... requested=...`：启动时读回验证通过。
- `unchanged mask=...`：拓扑或请求核心数无效，未设置亲和性。
- `unsupported platform or processor groups; unchanged`：当前环境不支持，未设置亲和性。
- `disabled`：本功能已关闭。

如需关闭本功能，将 `AutoDetect = false` 和 `OverrideCores = 0` 写入配置后重启游戏。若同时安装了 PerformanceBooster，需另行确认其是否在本功能执行后修改进程亲和性。
