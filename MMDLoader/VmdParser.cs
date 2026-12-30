using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace AvatarPoseEditor.MMDLoader
{
    public class VmdBoneFrame
    {
        public string BoneName;
        public uint Frame;
        public Vector3 Position;
        public Quaternion Rotation;
        // VMD 64 字节插值曲线：位置 X/Y/Z 和旋转各一组控制点 (x1,y1,x2,y2)
        public byte[] Interpolation;
    }

    public class VmdMorphFrame
    {
        public string Name;
        public uint Frame;
        public float Weight;
    }

    public class VmdCameraFrame
    {
        public uint Frame;
        // MMD 相机注视中心点（MMD 坐标）
        public Vector3 Position;
        // MMD 欧拉角（弧度）
        public Vector3 Rotation;
        public float Distance;
        // 24 字节：6 条 Bezier 曲线（X/Y/Z/旋转/距离/FOV），每条 4 字节
        public byte[] Interpolation;
        public float Fov;
        // 0 = 透视, 1 = 正交（VMD 原始标志）
        public bool Orthographic;
    }

    public class VmdMotion
    {
        public List<VmdBoneFrame> BoneFrames = new List<VmdBoneFrame>();
        public Dictionary<string, List<VmdBoneFrame>> BoneTracks = new Dictionary<string, List<VmdBoneFrame>>();
        public List<VmdBoneFrame> CenterFrames = new List<VmdBoneFrame>();
        public List<VmdMorphFrame> MorphFrames = new List<VmdMorphFrame>();
        public Dictionary<string, List<VmdMorphFrame>> MorphTracks = new Dictionary<string, List<VmdMorphFrame>>();
        public List<VmdCameraFrame> CameraFrames = new List<VmdCameraFrame>();
        public uint LastFrame;
        public uint CameraLastFrame;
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
                    f.Interpolation = br.ReadBytes(64);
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
                    if (!m.MorphTracks.TryGetValue(mf.Name, out List<VmdMorphFrame> mlist))
                    {
                        mlist = new List<VmdMorphFrame>();
                        m.MorphTracks[mf.Name] = mlist;
                    }
                    mlist.Add(mf);
                }
                foreach (KeyValuePair<string, List<VmdMorphFrame>> kv in m.MorphTracks)
                {
                    kv.Value.Sort((a, b) => a.Frame.CompareTo(b.Frame));
                }

                // 部分 VMD（尤其纯镜头/被截断的配布文件）从相机段之后就没有数据，逐段做边界保护
                if (ms.Position + 4 > ms.Length)
                {
                    return m;
                }
                uint camCount = br.ReadUInt32();
                for (uint i = 0; i < camCount; i++)
                {
                    if (ms.Position + 61 > ms.Length)
                    {
                        break;
                    }
                    VmdCameraFrame cf = new VmdCameraFrame();
                    cf.Frame = br.ReadUInt32();
                    cf.Distance = br.ReadSingle();
                    float cx = br.ReadSingle();
                    float cy = br.ReadSingle();
                    float cz = br.ReadSingle();
                    float crx = br.ReadSingle();
                    float cry = br.ReadSingle();
                    float crz = br.ReadSingle();
                    cf.Position = new Vector3(cx, cy, cz);
                    cf.Rotation = new Vector3(crx, cry, crz);
                    cf.Interpolation = br.ReadBytes(24);
                    // VMD 镜头的 FOV 是 int32（度），不是 float
                    cf.Fov = br.ReadInt32();
                    cf.Orthographic = br.ReadByte() != 0;
                    if (cf.Frame > m.CameraLastFrame)
                    {
                        m.CameraLastFrame = cf.Frame;
                    }
                    m.CameraFrames.Add(cf);
                }
                m.CameraFrames.Sort((a, b) => a.Frame.CompareTo(b.Frame));

                if (ms.Position + 4 > ms.Length)
                {
                    return m;
                }
                uint lightCount = br.ReadUInt32();
                for (uint i = 0; i < lightCount; i++)
                {
                    if (ms.Position + 28 > ms.Length)
                    {
                        return m;
                    }
                    br.ReadBytes(28);
                }

                if (ms.Position + 4 > ms.Length)
                {
                    return m;
                }
                uint shadowCount = br.ReadUInt32();
                for (uint i = 0; i < shadowCount; i++)
                {
                    if (ms.Position + 9 > ms.Length)
                    {
                        return m;
                    }
                    br.ReadBytes(9);
                }

                // v2 的显示/IK 段可选，此处忽略。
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

        /// <summary>同时返回 gogh local 旋转与目标世界朝向（用于脚/脚趾最后对齐世界朝向）。</summary>
        public static Dictionary<HumanBodyBones, Quaternion> SampleAtInterp(VmdMotion m, float frame, out Dictionary<HumanBodyBones, Quaternion> goghWorld)
        {
            Dictionary<string, Quaternion> mmdLocal = SampleMmdLocal(m, frame);
            goghWorld = BoneMapper.ComputeGoghWorld(mmdLocal);
            return BoneMapper.ComputeGoghLocalFromWorld(goghWorld);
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
                            float eased = EvalCurve(track[i + 1].Interpolation, 48, t);
                            q = Slerp(track[i].Rotation, track[i + 1].Rotation, eased);
                            break;
                        }
                    }
                }
                result[kv.Key] = q;
            }
            return result;
        }

        /// <summary>VMD 插值曲线控制点：x1,y1,x2,y2 两个控制点，曲线从 (0,0) 到 (1,1)。</summary>
        private static float EvalCurve(byte[] interp, int offset, float t)
        {
            if (interp == null || interp.Length < 64)
            {
                return t;
            }
            return EvalBezier(interp[offset], interp[offset + 4], interp[offset + 8], interp[offset + 12], t);
        }

        private static float EvalBezier(int ix1, int iy1, int ix2, int iy2, float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float x1 = Mathf.Clamp01(ix1 / 127f);
            float y1 = Mathf.Clamp01(iy1 / 127f);
            float x2 = Mathf.Clamp01(ix2 / 127f);
            float y2 = Mathf.Clamp01(iy2 / 127f);
            if (Mathf.Abs(x1 - y1) < 1e-4f && Mathf.Abs(x2 - y2) < 1e-4f)
            {
                return t;
            }
            float cx = 3f * x1;
            float bx = 3f * (x2 - x1) - cx;
            float ax = 1f - cx - bx;
            float cy = 3f * y1;
            float by = 3f * (y2 - y1) - cy;
            float ay = 1f - cy - by;
            float lo = 0f;
            float hi = 1f;
            float s = t;
            for (int i = 0; i < 20; i++)
            {
                s = (lo + hi) * 0.5f;
                float xs = ((ax * s + bx) * s + cx) * s;
                if (xs < t)
                {
                    lo = s;
                }
                else
                {
                    hi = s;
                }
            }
            float ys = ((ay * s + by) * s + cy) * s;
            return Mathf.Clamp01(ys);
        }

        private static Quaternion Slerp(Quaternion a, Quaternion b, float t)
        {
            float dot = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
            if (dot < 0f)
            {
                b = new Quaternion(0f - b.x, 0f - b.y, 0f - b.z, 0f - b.w);
                dot = -dot;
            }
            if (dot > 0.9995f)
            {
                return Nlerp(a, b, t);
            }
            float theta = Mathf.Acos(Mathf.Clamp(dot, -1f, 1f));
            float sinTheta = Mathf.Sin(theta);
            if (Mathf.Abs(sinTheta) < 1e-5f)
            {
                return Nlerp(a, b, t);
            }
            float wa = Mathf.Sin((1f - t) * theta) / sinTheta;
            float wb = Mathf.Sin(t * theta) / sinTheta;
            return new Quaternion(a.x * wa + b.x * wb, a.y * wa + b.y * wb, a.z * wa + b.z * wb, a.w * wa + b.w * wb);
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

        /// <summary>采样指定浮点帧号下每个 MMD morph 的权重（线性插值，clamp 0~1）。</summary>
        public static Dictionary<string, float> SampleMorphs(VmdMotion m, float frame)
        {
            Dictionary<string, float> result = new Dictionary<string, float>();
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
                float w;
                if (frame <= track[0].Frame)
                {
                    w = track[0].Weight;
                }
                else if (frame >= track[track.Count - 1].Frame)
                {
                    w = track[track.Count - 1].Weight;
                }
                else
                {
                    w = track[track.Count - 1].Weight;
                    for (int i = 0; i < track.Count - 1; i++)
                    {
                        if (frame >= track[i].Frame && frame <= track[i + 1].Frame)
                        {
                            float f0 = track[i].Frame;
                            float f1 = track[i + 1].Frame;
                            float t = (f1 > f0) ? (frame - f0) / (f1 - f0) : 0f;
                            w = track[i].Weight + (track[i + 1].Weight - track[i].Weight) * t;
                            break;
                        }
                    }
                }
                result[kv.Key] = Mathf.Clamp(w, 0f, 1f);
            }
            return result;
        }

        /// <summary>采样 MMD 相机在指定浮点帧号的关键帧（位置/旋转按 Bezier 曲线插值，欧拉角线性插值）。</summary>
        public static bool SampleCamera(VmdMotion m, float frame, out VmdCameraFrame result)
        {
            result = null;
            if (m == null || m.CameraFrames == null || m.CameraFrames.Count == 0)
            {
                return false;
            }
            List<VmdCameraFrame> frames = m.CameraFrames;
            if (frames.Count == 1 || frame <= frames[0].Frame)
            {
                result = frames[0];
                return true;
            }
            VmdCameraFrame last = frames[frames.Count - 1];
            if (frame >= last.Frame)
            {
                result = last;
                return true;
            }
            for (int i = 0; i < frames.Count - 1; i++)
            {
                VmdCameraFrame a = frames[i];
                VmdCameraFrame b = frames[i + 1];
                if (frame < a.Frame || frame > b.Frame)
                {
                    continue;
                }
                float f0 = a.Frame;
                float f1 = b.Frame;
                float t = (f1 > f0) ? (frame - f0) / (f1 - f0) : 0f;
                byte[] interp = b.Interpolation;
                float kx = EvalCameraCurve(interp, 0, t);
                float ky = EvalCameraCurve(interp, 4, t);
                float kz = EvalCameraCurve(interp, 8, t);
                float kr = EvalCameraCurve(interp, 12, t);
                float kd = EvalCameraCurve(interp, 16, t);
                float kf = EvalCameraCurve(interp, 20, t);
                VmdCameraFrame r = new VmdCameraFrame();
                r.Frame = b.Frame;
                r.Position = new Vector3(
                    a.Position.x + (b.Position.x - a.Position.x) * kx,
                    a.Position.y + (b.Position.y - a.Position.y) * ky,
                    a.Position.z + (b.Position.z - a.Position.z) * kz);
                r.Rotation = new Vector3(
                    a.Rotation.x + (b.Rotation.x - a.Rotation.x) * kr,
                    a.Rotation.y + (b.Rotation.y - a.Rotation.y) * kr,
                    a.Rotation.z + (b.Rotation.z - a.Rotation.z) * kr);
                r.Distance = a.Distance + (b.Distance - a.Distance) * kd;
                r.Fov = a.Fov + (b.Fov - a.Fov) * kf;
                r.Orthographic = a.Orthographic;
                r.Interpolation = b.Interpolation;
                result = r;
                return true;
            }
            result = last;
            return true;
        }

        private static float EvalCameraCurve(byte[] interp, int offset, float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            if (interp == null || interp.Length < 24 || offset + 3 >= interp.Length)
            {
                return t;
            }
            return EvalBezier(interp[offset], interp[offset + 1], interp[offset + 2], interp[offset + 3], t);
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
                    byte[] interp = frames[i + 1].Interpolation;
                    float kx = EvalCurve(interp, 0, k);
                    float ky = EvalCurve(interp, 16, k);
                    float kz = EvalCurve(interp, 32, k);
                    Vector3 pa = frames[i].Position;
                    Vector3 pb = frames[i + 1].Position;
                    return new Vector3(pa.x + (pb.x - pa.x) * kx, pa.y + (pb.y - pa.y) * ky, pa.z + (pb.z - pa.z) * kz);
                }
            }
            return frames[frames.Count - 1].Position;
        }
    }
}
