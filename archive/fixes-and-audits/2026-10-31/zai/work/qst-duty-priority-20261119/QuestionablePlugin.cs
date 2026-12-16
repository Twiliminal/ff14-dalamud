using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
using QuestionableCreditsGuard;
using WrathCombo.API;

namespace Questionable;

public sealed class QuestionablePlugin : IAsyncDalamudPlugin, IAsyncDisposable
{
	[StructLayout(LayoutKind.Auto)]
	[CompilerGenerated]
	private struct <DisposeAsync>d__22 : IAsyncStateMachine
	{
		public int <>1__state;

		public AsyncValueTaskMethodBuilder <>t__builder;

		public QuestionablePlugin <>4__this;

		private ConfiguredValueTaskAwaitable.ConfiguredValueTaskAwaiter <>u__1;

		private void MoveNext()
		{
			int num = <>1__state;
			QuestionablePlugin questionablePlugin = <>4__this;
			try
			{
				ConfiguredValueTaskAwaitable.ConfiguredValueTaskAwaiter awaiter;
				if (num != 0)
				{
					ServiceProvider serviceProvider = Interlocked.Exchange(ref questionablePlugin._serviceProvider, null);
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
					if (asyncDisposable == null)
					{
						serviceProvider?.Dispose();
						goto IL_00b0;
					}
					awaiter = asyncDisposable.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false).GetAwaiter();
					if (!awaiter.IsCompleted)
					{
						num = (<>1__state = 0);
						<>u__1 = awaiter;
						<>t__builder.AwaitUnsafeOnCompleted(ref awaiter, ref this);
						return;
					}
				}
				else
				{
					awaiter = <>u__1;
					<>u__1 = default;
					num = (<>1__state = -1);
				}
				awaiter.GetResult();
				goto IL_00b0;
				IL_00b0:
				if (questionablePlugin._ecommonsInitialized)
				{
					questionablePlugin._ecommonsInitialized = false;
					ECommonsMain.Dispose();
				}
			}
			catch (Exception exception)
			{
				<>1__state = -2;
				<>t__builder.SetException(exception);
				return;
			}
			<>1__state = -2;
			<>t__builder.SetResult();
		}

		void IAsyncStateMachine.MoveNext()
		{
			//ILSpy generated this explicit interface implementation from .override directive in MoveNext
			this.MoveNext();
		}

		[DebuggerHidden]
		private void SetStateMachine(IAsyncStateMachine stateMachine)
		{
			<>t__builder.SetStateMachine(stateMachine);
		}

		void IAsyncStateMachine.SetStateMachine(IAsyncStateMachine stateMachine)
		{
			//ILSpy generated this explicit interface implementation from .override directive in SetStateMachine
			this.SetStateMachine(stateMachine);
		}
	}

	private ServiceProvider? _serviceProvider;

	private bool _ecommonsInitialized;

	private IDisposable _creditsGuard;

	public QuestionablePlugin(IDalamudPluginInterface pluginInterface, IClientState clientState, ITargetManager targetManager, IFramework framework, IGameGui gameGui, IDataManager dataManager, ISigScanner sigScanner, IObjectTable objectTable, IPluginLog pluginLog, ICondition condition, IChatGui chatGui, ICommandManager commandManager, IAddonLifecycle addonLifecycle, IKeyState keyState, IContextMenu contextMenu, IToastGui toastGui, IGameInteropProvider gameInteropProvider, ITextureProvider textureProvider)
	{
		<pluginInterface>P = pluginInterface;
		<clientState>P = clientState;
		<targetManager>P = targetManager;
		<framework>P = framework;
		<gameGui>P = gameGui;
		<dataManager>P = dataManager;
		<sigScanner>P = sigScanner;
		<objectTable>P = objectTable;
		<pluginLog>P = pluginLog;
		<condition>P = condition;
		<chatGui>P = chatGui;
		<commandManager>P = commandManager;
		<addonLifecycle>P = addonLifecycle;
		<keyState>P = keyState;
		<contextMenu>P = contextMenu;
		<toastGui>P = toastGui;
		<gameInteropProvider>P = gameInteropProvider;
		<textureProvider>P = textureProvider;
		base..ctor();
		_creditsGuard = HostEntry.Attach(pluginInterface);
	}

	public async Task LoadAsync(CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(<pluginInterface>P, "pluginInterface");
		ArgumentNullException.ThrowIfNull(<chatGui>P, "chatGui");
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
			<chatGui>P.PrintError(LocalizeShortcut._L("Unable to load plugin, check /xllog for details"), LocalizeShortcut._L("Questionable"), (ushort?)null);
			throw;
		}
	}

	[AsyncStateMachine(typeof(<DisposeAsync>d__22))]
	public ValueTask DisposeAsync()
	{
		<DisposeAsync>d__22 stateMachine = default;
		stateMachine.<>t__builder = AsyncValueTaskMethodBuilder.Create();
		stateMachine.<>4__this = this;
		stateMachine.<>1__state = -1;
		stateMachine.<>t__builder.Start(ref stateMachine);
		ValueTask task = stateMachine.<>t__builder.Task;
		IDisposable creditsGuard = _creditsGuard;
		_creditsGuard = null;
		return HostEntry.DetachAfter(task, creditsGuard);
	}

	private ServiceProvider BuildAndInitialize()
	{
		//IL_016a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0174: Expected Obj, but got Unknown
		ECommonsMain.Init(<pluginInterface>P, this, Module.DalamudReflector);
		_ecommonsInitialized = true;
		WrathIPCWrapper.Init(<pluginInterface>P, WrathIPCWrapper.ErrorType.IPCNotReady | WrathIPCWrapper.ErrorType.Unexpected);
		PunishLibMain.Init(<pluginInterface>P, "Questionable", new AboutPlugin
		{
			Developer = "alydev",
			Sponsor = "https://ko-fi.com/alydev"
		});
		ServiceCollection serviceCollection = new ServiceCollection();
		serviceCollection.AddLogging((ILoggingBuilder builder) =>
		{
			builder.SetMinimumLevel(LogLevel.Trace).ClearProviders().AddDalamudLogger(<pluginLog>P, (string t) => t.Substring(t.LastIndexOf('.') + 1));
		});
		serviceCollection.AddSingleton<IAsyncDalamudPlugin>((IAsyncDalamudPlugin)(object)this);
		serviceCollection.AddSingleton<IDalamudPluginInterface>(<pluginInterface>P);
		serviceCollection.AddSingleton<IClientState>(<clientState>P);
		serviceCollection.AddSingleton<ITargetManager>(<targetManager>P);
		serviceCollection.AddSingleton<IFramework>(<framework>P);
		serviceCollection.AddSingleton<IGameGui>(<gameGui>P);
		serviceCollection.AddSingleton<IDataManager>(<dataManager>P);
		serviceCollection.AddSingleton<ISigScanner>(<sigScanner>P);
		serviceCollection.AddSingleton<IObjectTable>(<objectTable>P);
		serviceCollection.AddSingleton<IPluginLog>(<pluginLog>P);
		serviceCollection.AddSingleton<ICondition>(<condition>P);
		serviceCollection.AddSingleton<IChatGui>(<chatGui>P);
		serviceCollection.AddSingleton<ICommandManager>(<commandManager>P);
		serviceCollection.AddSingleton<IAddonLifecycle>(<addonLifecycle>P);
		serviceCollection.AddSingleton<IKeyState>(<keyState>P);
		serviceCollection.AddSingleton<IContextMenu>(<contextMenu>P);
		serviceCollection.AddSingleton<IToastGui>(<toastGui>P);
		serviceCollection.AddSingleton<IGameInteropProvider>(<gameInteropProvider>P);
		serviceCollection.AddSingleton<ITextureProvider>(<textureProvider>P);
		serviceCollection.AddSingleton<WindowSystem>(new WindowSystem("Questionable"));
		Configuration configuration = (Configuration)(object)<pluginInterface>P.GetPluginConfig();
		if (configuration != null && configuration.Version != 2)
		{
			<pluginInterface>P.ConfigFile.CopyTo(Path.ChangeExtension(<pluginInterface>P.ConfigFile.FullName, ".json.bak"), overwrite: true);
			configuration.Version = 2;
		}
		Configuration configuration2 = configuration ?? new Configuration();
		if (!configuration2.AutoRedeemOffResetApplied)
		{
			configuration2.ApplyAutoRedeemRewardItemsInitialReset();
			configuration2.AutoRedeemOffResetApplied = true;
			<pluginInterface>P.SavePluginConfig((IPluginConfiguration)(object)configuration2);
		}
		serviceCollection.AddSingleton(configuration2);
		LocalizeShortcut.Initialize(configuration2, <dataManager>P, <clientState>P);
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
