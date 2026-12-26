#nullable disable
using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.TorpedoShotNullGuard
{
	/// <summary>
	/// Tweaks_Fixes.Vehicle_patch.TorpedoShotPrefix 在 torpedoType 为 null 时先解引用再判空。
	/// TorpedoImprovements 的 SeaMoth.OnUpgradeModuleUse 在找不到匹配鱼雷时会传入 null，
	/// 原版 Vehicle.TorpedoShot 能处理这个空值。这里只在 Tweaks 前缀入口加一个最小空值守卫：
	/// 跳过 Tweaks 的前缀 body，让 Tweaks 前缀返回 true，由原版方法接手。
	/// 不修改 TorpedoShotPostfix：它不使用 torpedoType，null 路径也不会进入它。
	/// </summary>
	internal static class TorpedoShotNullGuardFeature
	{
		private static ManualLogSource _log;
		private static Harmony _harmony;

		internal static void Initialize(Harmony harmony, ManualLogSource log, MonoBehaviour host)
		{
			_log = log;
			_harmony = harmony;
			host.StartCoroutine(WaitAndPatch());
		}

		private static IEnumerator WaitAndPatch()
		{
			for (int i = 0; i < 120; i++)
			{
				if (TryPatch())
					yield break;

				yield return new WaitForSecondsRealtime(0.5f);
			}

			_log?.LogWarning("[TSNG] Tweaks_Fixes.Vehicle_patch.TorpedoShotPrefix not found after 60s; no patch applied.");
		}

		private static Assembly FindTweaksAssembly()
		{
			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			for (int i = 0; i < assemblies.Length; i++)
			{
				Assembly assembly = assemblies[i];
				if (assembly != null && assembly.GetName().Name == "Tweaks and Fixes")
					return assembly;
			}

			return null;
		}

		private static bool IsPrefixSignature(MethodInfo method)
		{
			if (method == null)
				return false;

			ParameterInfo[] parameters = method.GetParameters();
			return parameters.Length == 5
				&& parameters[0].ParameterType == typeof(Vehicle)
				&& parameters[1].ParameterType == typeof(ItemsContainer)
				&& parameters[2].ParameterType == typeof(TorpedoType).MakeByRefType()
				&& parameters[3].ParameterType == typeof(Transform)
				&& parameters[4].ParameterType == typeof(bool).MakeByRefType();
		}

		private static bool TryPatch()
		{
			Assembly assembly = FindTweaksAssembly();
			if (assembly == null)
				return false;

			Type vehiclePatch = assembly.GetType("Tweaks_Fixes.Vehicle_patch", false);
			if (vehiclePatch == null)
				return false;

			MethodInfo target = null;
			MethodInfo[] methods = vehiclePatch.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
			for (int i = 0; i < methods.Length; i++)
			{
				MethodInfo method = methods[i];
				if (method.Name == "TorpedoShotPrefix" && IsPrefixSignature(method))
				{
					target = method;
					break;
				}
			}

			if (target == null)
			{
				_log?.LogWarning("[TSNG] Tweaks_Fixes.Vehicle_patch.TorpedoShotPrefix signature mismatch; no patch applied.");
				return true;
			}

			try
			{
				MethodInfo guard = typeof(TorpedoShotNullGuardFeature).GetMethod(
					"PrefixGuard", BindingFlags.Static | BindingFlags.NonPublic);
				if (guard == null)
				{
					_log?.LogWarning("[TSNG] PrefixGuard method not found; no patch applied.");
					return true;
				}

				_harmony.Patch(target, prefix: new HarmonyMethod(guard));
				Version version = assembly.GetName().Version;
				_log?.LogInfo("[TSNG] installed; targetVersion=" +
					(version != null ? version.ToString() : "") +
					" prefix=TorpedoShotPrefix");
				return true;
			}
			catch (Exception exception)
			{
				_log?.LogError("[TSNG] patch failed: " + exception);
				return false;
			}
		}

		private static bool PrefixGuard(
			Vehicle __0,
			ItemsContainer __1,
			ref TorpedoType __2,
			Transform __3,
			ref bool __result)
		{
			if (__2 != null)
				return true;

			__result = true;
			return false;
		}
	}
}
