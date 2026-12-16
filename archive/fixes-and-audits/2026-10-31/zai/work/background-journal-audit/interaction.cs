using System;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Questionable.Utils;

namespace Questionable.Controller.GameUi;

internal sealed class InteractionUiController : IDisposable
{
	private readonly QuestController _questController;

	private readonly DialogueChoiceHandler _dialogueChoiceHandler;

	private readonly YesNoChoiceHandler _yesNoChoiceHandler;

	private readonly PointMenuHandler _pointMenuHandler;

	public unsafe InteractionUiController(QuestController questController, IGameGuiAdapter gameGui, DialogueChoiceHandler dialogueChoiceHandler, YesNoChoiceHandler yesNoChoiceHandler, PointMenuHandler pointMenuHandler)
	{
		_questController = questController;
		_dialogueChoiceHandler = dialogueChoiceHandler;
		_yesNoChoiceHandler = yesNoChoiceHandler;
		_pointMenuHandler = pointMenuHandler;
		_questController.AutomationTypeChanged += OnAutomationTypeChanged;
		if (gameGui.TryGetAddonByName("RhythmAction", out var addon))
		{
			((AtkUnitBase)addon).Close(true);
		}
	}

	public void Dispose()
	{
		_questController.AutomationTypeChanged -= OnAutomationTypeChanged;
	}

	private void OnAutomationTypeChanged(object sender, QuestController.EAutomationType automationType)
	{
		if (automationType != QuestController.EAutomationType.Manual)
		{
			HandleCurrentDialogueChoices();
		}
	}

	internal void HandleCurrentDialogueChoices()
	{
		_dialogueChoiceHandler.CheckExisting();
		_yesNoChoiceHandler.CheckExisting();
		_pointMenuHandler.CheckExisting();
	}
}
