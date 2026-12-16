using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using BossMod.Autorotation;
using BossMod.Pathfinding;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Microsoft.Extensions.Hosting;

namespace BossMod.Services;

internal sealed class IpcService(IDalamudPluginInterface dalamud, RotationModuleManager autorotation, ObstacleMapManager obstacles, JsonSerializerOptions serOptions) : IHostedService
{
	private Action _stopActions = () =>
	{
	};

	private readonly ConfigRoot config = Service.Config;

	public async Task StartAsync(CancellationToken cancellationToken)
	{
		Register("HasModuleByDataId", (uint dataId) => BossModuleRegistry.FindByOID(dataId) != null);
		Register("Configuration", (IReadOnlyList<string> args, bool save) => config.ConsoleCommand(string.Join(' ', args)));
		DateTime lastModified = DateTime.Now;
		config.Modified.Subscribe(() =>
		{
			lastModified = DateTime.Now;
		});
		Register("Configuration.LastModified", () => lastModified);
		Register("Configuration.DisableModule", (string name, bool disable) =>
		{
			List<string> disabledModules = config.Get<BossModuleConfig>().DisabledModules;
			if (!disable)
			{
				return disabledModules.Remove(name);
			}
			if (!disabledModules.Contains(name))
			{
				disabledModules.Add(name);
				return true;
			}
			return false;
		});
		Register("Rotation.ActionQueue.HasEntries", () => autorotation.Hints.ActionsToExecute.Entries.Any((ActionQueue.Entry x) => !x.Manual));
		Register("Presets.ListAll", () => autorotation.Database.Presets.AllPresets.Select((Preset p) => p.Name).ToList());
		Register("Presets.Get", (string name) =>
		{
			Preset preset = autorotation.Database.Presets.FindPresetByName(name);
			return (!(preset != null)) ? null : JsonSerializer.Serialize(preset, serOptions);
		});
		Register("Presets.Create", (string presetSerialized, bool overwrite) =>
		{
			JsonDocumentOptions documentOptions = new JsonDocumentOptions
			{
				AllowTrailingCommas = true,
				CommentHandling = JsonCommentHandling.Skip
			};
			JsonNode jsonNode = JsonNode.Parse(presetSerialized, null, documentOptions);
			if (jsonNode == null)
			{
				return false;
			}
			jsonNode = new JsonArray((JsonNode)jsonNode);
			int startingVersion = 0;
			FileInfo path = new FileInfo("<in-memory preset>");
			foreach (VersionedJSONSchema.ConvertDelegate converter in PlanPresetConverter.PresetSchema.Converters)
			{
				jsonNode = converter(jsonNode, startingVersion, path);
			}
			Preset p = jsonNode.AsArray()[0].Deserialize<Preset>(serOptions);
			if (p == null)
			{
				return false;
			}
			int num = autorotation.Database.Presets.UserPresets.FindIndex((Preset x) => x.Name == p.Name);
			if (num >= 0 && !overwrite)
			{
				return false;
			}
			autorotation.Database.Presets.Modify(num, p);
			return true;
		});
		Register("Presets.Delete", (string name) =>
		{
			int num = autorotation.Database.Presets.UserPresets.FindIndex((Preset x) => x.Name == name);
			if (num < 0)
			{
				return false;
			}
			autorotation.Database.Presets.Modify(num, null);
			return true;
		});
		Register("Presets.GetActive", () => (autorotation.Presets.Count != 1) ? null : autorotation.Presets[0].Name);
		Register("Presets.SetActive", (string name) =>
		{
			Preset preset = autorotation.Database.Presets.FindPresetByName(name);
			if (preset == null)
			{
				return false;
			}
			autorotation.Clear();
			autorotation.Activate(preset);
			return true;
		});
		Register("Presets.ClearActive", () =>
		{
			if (autorotation.Presets.Count == 0)
			{
				return false;
			}
			autorotation.Clear();
			return true;
		});
		Register("Presets.GetForceDisabled", () => autorotation.IsForceDisabled);
		Register("Presets.SetForceDisabled", () =>
		{
			if (autorotation.IsForceDisabled)
			{
				return false;
			}
			autorotation.SetForceDisabled();
			return true;
		});
		Register("Presets.Activate", (string name) =>
		{
			Preset preset = autorotation.Database.Presets.FindPresetByName(name);
			if (preset == null || autorotation.Presets.Contains(preset))
			{
				return false;
			}
			autorotation.Activate(preset);
			return true;
		});
		Register("Presets.Deactivate", (string name) =>
		{
			Preset preset = autorotation.Database.Presets.FindPresetByName(name);
			if (preset == null || !autorotation.Presets.Contains(preset))
			{
				return false;
			}
			autorotation.Deactivate(preset);
			return true;
		});
		Register("Presets.GetActiveList", () => autorotation.Presets.Select((Preset p) => p.Name).ToList());
		Register("Presets.SetActiveList", (List<string> names) =>
		{
			List<Preset> list = new List<Preset>();
			foreach (string name in names)
			{
				Preset preset = autorotation.Database.Presets.FindPresetByName(name);
				if (preset == null)
				{
					Service.Log("Presets.SetActiveList: input contained unrecognized preset name " + name + " - giving up");
					return false;
				}
				list.Add(preset);
			}
			autorotation.Clear();
			foreach (Preset item in list)
			{
				autorotation.Activate(item);
			}
			return true;
		});
		Register("Presets.AddTransientStrategy", (string presetName, string moduleTypeName, string trackName, string value) => addTransientStrategy(presetName, moduleTypeName, trackName, value));
		Register("Presets.AddTransientStrategyTargetEnemyOID", (string presetName, string moduleTypeName, string trackName, string value, int oid) => addTransientStrategy(presetName, moduleTypeName, trackName, value, StrategyTarget.EnemyByOID, oid));
		Register("Presets.ClearTransientStrategy", (string presetName, string moduleTypeName, string trackName) =>
		{
			if (!RotationModuleRegistry.Modules.TryGetValue(moduleTypeName, out var md))
			{
				return false;
			}
			int iTrack = md.Definition.Configs.FindIndex((StrategyConfig td) => td.InternalName == trackName);
			if (iTrack < 0)
			{
				return false;
			}
			Preset.ModuleSettings moduleSettings = autorotation.Database.Presets.FindPresetByName(presetName)?.Modules.Find((Preset.ModuleSettings m) => m.Type == md.ModuleType);
			if (moduleSettings == null)
			{
				return false;
			}
			int num = moduleSettings.TransientSettings.FindIndex((Preset.ModuleSetting s) => s.Track == iTrack);
			if (num < 0)
			{
				return false;
			}
			moduleSettings.TransientSettings.RemoveAt(num);
			return true;
		});
		Register("Presets.ClearTransientModuleStrategies", (string presetName, string moduleTypeName) =>
		{
			if (!RotationModuleRegistry.Modules.TryGetValue(moduleTypeName, out var md))
			{
				return false;
			}
			Preset.ModuleSettings moduleSettings = autorotation.Database.Presets.FindPresetByName(presetName)?.Modules.Find((Preset.ModuleSettings m) => m.Type == md.ModuleType);
			if (moduleSettings == null)
			{
				return false;
			}
			moduleSettings.TransientSettings.Clear();
			return true;
		});
		Register("Presets.ClearTransientPresetStrategies", (string presetName) =>
		{
			Preset preset = autorotation.Database.Presets.FindPresetByName(presetName);
			if (preset == null)
			{
				return false;
			}
			foreach (Preset.ModuleSettings module in preset.Modules)
			{
				module.TransientSettings.Clear();
			}
			return true;
		});
		Register("ObstacleMap.Generate", (Vector3 centerWorld, float radius, bool writeToFile) => obstacles.GenerateMap(centerWorld, radius, writeToFile, insertAtFront: false));
		Register("ObstacleMap.GetGenerationStatus", () => obstacles.GenerationStatus);
		Register("ObstacleMap.HasTempMap", obstacles.HasTempMap);
		Register("ObstacleMap.ClearTempMap", obstacles.ClearTempMap);
		Register("ObstacleMap.EvaluateTempMapQuality", obstacles.EvaluateTempMapQuality);
		bool addTransientStrategy(string presetName, string moduleTypeName, string trackName, string value, StrategyTarget target = StrategyTarget.Automatic, int targetParam = 0)
		{
			if (!RotationModuleRegistry.Modules.TryGetValue(moduleTypeName, out var md))
			{
				return false;
			}
			int iTrack = md.Definition.Configs.FindIndex((StrategyConfig td) => td.InternalName == trackName);
			if (iTrack < 0)
			{
				return false;
			}
			StrategyConfig strategyConfig = md.Definition.Configs[iTrack];
			StrategyValue value2;
			if (!(strategyConfig is StrategyConfigTrack strategyConfigTrack))
			{
				if (!(strategyConfig is StrategyConfigFloat strategyConfigFloat))
				{
					if (!(strategyConfig is StrategyConfigInt strategyConfigInt))
					{
						throw new ArgumentException($"unhandled config type {strategyConfig.GetType()}");
					}
					value2 = new StrategyValueInt
					{
						Value = Math.Clamp(long.Parse(value), strategyConfigInt.MinValue, strategyConfigInt.MaxValue)
					};
				}
				else
				{
					value2 = new StrategyValueFloat
					{
						Value = Math.Clamp(float.Parse(value), strategyConfigFloat.MinValue, strategyConfigFloat.MaxValue)
					};
				}
			}
			else
			{
				int num = strategyConfigTrack.Options.FindIndex((StrategyOption od) => od.InternalName == value);
				if (num < 0)
				{
					return false;
				}
				value2 = new StrategyValueTrack
				{
					Option = num,
					Target = target,
					TargetParam = targetParam
				};
			}
			Preset.ModuleSettings moduleSettings = autorotation.Database.Presets.FindPresetByName(presetName)?.Modules.Find((Preset.ModuleSettings m) => m.Type == md.ModuleType);
			if (moduleSettings == null)
			{
				return false;
			}
			Preset.ModuleSetting moduleSetting = new Preset.ModuleSetting(Preset.Modifier.None, iTrack, value2);
			int num2 = moduleSettings.TransientSettings.FindIndex((Preset.ModuleSetting s) => s.Track == iTrack);
			if (num2 < 0)
			{
				moduleSettings.TransientSettings.Add(moduleSetting);
			}
			else
			{
				moduleSettings.TransientSettings[num2] = moduleSetting;
			}
			return true;
		}
	}

	public Task StopAsync(CancellationToken cancellationToken)
	{
		_stopActions();
		return Task.CompletedTask;
	}

	private void Register<TRet>(string name, Func<TRet> func)
	{
		ICallGateProvider<TRet> ipcProvider = dalamud.GetIpcProvider<TRet>("BossMod." + name);
		ipcProvider.RegisterFunc(func);
		_stopActions = (Action)Delegate.Combine(_stopActions, new Action(((ICallGateProvider)ipcProvider).UnregisterFunc));
	}

	private void Register<T1, TRet>(string name, Func<T1, TRet> func)
	{
		ICallGateProvider<T1, TRet> ipcProvider = dalamud.GetIpcProvider<T1, TRet>("BossMod." + name);
		ipcProvider.RegisterFunc(func);
		_stopActions = (Action)Delegate.Combine(_stopActions, new Action(((ICallGateProvider)ipcProvider).UnregisterFunc));
	}

	private void Register<T1, T2, TRet>(string name, Func<T1, T2, TRet> func)
	{
		ICallGateProvider<T1, T2, TRet> ipcProvider = dalamud.GetIpcProvider<T1, T2, TRet>("BossMod." + name);
		ipcProvider.RegisterFunc(func);
		_stopActions = (Action)Delegate.Combine(_stopActions, new Action(((ICallGateProvider)ipcProvider).UnregisterFunc));
	}

	private void Register<T1, T2, T3, TRet>(string name, Func<T1, T2, T3, TRet> func)
	{
		ICallGateProvider<T1, T2, T3, TRet> ipcProvider = dalamud.GetIpcProvider<T1, T2, T3, TRet>("BossMod." + name);
		ipcProvider.RegisterFunc(func);
		_stopActions = (Action)Delegate.Combine(_stopActions, new Action(((ICallGateProvider)ipcProvider).UnregisterFunc));
	}

	private void Register<T1, T2, T3, T4, TRet>(string name, Func<T1, T2, T3, T4, TRet> func)
	{
		ICallGateProvider<T1, T2, T3, T4, TRet> ipcProvider = dalamud.GetIpcProvider<T1, T2, T3, T4, TRet>("BossMod." + name);
		ipcProvider.RegisterFunc(func);
		_stopActions = (Action)Delegate.Combine(_stopActions, new Action(((ICallGateProvider)ipcProvider).UnregisterFunc));
	}

	private void Register<T1, T2, T3, T4, T5, TRet>(string name, Func<T1, T2, T3, T4, T5, TRet> func)
	{
		ICallGateProvider<T1, T2, T3, T4, T5, TRet> ipcProvider = dalamud.GetIpcProvider<T1, T2, T3, T4, T5, TRet>("BossMod." + name);
		ipcProvider.RegisterFunc(func);
		_stopActions = (Action)Delegate.Combine(_stopActions, new Action(((ICallGateProvider)ipcProvider).UnregisterFunc));
	}
}
