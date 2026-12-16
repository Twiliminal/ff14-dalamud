using Dalamud.Configuration;
using System.Text.Json.Serialization;

namespace NpcTalkAuto;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 5;
    public bool NpcEnabled { get; set; } = true;
    public bool CutsceneEnabled { get; set; } = true;
    public bool AdvanceNpcDialogue { get; set; } = true;
    public bool SelectFirstNpcChoice { get; set; } = true;
    public bool SelectFirstCutsceneChoice { get; set; } = true;
    public bool ConfirmWaitForCompanions { get; set; } = true;
    public float IntervalSeconds { get; set; } = 0.5f;
    public bool ShowDuringCutscenes { get; set; } = true;

    [JsonIgnore]
    public bool AutomationEnabled => NpcEnabled || CutsceneEnabled;

    public void SetNpcEnabled(bool enabled)
    {
        NpcEnabled = enabled;
        SyncLegacyFields();
    }

    public void SetCutsceneEnabled(bool enabled)
    {
        CutsceneEnabled = enabled;
        SyncLegacyFields();
    }

    public void SetAutomationEnabled(bool enabled)
    {
        NpcEnabled = enabled;
        CutsceneEnabled = enabled;
        SyncLegacyFields();
    }

    public void Normalize()
    {
        if (Version < 5)
        {
            NpcEnabled = AdvanceNpcDialogue || SelectFirstNpcChoice || ConfirmWaitForCompanions;
            CutsceneEnabled = SelectFirstCutsceneChoice;
        }
        Version = 5;
        SyncLegacyFields();
        ShowDuringCutscenes = true;
        IntervalSeconds = float.IsFinite(IntervalSeconds)
            ? Math.Clamp(IntervalSeconds, 0.1f, 60f) : 0.5f;
    }

    private void SyncLegacyFields()
    {
        AdvanceNpcDialogue = NpcEnabled;
        SelectFirstNpcChoice = NpcEnabled;
        SelectFirstCutsceneChoice = CutsceneEnabled;
        ConfirmWaitForCompanions = NpcEnabled || CutsceneEnabled;
    }
}
