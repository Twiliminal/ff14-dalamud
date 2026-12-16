using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json;
using RainbowMage.OverlayPlugin.EventSources;
using RainbowMage.OverlayPlugin.Handlers.Ipc;
using RainbowMage.OverlayPlugin.MemoryProcessors;
using RainbowMage.OverlayPlugin.MemoryProcessors.Aggro;
using RainbowMage.OverlayPlugin.MemoryProcessors.AtkStage;
using RainbowMage.OverlayPlugin.MemoryProcessors.Combatant;
using RainbowMage.OverlayPlugin.MemoryProcessors.ContentFinderSettings;
using RainbowMage.OverlayPlugin.MemoryProcessors.Enmity;
using RainbowMage.OverlayPlugin.MemoryProcessors.EnmityHud;
using RainbowMage.OverlayPlugin.MemoryProcessors.InCombat;
using RainbowMage.OverlayPlugin.MemoryProcessors.JobGauge;
using RainbowMage.OverlayPlugin.MemoryProcessors.Party;
using RainbowMage.OverlayPlugin.MemoryProcessors.Target;
using RainbowMage.OverlayPlugin.NetworkProcessors;
using RainbowMage.OverlayPlugin.WebSocket;

namespace RainbowMage.OverlayPlugin;

public class PluginMain
{
	private readonly TinyIoCContainer _container;

	private ILogger _logger;

	private Timer _configSaveTimer;

	public string Status { get; private set; }

	internal string ConfigPath { get; private set; }

	internal PluginConfig Config { get; private set; }

	internal List<IOverlay> Overlays { get; private set; }

	internal string PluginDirectory { get; }

	internal event EventHandler OverlaysChanged;

	public PluginMain(string pluginDirectory, ILogger logger, TinyIoCContainer container)
	{
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Expected Obj, but got Unknown
		_container = container;
		PluginDirectory = pluginDirectory;
		_logger = logger;
		_configSaveTimer = new Timer();
		_configSaveTimer.Interval = 300000;
		_configSaveTimer.Tick += (object? o, EventArgs e) =>
		{
			SaveConfig();
		};
		_container.Register(this);
	}

	public void InitPlugin(string configPath)
	{
		//IL_0484: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Status = "初始化阶段1：基础设施";
			ConfigPath = configPath;
			_logger.Log(LogLevel.Info, "InitPlugin: PluginDirectory = {0}", PluginDirectory);
			FFXIVExportVariables.Init();
			_container.Register(new NativeMethods(_container));
			_container.Register(new EventDispatcher(_container));
			_container.Register(new Registry(_container));
			_container.Register(new KeyboardHook(_container));
			Status = "初始化阶段1：配置";
			if (!LoadConfig())
			{
				_logger.Log(LogLevel.Error, "Failed to load the plugin config. Please report this error on the GitHub repo or on the ACT Discord.");
				_logger.Log(LogLevel.Error, "");
				_logger.Log(LogLevel.Error, "  ACT Discord: https://discord.gg/ahFKcmx");
				_logger.Log(LogLevel.Error, "  GitHub repo: https://github.com/ngld/OverlayPlugin");
				FailWithLog();
				return;
			}
			SaveConfig();
			Status = "初始化阶段1：WebSocket服务";
			_container.Register(new ServerController(_container));
			Status = "初始化阶段1：消息总线";
			OverlayApi.BroadcastMessage += (object? o, BroadcastMessageEventArgs e) =>
			{
				Task.Run(() =>
				{
					foreach (IOverlay overlay in Overlays)
					{
						overlay.SendMessage(e.Message);
					}
				});
			};
			OverlayApi.SendMessage += (object? o, SendMessageEventArgs e) =>
			{
				Task.Run(() =>
				{
					Overlays.FirstOrDefault((IOverlay x) => x.Name == e.Target)?.SendMessage(e.Message);
				});
			};
			OverlayApi.OverlayMessage += (object? o, SendMessageEventArgs e) =>
			{
				Task.Run(() =>
				{
					Overlays.FirstOrDefault((IOverlay x) => x.Name == e.Target)?.OverlayMessage(e.Message);
				});
			};
			Status = "初始化阶段1：预设";
			try
			{
				string value = "{}";
				try
				{
					Assembly executingAssembly = Assembly.GetExecutingAssembly();
					string name = executingAssembly.GetManifestResourceNames().Single((string str) => str.EndsWith("overlays.json"));
					using Stream stream = executingAssembly.GetManifestResourceStream(name);
					using StreamReader streamReader = new StreamReader(stream);
					value = streamReader.ReadToEnd();
				}
				catch (Exception arg)
				{
					_logger.Log(LogLevel.Error, string.Format(Resources.ErrorCouldNotLoadPresets, arg));
				}
				OverlayTemplateConfig? overlayTemplateConfig = JsonConvert.DeserializeObject<OverlayTemplateConfig>(value);
				Registry registry = _container.Resolve<Registry>();
				foreach (OverlayTemplate overlay2 in overlayTemplateConfig.Overlays)
				{
					registry.RegisterOverlayPreset2(overlay2);
				}
			}
			catch (Exception value2)
			{
				_logger.Log(LogLevel.Error, $"Failed to load presets: {value2}");
			}
			try
			{
				Status = "初始化阶段2：集成";
				_container.Register(new FFXIVRepository(_container));
				_container.Register(new NetworkParser(_container));
				_container.Register(new TriggIntegration(_container));
				_container.Register(new FFXIVCustomLogLines(_container));
				_container.Register(new FFXIVMemory(_container));
				_container.Register<ICombatantMemory, CombatantMemoryManager>();
				_container.Register<ITargetMemory, TargetMemoryManager>();
				_container.Register<IContentFinderSettingsMemory, ContentFinderSettingsMemoryManager>();
				_container.Register<IAggroMemory, AggroMemoryManager>();
				_container.Register<IEnmityMemory, EnmityMemoryManager>();
				_container.Register<IEnmityHudMemory, EnmityHudMemoryManager>();
				_container.Register<IInCombatMemory, InCombatMemoryManager>();
				_container.Register<IAtkStageMemory, AtkStageMemoryManager>();
				_container.Register<IPartyMemory, PartyMemoryManager>();
				_container.Register<IJobGaugeMemory, JobGaugeMemoryManager>();
				_container.Register(new OverlayPluginLogLines(_container));
				Status = "初始化阶段2：附加组件";
				LoadAddons();
				Status = "初始化阶段2：UI";
				try
				{
					Status = "初始化阶段2：悬浮窗";
					InitializeOverlays();
					Status = "初始化阶段2：Dalamud IPC";
					_container.Register(new IpcHandlerController(_container));
					if (Config.WSServerRunning)
					{
						Status = "初始化阶段2：WebSocket 服务";
						_container.Resolve<ServerController>().Start();
					}
					Status = "初始化阶段2：保存计时器";
					_configSaveTimer.Start();
					Status = "就绪";
				}
				catch (Exception ex)
				{
					_logger.Log(LogLevel.Error, "InitPlugin: {0}", ex);
				}
			}
			catch (Exception ex2)
			{
				_logger.Log(LogLevel.Error, "InitPlugin: {0}", ex2);
			}
		}
		catch (Exception ex3)
		{
			_logger.Log(LogLevel.Error, "InitPlugin: {0}", ex3.ToString());
			MessageBox.Show(ex3.ToString());
			FailWithLog();
			throw;
		}
	}

	private void FailWithLog()
	{
	}

	private void InitializeOverlays()
	{
		Overlays = new List<IOverlay>();
		foreach (IOverlayConfig overlay2 in Config.Overlays)
		{
			NamedParameterOverloads namedParameterOverloads = new NamedParameterOverloads();
			namedParameterOverloads["config"] = overlay2;
			namedParameterOverloads["name"] = overlay2.Name;
			IOverlay overlay = (IOverlay)_container.Resolve(overlay2.OverlayType, namedParameterOverloads);
			if (overlay != null)
			{
				RegisterOverlay(overlay);
				continue;
			}
			_logger.Log(LogLevel.Error, "InitPlugin: Could not find addon for {0}.", overlay2.Name);
		}
	}

	internal void RegisterOverlay(IOverlay overlay)
	{
		overlay.Start();
		Overlays.Add(overlay);
		OverlaysChanged?.Invoke(this, null);
	}

	internal void RemoveOverlay(IOverlay overlay)
	{
		Overlays.Remove(overlay);
		overlay.Dispose();
		OverlaysChanged?.Invoke(this, null);
	}

	public void DeInitPlugin()
	{
		SaveConfig(force: true);
		if (Overlays != null)
		{
			foreach (IOverlay overlay in Overlays)
			{
				overlay.Dispose();
			}
			Overlays.Clear();
		}
		try
		{
			_container.Resolve<LineCombatant>().Dispose();
		}
		catch (Exception ex)
		{
			_logger.Log(LogLevel.Error, "DeInitPlugin: Failed to dispose LineCombatant " + ex.Message);
		}
		try
		{
			foreach (IEventSource eventSource in _container.Resolve<Registry>().EventSources)
			{
				eventSource.Stop();
				eventSource.Dispose();
			}
		}
		catch (Exception ex2)
		{
			_logger.Log(LogLevel.Error, "DeInitPlugin: Failed to stop event sources " + ex2.Message);
		}
		try
		{
			_container.Resolve<ServerController>().Stop();
		}
		catch (Exception ex3)
		{
			_logger.Log(LogLevel.Error, "DeInitPlugin: Failed to stop WebSocket server " + ex3.Message);
		}
		try
		{
			_container.Resolve<IpcHandlerController>().Dispose();
		}
		catch (Exception ex4)
		{
			_logger.Log(LogLevel.Error, "DeInitPlugin: Failed to dispose IPC handlers " + ex4.Message);
		}
		_logger.Log(LogLevel.Info, "DeInitPlugin: Finalized.");
		Status = "Finalized.";
	}

	private void LoadAddons()
	{
		try
		{
			Registry registry = _container.Resolve<Registry>();
			_container.Register(BuiltinEventConfig.LoadConfig(Config));
			registry.StartEventSource(new MiniParseEventSource(_container));
			registry.StartEventSource(new FFXIVOptionalEventSource(_container));
			registry.StartEventSource(new FFXIVRequiredEventSource(_container));
			registry.StartEventSource(new EnmityEventSource(_container));
			registry.StartEventSource(new FFXIVClientStructsEventSource(_container));
			_logger.Log(LogLevel.Info, "LoadAddons: Enabling builtin Cactbot event source.");
			registry.StartEventSource(new CactbotEventSource(_container));
			registry.StartEventSources();
		}
		catch (Exception ex)
		{
			_logger.Log(LogLevel.Error, "LoadAddons: {0}", ex);
		}
	}

	private bool LoadConfig()
	{
		if (Config != null)
		{
			return true;
		}
		try
		{
			Config = new PluginConfig(GetConfigPath(), _container);
		}
		catch (Exception ex)
		{
			Config = null;
			_logger.Log(LogLevel.Error, "LoadConfig: {0}", ex);
			return false;
		}
		_container.Register(Config);
		_container.Register((IPluginConfig)Config);
		return true;
	}

	private void SaveConfig(bool force = false)
	{
		//IL_00de: Unknown result type (might be due to invalid IL or missing references)
		if (!_container.TryResolve<Registry>(out var resolvedType) || Config == null || Overlays == null || resolvedType.EventSources == null)
		{
			return;
		}
		try
		{
			foreach (IOverlay overlay in Overlays)
			{
				overlay.SavePositionAndSize();
			}
			foreach (IEventSource eventSource in resolvedType.EventSources)
			{
				eventSource?.SaveConfig(Config);
			}
			_container.Resolve<BuiltinEventConfig>().SaveConfig(Config);
			Config.SaveJson(force);
		}
		catch (Exception ex)
		{
			_logger.Log(LogLevel.Error, "SaveConfig: {0}", ex);
			MessageBox.Show(ex.ToString());
		}
	}

	private string GetConfigPath(bool xml = false)
	{
		Directory.CreateDirectory(ConfigPath);
		return Path.Combine(ConfigPath, "RainbowMage.OverlayPlugin.config." + (xml ? "xml" : "json"));
	}
}
