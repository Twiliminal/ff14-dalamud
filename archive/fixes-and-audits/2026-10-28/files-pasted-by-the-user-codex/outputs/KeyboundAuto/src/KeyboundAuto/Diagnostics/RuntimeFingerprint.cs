namespace KeyboundAuto.Diagnostics;

public sealed record RuntimeFingerprint(string GameVersion, string Region, string ClientLanguage,
    string DalamudVersion, string DalamudMvid, string ClientStructsVersion, string ClientStructsMvid);
