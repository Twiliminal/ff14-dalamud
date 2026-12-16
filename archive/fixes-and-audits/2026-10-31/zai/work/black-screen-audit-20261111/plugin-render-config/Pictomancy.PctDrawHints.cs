namespace Pictomancy;

public record struct PctDrawHints()
{
	public bool DrawInCutscene { get; init; } = false;

	public bool DrawWhenFaded { get; init; } = false;

	public AutoDraw AutoDraw { get; init; } = AutoDraw.ImGuiOverlay;

	public byte MaxAlpha { get; init; } = byte.MaxValue;

	public AlphaBlendMode AlphaBlendMode { get; init; } = AlphaBlendMode.Add;

	public UIMask UIMask { get; init; } = UIMask.Default;

	public PctDxParams DefaultParams { get; init; } = new PctDxParams();

	public float MaxAlphaFraction => (float)(int)MaxAlpha / 255f;
}
