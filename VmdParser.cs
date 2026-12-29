using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace AvatarPoseEditor
{
    public class VmdBoneFrame
    {
        public string BoneName;
        public uint Frame;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    public class VmdIkFrame
    {
        public uint Frame;
        public byte State;
    }

    public class VmdMorphFrame
    {
        public string Name;
        public uint Frame;
        public float Weight;
    }

    public class VmdMotion
    {
        public List<VmdBoneFrame> BoneFrames = new List<VmdBoneFrame>();
        public Dictionary<string, List<VmdBoneFrame>> BoneTracks = new Dictionary<string, List<VmdBoneFrame>>();
        public List<VmdBoneFrame> CenterFrames = new List<VmdBoneFrame>();
        public Dictionary<string, List<VmdIkFrame>> IkTracks = new Dictionary<string, List<VmdIkFrame>>(StringComparer.Ordinal);
        public List<VmdMorphFrame> MorphFrames = new List<VmdMorphFrame>();
        public Dictionary<string, List<VmdMorphFrame>> MorphTracks = new Dictionary<string, List<VmdMorphFrame>>(StringComparer.Ordinal);
        public uint LastFrame;

    }

    /// <summary>VMD（Vocaloid Motion Data）二进制解析。字节序 Little-Endian，骨骼名 Shift-JIS。</summary>
    public static class VmdParser
    {
        private static bool _sjisReady;
        private static Encoding _sjis;

        private static Encoding Sjis()
        {
            if (!_sjisReady)
            {
                _sjisReady = true;
                try
                {
                    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                    _sjis = Encoding.GetEncoding(932);
                }
                catch
                {
                    _sjis = Encoding.UTF8;
                }
            }
            return _sjis;
        }

        private static string ReadSjis(byte[] buf, int offset, int len)
        {
            int end = offset;
            int max = offset + len;
            while (end < max && buf[end] != 0)
            {
                end++;
            }
            int count = end - offset;
            if (count <= 0)
            {
                return "";
            }
            return Sjis().GetString(buf, offset, count);
        }

        public static VmdMotion Load(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(data))
            using (BinaryReader br = new BinaryReader(ms))
            {
                byte[] sig = br.ReadBytes(30);
                string sigStr = Encoding.ASCII.GetString(sig).TrimEnd('\0');
                bool v2 = sigStr.IndexOf("0002", StringComparison.Ordinal) >= 0;
                int modelNameLen = v2 ? 20 : 10;
                br.ReadBytes(modelNameLen);

                VmdMotion m = new VmdMotion();

                uint boneCount = br.ReadUInt32();
                for (uint i = 0; i < boneCount; i++)
                {
                    VmdBoneFrame f = new VmdBoneFrame();
                    f.BoneName = ReadSjis(br.ReadBytes(15), 0, 15);
                    f.Frame = br.ReadUInt32();
                    float px = br.ReadSingle();
                    float py = br.ReadSingle();
                    float pz = br.ReadSingle();
                    float qx = br.ReadSingle();
                    float qy = br.ReadSingle();
                    float qz = br.ReadSingle();
                    float qw = br.ReadSingle();
                    br.ReadBytes(64); // 插值曲线，忽略
                    f.Position = new Vector3(px, py, pz);
                    Quaternion q = new Quaternion(qx, qy, qz, qw);
                    float mag = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
                    if (mag > 0.0001f)
                    {
                        q.x /= mag;
                        q.y /= mag;
                        q.z /= mag;
                        q.w /= mag;
                    }
                    f.Rotation = q;
                    if (f.Frame > m.LastFrame)
                    {
                        m.LastFrame = f.Frame;
                    }
                    m.BoneFrames.Add(f);
                    if (f.BoneName == "センター")
                    {
                        m.CenterFrames.Add(f);
                    }
                }

                foreach (VmdBoneFrame f in m.BoneFrames)
                {
                    if (!m.BoneTracks.TryGetValue(f.BoneName, out List<VmdBoneFrame> list))
                    {
                        list = new List<VmdBoneFrame>();
                        m.BoneTracks[f.BoneName] = list;
                    }
                    list.Add(f);
                }
                foreach (KeyValuePair<string, List<VmdBoneFrame>> kv in m.BoneTracks)
                {
                    kv.Value.Sort((a, b) => a.Frame.CompareTo(b.Frame));
                }
                m.CenterFrames.Sort((a, b) => a.Frame.CompareTo(b.Frame));

                uint morphCount = br.ReadUInt32();
                for (uint i = 0; i < morphCount; i++)
                {
                    VmdMorphFrame mf = new VmdMorphFrame();
                    mf.Name = ReadSjis(br.ReadBytes(15), 0, 15);
                    mf.Frame = br.ReadUInt32();
                    mf.Weight = br.ReadSingle();
                    if (mf.Frame > m.LastFrame)
                    {
                        m.LastFrame = mf.Frame;
                    }
                    m.MorphFrames.Add(mf);
                }
                foreach (VmdMorphFrame mf in m.MorphFrames)
                {
                    if (!m.MorphTracks.TryGetValue(mf.Name, out List<VmdMorphFrame> list))
                    {
                        list = new List<VmdMorphFrame>();
                        m.MorphTracks[mf.Name] = list;
                    }
                    list.Add(mf);
                }
                foreach (KeyValuePair<string, List<VmdMorphFrame>> kv in m.MorphTracks)
                {
                    kv.Value.Sort((a, b) => a.Frame.CompareTo(b.Frame));
                }

                uint camCount = br.ReadUInt32();
                for (uint i = 0; i < camCount; i++)
                {
                    br.ReadBytes(61);
                }

                uint lightCount = br.ReadUInt32();
                for (uint i = 0; i < lightCount; i++)
                {
                    br.ReadBytes(28);
                }

                uint shadowCount = br.ReadUInt32();
                for (uint i = 0; i < shadowCount; i++)
                {
                    br.ReadBytes(9);
                }

                // v2 的 IK 段：记录每根 IK 骨的启用状态（足IK关闭的 FK 动作不能强行走 IK）。
                try
                {
                    if (ms.Position + 4 <= ms.Length)
                    {
                        uint ikCount = br.ReadUInt32();
                        for (uint i = 0; i < ikCount; i++)
                        {
                            if (ms.Position + 9 > ms.Length) break;
                            uint ikFrame = br.ReadUInt32();
                            br.ReadByte(); // display
                            uint entryCount = br.ReadUInt32();
                            for (uint j = 0; j < entryCount; j++)
                            {
                                if (ms.Position + 21 > ms.Length) break;
                                string ikName = ReadSjis(br.ReadBytes(20), 0, 20);
                                byte state = br.ReadByte();
                                if (string.IsNullOrEmpty(ikName)) continue;
                                if (!m.IkTracks.TryGetValue(ikName, out List<VmdIkFrame> list))
                                {
                                    list = new List<VmdIkFrame>();
                                    m.IkTracks[ikName] = list;
                                }
                                list.Add(new VmdIkFrame { Frame = ikFrame, State = state });
                            }
                        }
                        foreach (KeyValuePair<string, List<VmdIkFrame>> kv in m.IkTracks)
                        {
                            kv.Value.Sort((a, b) => a.Frame.CompareTo(b.Frame));
                        }
                    }
                }
                catch
                {
                    // 旧版/残缺 IK 段忽略，保持原有行为。
                }
                return m;
            }
        }

        /// <summary>采样指定帧号下每根骨骼的 gogh local 旋转（世界空间重定向）。</summary>
        public static Dictionary<HumanBodyBones, Quaternion> SampleAt(VmdMotion m, uint frame)
        {
            return BoneMapper.ComputeGoghLocal(SampleMmdLocal(m, frame));
        }

        /// <summary>线性插值采样指定浮点帧号（用于播放），返回 gogh local 旋转（世界空间重定向）。</summary>
        public static Dictionary<HumanBodyBones, Quaternion> SampleAtInterp(VmdMotion m, float frame)
        {
            return BoneMapper.ComputeGoghLocal(SampleMmdLocal(m, frame));
        }

        /// <summary>采样指定浮点帧号下每根 MMD 骨骼的原始局部旋转（按骨名，未重定向、未翻 z）。</summary>
        public static Dictionary<string, Quaternion> SampleMmdLocal(VmdMotion m, float frame)
        {
            Dictionary<string, Quaternion> result = new Dictionary<string, Quaternion>();
            foreach (KeyValuePair<string, List<VmdBoneFrame>> kv in m.BoneTracks)
            {
                List<VmdBoneFrame> track = kv.Value;
                if (track == null || track.Count == 0)
                {
                    continue;
                }
                Quaternion q;
                if (frame <= track[0].Frame)
                {
                    q = track[0].Rotation;
                }
                else if (frame >= track[track.Count - 1].Frame)
                {
                    q = track[track.Count - 1].Rotation;
                }
                else
                {
                    q = track[track.Count - 1].Rotation;
                    for (int i = 0; i < track.Count - 1; i++)
                    {
                        if (frame >= track[i].Frame && frame <= track[i + 1].Frame)
                        {
                            float f0 = track[i].Frame;
                            float f1 = track[i + 1].Frame;
                            float t = (f1 > f0) ? (frame - f0) / (f1 - f0) : 0f;
                            q = Nlerp(track[i].Rotation, track[i + 1].Rotation, t);
                            break;
                        }
                    }
                }
                result[kv.Key] = q;
            }
            return result;
        }

        /// <summary>采样指定骨骼名的单根局部旋转（用于 足尖ＩＫ 等非 humanoid 控制骨）。</summary>
        public static Quaternion SampleBoneLocal(VmdMotion m, string boneName, float frame)
        {
            if (m == null || !m.BoneTracks.TryGetValue(boneName, out List<VmdBoneFrame> track) || track == null || track.Count == 0)
            {
                return Quaternion.identity;
            }
            if (frame <= track[0].Frame)
            {
                return track[0].Rotation;
            }
            if (frame >= track[track.Count - 1].Frame)
            {
                return track[track.Count - 1].Rotation;
            }
            for (int i = 0; i < track.Count - 1; i++)
            {
                if (frame >= track[i].Frame && frame <= track[i + 1].Frame)
                {
                    float f0 = track[i].Frame;
                    float f1 = track[i + 1].Frame;
                    float t = (f1 > f0) ? (frame - f0) / (f1 - f0) : 0f;
                    return Nlerp(track[i].Rotation, track[i + 1].Rotation, t);
                }
            }
            return track[track.Count - 1].Rotation;
        }

        private static Quaternion Nlerp(Quaternion a, Quaternion b, float t)
        {
            // 四元数双覆盖修正：若 b 与 a 点积为负（同一旋转取反号），先取反 b，
            // 避免插值穿过 0 点走"短路"，导致转圈转到一半又转回来
            float dot = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
            if (dot < 0f)
            {
                b.x = -b.x;
                b.y = -b.y;
                b.z = -b.z;
                b.w = -b.w;
            }
            Quaternion r = new Quaternion(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t);
            float m = Mathf.Sqrt(r.x * r.x + r.y * r.y + r.z * r.z + r.w * r.w);
            if (m > 0.0001f)
            {
                r.x /= m;
                r.y /= m;
                r.z /= m;
                r.w /= m;
            }
            return r;
        }

        /// <summary>采样 VMD 表情（morph）权重，返回 morph 名 → 0..1 权重。</summary>
        public static Dictionary<string, float> SampleMorphs(VmdMotion m, float frame)
        {
            Dictionary<string, float> result = new Dictionary<string, float>(StringComparer.Ordinal);
            if (m == null || m.MorphTracks == null)
            {
                return result;
            }
            foreach (KeyValuePair<string, List<VmdMorphFrame>> kv in m.MorphTracks)
            {
                List<VmdMorphFrame> track = kv.Value;
                if (track == null || track.Count == 0)
                {
                    continue;
                }
                float weight;
                if (frame <= track[0].Frame)
                {
                    weight = track[0].Weight;
                }
                else if (frame >= track[track.Count - 1].Frame)
                {
                    weight = track[track.Count - 1].Weight;
                }
                else
                {
                    weight = track[track.Count - 1].Weight;
                    for (int i = 0; i < track.Count - 1; i++)
                    {
                        if (frame >= track[i].Frame && frame <= track[i + 1].Frame)
                        {
                            float f0 = track[i].Frame;
                            float f1 = track[i + 1].Frame;
                            float t = (f1 > f0) ? (frame - f0) / (f1 - f0) : 0f;
                            weight = track[i].Weight + (track[i + 1].Weight - track[i].Weight) * t;
                            break;
                        }
                    }
                }
                result[kv.Key] = Mathf.Clamp(weight, 0f, 1f);
            }
            return result;
        }

        /// <summary>采样センター（移动全身）在指定浮点帧号的位置。</summary>
        public static Vector3 SampleCenterPos(VmdMotion m, float frame)
        {
            return SamplePos(m.CenterFrames, frame);
        }

        /// <summary>采样指定骨骼名的位置（用于 足ＩＫ / つま先ＩＫ 等 IK 目标）。</summary>
        public static Vector3 SampleBonePos(VmdMotion m, string boneName, float frame)
        {
            if (m.BoneTracks.TryGetValue(boneName, out List<VmdBoneFrame> track) && track.Count > 0)
            {
                return SamplePos(track, frame);
            }
            return Vector3.zero;
        }

        /// <summary>整体位移：部分动作把位移打在 グルーブ/全ての親 上，不只是 センター。</summary>
        public static Vector3 SampleRootPos(VmdMotion m, float frame)
        {
            Vector3 p = SampleCenterPos(m, frame);
            p += SampleBonePos(m, "グルーブ", frame);
            p += SampleBonePos(m, "全ての親", frame);
            return p;
        }

        /// <summary>读取 VMD IK 段中某根 IK 骨在指定帧的启用状态；没有 IK 信息时保持旧行为（启用）。</summary>
        public static bool IsIkEnabled(VmdMotion m, string ikName, float frame)
        {
            if (m.IkTracks.TryGetValue(ikName, out List<VmdIkFrame> track) && track.Count > 0)
            {
                byte state = track[0].State;
                for (int i = 0; i < track.Count; i++)
                {
                    if (track[i].Frame <= frame)
                    {
                        state = track[i].State;
                    }
                    else
                    {
                        break;
                    }
                }
                return state != 0;
            }
            return true;
        }

        private static Vector3 SamplePos(List<VmdBoneFrame> frames, float frame)
        {
            if (frames == null || frames.Count == 0)
            {
                return Vector3.zero;
            }
            if (frame <= frames[0].Frame)
            {
                return frames[0].Position;
            }
            if (frame >= frames[frames.Count - 1].Frame)
            {
                return frames[frames.Count - 1].Position;
            }
            for (int i = 0; i < frames.Count - 1; i++)
            {
                if (frame >= frames[i].Frame && frame <= frames[i + 1].Frame)
                {
                    float f0 = frames[i].Frame;
                    float f1 = frames[i + 1].Frame;
                    float k = (f1 > f0) ? (frame - f0) / (f1 - f0) : 0f;
                    return Vector3.Lerp(frames[i].Position, frames[i + 1].Position, k);
                }
            }
            return frames[frames.Count - 1].Position;
        }
    }
}
