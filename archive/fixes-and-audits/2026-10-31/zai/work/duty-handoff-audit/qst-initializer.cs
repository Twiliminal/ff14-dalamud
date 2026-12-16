using System;
using System.Globalization;
using System.IO;
using Dalamud.Game.Gui.Toast;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons.DalamudServices;
using I18N.DotNet;
using Lumina.Excel.Sheets;
using Microsoft.Extensions.Logging;
using Questionable.Controller;
using Questionable.Controller.GameUi;
using Questionable.Controller.Utils;
using Questionable.Data;
using Questionable.Domain;
using Questionable.Utils;
using Questionable.Windows;

namespace Questionable;

internal sealed class DalamudInitializer : IDisposable
{
	private readonly Configuration _configuration;

	private readonly ConfigWindow _configWindow;

	private readonly IFramework _framework;

	private readonly HighlightObject _highlightObject;

	private readonly ILogger<DalamudInitializer> _logger;

	private readonly MovementController _movementController;

	private readonly OneTimeSetupWindow _oneTimeSetupWindow;

	private readonly PartyWatchDog _partyWatchDog;

	private readonly IDalamudPluginInterface _pluginInterface;

	private readonly QuestController _questController;

	private readonly QuestWindow _questWindow;

	private readonly IChatGui _chatGui;

	private readonly IToastGui _toastGui;

	private readonly WindowSystem _windowSystem;

	private bool _disposed;

	internal bool FlagGearUnequippable;

	public DalamudInitializer(IDalamudPluginInterface pluginInterface, IFramework framework, QuestController questController, MovementController movementController, WindowSystem windowSystem, OneTimeSetupWindow oneTimeSetupWindow, QuestWindow questWindow, DebugOverlay debugOverlay, ConfigWindow configWindow, QuestSelectionWindow questSelectionWindow, QuestValidationWindow questValidationWindow, JournalProgressWindow journalProgressWindow, PriorityWindow priorityWindow, PathEditorWindow pathEditorWindow, IChatGui chatGui, IToastGui toastGui, Configuration configuration, HighlightObject highlightObject, PartyWatchDog partyWatchDog, ILogger<DalamudInitializer> logger)
	{
		//IL_026a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0274: Expected Obj, but got Unknown
		//IL_0281: Unknown result type (might be due to invalid IL or missing references)
		//IL_028b: Expected Obj, but got Unknown
		//IL_0298: Unknown result type (might be due to invalid IL or missing references)
		//IL_02a2: Expected Obj, but got Unknown
		//IL_02af: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b9: Expected Obj, but got Unknown
		_pluginInterface = pluginInterface;
		_framework = framework;
		_questController = questController;
		_movementController = movementController;
		_windowSystem = windowSystem;
		_oneTimeSetupWindow = oneTimeSetupWindow;
		_questWindow = questWindow;
		_configWindow = configWindow;
		_chatGui = chatGui;
		_toastGui = toastGui;
		_configuration = configuration;
		_highlightObject = highlightObject;
		_partyWatchDog = partyWatchDog;
		_logger = logger;
		SetupI18N(_configuration.General.Language);
		((Window)oneTimeSetupWindow).WindowName = LocalizeShortcut._L("Questionable Setup") + "###QuestionableOneTimeSetup";
		((Window)debugOverlay).WindowName = LocalizeShortcut._L("Questionable Debug Overlay") + "###QuestionableDebugOverlay";
		((Window)questSelectionWindow).WindowName = LocalizeShortcut._L("Quest Selection") + "{WindowId}";
		((Window)questValidationWindow).WindowName = LocalizeShortcut._L("Quest Validation") + "###QuestionableValidator";
		((Window)journalProgressWindow).WindowName = LocalizeShortcut._L("Journal Progress") + "###QuestionableJournalProgress";
		((Window)priorityWindow).WindowName = LocalizeShortcut._L("Priority Quests") + "###QuestionableQuestPriority";
		((Window)pathEditorWindow).WindowName = LocalizeShortcut._L("Path Editor") + "###QuestionablePathEditor";
		((Window)configWindow).WindowName = LocalizeShortcut._L("Config - Questionable") + "###QuestionableConfig";
		_windowSystem.AddWindow((IWindow)(object)oneTimeSetupWindow);
		_windowSystem.AddWindow((IWindow)(object)questWindow);
		_windowSystem.AddWindow((IWindow)(object)configWindow);
		_windowSystem.AddWindow((IWindow)(object)debugOverlay);
		_windowSystem.AddWindow((IWindow)(object)questSelectionWindow);
		_windowSystem.AddWindow((IWindow)(object)questValidationWindow);
		_windowSystem.AddWindow((IWindow)(object)journalProgressWindow);
		_windowSystem.AddWindow((IWindow)(object)priorityWindow);
		_windowSystem.AddWindow((IWindow)(object)pathEditorWindow);
		_pluginInterface.UiBuilder.Draw += _windowSystem.Draw;
		_pluginInterface.UiBuilder.OpenMainUi += ToggleQuestWindow;
		_pluginInterface.UiBuilder.OpenConfigUi += ((Window)_configWindow).Toggle;
		_framework.Update += FrameworkUpdate;
		_toastGui.Toast += OnToast;
		_toastGui.ErrorToast += OnErrorToast;
		_toastGui.QuestToast += OnQuestToast;
		_configuration.Advanced.AbandonQuestBeforeCompletion = false;
		_configuration.Advanced.RemoveFromPriorityWhenAbandoned = false;
		if (_configuration.Advanced.StartMinimized)
		{
			_questWindow.IsMinimized = true;
		}
		if (_configuration.Advanced.ShowWindowOnStart)
		{
			ToggleQuestWindow();
		}
	}

	public void Dispose()
	{
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Expected Obj, but got Unknown
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Expected Obj, but got Unknown
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Expected Obj, but got Unknown
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Expected Obj, but got Unknown
		if (!_disposed)
		{
			_disposed = true;
			_toastGui.QuestToast -= OnQuestToast;
			_toastGui.ErrorToast -= OnErrorToast;
			_toastGui.Toast -= OnToast;
			_framework.Update -= FrameworkUpdate;
			_pluginInterface.UiBuilder.OpenConfigUi -= ((Window)_configWindow).Toggle;
			_pluginInterface.UiBuilder.OpenMainUi -= ToggleQuestWindow;
			_pluginInterface.UiBuilder.Draw -= _windowSystem.Draw;
			_windowSystem.RemoveAllWindows();
		}
	}

	private void FrameworkUpdate(IFramework framework)
	{
		_partyWatchDog.Update();
		_questController.Update();
		try
		{
			_movementController.Update();
		}
		catch (MovementController.PathfindingFailedException ex)
		{
			_logger.LogError(ex, $"PathfindingFailedException NeverFly:{_configuration.Advanced.NeverFly}");
			if (_configuration.Advanced.NeverFly)
			{
				_chatGui.PrintError(LocalizeShortcut._L("vnavmesh was not able to find a path. This may be due to the 'Disable flying' setting in QST config > Advanced. Please uncheck this if you expected this to run fine.") + " " + ex.Message, CommandHandler.MessageTag, (ushort?)(ushort)576);
			}
			else
			{
				_chatGui.PrintError(LocalizeShortcut._LF("vnavmesh was not able to find a path! Please report this to Questionable developers. {0}", _questController.CurrentQuest?.ToString() ?? "") + " " + ex.Message, CommandHandler.MessageTag, (ushort?)(ushort)576);
			}
			_questController.Stop(LocalizeShortcut._L("Pathfinding failed"));
		}
	}

	private void OnToast(ref SeString message, ref ToastOptions options, ref bool isHandled)
	{
		_logger.LogTrace("Normal Toast: {Message}", message);
	}

	private void OnErrorToast(ref SeString message, ref bool isHandled)
	{
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		string? actualAnswer = ((object)message).ToString();
		LogMessage row = Svc.Data.GetExcelSheet<LogMessage>((Nullable)null, (string)null).GetRow(1951u);
		if (DialogueReferenceResolver.IsMatch(actualAnswer, new StringOrRegex(row.Text.ToRegex())) && _questController.IsRunning)
		{
			FlagGearUnequippable = true;
			_logger.LogDebug("Toast: Gear Unequippable");
		}
		else if (FlagGearUnequippable)
		{
			FlagGearUnequippable = false;
		}
		_logger.LogTrace("Error Toast: {Message}", message);
	}

	private void OnQuestToast(ref SeString message, ref QuestToastOptions options, ref bool isHandled)
	{
		_logger.LogTrace("Quest Toast: {Message}", message);
	}

	private void ToggleQuestWindow()
	{
		if (_configuration.IsPluginSetupComplete())
		{
			_questWindow.ToggleOrUncollapse();
		}
		else
		{
			_oneTimeSetupWindow.IsOpenAndUncollapsed = true;
		}
	}

	internal static void SetupI18N(CultureInfo culture)
	{
		GlobalLocalizer.Localizer.Load(culture);
	}

	internal static void SetupI18N(string language)
	{
		CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
		GlobalLocalizer.Localizer.LoadXML(Path.Combine(Svc.PluginInterface.AssemblyLocation.Directory?.FullName ?? new FileInfo(typeof(DalamudInitializer).Assembly.Location).DirectoryName ?? "", "Resources", "I18N.xml"), CultureInfo.CurrentUICulture);
	}
}
