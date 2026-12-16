namespace KeyboundAuto.Detection;

internal interface IUiSnapshotSource
{
    UiSnapshot? Find(string name);
}
