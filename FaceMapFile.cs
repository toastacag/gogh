using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AvatarPoseEditor
{

public sealed class FaceMapFile
{
	public string Active { get; set; }

	public List<FaceMapPreset> Presets { get; set; }

	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public List<MmdFaceTarget> Bindings { get; set; }
}
}
