using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using AutoDuty.Configurations.Obsolete;
using AutoDuty.Data;
using AutoDuty.Helpers;
using AutoDuty.Managers;
using AutoDuty.Multibox;
using AutoDuty.Windows;
using ECommons;
using ECommons.Configuration;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NightmareUI.Censoring;

namespace AutoDuty.Configurations;

[JsonObject(/*Could not decode attribute arguments.*/)]
public class ConfigurationMain
{
	[JsonObject(/*Could not decode attribute arguments.*/)]
	public struct CharData
	{
		public required ulong CID;

		public string Name;

		public string World;

		public readonly string GetName()
		{
			if (Name.Length == 0)
			{
				return CID.ToString();
			}
			return Censor.Character(Name, World);
		}

		public override readonly int GetHashCode()
		{
			return CID.GetHashCode();
		}
	}

	[JsonObject(/*Could not decode attribute arguments.*/)]
	public class StatData
	{
		public int dungeonsRun;

		public List<Classes.DutyDataRecord> dutyRecords = new List<Classes.DutyDataRecord>();

		public TimeSpan timeSpent = TimeSpan.Zero;

		public StatData Filter(Func<Classes.DutyDataRecord, bool> filter)
		{
			StatData statData = new StatData();
			statData.dutyRecords.AddRange(dutyRecords.Where(filter));
			statData.dungeonsRun = statData.dutyRecords.Count;
			foreach (Classes.DutyDataRecord dutyRecord in statData.dutyRecords)
			{
				statData.timeSpent += dutyRecord.Duration;
			}
			return statData;
		}
	}

	public class AutoDutySerializationBinder : DefaultSerializationBinder
	{
		public override Type BindToType(string? assemblyName, string typeName)
		{
			if (assemblyName != null && assemblyName.StartsWith("AutoDuty"))
			{
				if (typeName.Contains("AutoDuty.Data.Classes+PathActionCondition"))
				{
					typeName = typeName.Replace("AutoDuty.Data.Classes+PathActionCondition", "AutoDuty.Data.PathActionCondition");
				}
				Type type = typeof(Configuration).Assembly.GetType(typeName);
				if (type != null)
				{
					return type;
				}
				type = typeof(ConfigurationProfileV2).Assembly.GetType(typeName);
				if (type != null)
				{
					return type;
				}
			}
			return ((DefaultSerializationBinder)this).BindToType(assemblyName, typeName);
		}
	}

	[JsonObject(/*Could not decode attribute arguments.*/)]
	public class ProfileData
	{
		public required string Name;

		public required Guid guid;

		public HashSet<ulong> CIDs = new HashSet<ulong>();

		public required ConfigurationProfileV2 Config;
	}

	public class AutoDutySerializationFactory : DefaultSerializationFactory, ISerializationFactory
	{
		public override string DefaultConfigFileName { get; } = "AutoDutyConfigV2.json";

		public new string Serialize(object config)
		{
			return base.Serialize(config);
		}

		public override byte[] SerializeAsBin(object config)
		{
			return Encoding.UTF8.GetBytes(Serialize(config));
		}
	}

	public const string CONFIGNAME_BARE = "Bare";

	public static readonly Guid CONFIGGUID_BARE = Guid.AllBitsSet;

	private Guid activeProfileGuid = Guid.AllBitsSet;

	[JsonProperty]
	private readonly HashSet<ProfileData> profileData = new HashSet<ProfileData>();

	private readonly Dictionary<string, ProfileData> profileByName = new Dictionary<string, ProfileData>();

	private readonly Dictionary<ulong, ProfileData> profileByCID = new Dictionary<ulong, ProfileData>();

	private readonly Dictionary<Guid, ProfileData> profileByGuid = new Dictionary<Guid, ProfileData>();

	[JsonProperty]
	public readonly Dictionary<ulong, CharData> charByCID = new Dictionary<ulong, CharData>();

	[JsonProperty]
	public readonly Dictionary<string, Guid> profileByPluginName = new Dictionary<string, Guid>();

	[JsonProperty]
	public Dictionary<ulong, CrucibleCharacterData> crucibleConfigByCID = new Dictionary<ulong, CrucibleCharacterData>();

	public const string PLAYLISTNAME_EPHEMERAL = "Ephemeral";

	[JsonProperty]
	public Dictionary<ulong, int> dutyCountSinceReset = new Dictionary<ulong, int>();

	[JsonProperty]
	public DateTime dutyCountResetDate;

	[JsonProperty]
	public StatData stats = new StatData();

	[JsonProperty]
	public HashSet<string> DoNotUpdatePathFiles = new HashSet<string>();

	[JsonProperty]
	internal bool updatePathsOnStartup = true;

	internal uint noviceQueue;

	[JsonProperty]
	public MultiboxUtility.MultiboxConfiguration multibox = new MultiboxUtility.MultiboxConfiguration();

	public static ConfigurationMain Instance { get; set; } = null;

	[JsonProperty]
	public string DefaultConfigName { get; set; } = "Bare";

	[JsonProperty]
	internal string Language { get; set; } = "zh-CN";

	public Guid ActiveProfileGuid => activeProfileGuid;

	public ProfileData ActiveProfile => profileByGuid[activeProfileGuid];

	public string ActiveProfileName => ActiveProfile.Name;

	public bool Initialized { get; private set; }

	[JsonProperty]
	public List<Classes.Playlist> Playlists { get; set; } = new List<Classes.Playlist>();

	public bool UpdatePathsOnStartup
	{
		get
		{
			if (AutoDuty.Plugin.isDev)
			{
				return updatePathsOnStartup;
			}
			return true;
		}
		set
		{
			updatePathsOnStartup = value;
		}
	}

	public IEnumerable<string> ConfigNames => profileByName.Keys;

	public IEnumerable<Guid> ConfigGuids => profileByGuid.Keys;

	public ProfileData GetCurrentProfile
	{
		get
		{
			if (!profileByGuid.TryGetValue(ActiveProfileGuid, out ProfileData value))
			{
				SetProfileToDefault();
				return GetCurrentProfile;
			}
			return value;
		}
	}

	public ConfigurationProfileV2 GetCurrentConfig => GetCurrentProfile.Config;

	public static JsonSerializerSettings JsonSerializerSettings { get; }

	public ProfileData? GetProfileByGuid(Guid guid)
	{
		return profileByGuid.GetValueOrDefault(guid);
	}

	public void ActivatePluginProfile(string name, bool on)
	{
		if (!on)
		{
			if (profileByPluginName.TryGetValue(name, out var value) && ActiveProfileGuid == value)
			{
				SetProfileToDefault();
			}
			return;
		}
		if (!profileByPluginName.TryGetValue(name, out var _))
		{
			ConfigurationProfileV2 configurationProfileV = (profileByName.TryGetValue(DefaultConfigName, out ProfileData value3) ? value3.Config.JSONClone(JsonSerializerSettings) : profileByGuid[CONFIGGUID_BARE].Config.JSONClone(JsonSerializerSettings));
			int num = -1;
			string text;
			do
			{
				num++;
				text = name + ((num > 0) ? $" ({num})" : string.Empty);
			}
			while (ConfigNames.Contains(text));
			ProfileData profileData = ((configurationProfileV == null) ? CreateProfile(text) : CreateProfile(text, configurationProfileV));
			profileByPluginName[name] = profileData.guid;
		}
		if (profileByPluginName.TryGetValue(name, out var value4))
		{
			SetProfile(value4);
		}
	}

	public static void Initialization()
	{
		Instance = EzConfig.Init<ConfigurationMain>();
		bool flag = false;
		if (Instance.profileData.Count == 0 && File.Exists(Path.Combine(EzConfig.GetPluginConfigDirectory(), "AutoDutyConfig.json")))
		{
			flag = true;
			EzConfig.Set(Instance = EzConfig.LoadConfiguration<ConfigurationMain>("AutoDutyConfig.json"));
			Instance.Migrate();
		}
		Instance.Init();
		if (flag)
		{
			Save();
		}
	}

	public void Init()
	{
		DebugLog("Found profiles: " + this.profileData.Count + "\n" + string.Join("\n", this.profileData.Select((ProfileData p) => p.Name)) + "\nDefault: " + DefaultConfigName);
		if (this.profileData.Count == 0)
		{
			this.profileData.Add(new ProfileData
			{
				Name = "Default",
				guid = Guid.NewGuid(),
				Config = new ConfigurationProfileV2()
			});
			DefaultConfigName = "Default";
		}
		foreach (ProfileData profileDatum in this.profileData)
		{
			if (profileDatum.Name != "Bare" && profileDatum.guid != Guid.AllBitsSet)
			{
				RegisterProfileData(profileDatum);
			}
		}
		ProfileData profileData = new ProfileData
		{
			Name = "Bare",
			guid = Guid.AllBitsSet,
			Config = new ConfigurationProfileV2()
		};
		profileData.Config.Loop.Pre.Enabled = false;
		profileData.Config.Loop.Between.Enabled = false;
		profileData.Config.Loop.Termination.Enabled = false;
		profileData.Config.DutyConfig.LootTreasure = false;
		RegisterProfileData(profileData);
		SetProfileToDefault();
		if (Playlists.Count == 0)
		{
			Playlists.Add(new Classes.Playlist());
		}
		Playlists[0] = new Classes.Playlist
		{
			Name = "Ephemeral"
		};
		AutoDuty.Plugin.PlaylistCurrent = Playlists[0].JSONClone();
		MainTab.playlistName = "Ephemeral";
		void RegisterProfileData(ProfileData profile)
		{
			if (profile.CIDs.Count != 0)
			{
				foreach (ulong cID in profile.CIDs)
				{
					profileByCID[cID] = profile;
				}
			}
			profileByName[profile.Name] = profile;
			if (profile.guid == Guid.Empty)
			{
				profile.guid = Guid.NewGuid();
			}
			profileByGuid[profile.guid] = profile;
		}
	}

	private void Migrate()
	{
		DebugLog("Migrating configs...");
		DebugLog("Migrating V1 configs..");
		string path = Path.Combine(EzConfig.GetPluginConfigDirectory(), "AutoDutyConfig.json");
		if (File.Exists(path))
		{
			DebugLog("Found V1 config file");
			try
			{
				string text;
				using (StreamReader streamReader = new StreamReader(path, Encoding.UTF8))
				{
					text = streamReader.ReadToEnd();
				}
				JObject val = JsonConvert.DeserializeObject<JObject>(text);
				JToken obj = ((val != null) ? val["profileData"] : null);
				JArray val2 = (JArray)(object)((obj is JArray) ? obj : null);
				if (val2 != null)
				{
					DebugLog($"Found {((JContainer)val2).Count} profiles");
					foreach (JToken item in val2)
					{
						string profileName = (string)item[(object)"Name"];
						Configuration configuration = EzConfig.DefaultSerializationFactory.Deserialize<Configuration>(((object)item[(object)"Config"]).ToString());
						DebugLog("Found profile: " + profileName);
						if (configuration != null)
						{
							DebugLog("Migrating profile");
							ConfigurationProfileV2 config = MigrateConfigurationV1ToV2(configuration);
							profileData.First((ProfileData pf) => pf.Name == profileName).Config = config;
						}
					}
				}
			}
			catch (Exception ex)
			{
				DebugLog("Failed to migrate V1 configs: " + ex.Message);
			}
		}
		if (profileData.Count != 0 || !Svc.PluginInterface.ConfigFile.Exists)
		{
			return;
		}
		try
		{
			Configuration configuration2 = EzConfig.DefaultSerializationFactory.Deserialize<Configuration>(File.ReadAllText(Svc.PluginInterface.ConfigFile.FullName, Encoding.UTF8));
			if (configuration2 != null)
			{
				ConfigurationProfileV2 config2 = MigrateConfigurationV1ToV2(configuration2);
				CreateProfile("Migrated", config2);
				SetProfileAsDefault();
			}
		}
		catch (Exception ex2)
		{
			DebugLog("Failed to migrate Legacy config: " + ex2.Message);
		}
		static void DebugLog(string message)
		{
			ConfigurationMain.DebugLog("[Migration]: " + message);
		}
	}

	public bool SetProfile(string name)
	{
		DebugLog("Changing profile to: " + name);
		if (profileByName.TryGetValue(name, out ProfileData value))
		{
			return SetProfile(value.guid);
		}
		return false;
	}

	public bool SetProfile(Guid guid)
	{
		DebugLog("Changing profile to: " + guid);
		if (profileByGuid.ContainsKey(guid))
		{
			activeProfileGuid = guid;
			return true;
		}
		return false;
	}

	public void SetProfileAsDefault()
	{
		if (profileByGuid.ContainsKey(ActiveProfileGuid))
		{
			DefaultConfigName = ActiveProfileName;
			Save();
		}
	}

	public void SetProfileToDefault()
	{
		SetProfile(CONFIGGUID_BARE);
		Svc.Framework.RunOnTick((Action)(() =>
		{
			DebugLog($"Setting to default profile for {(Player.Available ? Player.Name : "Unknown")} ({Player.CID}) {PlayerHelper.IsValid}");
			if (!Player.Available || !profileByCID.TryGetValue(Player.CID, out ProfileData value) || !SetProfile(value.guid))
			{
				DebugLog("No char default found. Using general default");
				if (!SetProfile(DefaultConfigName))
				{
					DebugLog("Fallback, using bare");
					DefaultConfigName = "Bare";
					SetProfile("Bare");
				}
				Initialized = true;
			}
		}), default(TimeSpan), 0, default(CancellationToken));
	}

	public ProfileData CreateNewProfile()
	{
		return CreateProfile("Profile" + (profileByName.Count - 1).ToString(CultureInfo.InvariantCulture));
	}

	public ProfileData CreateProfile(string name)
	{
		return CreateProfile(name, new ConfigurationProfileV2());
	}

	public ProfileData CreateProfile(string name, ConfigurationProfileV2 config, bool setActive = true)
	{
		DebugLog("Creating new Profile: " + name);
		ProfileData profileData = new ProfileData
		{
			Name = name,
			guid = Guid.NewGuid(),
			Config = config
		};
		this.profileData.Add(profileData);
		profileByName.Add(name, profileData);
		profileByGuid.Add(profileData.guid, profileData);
		if (setActive)
		{
			SetProfile(name);
		}
		return profileData;
	}

	public void DuplicateCurrentProfile()
	{
		int value = 0;
		string text = (ActiveProfileName.EndsWith("_Copy") ? ActiveProfileName : (ActiveProfileName + "_Copy"));
		string text2;
		do
		{
			text2 = ((value++ > 0) ? $"{text}{value}" : text);
		}
		while (profileByName.ContainsKey(text2));
		ConfigurationProfileV2 configurationProfileV = GetCurrentConfig.JSONClone(JsonSerializerSettings);
		if (configurationProfileV != null)
		{
			CreateProfile(text2, configurationProfileV);
		}
	}

	public void RemoveCurrentProfile()
	{
		DebugLog("Removing " + ActiveProfileName);
		profileData.Remove(GetCurrentProfile);
		profileByName.Remove(ActiveProfileName);
		profileByGuid.Remove(ActiveProfileGuid);
		SetProfileToDefault();
	}

	public bool RenameCurrentProfile(string newName)
	{
		if (profileByName.ContainsKey(newName))
		{
			return false;
		}
		ProfileData getCurrentProfile = GetCurrentProfile;
		profileByName.Remove(ActiveProfileName);
		profileByName[newName] = getCurrentProfile;
		getCurrentProfile.Name = newName;
		Save();
		return true;
	}

	public ProfileData? GetProfile(string name)
	{
		return profileByName.GetValueOrDefault(name);
	}

	public void SetCharacterDefault()
	{
		Svc.Framework.RunOnTick((Action)(() =>
		{
			if (PlayerHelper.IsValid)
			{
				ulong cID = Player.CID;
				if (profileByCID.TryGetValue(cID, out ProfileData value))
				{
					value.CIDs.Remove(cID);
				}
				GetCurrentProfile.CIDs.Add(cID);
				profileByCID.Add(cID, GetCurrentProfile);
				charByCID[cID] = new CharData
				{
					CID = cID,
					Name = Player.Name,
					World = Player.CurrentWorldName
				};
				Save();
				LevelingHelper.ResetLevelingDuties();
			}
		}), default(TimeSpan), 0, default(CancellationToken));
	}

	public void RemoveCharacterDefault()
	{
		Svc.Framework.RunOnTick((Action)(() =>
		{
			if (PlayerHelper.IsValid)
			{
				ulong cID = Player.CID;
				profileByGuid[ActiveProfileGuid].CIDs.Remove(cID);
				profileByCID.Remove(cID);
				Save();
			}
		}), default(TimeSpan), 0, default(CancellationToken));
	}

	public static void DebugLog(string message)
	{
		Svc.Log.Debug("Configuration Main: " + message, Array.Empty<object>());
	}

	public static void Save()
	{
		if (!ConfigOverrideHelper.HasOverrides)
		{
			EzConfig.Save();
		}
	}

	private ConfigurationProfileV2 MigrateConfigurationV1ToV2(Configuration oldConfig)
	{
		//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
		ConfigurationProfileV2 configurationProfileV = new ConfigurationProfileV2();
		configurationProfileV.Meta.AutoDutyModeEnum = oldConfig.AutoDutyModeEnum;
		configurationProfileV.Meta.LoopTimes = oldConfig.LoopTimes;
		configurationProfileV.Meta.DutyModeEnum = oldConfig.DutyModeEnum;
		configurationProfileV.Meta.Unsynced = oldConfig.Unsynced;
		configurationProfileV.Meta.HideUnavailableDuties = oldConfig.HideUnavailableDuties;
		configurationProfileV.Meta.PreferTrustOverSupportLeveling = oldConfig.PreferTrustOverSupportLeveling;
		configurationProfileV.Meta.SquadronAssignLowestMembers = oldConfig.SquadronAssignLowestMembers;
		configurationProfileV.Meta.ShowMainWindowOnStartup = oldConfig.ShowMainWindowOnStartup;
		configurationProfileV.Meta.PathSelectionsByPath = oldConfig.PathSelectionsByPath;
		configurationProfileV.Log.AutoScroll = oldConfig.AutoScroll;
		configurationProfileV.Log.LogEventLevel = oldConfig.LogEventLevel;
		configurationProfileV.Overlay.Show = oldConfig.ShowOverlay;
		configurationProfileV.Overlay.HideWhenStopped = oldConfig.HideOverlayWhenStopped;
		configurationProfileV.Overlay.Lock = oldConfig.LockOverlay;
		configurationProfileV.Overlay.NoBG = oldConfig.OverlayNoBG;
		configurationProfileV.Overlay.AnchorBottom = oldConfig.OverlayAnchorBottom;
		configurationProfileV.Overlay.ShowDutyLoopText = oldConfig.ShowDutyLoopText;
		configurationProfileV.Overlay.ShowActionText = oldConfig.ShowActionText;
		configurationProfileV.Meta.UseSliderInputs = oldConfig.UseSliderInputs;
		configurationProfileV.Overlay.GoToActions = oldConfig.GotoButton;
		configurationProfileV.Overlay.LoopActions = new ConfigurationProfileV2.LoopActions
		{
			new GCTurnInLoopActionConfig
			{
				Enabled = oldConfig.autoGCTurnin,
				SlotsLeftBool = oldConfig.AutoGCTurninSlotsLeftBool,
				SlotsLeft = oldConfig.AutoGCTurninSlotsLeft,
				UseTicket = oldConfig.AutoGCTurninUseTicket
			},
			new DesynthLoopActionConfig
			{
				Enabled = oldConfig.DesynthButton,
				SkillUp = oldConfig.AutoDesynthSkillUp,
				SkillUpLimit = oldConfig.AutoDesynthSkillUpLimit,
				NQOnly = oldConfig.AutoDesynthNQOnly,
				NoGearset = oldConfig.AutoDesynthNoGearset,
				Categories = oldConfig.AutoDesynthCategories
			},
			new ExtractLoopActionConfig
			{
				Enabled = oldConfig.ExtractButton,
				AutoExtractAll = oldConfig.AutoExtractAll
			},
			new RepairLoopActionConfig
			{
				Enabled = oldConfig.RepairButton,
				AutoRepairPct = oldConfig.AutoRepairPct,
				AutoRepairSelf = oldConfig.AutoRepairSelf,
				PreferredRepairNPC = oldConfig.PreferredRepairNPC
			},
			new AutoEquipLoopActionConfig
			{
				Enabled = oldConfig.EquipButton,
				RecommendedGearSource = oldConfig.AutoEquipRecommendedGearSource,
				GearsetterOldToInventory = oldConfig.AutoEquipRecommendedGearGearsetterOldToInventory
			},
			new CofferOpenLoopActionConfig
			{
				Enabled = oldConfig.CofferButton,
				Gearset = oldConfig.AutoOpenCoffersGearset,
				UseBlacklist = oldConfig.AutoOpenCoffersBlacklistUse,
				Blacklist = oldConfig.AutoOpenCoffersBlacklist
			},
			new TripleTriadUseLoopActionConfig(),
			new TripleTriadSellLoopActionConfig
			{
				TripleTriadSellMinItemCount = oldConfig.TripleTriadSellMinItemCount,
				TripleTriadSellMinSlotCount = oldConfig.TripleTriadSellMinSlotCount
			}
		};
		configurationProfileV.DutyConfig.AutoExitDuty = oldConfig.AutoExitDuty;
		configurationProfileV.DutyConfig.OnlyExitWhenDutyDone = oldConfig.OnlyExitWhenDutyDone;
		configurationProfileV.DutyConfig.AutoManageRotationPluginState = oldConfig.AutoManageRotationPluginState;
		configurationProfileV.DutyConfig.RotationPlugin = oldConfig.rotationPlugin;
		configurationProfileV.DutyConfig.Wrath.AutoSetupJobs = oldConfig.Wrath_AutoSetupJobs;
		configurationProfileV.DutyConfig.Wrath.TargetingTank = oldConfig.Wrath_TargetingTank;
		configurationProfileV.DutyConfig.Wrath.TargetingNonTank = oldConfig.Wrath_TargetingNonTank;
		configurationProfileV.DutyConfig.RSR.TargetHostileType = oldConfig.RSR_TargetHostileType;
		configurationProfileV.DutyConfig.RSR.TargetingTypeTank = oldConfig.RSR_TargetingTypeTank;
		configurationProfileV.DutyConfig.RSR.TargetingTypeNonTank = oldConfig.RSR_TargetingTypeNonTank;
		configurationProfileV.DutyConfig.AutoManageBossModAISettings = oldConfig.AutoManageBossModAISettings;
		configurationProfileV.DutyConfig.BossMod.UpdatePresetsAutomatically = oldConfig.BM_UpdatePresetsAutomatically;
		configurationProfileV.DutyConfig.BossMod.MaxDistanceToTargetRoleBased = oldConfig.MaxDistanceToTargetRoleBased;
		configurationProfileV.DutyConfig.BossMod.MaxDistanceToTargetFloat = oldConfig.MaxDistanceToTargetFloat;
		configurationProfileV.DutyConfig.BossMod.MaxDistanceToTargetAoEFloat = oldConfig.MaxDistanceToTargetAoEFloat;
		configurationProfileV.DutyConfig.BossMod.PositionalRoleBased = oldConfig.PositionalRoleBased;
		configurationProfileV.DutyConfig.BossMod.MaxDistanceToTargetRoleMelee = oldConfig.MaxDistanceToTargetRoleMelee;
		configurationProfileV.DutyConfig.BossMod.MaxDistanceToTargetRoleRanged = oldConfig.MaxDistanceToTargetRoleRanged;
		configurationProfileV.DutyConfig.BossMod.PositionalEnum = oldConfig.PositionalEnum;
		configurationProfileV.DutyConfig.BossMod.PositionalAvarice = oldConfig.positionalAvarice;
		configurationProfileV.DutyConfig.AutoManageVnavAlignCamera = oldConfig.AutoManageVnavAlignCamera;
		configurationProfileV.DutyConfig.LootTreasure = oldConfig.LootTreasure;
		configurationProfileV.DutyConfig.LootMethodEnum = oldConfig.LootMethodEnum;
		configurationProfileV.DutyConfig.LootBossTreasureOnly = oldConfig.LootBossTreasureOnly;
		configurationProfileV.DutyConfig.TreasureCofferScanDistance = oldConfig.TreasureCofferScanDistance;
		configurationProfileV.DutyConfig.Stuck.RebuildNavmeshOnStuck = oldConfig.RebuildNavmeshOnStuck;
		configurationProfileV.DutyConfig.Stuck.RebuildNavmeshAfterStuckXTimes = oldConfig.RebuildNavmeshAfterStuckXTimes;
		configurationProfileV.DutyConfig.Stuck.MinStuckTime = oldConfig.MinStuckTime;
		configurationProfileV.DutyConfig.Stuck.StuckOnStep = oldConfig.StuckOnStep;
		configurationProfileV.DutyConfig.Stuck.StuckReturnX = oldConfig.StuckReturnX;
		configurationProfileV.DutyConfig.Stuck.StuckReturn = oldConfig.StuckReturn;
		configurationProfileV.DutyConfig.PathDrawEnabled = oldConfig.PathDrawEnabled;
		configurationProfileV.DutyConfig.PathDrawStepCount = oldConfig.PathDrawStepCount;
		configurationProfileV.DutyConfig.DisableRenderWhileActive = oldConfig.DisableRenderWhileActive;
		configurationProfileV.DutyConfig.OverridePartyValidation = oldConfig.OverridePartyValidation;
		configurationProfileV.DutyConfig.UsingAlternativeRotationPlugin = oldConfig.UsingAlternativeRotationPlugin;
		configurationProfileV.DutyConfig.UsingAlternativeMovementPlugin = oldConfig.UsingAlternativeMovementPlugin;
		configurationProfileV.DutyConfig.UsingAlternativeBossPlugin = oldConfig.UsingAlternativeBossPlugin;
		configurationProfileV.DutyConfig.TreatUnsyncAsW2W = oldConfig.TreatUnsyncAsW2W;
		configurationProfileV.DutyConfig.W2WJobs = oldConfig.W2WJobs;
		configurationProfileV.DutyConfig.LevelingListExperimentalEntries = oldConfig.LevelingListExperimentalEntries;
		configurationProfileV.Loop.Pre.Enabled = oldConfig.EnablePreLoopActions;
		configurationProfileV.Loop.Pre.Actions = new ConfigurationProfileV2.LoopActions
		{
			new ExecuteCommandsLoopActionConfig
			{
				Enabled = oldConfig.ExecuteCommandsPreLoop,
				CustomCommands = oldConfig.CustomCommandsPreLoop
			},
			new PlaylistPreLoopActionConfig(),
			new ConsumeItemsLoopActionConfig
			{
				Enabled = oldConfig.AutoConsume,
				AutoConsumeIgnoreStatus = oldConfig.AutoConsumeIgnoreStatus,
				AutoConsumeTime = oldConfig.AutoConsumeTime,
				AutoConsumeItemsList = oldConfig.AutoConsumeItemsList
			},
			new AutoEquipLoopActionConfig
			{
				Enabled = oldConfig.AutoEquipRecommendedGear,
				RecommendedGearSource = oldConfig.AutoEquipRecommendedGearSource,
				GearsetterOldToInventory = oldConfig.AutoEquipRecommendedGearGearsetterOldToInventory
			},
			new RepairLoopActionConfig
			{
				Enabled = oldConfig.AutoRepair,
				AutoRepairPct = oldConfig.AutoRepairPct,
				AutoRepairSelf = oldConfig.AutoRepairSelf,
				PreferredRepairNPC = oldConfig.PreferredRepairNPC
			},
			new RetireLoopActionConfig
			{
				Enabled = oldConfig.RetireMode,
				RetireLocationEnum = oldConfig.RetireLocationEnum
			}
		};
		configurationProfileV.Loop.Between.Enabled = oldConfig.EnableBetweenLoopActions;
		configurationProfileV.Loop.Between.ExecuteLastLoop = oldConfig.ExecuteBetweenLoopActionLastLoop;
		configurationProfileV.Loop.Between.Actions = new ConfigurationProfileV2.LoopActions
		{
			new WaitLoopActionConfig
			{
				WaitTime = oldConfig.WaitTimeBeforeAfterLoopActions * 1000
			},
			new ExecuteCommandsLoopActionConfig
			{
				Enabled = oldConfig.ExecuteCommandsBetweenLoop,
				CustomCommands = oldConfig.CustomCommandsBetweenLoop
			},
			new CofferOpenLoopActionConfig
			{
				Enabled = oldConfig.AutoOpenCoffers,
				Gearset = oldConfig.AutoOpenCoffersGearset,
				UseBlacklist = oldConfig.AutoOpenCoffersBlacklistUse,
				Blacklist = oldConfig.AutoOpenCoffersBlacklist
			},
			new AutoRetainerLoopActionConfig
			{
				Enabled = (oldConfig != null && oldConfig.EnableAutoRetainer && !oldConfig.EnableAutoRetainerMultiMode),
				PreferredSummoningBellEnum = oldConfig.PreferredSummoningBellEnum,
				AutoRetainerRemainingTime = oldConfig.AutoRetainer_RemainingTime
			},
			new AutoRetainerMultiModeLoopActionConfig
			{
				Enabled = oldConfig.EnableAutoRetainerMultiMode,
				MultiModeType = oldConfig.AutoRetainerMultiModeType
			},
			new PlaylistSwitchLoopActionConfig(),
			new AutoEquipLoopActionConfig
			{
				Enabled = oldConfig.AutoEquipRecommendedGear,
				RecommendedGearSource = oldConfig.AutoEquipRecommendedGearSource,
				GearsetterOldToInventory = oldConfig.AutoEquipRecommendedGearGearsetterOldToInventory
			},
			new GlamourLoopActionConfig
			{
				Enabled = oldConfig.GlamourChestEntrust
			},
			new ArmoireLoopActionConfig
			{
				Enabled = oldConfig.ArmoireEntrust
			},
			new RepairLoopActionConfig
			{
				Enabled = oldConfig.AutoRepair,
				AutoRepairPct = oldConfig.AutoRepairPct,
				AutoRepairSelf = oldConfig.AutoRepairSelf,
				PreferredRepairNPC = oldConfig.PreferredRepairNPC
			},
			new ExtractLoopActionConfig
			{
				Enabled = oldConfig.AutoExtract,
				AutoExtractAll = oldConfig.AutoExtractAll
			},
			new DesynthLoopActionConfig
			{
				Enabled = oldConfig.AutoDesynth,
				SkillUp = oldConfig.AutoDesynthSkillUp,
				SkillUpLimit = oldConfig.AutoDesynthSkillUpLimit,
				NQOnly = oldConfig.AutoDesynthNQOnly,
				NoGearset = oldConfig.AutoDesynthNoGearset,
				Categories = oldConfig.AutoDesynthCategories
			},
			new GCTurnInLoopActionConfig
			{
				Enabled = oldConfig.AutoGCTurnin,
				SlotsLeftBool = oldConfig.AutoGCTurninSlotsLeftBool,
				SlotsLeft = oldConfig.AutoGCTurninSlotsLeft,
				UseTicket = oldConfig.AutoGCTurninUseTicket
			},
			new TripleTriadUseLoopActionConfig
			{
				Enabled = oldConfig.TripleTriadRegister
			},
			new TripleTriadSellLoopActionConfig
			{
				Enabled = oldConfig.TripleTriadSell,
				TripleTriadSellMinItemCount = oldConfig.TripleTriadSellMinItemCount,
				TripleTriadSellMinSlotCount = oldConfig.TripleTriadSellMinSlotCount
			},
			new DiscardItemsLoopActionConfig
			{
				Enabled = oldConfig.DiscardItems
			},
			new RetireLoopActionConfig
			{
				Enabled = oldConfig.RetireMode,
				RetireLocationEnum = oldConfig.RetireLocationEnum
			},
			new ConsumeItemsLoopActionConfig
			{
				Enabled = oldConfig.AutoConsume,
				AutoConsumeIgnoreStatus = oldConfig.AutoConsumeIgnoreStatus,
				AutoConsumeTime = oldConfig.AutoConsumeTime,
				AutoConsumeItemsList = oldConfig.AutoConsumeItemsList
			}
		};
		configurationProfileV.Loop.Termination.Enabled = oldConfig.EnableTerminationActions;
		configurationProfileV.Loop.Termination.StopLevel = oldConfig.StopLevel;
		configurationProfileV.Loop.Termination.StopLevelInt = oldConfig.StopLevelInt;
		configurationProfileV.Loop.Termination.StopNoRestedXP = oldConfig.StopNoRestedXP;
		configurationProfileV.Loop.Termination.StopItemQty = oldConfig.StopItemQty;
		configurationProfileV.Loop.Termination.StopItemAll = oldConfig.StopItemAll;
		configurationProfileV.Loop.Termination.StopItemQtyItemDictionary = oldConfig.StopItemQtyItemDictionary;
		configurationProfileV.Loop.Termination.StopItemQtyInt = oldConfig.StopItemQtyInt;
		configurationProfileV.Loop.Termination.StopWhenDutyGathered = oldConfig.StopWhenDutyGathered;
		configurationProfileV.Loop.Termination.TerminationBLUSpellsEnabled = oldConfig.TerminationBLUSpellsEnabled;
		configurationProfileV.Loop.Termination.TerminationBLUSpells = oldConfig.TerminationBLUSpells;
		configurationProfileV.Loop.Termination.TerminationBLUSpellsAll = oldConfig.TerminationBLUSpellsAll;
		configurationProfileV.Loop.Termination.TerminationInventoryFree = oldConfig.TerminationInventoryFree;
		configurationProfileV.Loop.Termination.TerminationInventoryFreeSlots = oldConfig.TerminationInventoryFreeSlots;
		configurationProfileV.Loop.Termination.TerminationiLvl = oldConfig.TerminationiLvl;
		configurationProfileV.Loop.Termination.TerminationiLvlInt = oldConfig.TerminationiLvlInt;
		configurationProfileV.Loop.Termination.Actions = new ConfigurationProfileV2.LoopActions
		{
			new ExecuteCommandsLoopActionConfig
			{
				Enabled = oldConfig.ExecuteCommandsTermination,
				CustomCommands = oldConfig.CustomCommandsTermination
			},
			new PlaySoundLoopActionConfig
			{
				Enabled = oldConfig.PlayEndSound,
				CustomSound = oldConfig.CustomSound,
				CustomSoundVolume = oldConfig.CustomSoundVolume,
				SoundEnum = oldConfig.SoundEnum,
				SoundPath = oldConfig.SoundPath
			}
		};
		configurationProfileV.Loop.Termination.TerminationMethodEnum = oldConfig.TerminationMethodEnum;
		configurationProfileV.Loop.Termination.TerminationKeepActive = oldConfig.TerminationKeepActive;
		configurationProfileV.SelectedTrustMembers = oldConfig.SelectedTrustMembers;
		return configurationProfileV;
	}

	static ConfigurationMain()
	{
		//IL_0010: Unknown result type (might be due to invalid IL or missing references)
		//IL_0015: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected Obj, but got Unknown
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_004e: Expected Obj, but got Unknown
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Expected Obj, but got Unknown
		JsonSerializerSettings val = new JsonSerializerSettings
		{
			Formatting = (Formatting)1,
			DefaultValueHandling = (DefaultValueHandling)0
		};
		int num = 1;
		List<JsonConverter> list = new List<JsonConverter>(num);
		CollectionsMarshal.SetCount(list, num);
		CollectionsMarshal.AsSpan(list)[0] = (JsonConverter)new StringEnumConverter((NamingStrategy)new DefaultNamingStrategy(), true);
		val.Converters = list;
		val.TypeNameHandling = (TypeNameHandling)4;
		val.TypeNameAssemblyFormatHandling = (TypeNameAssemblyFormatHandling)0;
		val.Culture = CultureInfo.InvariantCulture;
		val.SerializationBinder = (ISerializationBinder)(object)new AutoDutySerializationBinder();
		val.ObjectCreationHandling = (ObjectCreationHandling)2;
		JsonSerializerSettings = val;
	}
}
