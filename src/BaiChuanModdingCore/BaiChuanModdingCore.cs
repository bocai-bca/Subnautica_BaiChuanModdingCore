using System;
using System.Reflection;
using BaiChuanModdingCore.Features.AchievementFontFix;
using BaiChuanModdingCore.Features.AlterraGenMultiFuel;
using BaiChuanModdingCore.Features.AnthVoidTentacleFix;
using BaiChuanModdingCore.Features.ArchitectsLibraryOptimizations;
using BaiChuanModdingCore.Features.AquariumOverflowResearchStation;
using BaiChuanModdingCore.Features.ArenaTeleportBlocker;
using BaiChuanModdingCore.Features.AuroraSecondExplosion;
using BaiChuanModdingCore.Features.AutoCpuAffinity;
using BaiChuanModdingCore.Features.BlueprintTrackerPerf;
using BaiChuanModdingCore.Features.BuildingTweaksPerf;
using BaiChuanModdingCore.Features.CameraDroneRepairFixes;
using BaiChuanModdingCore.Features.CameraDroneShieldFixes;
using BaiChuanModdingCore.Features.CameraDroneSpeedFixes;
using BaiChuanModdingCore.Features.CameraDroneStasisFixes;
using BaiChuanModdingCore.Features.CameraDroneUpgradesFixes;
using BaiChuanModdingCore.Features.AuroresourceFixes;
using BaiChuanModdingCore.Features.ChargerWirelessChargingFixes;
using BaiChuanModdingCore.Features.ConfigurableChunkDropsFixes;
using BaiChuanModdingCore.Features.CustomBatteriesFixes;
using BaiChuanModdingCore.Features.CustomBeaconsFixes;
using BaiChuanModdingCore.Features.CyclopsBioReactorFixes;
using BaiChuanModdingCore.Features.CyclopsAutoZapperLavaLarvaFix;
using BaiChuanModdingCore.Features.CyclopsCameraDroneFixes;
using BaiChuanModdingCore.Features.CyclopsLaserCannonOptimizations;
using BaiChuanModdingCore.Features.CyclopsThermalUpgradesOptimizations;
using BaiChuanModdingCore.Features.DADTankSubPackOptimizations;
using BaiChuanModdingCore.Features.DecorationsModScanFix;
using BaiChuanModdingCore.Features.DockedVehicleStorageAccessOptimizations;
using BaiChuanModdingCore.Features.EquippableItemIconsOptimizations;
using BaiChuanModdingCore.Features.EquivalentExchangeOptimizations;
using BaiChuanModdingCore.Features.DeExtinctionOptimizations;
using BaiChuanModdingCore.Features.StasisRifleFixAttachPoseFix;
using BaiChuanModdingCore.Features.LeviathanListExpander;
using BaiChuanModdingCore.Features.CreatureHpFix;
using BaiChuanModdingCore.Features.EasyCraftCreativeFix;
using BaiChuanModdingCore.Features.EcoceanPerf;
using BaiChuanModdingCore.Features.SeamothModuleCompat;
using BaiChuanModdingCore.Features.SeamothEnhancementUIOptimizations;
using BaiChuanModdingCore.Features.SocknauticaArenaDeath;
using BaiChuanModdingCore.Features.SocknauticaArenaWarning;
using BaiChuanModdingCore.Features.SocknauticaPdaEntries;
using BaiChuanModdingCore.Features.LookRotationGuard;
using BaiChuanModdingCore.Features.MosasaurusSpawnPoints;
using BaiChuanModdingCore.Features.PrawnSuitFabricator;
using BaiChuanModdingCore.Features.ResourceTrackerGuard;
using BaiChuanModdingCore.Features.TankModuleInstaller;
using BaiChuanModdingCore.Features.TooltipRainbowGradient;
using BaiChuanModdingCore.Features.TorpedoImprovementsFixes;
using BaiChuanModdingCore.Features.TorpedoShotNullGuard;
using BaiChuanModdingCore.Features.ExplosiveTorpedoFixes;
using BaiChuanModdingCore.Features.FCS_FEHolderFixes;
using BaiChuanModdingCore.Features.TweaksLightingPanelUIFix;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace BaiChuanModdingCore
{
	[BepInPlugin("net.bcasoft.baichuanmoddingcore", "BaiChuanModdingCore", "0.1.3.0")]
	public class BaiChuanModdingCore : BaseUnityPlugin
	{
		internal Harmony harmony = new("net.bcasoft.baichuanmoddingcore");
		
		private void Awake()
		{
			Instance = this;
			logger = Logger;
			PrawnSuitFabricatorFeature.Initialize(Config, Logger);
			AutoCpuAffinityFeature.Initialize(Config, Logger);
			MosasaurusSpawnPointsFeature.Initialize(Logger, this);
			TooltipRainbowGradientFeature.Initialize(Config, Logger);
			TankModuleInstallerFeature.Initialize(Logger);
			LookRotationGuardPatch.Initialize(Logger);
			ResourceTrackerGuardPatch.Initialize(Logger);
			AchievementFontFixFeature.Initialize(harmony, Logger);
			AquariumOverflowResearchStationFeature.Initialize(harmony, Logger);
			ArenaTeleportBlockerFeature.Initialize(Config, harmony, Logger, this);
			AuroraSecondExplosionFeature.Initialize(Config, Logger, this);
			LeviathanListExpanderFeature.Initialize(Config, harmony, Logger, this);
			CreatureHpFixFeature.Initialize(Logger, this);
			AnthVoidTentacleFixFeature.Initialize(harmony, Logger);
			EasyCraftCreativeFixFeature.Initialize(harmony, Logger);
			BuildingTweaksPerfFeature.Initialize(harmony, Logger);
			BlueprintTrackerPerfFeature.Initialize(harmony, Logger);
			ArchitectsLibraryOptimizationsFeature.Initialize(harmony, Logger, this);
			DecorationsModScanFixFeature.Initialize(harmony, Logger, this);
			EcoceanPerfFeature.Initialize(harmony, Logger);
			SeamothModuleCompatFeature.Initialize(harmony, Logger);
			SeamothEnhancementUIOptimizationsFeature.Initialize(harmony, Logger, this);
			CameraDroneRepairFixesFeature.Initialize(harmony, Logger, this);
			CameraDroneShieldFixesFeature.Initialize(harmony, Logger, this);
			CameraDroneSpeedFixesFeature.Initialize(harmony, Logger, this);
			CameraDroneStasisFixesFeature.Initialize(harmony, Logger, this);
			CameraDroneUpgradesFixesFeature.Initialize(harmony, Logger, this);
			ChargerWirelessChargingFixesFeature.Initialize(harmony, Logger, this);
			AuroresourceFixesFeature.Initialize(harmony, Logger, this);
			ConfigurableChunkDropsFixesFeature.Initialize(harmony, Logger, this);
			CustomBatteriesFixesFeature.Initialize(harmony, Logger, this);
			CustomBeaconsFixesFeature.Initialize(harmony, Logger, this);
			CyclopsBioReactorFixesFeature.Initialize(harmony, Logger, this);
			StasisRifleFixAttachPoseFixFeature.Initialize(harmony, Logger, this);
			CyclopsAutoZapperLavaLarvaFixFeature.Initialize(harmony, Logger, this);
			CyclopsCameraDroneFixesFeature.Initialize(harmony, Logger, this);
			CyclopsLaserCannonOptimizationsFeature.Initialize(harmony, Logger, this);
			CyclopsThermalUpgradesOptimizationsFeature.Initialize(harmony, Logger, this);
			DADTankSubPackOptimizationsFeature.Initialize(harmony, Logger, this);
			DockedVehicleStorageAccessOptimizationsFeature.Initialize(harmony, Logger, this);
			EquippableItemIconsOptimizationsFeature.Initialize(harmony, Logger, this);
			EquivalentExchangeOptimizationsFeature.Initialize(harmony, Logger, this);
			DeExtinctionOptimizationsFeature.Initialize(harmony, Logger, this);
			SocknauticaPdaEntriesFeature.Initialize(harmony, Logger);
			SocknauticaArenaWarningFeature.Initialize(harmony, Logger);
			SocknauticaArenaDeathFeature.Initialize(harmony, Logger);
			AlterraGenMultiFuelFeature.Initialize(Config, harmony, Logger, this);
			TorpedoShotNullGuardFeature.Initialize(harmony, Logger, this);
			TorpedoImprovementsFixesFeature.Initialize(harmony, Logger, this);
			ExplosiveTorpedoFixesFeature.Initialize(harmony, Logger, this);
			FCS_FEHolderFixesFeature.Initialize(harmony, Logger, this);
			TweaksLightingPanelUIFixFeature.Initialize(harmony, Logger);
			try
			{
				HarmonyMethod prefix = new(typeof(Patch_CraftData).GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public));
				harmony.Patch(typeof(CraftData).GetMethod("GetPrefabForTechType", BindingFlags.Public | BindingFlags.Static), prefix,new HarmonyMethod(typeof(Patch_CraftData).GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public)));
				harmony.Patch(typeof(CraftData).GetMethod("GetPrefabForTechTypeAsync", BindingFlags.Public | BindingFlags.Static, null, [typeof(TechType), typeof(bool)], null), prefix,new HarmonyMethod(typeof(Patch_CraftData).GetMethod("PostfixAsync", BindingFlags.Static | BindingFlags.Public)));
				harmony.Patch(typeof(MainMenuMusic).GetMethod("Play", BindingFlags.Public | BindingFlags.Static), null, new HarmonyMethod(typeof(MainMenuMusicModded).GetMethod("PlayPostfix", BindingFlags.Static | BindingFlags.Public)));
				harmony.Patch(typeof(MainMenuMusic).GetMethod("Stop", BindingFlags.Public | BindingFlags.Static), null, new HarmonyMethod(typeof(MainMenuMusicModded).GetMethod("StopPostfix", BindingFlags.Static | BindingFlags.Public)));
				CreaturePatches.DoPatch(harmony);
				harmony.PatchAll();
			}
			catch (Exception e)
			{
				Console.WriteLine(e);
				throw;
			}
			if (!MainMenuMusicModded.LoadModMusic())
			{
				logger?.LogError("Failed to load mod music.");
			}
			if (!FrameDistributedTask_PlayerIntoVoid.LoadSound())
			{
				logger?.LogError("Failed to load SoundOnPlayerIntoVoid.");
			}
			if (!FrameDistributedTask_GargantuanMusic.LoadSound())
			{
				logger?.LogError("Failed to load GargantuanMusic.");
			}
			dropAllOnDeath = Config.Bind("Switches", "DropAllOnDeath", false, "Control will the patch which is \"drop all items on player death\" work.");
			logger?.LogMessage("Loaded.");
			NuclearReactorModify.DoModify();
		}

		private void Start()
		{
			Invoke(nameof(InitMusicPlay), 1f);
		}

		private void Update()
		{
			if (PrawnSuitFabricatorFeature.Active)
			{
				PrawnSuitFabricatorFeature.Update();
			}

			TooltipRainbowGradientFeature.Tick();
			FrameDistributedTaskManager.Update();
		}

		public void InitMusicPlay()
		{
			MainMenuMusic.Stop();
			MainMenuMusic.Play();
			logger?.LogMessage("Playing mod music manually.");
		}

		internal static ManualLogSource? logger;

		public static BaiChuanModdingCore? Instance;

		internal static ConfigEntry<bool>? dropAllOnDeath;
	}
}
