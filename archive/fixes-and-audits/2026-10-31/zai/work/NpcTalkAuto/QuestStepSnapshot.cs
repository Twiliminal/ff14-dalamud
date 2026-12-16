namespace NpcTalkAuto;

// The public IPC converts the provider's DTO to this local type across load contexts.
public sealed class QuestStepSnapshot
{
    public string? QuestId { get; set; }
    public byte Sequence { get; set; }
    public int Step { get; set; }
    public string? InteractionType { get; set; }
    public uint TerritoryId { get; set; }
}
