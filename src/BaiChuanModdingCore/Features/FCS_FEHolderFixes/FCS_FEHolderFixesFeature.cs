#nullable disable
using System;
using System.Collections;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.FCS_FEHolderFixes
{
	/// <summary>
	/// FCS_FEHolder 1.0.1 的三处修复，独立于已停止加载的裸源码修改版：
	/// 1) TakeTank 改用 AddToInventorySync 并修正 fuel 写入对象；
	/// 2) OnHandClick 先完成 Setup 并守卫 _tankMesh 空引用；
	/// 3) LoadData 按当前存档目录跳过重复 JSON 读取。
	/// 不包含探针计数、调试日志或对 TryStoreTank 的额外改写。
	/// </summary>
	internal static class FCS_FEHolderFixesFeature
	{
		private const string ControllerTypeName = "MAC.FireExtinguisherHolder.Mono.FEHolderController";
		private const string ModTypeName = "MAC.FireExtinguisherHolder.Config.Mod";

		private static ManualLogSource _log;
		private static Harmony _harmony;
		private static FieldInfo _fuelField;
		private static FieldInfo _hasTankField;
		private static FieldInfo _tankMeshField;
		private static FieldInfo _initializedField;
		private static FieldInfo _saveDataField;
		private static MethodInfo _setupMethod;
		private static MethodInfo _getSaveFileDirectoryMethod;
		private static string _lastLoadedDirectory;
		private static bool _takePatched;
		private static bool _clickPatched;
		private static bool _loadPatched;
		private static bool _cacheSkipLogged;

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

			_log?.LogWarning("[FEHFix] FCS FEHolder target not found after 60s; no patch applied.");
		}

		private static Type FindType(string fullName)
		{
			Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
			for (int i = 0; i < assemblies.Length; i++)
			{
				Assembly assembly = assemblies[i];
				if (assembly == null)
					continue;

				Type type = assembly.GetType(fullName, false);
				if (type != null)
					return type;
			}

			return null;
		}

		private static bool TryPatch()
		{
			if (_takePatched && _clickPatched && _loadPatched)
				return true;

			Type controllerType = FindType(ControllerTypeName);
			Type modType = FindType(ModTypeName);
			if (controllerType == null || modType == null)
				return false;

			MethodInfo takeTank = controllerType.GetMethod(
				"TakeTank", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			MethodInfo onHandClick = controllerType.GetMethod(
				"OnHandClick", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			MethodInfo setup = controllerType.GetMethod(
				"Setup", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			MethodInfo loadData = modType.GetMethod(
				"LoadData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
			MethodInfo getSaveFileDirectory = modType.GetMethod(
				"GetSaveFileDirectory", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

			_fuelField = controllerType.GetField("_fuel", BindingFlags.Instance | BindingFlags.NonPublic);
			_hasTankField = controllerType.GetField("_hasTank", BindingFlags.Instance | BindingFlags.NonPublic);
			_tankMeshField = controllerType.GetField("_tankMesh", BindingFlags.Instance | BindingFlags.NonPublic);
			_initializedField = controllerType.GetField("_initialized", BindingFlags.Instance | BindingFlags.NonPublic);
			_saveDataField = modType.GetField("_fEHolderSaveData", BindingFlags.Static | BindingFlags.NonPublic);

			if (!IsVoidNoArgs(takeTank) || !IsVoidNoArgs(setup) ||
				onHandClick == null || onHandClick.IsStatic ||
				onHandClick.ReturnType != typeof(void) ||
				onHandClick.GetParameters().Length != 1 ||
				_fuelField == null || _fuelField.FieldType != typeof(float) ||
				_hasTankField == null || _hasTankField.FieldType != typeof(bool) ||
				_tankMeshField == null || _tankMeshField.FieldType != typeof(GameObject) ||
				_initializedField == null || _initializedField.FieldType != typeof(bool) ||
				_saveDataField == null || !_saveDataField.IsStatic ||
				!IsStaticVoidNoArgs(loadData) ||
				getSaveFileDirectory == null || !getSaveFileDirectory.IsStatic ||
				getSaveFileDirectory.ReturnType != typeof(string) ||
				getSaveFileDirectory.GetParameters().Length != 0)
			{
				_log?.LogWarning("[FEHFix] FCS FEHolder signature mismatch; no patch applied.");
				return true;
			}

			_setupMethod = setup;
			_getSaveFileDirectoryMethod = getSaveFileDirectory;

			try
			{
				if (!_takePatched)
				{
					MethodInfo takePrefix = typeof(FCS_FEHolderFixesFeature).GetMethod(
						nameof(TakeTankPrefix), BindingFlags.Static | BindingFlags.NonPublic);
					_harmony.Patch(takeTank, prefix: new HarmonyMethod(takePrefix));
					_takePatched = true;
				}

				if (!_clickPatched)
				{
					MethodInfo clickPrefix = typeof(FCS_FEHolderFixesFeature).GetMethod(
						nameof(OnHandClickPrefix), BindingFlags.Static | BindingFlags.NonPublic);
					_harmony.Patch(onHandClick, prefix: new HarmonyMethod(clickPrefix));
					_clickPatched = true;
				}

				if (!_loadPatched)
				{
					MethodInfo loadPrefix = typeof(FCS_FEHolderFixesFeature).GetMethod(
						nameof(LoadDataPrefix), BindingFlags.Static | BindingFlags.NonPublic);
					MethodInfo loadPostfix = typeof(FCS_FEHolderFixesFeature).GetMethod(
						nameof(LoadDataPostfix), BindingFlags.Static | BindingFlags.NonPublic);
					_harmony.Patch(loadData, prefix: new HarmonyMethod(loadPrefix), postfix: new HarmonyMethod(loadPostfix));
					_loadPatched = true;
				}

				if (_takePatched && _clickPatched && _loadPatched)
				{
					Version version = controllerType.Assembly.GetName().Version;
					_log?.LogInfo("[FEHFix] installed; targetVersion=" +
						(version != null ? version.ToString() : "") +
						" methods=TakeTank,OnHandClick,LoadData");
					return true;
				}
			}
			catch (Exception exception)
			{
				_log?.LogError("[FEHFix] patch failed: " + exception);
				return false;
			}

			return false;
		}

		private static bool IsVoidNoArgs(MethodInfo method)
		{
			return method != null && !method.IsStatic &&
				method.ReturnType == typeof(void) &&
				method.GetParameters().Length == 0;
		}

		private static bool IsStaticVoidNoArgs(MethodInfo method)
		{
			return method != null && method.IsStatic &&
				method.ReturnType == typeof(void) &&
				method.GetParameters().Length == 0;
		}

		private static bool OnHandClickPrefix(object __instance)
		{
			try
			{
				if (!(bool)_initializedField.GetValue(__instance))
				{
					_setupMethod.Invoke(__instance, null);
				}

				GameObject tankMesh = _tankMeshField.GetValue(__instance) as GameObject;
				if (tankMesh == null)
				{
					_log?.LogWarning("[FEHFix] Tank Mesh Not Found");
					return false;
				}

				return true;
			}
			catch (Exception exception)
			{
				_log?.LogError("[FEHFix] OnHandClick guard error: " + exception);
				return false;
			}
		}

		private static bool TakeTankPrefix(object __instance)
		{
			try
			{
				if (Inventory.main == null)
				{
					_log?.LogWarning("[FEHFix] Inventory.main is null; TakeTank skipped.");
					return false;
				}

				Vector2int itemSize = CraftData.GetItemSize(TechType.FireExtinguisher);
				if (!Inventory.main.HasRoomFor(itemSize.x, itemSize.y))
				{
					_log?.LogInfo("[FEHFix] InventoryFull");
					return false;
				}

				GameObject tank = CraftData.AddToInventorySync(TechType.FireExtinguisher, 1, false, false);
				if (tank == null)
				{
					return false;
				}

				FireExtinguisher extinguisher = tank.GetComponent<FireExtinguisher>();
				if (extinguisher == null)
				{
					_log?.LogError("[FEHFix] Added extinguisher has no FireExtinguisher component.");
					return false;
				}

				extinguisher.fuel = (float)_fuelField.GetValue(__instance);
				_hasTankField.SetValue(__instance, false);

				GameObject tankMesh = _tankMeshField.GetValue(__instance) as GameObject;
				if (tankMesh != null)
				{
					tankMesh.SetActive(false);
				}

				return false;
			}
			catch (Exception exception)
			{
				_log?.LogError("[FEHFix] TakeTank replacement error: " + exception);
				return false;
			}
		}

		private static string GetCurrentSaveDirectory()
		{
			if (_getSaveFileDirectoryMethod == null)
				return null;

			return _getSaveFileDirectoryMethod.Invoke(null, null) as string;
		}

		private static bool LoadDataPrefix()
		{
			try
			{
				string currentDirectory = GetCurrentSaveDirectory();
				object saveData = _saveDataField.GetValue(null);
				if (!string.IsNullOrEmpty(currentDirectory) &&
					!string.IsNullOrEmpty(_lastLoadedDirectory) &&
					string.Equals(currentDirectory, _lastLoadedDirectory, StringComparison.Ordinal) &&
					saveData != null)
				{
					if (!_cacheSkipLogged)
					{
						_cacheSkipLogged = true;
						_log?.LogInfo("[FEHFix] save data cache hit; skipping repeated LoadData.");
					}

					return false;
				}
			}
			catch (Exception exception)
			{
				_log?.LogWarning("[FEHFix] LoadData cache check failed: " + exception);
			}

			return true;
		}

		private static void LoadDataPostfix()
		{
			try
			{
				_lastLoadedDirectory = GetCurrentSaveDirectory();
			}
			catch (Exception exception)
			{
				_log?.LogWarning("[FEHFix] LoadData cache update failed: " + exception);
			}
		}
	}
}
