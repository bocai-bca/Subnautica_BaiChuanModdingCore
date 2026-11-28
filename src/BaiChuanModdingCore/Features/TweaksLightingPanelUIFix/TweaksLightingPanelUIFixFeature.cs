using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace BaiChuanModdingCore.Features.TweaksLightingPanelUIFix
{
	/// <summary>
	/// 只保留 Tweaks and Fixes 在 Cyclops 断电时隐藏灯光面板 UI 的额外效果。
	/// 电源检查和外部灯开关仍由原版 CyclopsLightingPanel.Update 负责。
	/// </summary>
	internal static class TweaksLightingPanelUIFixFeature
	{
		private sealed class State
		{
			internal bool Initialized;
			internal bool Powered;
		}

		private static readonly ConditionalWeakTable<CyclopsLightingPanel, State> States =
			new ConditionalWeakTable<CyclopsLightingPanel, State>();

		private static ManualLogSource? _log;
		private static bool _errorLogged;

		internal static void Initialize(Harmony harmony, ManualLogSource log)
		{
			_log = log;
			try
			{
				MethodInfo? update = AccessTools.Method(
					typeof(CyclopsLightingPanel), "Update");
				if (update == null)
				{
					_log?.LogWarning("[TweaksLightingPanelUIFix] CyclopsLightingPanel.Update not found");
					return;
				}

				harmony.Patch(update, postfix: new HarmonyMethod(
					typeof(TweaksLightingPanelUIFixFeature).GetMethod(
						nameof(Postfix),
						BindingFlags.Static | BindingFlags.NonPublic)));
				_log?.LogInfo("[TweaksLightingPanelUIFix] installed");
			}
			catch (Exception ex)
			{
				_log?.LogWarning("[TweaksLightingPanelUIFix] install failed: " + ex.Message);
			}
		}

		private static void Postfix(CyclopsLightingPanel __instance)
		{
			try
			{
				OnPanelUpdate(__instance);
			}
			catch (Exception ex)
			{
				if (!_errorLogged)
				{
					_errorLogged = true;
					_log?.LogWarning("[TweaksLightingPanelUIFix] update failed: " + ex.Message);
				}
			}
		}

		private static void OnPanelUpdate(CyclopsLightingPanel panel)
		{
			if (panel == null || panel.cyclopsRoot == null ||
				panel.cyclopsRoot.powerRelay == null)
			{
				return;
			}

			bool powered = panel.cyclopsRoot.powerRelay.IsPowered();
			State state = States.GetOrCreateValue(panel);

			if (!state.Initialized)
			{
				state.Initialized = true;
				state.Powered = powered;
				return;
			}

			if (state.Powered && !powered)
			{
				if (panel.uiPanel != null)
				{
					panel.uiPanel.SetBool("PanelActive", false);
					panel.Invoke("ButtonsOff", 0f);
				}
			}

			state.Powered = powered;
		}
	}
}
