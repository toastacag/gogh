using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using UnityEngine;

namespace AvatarPoseEditor.MMDLoader
{
    /// <summary>
    /// VRMPose（three-vrm 的姿势 JSON）解析：{ 骨骼名: { "rotation":[x,y,z,w], "position":[x,y,z] } }。
    /// 骨骼名兼容 VRM camelCase（leftUpperArm）与 Unity PascalCase（LeftUpperArm）。
    /// </summary>
    public static class VrmPoseParser
    {
        public static Dictionary<HumanBodyBones, Quaternion> ParseFile(string path)
        {
            string json = File.ReadAllText(path);
            return Parse(json);
        }

        public static Dictionary<HumanBodyBones, Quaternion> Parse(string json)
        {
            Dictionary<HumanBodyBones, Quaternion> result = new Dictionary<HumanBodyBones, Quaternion>();
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
                {
                    if (!TryMap(prop.Name, out HumanBodyBones h))
                    {
                        continue;
                    }
                    if (prop.Value.ValueKind == JsonValueKind.Object &&
                        prop.Value.TryGetProperty("rotation", out JsonElement rot) &&
                        rot.ValueKind == JsonValueKind.Array && rot.GetArrayLength() >= 4)
                    {
                        float x = rot[0].GetSingle();
                        float y = rot[1].GetSingle();
                        float z = rot[2].GetSingle();
                        float w = rot[3].GetSingle();
                        Quaternion q = new Quaternion(x, y, z, w);
                        result[h] = BoneMapper.VrmToUnity(q);
                    }
                }
            }
            return result;
        }

        private static bool TryMap(string name, out HumanBodyBones h)
        {
            if (BoneMapper.TryVrm(name, out h))
            {
                return true;
            }
            return Enum.TryParse<HumanBodyBones>(name, out h);
        }
    }
}
