using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

namespace BaiChuanModdingCore.Features.EcoceanPerf
{
	/// <summary>
	/// Keep shield guards only. Final target caching skipped live grapple checks (11/25).
	/// </summary>
	internal static class EcoceanPerfFeature
	{
		internal static ManualLogSource? Log;

		internal static void Initialize(Harmony harmony, ManualLogSource log)
		{
			Log = log;
			Patches.Install(harmony);
		}
	}

	internal static class Patches
	{
		private static readonly FieldInfo? SubRootLive =
			AccessTools.Field(typeof(SubRoot), "live");

		internal static void Install(Harmony harmony)
		{
			PatchShield(harmony, "StartSubShielded");
			PatchShield(harmony, "EndSubShielded");
			EcoceanPerfFeature.Log?.LogInfo("[EcoceanPerf] shield guards only");
		}

		private static void PatchShield(Harmony harmony, string methodName)
		{
			MethodInfo? method = AccessTools.Method(typeof(SubRoot), methodName);
			if (method == null)
			{
				EcoceanPerfFeature.Log?.LogWarning(
					"[EcoceanPerf] SubRoot." + methodName + " not found");
				return;
			}

			harmony.Patch(method, prefix: new HarmonyMethod(
				typeof(Patches).GetMethod(nameof(ShieldPrefix),
					BindingFlags.Static | BindingFlags.NonPublic)));
		}

		private static bool ShieldPrefix(object __instance)
		{
			// Ecocean 可能在无 LiveMixin 的 SubRoot 上调用护盾启停。
			// 原版直接访问 live，可能空引用。
			return __instance != null &&
				SubRootLive != null &&
				SubRootLive.GetValue(__instance) != null;
		}
	}
}
