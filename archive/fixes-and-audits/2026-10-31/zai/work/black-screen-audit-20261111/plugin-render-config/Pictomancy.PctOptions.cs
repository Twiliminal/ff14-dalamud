namespace Pictomancy;

public sealed class PctOptions
{
	public bool EnableDxRenderer { get; init; } = true;

	public bool EnableKtkOutput { get; init; }

	public bool EnableVfxRenderer { get; init; } = true;

	public int MaxFans { get; init; } = 2048;

	public int MaxTriangleVertices { get; init; } = 3072;

	public int MaxStrokeSegments { get; init; } = 245760;

	public int MaxClipZones { get; init; } = 1024;

	public int MaxSpheres { get; init; } = 256;

	public int MaxImages { get; init; } = 256;

	public int MaxSprites { get; init; } = 256;
}
