namespace AvatarPoseEditor
{

public sealed class MmdFaceTarget
{
	public string Morph { get; set; }

	public string BlendShape { get; set; }

	public float DefaultScale { get; set; }

	public float Scale { get; set; }

	public MmdFaceTarget()
	{
	}

	public MmdFaceTarget(string morph, string blendShape, float scale)
	{
		Morph = morph;
		BlendShape = blendShape;
		DefaultScale = scale;
		Scale = scale;
	}
}
}
