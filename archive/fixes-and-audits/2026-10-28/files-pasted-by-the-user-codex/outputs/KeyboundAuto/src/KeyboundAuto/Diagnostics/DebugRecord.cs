namespace KeyboundAuto.Diagnostics;

/// <summary>Data must be a detached managed observation, never a live game object or native pointer wrapper.</summary>
public sealed record DebugRecord(DateTimeOffset Time, string Kind, object Data);
