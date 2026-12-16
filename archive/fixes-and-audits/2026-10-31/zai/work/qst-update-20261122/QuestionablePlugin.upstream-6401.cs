using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Configuration;
using Dalamud.Extensions.MicrosoftLogging;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PunishLib;
using Questionable.AutoGen;
using Questionable.Controller;
using Questionable.Controller.GameUi;
using Questionable.Data;
using Questionable.External;
using Questionable.PathData;
using Questionable.Utils;
using Questionable.Validation;
using Questionable.Validation.Validators;
using Questionable.Windows.Common.Ui;
using Questionable.Windows.ConfigComponents;
using WrathCombo.API;

namespace Questionable;

public sealed class QuestionablePlugin(IDalamudPluginInterface pluginInterface, IClientState clientState, ITargetManager targetManager, IFramework framework, IGameGui gameGui, IDataManager dataManager, ISigScanner sigScanner, IObjectTable objectTable, IPluginLog pluginLog, ICondition condition, IChatGui chatGui, ICommandManager commandManager, IAddonLifecycle addonLifecycle, IKeyState keyState, IContextMenu contextMenu, IToastGui toastGui, IGameInteropProvider gameInteropProvider, ITextureProvider textureProvider) : IAsyncDalamudPlugin, IAsyncDisposable
{
	private ServiceProvider? _serviceProvider;

	private bool _ecommonsInitialized;

	public async Task LoadAsync(CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(pluginInterface, "pluginInterface");
		ArgumentNullException.ThrowIfNull(chatGui, "chatGui");
		try
		{
			_serviceProvider = await Task.Run((Func<ServiceProvider>)BuildAndInitialize, cancellationToken).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception)
		{
			chatGui.PrintError(LocalizeShortcut._L("Unable to load plugin, check /xllog for details"), LocalizeShortcut._L("Questionable"), (ushort?)null);
			throw;
		}
	}

	public async ValueTask DisposeAsync()
	{
		ServiceProvider serviceProvider = Interlocked.Exchange(ref _serviceProvider, null);
		try
		{
			if (serviceProvider != null)
			{
				serviceProvider.GetService<DalamudInitializer>()?.Dispose();
			}
		}
		catch (ObjectDisposedException)
		{
		}
		IAsyncDisposable asyncDisposable = serviceProvider;
		if (asyncDisposable != null)
		{
			await asyncDisposable.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		else
		{
			serviceProvider?.Dispose();
		}
		if (_ecommonsInitialized)
		{
			_ecommonsInitialized = false;
			ECommonsMain.Dispose();
		}
	}

	private ServiceProvider BuildAndInitialize()
	{
		//IL_016a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0174: Expected Obj, but got Unknown
		ECommonsMain.Init(pluginInterface, this, Module.DalamudReflector);
		_ecommonsInitialized = true;
		WrathIPCWrapper.Init(pluginInterface, WrathIPCWrapper.ErrorType.IPCNotReady | WrathIPCWrapper.ErrorType.Unexpected);
		PunishLibMain.Init(pluginInterface, "Questionable", new AboutPlugin
		{
			Developer = "alydev",
			Sponsor = "https://ko-fi.com/alydev"
		});
		ServiceCollection serviceCollection = new ServiceCollection();
		serviceCollection.AddLogging((ILoggingBuilder builder) =>
		{
			builder.SetMinimumLevel(LogLevel.Trace).ClearProviders().AddDalamudLogger(pluginLog, (string t) => t.Substring(t.LastIndexOf('.') + 1));
		});
		serviceCollection.AddSingleton<IAsyncDalamudPlugin>((IAsyncDalamudPlugin)(object)this);
		serviceCollection.AddSingleton<IDalamudPluginInterface>(pluginInterface);
		serviceCollection.AddSingleton<IClientState>(clientState);
		serviceCollection.AddSingleton<ITargetManager>(targetManager);
		serviceCollection.AddSingleton<IFramework>(framework);
		serviceCollection.AddSingleton<IGameGui>(gameGui);
		serviceCollection.AddSingleton<IDataManager>(dataManager);
		serviceCollection.AddSingleton<ISigScanner>(sigScanner);
		serviceCollection.AddSingleton<IObjectTable>(objectTable);
		serviceCollection.AddSingleton<IPluginLog>(pluginLog);
		serviceCollection.AddSingleton<ICondition>(condition);
		serviceCollection.AddSingleton<IChatGui>(chatGui);
		serviceCollection.AddSingleton<ICommandManager>(commandManager);
		serviceCollection.AddSingleton<IAddonLifecycle>(addonLifecycle);
		serviceCollection.AddSingleton<IKeyState>(keyState);
		serviceCollection.AddSingleton<IContextMenu>(contextMenu);
		serviceCollection.AddSingleton<IToastGui>(toastGui);
		serviceCollection.AddSingleton<IGameInteropProvider>(gameInteropProvider);
		serviceCollection.AddSingleton<ITextureProvider>(textureProvider);
		serviceCollection.AddSingleton<WindowSystem>(new WindowSystem("Questionable"));
		Configuration configuration = (Configuration)(object)pluginInterface.GetPluginConfig();
		if (configuration != null && configuration.Version != 2)
		{
			pluginInterface.ConfigFile.CopyTo(Path.ChangeExtension(pluginInterface.ConfigFile.FullName, ".json.bak"), overwrite: true);
			configuration.Version = 2;
		}
		Configuration configuration2 = configuration ?? new Configuration();
		if (!configuration2.AutoRedeemOffResetApplied)
		{
			configuration2.ApplyAutoRedeemRewardItemsInitialReset();
			configuration2.AutoRedeemOffResetApplied = true;
			pluginInterface.SavePluginConfig((IPluginConfiguration)(object)configuration2);
		}
		serviceCollection.AddSingleton(configuration2);
		LocalizeShortcut.Initialize(configuration2, dataManager, clientState);
		QstTheme.Initialize(configuration2);
		serviceCollection.AddQuestionable();
		serviceCollection.AddSingleton((IServiceProvider sp) => new QuestGameData(sp.GetRequiredService<IDataManager>().GameData));
		((IServiceCollection)serviceCollection).AddSingleton((Func<IServiceProvider, IAetheryteTerritoryProvider>)((IServiceProvider sp) => sp.GetRequiredService<AetheryteData>()));
		((IServiceCollection)serviceCollection).AddSingleton((Func<IServiceProvider, IQuestValidator>)((IServiceProvider sp) => sp.GetRequiredService<JsonSchemaValidator>()));
		serviceCollection.AddSingleton((IServiceProvider sp) => new Lazy<QuestController>(sp.GetRequiredService<QuestController>));
		ServiceProvider serviceProvider = serviceCollection.BuildServiceProvider();
		Initialize(serviceProvider);
		return serviceProvider;
	}

	private static void Initialize(IServiceProvider serviceProvider)
	{
		PathDataUpdater requiredService = serviceProvider.GetRequiredService<PathDataUpdater>();
		serviceProvider.GetRequiredService<QuestRegistry>().Reload();
		serviceProvider.GetRequiredService<GatheringPointRegistry>().Reload();
		serviceProvider.GetRequiredService<SinglePlayerDutyConfigComponent>().Reload();
		serviceProvider.GetRequiredService<DalamudInitializer>();
		serviceProvider.GetRequiredService<CommandHandler>();
		serviceProvider.GetRequiredService<ContextMenuController>();
		serviceProvider.GetRequiredService<CraftworksSupplyController>();
		serviceProvider.GetRequiredService<CreditsController>();
		serviceProvider.GetRequiredService<HelpUiController>();
		serviceProvider.GetRequiredService<PointMenuHandler>();
		serviceProvider.GetRequiredService<HousingSelectBlockHandler>();
		serviceProvider.GetRequiredService<YesNoChoiceHandler>();
		serviceProvider.GetRequiredService<DialogueChoiceHandler>();
		serviceProvider.GetRequiredService<ShopController>();
		serviceProvider.GetRequiredService<GrandCompanyExchangeController>();
		serviceProvider.GetRequiredService<ChocoboNamingController>();
		serviceProvider.GetRequiredService<QuestionableIpc>();
		serviceProvider.GetRequiredService<TextAdvanceIpc>();
		serviceProvider.GetRequiredService<YesAlreadyIpc>();
		serviceProvider.GetRequiredService<DailyRoutinesIpc>();
		requiredService.CheckForUpdates();
	}
}
