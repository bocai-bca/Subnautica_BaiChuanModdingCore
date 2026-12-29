using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace BaiChuanModdingCore.Features.AutoCpuAffinity
{
    // Windows x64, one processor group. Never expand the process's allowed mask.
    internal static class AutoCpuAffinityFeature
    {
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")]
        private static extern ushort GetActiveProcessorGroupCount();
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessAffinityMask(IntPtr process, out UIntPtr processMask, out UIntPtr systemMask);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessAffinityMask(IntPtr process, UIntPtr mask);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetLogicalProcessorInformationEx(int relationship, IntPtr buffer, ref uint size);

        internal static void Initialize(ConfigFile config, ManualLogSource log)
        {
            try
            {
                bool auto = config.Bind("AutoCpuAffinity", "AutoDetect", true,
                    "启动时自动选择最高性能等级的物理核心，每核使用一个逻辑处理器。关闭并设 OverrideCores=0 可保留系统调度。").Value;
                int count = config.Bind("AutoCpuAffinity", "OverrideCores", 0,
                    "正数优先于自动模式，按性能等级从高到低指定物理核心数。0 跟随 AutoDetect。修改后重启。").Value;
                if (!auto && count == 0)
                {
                    log.LogInfo("[AutoCpuAffinity] disabled");
                    return;
                }
                log.LogInfo("[AutoCpuAffinity] " + Apply(count));
            }
            catch (Exception e)
            {
                log.LogWarning("[AutoCpuAffinity] " + e.Message);
            }
        }

        private static ulong Current(IntPtr process)
        {
            if (!GetProcessAffinityMask(process, out var mask, out var system))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return mask.ToUInt64() & system.ToUInt64();
        }

        private static string Apply(int count)
        {
            if (IntPtr.Size != 8 || Environment.OSVersion.Platform != PlatformID.Win32NT ||
                GetActiveProcessorGroupCount() != 1)
                return "unsupported platform or processor groups; unchanged";
            var process = GetCurrentProcess();
            ulong original = Current(process);
            ulong target = Detect(original, count);
            if (target == 0 || (target & ~original) != 0)
                return $"unchanged mask=0x{original:X} requested={count} (invalid topology or core count)";
            if (target != original && !SetProcessAffinityMask(process, new UIntPtr(target)))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            ulong actual = Current(process);
            if (actual != target)
                throw new InvalidOperationException($"readback mismatch target=0x{target:X} actual=0x{actual:X}");
            return $"verified original=0x{original:X} mask=0x{actual:X} requested={count}";
        }

        private static ulong Detect(ulong allowed, int count)
        {
            const int RelationProcessorCore = 0;
            uint size = 0;
            GetLogicalProcessorInformationEx(RelationProcessorCore, IntPtr.Zero, ref size);
            if (size < 48 || size > 1024 * 1024) return 0;
            int capacity = (int)size;
            IntPtr data = Marshal.AllocHGlobal(capacity);
            try
            {
                if (!GetLogicalProcessorInformationEx(RelationProcessorCore, data, ref size))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                if (size > capacity) return 0;
                return Select(data, (int)size, allowed, count);
            }
            finally { Marshal.FreeHGlobal(data); }
        }

        // SYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX + PROCESSOR_RELATIONSHIP, x64.
        internal static ulong Select(IntPtr data, int size, ulong allowed, int count)
        {
            if (count < 0 || count > 64 || allowed == 0) return 0;
            var levels = new SortedDictionary<int, ulong>();
            ulong seen = 0;
            for (int offset = 0; offset < size;)
            {
                if (size - offset < 48 || Marshal.ReadInt32(data, offset) != 0) return 0;
                int length = Marshal.ReadInt32(data, offset + 4);
                if (length < 48 || length > size - offset ||
                    Marshal.ReadInt16(data, offset + 30) != 1 ||
                    Marshal.ReadInt16(data, offset + 40) != 0) return 0;
                ulong core = unchecked((ulong)Marshal.ReadInt64(data, offset + 32));
                if (core == 0 || (seen & core) != 0) return 0;
                seen |= core;
                ulong available = core & allowed;
                if (available != 0)
                {
                    int rank = -Marshal.ReadByte(data, offset + 9);
                    levels.TryGetValue(rank, out ulong bits);
                    levels[rank] = bits | (available & unchecked(0UL - available));
                }
                offset += length;
            }
            if ((allowed & ~seen) != 0) return 0;
            ulong selected = 0;
            foreach (ulong level in levels.Values)
            {
                if (count == 0) return (level & (level - 1)) == 0 ? 0 : level;
                for (ulong bits = level; bits != 0; bits &= bits - 1)
                {
                    selected |= bits & unchecked(0UL - bits);
                    if (--count == 0) return selected;
                }
            }
            return 0;
        }
    }
}
