using System;
using System.Numerics;
using System.Reflection;
using ECommons.ImGuiMethods;

namespace TextAdvance;

[Serializable]
public class TerritoryConfig
{
	public bool EnableQuestAccept = true;

	public bool EnableQuestComplete = true;

	public bool EnableRewardPick = true;

	public bool EnableRequestHandin = true;

	public bool EnableCutsceneEsc = true;

	public bool EnableCutsceneSkipConfirm = true;

	public bool EnableTalkSkip = true;

	public bool EnableRequestFill = true;

	public bool EnableAutoInteract;

	public bool QTIQuestEnabled = true;

	public Vector4 QTIQuestColor = EColor.PurpleBright;

	public bool QTIQuestTether = true;

	public float QTIQuestThickness = 2f;

	public bool QTIQuestHideWhenTargeted;

	public bool QTIAlwaysEnabled;

	public TerritoryConfig Clone()
	{
		TerritoryConfig territoryConfig = new TerritoryConfig();
		FieldInfo[] fields = territoryConfig.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public);
		foreach (FieldInfo fieldInfo in fields)
		{
			fieldInfo.SetValue(territoryConfig, fieldInfo.GetValue(this));
		}
		return territoryConfig;
	}

	public bool IsEnabled()
	{
		if (!EnableQuestAccept && !EnableQuestComplete && !EnableRequestHandin && !EnableCutsceneEsc && !EnableCutsceneSkipConfirm && !EnableTalkSkip && !EnableRequestFill && !EnableRewardPick)
		{
			return EnableAutoInteract;
		}
		return true;
	}
}
