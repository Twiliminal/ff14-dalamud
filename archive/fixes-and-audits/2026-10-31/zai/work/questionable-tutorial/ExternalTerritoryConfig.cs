using System;

namespace TextAdvance;

[Serializable]
public class ExternalTerritoryConfig
{
	public bool? EnableQuestAccept;

	public bool? EnableQuestComplete;

	public bool? EnableRewardPick;

	public bool? EnableRequestHandin;

	public bool? EnableCutsceneEsc;

	public bool? EnableCutsceneSkipConfirm;

	public bool? EnableTalkSkip;

	public bool? EnableRequestFill;

	public bool? EnableAutoInteract;

	public TerritoryConfig Merge(TerritoryConfig other)
	{
		TerritoryConfig territoryConfig = other.Clone();
		territoryConfig.EnableQuestAccept = EnableQuestAccept ?? other.EnableQuestAccept;
		territoryConfig.EnableQuestComplete = EnableQuestComplete ?? other.EnableQuestComplete;
		territoryConfig.EnableRewardPick = EnableRewardPick ?? other.EnableRewardPick;
		territoryConfig.EnableRequestHandin = EnableRequestHandin ?? other.EnableRequestHandin;
		territoryConfig.EnableCutsceneEsc = EnableCutsceneEsc ?? other.EnableCutsceneEsc;
		territoryConfig.EnableCutsceneSkipConfirm = EnableCutsceneSkipConfirm ?? other.EnableCutsceneSkipConfirm;
		territoryConfig.EnableTalkSkip = EnableTalkSkip ?? other.EnableTalkSkip;
		territoryConfig.EnableRequestFill = EnableRequestFill ?? other.EnableRequestFill;
		territoryConfig.EnableAutoInteract = EnableAutoInteract ?? other.EnableAutoInteract;
		return territoryConfig;
	}
}
