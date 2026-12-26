#nullable disable
using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.TorpedoImprovementsFixes
{
	/// <summary>
	/// TorpedoImprovements 的两个异常路径最小守卫：停靠时缺失鱼雷舱节点会 NRE，
	/// Reset 在图标未创建/数量不一致时会越界。保留原版正常路径，只在异常条件跳过。
	/// 不补丁 CreateIcons / onToggle；此前的去重尝试曾导致中央鱼雷型号显示消失。
	/// </summary>
	internal static class TorpedoImprovementsFixesFeature
	{
		private static readonly string[] DockNodeNames = new string[]
		{
			"TorpedoSiloLeft",
			"TorpedoSiloRight",
			"TorpedoSiloUpperLeft",
			"TorpedoSiloUpperRight"
		};

		private static ManualLogSource _log;
		private static Harmony _harmony;
		private static Assembly _modAssembly;
		private static FieldInfo _iconsField;

		internal static void Initialize(Harmony harmony, ManualLogSource log, MonoBehaviour host)
		{
			_harmony = harmony;
			_log = log;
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

			_log?.LogWarning("[TIPFix] TorpedoImprovements target methods not found within 60s; no patches applied.");
		}

		private static Assembly FindModAssembly()
		{
			if (_modAssembly != null)
				return _modAssembly;

			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			for (int i = 0; i < assemblies.Length; i++)
			{
				Assembly assembly = assemblies[i];
				if (assembly != null && assembly.GetName().Name == "TorpedoImprovements")
				{
					_modAssembly = assembly;
					return assembly;
				}
			}

			return null;
		}

		private static bool IsDockPostfix(MethodInfo method)
		{
			if (method == null || !method.IsStatic || method.ReturnType != typeof(void))
				return false;

			ParameterInfo[] parameters = method.GetParameters();
			return parameters.Length == 3
				&& parameters[0].ParameterType == typeof(SeaMoth)
				&& parameters[1].ParameterType == typeof(bool)
				&& parameters[2].ParameterType == typeof(Vehicle.DockType);
		}

		private static bool IsResetMethod(MethodInfo method)
		{
			if (method == null || method.IsStatic || method.ReturnType != typeof(void))
				return false;

			ParameterInfo[] parameters = method.GetParameters();
			return parameters.Length == 1 && parameters[0].ParameterType == typeof(SeaMoth);
		}

		private static bool TryPatch()
		{
			Assembly assembly = FindModAssembly();
			if (assembly == null)
				return false;

			Type dockPatchType = assembly.GetType("TorpedoImprovements.Patches.Seamoth_Patches+SeaMoth_OnDockedChanged_Patch", false);
			Type hudType = assembly.GetType("TorpedoImprovements.TorpedoHud", false);
			if (dockPatchType == null || hudType == null)
				return false;

			MethodInfo dockPostfix = dockPatchType.GetMethod(
				"Postfix",
				BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			MethodInfo resetMethod = hudType.GetMethod(
				"Reset",
				BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
				null,
				new Type[] { typeof(SeaMoth) },
				null);
			FieldInfo iconsField = hudType.GetField("icons", BindingFlags.Instance | BindingFlags.NonPublic);

			if (!IsDockPostfix(dockPostfix) || !IsResetMethod(resetMethod) || iconsField == null || iconsField.FieldType == null)
			{
				_log?.LogWarning("[TIPFix] TorpedoImprovements target signature mismatch; no patches applied.");
				return true;
			}

			try
			{
				MethodInfo dockPrefix = typeof(TorpedoImprovementsFixesFeature).GetMethod(
					"DockPrefix", BindingFlags.Static | BindingFlags.NonPublic);
				MethodInfo resetPrefix = typeof(TorpedoImprovementsFixesFeature).GetMethod(
					"ResetPrefix", BindingFlags.Static | BindingFlags.NonPublic);
				if (dockPrefix == null || resetPrefix == null)
				{
					_log?.LogError("[TIPFix] Prefix methods are missing; no patches applied.");
					return true;
				}

				_iconsField = iconsField;
				_harmony.Patch(dockPostfix, new HarmonyMethod(dockPrefix));
				_harmony.Patch(resetMethod, new HarmonyMethod(resetPrefix));

				Version version = assembly.GetName().Version;
				_log?.LogInfo("[TIPFix] installed; dock=Postfix guard, reset=Reset mismatch guard only, icons=original; mod=" +
					(version != null ? version.ToString() : ""));
				return true;
			}
			catch (Exception exception)
			{
				_log?.LogError("[TIPFix] patch failed: " + exception);
				return true;
			}
		}

		private static bool DockPrefix(SeaMoth __0, bool __1, Vehicle.DockType __2)
		{
			try
			{
				if (__0 == null)
					return false;

				for (int i = 0; i < DockNodeNames.Length; i++)
				{
					Transform node = __0.transform.Find(DockNodeNames[i]);
					if (node == null)
						continue;

					Collider collider = node.GetComponent<Collider>();
					if (collider == null)
						continue;

					collider.enabled = (int)__2 != 2;
				}
			}
			catch (Exception exception)
			{
				_log?.LogError("[TIPFix] DockPrefix error: " + exception);
			}

			// 原版 Postfix 在节点或 Collider 缺失时会抛 NRE；这里完成同样的
			// collider 更新后跳过原 Postfix。
			return false;
		}

		private static bool ResetPrefix(object __instance, SeaMoth seamoth)
		{
			try
			{
				if (__instance == null || seamoth == null || seamoth.torpedoTypes == null)
					return false;

				IList icons = _iconsField != null ? _iconsField.GetValue(__instance) as IList : null;
				if (icons == null || icons.Count != seamoth.torpedoTypes.Length)
				{
					// 图标未创建或数量不一致时原版 Reset 会越界；交给 HUD 的
					// Update 在激活时重建图标。
					return false;
				}

				// 正常路径完整保留原版 SetTechType / Refresh。
				return true;
			}
			catch (Exception exception)
			{
				_log?.LogError("[TIPFix] ResetPrefix error: " + exception);
				return false;
			}
		}
	}
}
