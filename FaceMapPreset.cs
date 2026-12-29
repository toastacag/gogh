using System;
using System.Collections.Generic;

namespace AvatarPoseEditor
{

public sealed class FaceMapPreset
{
	public string Name { get; set; }

	public List<MmdFaceTarget> Bindings { get; set; } = new List<MmdFaceTarget>();

	public Dictionary<string, float> Gates { get; set; } = new Dictionary<string, float>(StringComparer.Ordinal);

	public string SumMode { get; set; } = "Normalize";
}
}
