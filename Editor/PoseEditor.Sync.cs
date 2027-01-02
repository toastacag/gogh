using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Il2CppProject.NetWork;
using Il2CppSteamworks;
using Il2CppTMPro;
using AvatarPoseEditor.MMDLoader;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace AvatarPoseEditor.Editor
{
    public partial class PoseEditor
    {
        // =====================================================================
        // 联机同步（多人在线同步 VMD 舞蹈 + 一键跟跳）。本文件专用于联机功能。
        // 入口：SyncTick(每帧) / ToggleSync / ToggleFollow / SyncOnModelListRefreshed。
        // =====================================================================

        private const float SyncHeartbeatInterval = 1f;   // 心跳间隔（握手已做精确对齐，心跳只纠漂移 + 发现晚进房者）
        private const int SyncChunkSize = 256 * 1024;     // 兜底传输每片原始字节
        private const int SyncBtnWidth = 40;               // 同步/跟跳按钮宽
        private const float SyncColWidth = 46f;            // 模型列表按钮列总宽(按钮+右边距)
        private const float SyncDanceTimeout = 7f;        // 广播者超时判定(秒)

        private static PoseEditor _syncInstance;          // 供 Harmony 静态 postfix 回调

        private bool _syncEnabled;                        // 联机同步开关(每次进房重置为关)
        private bool _wasInRoom;                          // 进房检测
        private ulong _localSid;                          // 本地 SteamID(缓存)
        private string _localBaseId = "";                 // 本地 BaseId(GetMyId)
        private object _roomSession;                      // IRoomNetworkSession 实例
        private float _nextSessionResolve;
        private float _nextHeartbeat;
        private int _sendLogCount;
        private float _nextNoSessionLog;
        private float _nextDancePrune;
        private float _nextSessionLog;      // 诊断：会话状态定期打印
        private float _nextSendBlockLog;    // 诊断：发送被拦(缺会话/SteamID)定期打印
        private string _lastBroadcastVmd = "";
        private bool _lastBroadcastPlaying;

        private sealed class RemoteDance
        {
            public ulong Sid;
            public string BaseId = "";
            public string Vmd = "";
            public float T;
            public bool Playing;
            public string Music = "";
            public float LastSeen;
            public Transform Root;
            public Dictionary<HumanBodyBones, Transform> BoneMap;
            public ModelMotion Mm;
            public VmdMotion Motion;
            public string LoadedVmd = "";
            public bool BaselineReady;
            public string PendingVmd = "";   // 等待兜底传输的文件名
        }
        private readonly Dictionary<ulong, RemoteDance> _remoteDances = new Dictionary<ulong, RemoteDance>();

        private ulong _followSid;                          // 跟跳的玩家(0=无)

        private sealed class IncomingVmd { public string File = ""; public int Total; public float LastChunk; public readonly Dictionary<int, string> Chunks = new Dictionary<int, string>(); }
        private readonly Dictionary<string, IncomingVmd> _incomingVmds = new Dictionary<string, IncomingVmd>();

        private readonly List<GameObject> _syncRowButtons = new List<GameObject>();
        private static HarmonyLib.Harmony _syncHarmony;
        private static bool _syncHarmonyTried;
        private static int _recvLogCount;
        private static int _apeRecvLogCount;

        private sealed class SyncPayload
        {
            public string v { get; set; } = "ape";
            public string op { get; set; }
            public ulong sid { get; set; }
            public string vmd { get; set; }
            public float t { get; set; }
            public bool playing { get; set; }
            public string music { get; set; }
            public int i { get; set; }
            public int n { get; set; }
            public string data { get; set; }
        }

        public PoseEditor() { _syncInstance = this; }

        // ---------------- 每帧入口(由 Update 调用) ----------------
        public void SyncTick()
        {
            EnsureSyncHarmony();   // 无论开关/是否开面板都挂接收 patch（装 mod 即可收到同步者广播）
            if (Time.unscaledTime >= _nextSessionResolve)
            {
                _nextSessionResolve = Time.unscaledTime + 2f;
                EnsureSyncSession();
            }
            if (Time.unscaledTime >= _nextDancePrune)
            {
                _nextDancePrune = Time.unscaledTime + 5f;
                PruneRemoteDances();
                PruneIncomingVmds();
            }
            // 接收到的远程舞蹈始终渲染：所有装 mod 的玩家都能看到同步者，不必自己开同步
            TickRemoteDances();
            if (!_syncEnabled) return;   // 只有开了「同步」才广播自己
            if (_roomSession == null)
            {
                if (Time.unscaledTime >= _nextNoSessionLog)
                {
                    _nextNoSessionLog = Time.unscaledTime + 5f;
                    Log.Warning("[APE-SYNC] 未解析到房间会话，无法广播自己");
                }
                return;
            }
            BroadcastOwnMotion();
        }

        private void EnsureSyncSession()
        {
            if (_localSid == 0) _localSid = AvatarLocator.GetLocalSteamId();
            _roomSession = AvatarLocator.GetRoomNetworkSession();
            if (_roomSession != null && string.IsNullOrEmpty(_localBaseId))
            {
                object id = GameReflect.CallMethod(_roomSession, "GetMyId", null);
                if (id != null) _localBaseId = id.ToString();
            }
            DetectRoomChange();
            // 诊断：每 10 秒打印一次会话解析结果，定位"没广播"是卡在会话还是 SteamID
            if (Time.unscaledTime >= _nextSessionLog)
            {
                _nextSessionLog = Time.unscaledTime + 10f;
                string rt = _roomSession != null ? _roomSession.GetType().Name : "(无)";
                Log.Msg("[APE-SYNC] 会话状态 roomSession=" + rt
                    + " localSid=" + _localSid
                    + " localBaseId=" + (string.IsNullOrEmpty(_localBaseId) ? "(空)" : _localBaseId)
                    + " inRoom=" + IsInRoom()
                    + " syncEnabled=" + _syncEnabled);
            }
        }

        private void DetectRoomChange()
        {
            bool inRoom = IsInRoom();
            if (!_wasInRoom && inRoom)
            {
                // 进房：同步开关重置为关
                if (_syncEnabled) { _syncEnabled = false; _followSid = 0; }
                ClearRemoteDances();
                RefreshModelListIfOpen();
                RefreshTexts();
            }
            _wasInRoom = inRoom;
        }

        private bool IsInRoom()
        {
            if (_roomSession == null) return false;
            try
            {
                object rp = GameReflect.GetMember(_roomSession, "IsJoinedRoom");
                if (rp != null)
                {
                    object v = GameReflect.GetMember(rp, "Value");
                    if (v == null) return false;
                    try { return (bool)v; } catch { }
                    try { return Convert.ToBoolean(v); } catch { }
                    string s = v.ToString();
                    return s == "True";
                }
            }
            catch { }
            return false;
        }

        // ---------------- 开关 ----------------
        public void ToggleSync()
        {
            _syncEnabled = !_syncEnabled;
            if (_syncEnabled)
            {
                _followSid = 0;                       // 与跟跳互斥
                Transform own = FindLocalAvatarRootForSync();
                if (!AvatarLocator.IsNull(own)) SelectModelRoot(own, AvatarLocator.GetAvatarDisplayName(own));
                SetStatus("联机同步: 开 (播放即广播)");
            }
            else
            {
                // 结束同步：停止本地动作 + 广播 stop，让其他人立刻停止渲染我
                ModelMotion cm = CurrentMotion();
                string vmdName = (cm != null && cm.Motion != null) ? cm.MotionName : "";
                if (_followSid != 0) _followSid = 0;
                StopLocalMotion();
                _lastBroadcastVmd = "";
                _lastBroadcastPlaying = false;
                if (!string.IsNullOrEmpty(vmdName)) SendEvent("stop", vmdName, 0f);
                SetStatus("联机同步: 关");
            }
            RefreshModelListIfOpen();
            RefreshTexts();
        }

        public void ToggleFollow(ulong sid)
        {
            if (_followSid == sid)
            {
                // 记录当前跟跳的 VMD，用于广播 stop 让其他人立刻停止渲染我的动作
                ModelMotion cm = CurrentMotion();
                string vmdName = (cm != null && cm.Motion != null) ? cm.MotionName : "";
                _followSid = 0;
                _syncEnabled = false;   // 结束跟跳同时停止广播
                StopLocalMotion();
                _lastBroadcastVmd = "";
                _lastBroadcastPlaying = false;
                if (!string.IsNullOrEmpty(vmdName)) SendEvent("stop", vmdName, 0f);
                SetStatus("已结束跟跳");
                RefreshModelListIfOpen();
                RefreshTexts();
                return;
            }
            if (StartFollow(sid))
            {
                _syncEnabled = true;    // 跟跳成功自动进入同步状态（广播跟跳的动作）
            }
            RefreshModelListIfOpen();
            RefreshTexts();
        }

        // 停掉本地正在播的动作，交还 Animator 给游戏（结束跟跳/结束同步共用）
        private void StopLocalMotion()
        {
            ModelMotion cm = CurrentMotion();
            if (cm == null) return;
            ClearMotionFor(cm);
            if (!AvatarLocator.IsNull(cm.Animator)) cm.Animator.enabled = true;
            _lastShownFrame = -1;
            RefreshFrameDisplay();
        }

        // ---------------- 广播 ----------------
        private void BroadcastOwnMotion()
        {
            ModelMotion cm = CurrentMotion();
            string vmd = (cm != null && cm.Motion != null) ? cm.MotionName : "";
            bool playing = cm != null && cm.Playing;
            float t = cm != null ? cm.Time : 0f;
            if (vmd != _lastBroadcastVmd)
            {
                if (!string.IsNullOrEmpty(vmd)) SendEvent(playing ? "play" : "pause", vmd, t);
                else SendEvent("stop", _lastBroadcastVmd, 0f);
                _lastBroadcastVmd = vmd;
                _lastBroadcastPlaying = playing;
            }
            else if (playing != _lastBroadcastPlaying)
            {
                SendEvent(playing ? "play" : "pause", vmd, t);
                _lastBroadcastPlaying = playing;
            }
            if (playing && !string.IsNullOrEmpty(vmd) && Time.unscaledTime >= _nextHeartbeat)
            {
                _nextHeartbeat = Time.unscaledTime + SyncHeartbeatInterval;
                SendEvent("heartbeat", vmd, t);
            }
        }

        private void SendEvent(string op, string vmd, float t)
        {
            if (_roomSession == null || _localSid == 0)
            {
                // 原来这里静默返回，导致"没广播"看不到任何原因；现在定期打出来
                if (Time.unscaledTime >= _nextSendBlockLog)
                {
                    _nextSendBlockLog = Time.unscaledTime + 5f;
                    Log.Warning("[APE-SYNC] 无法广播(" + op + "): roomSession=" + (_roomSession != null ? "有" : "无")
                        + " localSid=" + _localSid + " syncEnabled=" + _syncEnabled);
                }
                return;
            }
            try
            {
                string music = MusicReady ? _musicName : "";
                if (op != "heartbeat" || _sendLogCount++ % 10 == 0)
                    Log.Msg("[APE-SYNC] 广播 " + op + " vmd=" + vmd + " t=" + t.ToString("0.0") + " sid=" + _localSid);
                SendEnvelopeTo(null, op, _localSid, vmd, t, (op == "play" || op == "heartbeat"), music, 0, 0, null);
            }
            catch (Exception ex) { Log.Warning("[APE-SYNC] 发送失败: " + ex.Message); }
        }

        private void SendEnvelopeTo(string targetBaseId, string op, ulong sid, string vmd, float t, bool playing, string music, int i, int n, string data)
        {
            SyncPayload p = new SyncPayload { v = "ape", op = op, sid = sid, vmd = vmd, t = t, playing = playing, music = music, i = i, n = n, data = data };
            string json = JsonSerializer.Serialize(p);
            MessageEnvelope env = new MessageEnvelope(_localBaseId, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), NetworkMessageType.DebugString, json);
            string err;
            if (string.IsNullOrEmpty(targetBaseId))
            {
                err = GameReflect.CallMethodError(_roomSession, "SendMessageToAll", new object[] { env });
                if (err != null) Log.Warning("[APE-SYNC] SendMessageToAll 失败: " + err);
            }
            else
            {
                err = GameReflect.CallMethodError(_roomSession, "SendMessageToUser", new object[] { targetBaseId, env });
                if (err != null) Log.Warning("[APE-SYNC] SendMessageToUser 失败(target=" + targetBaseId + "): " + err);
            }
        }

        // ---------------- 接收(Harmony) ----------------
        private static void EnsureSyncHarmony()
        {
            if (_syncHarmonyTried) return;
            _syncHarmonyTried = true;
            try
            {
                _syncHarmony = new HarmonyLib.Harmony("AvatarPoseEditor.Sync");
                MethodInfo target = typeof(SteamNetworkSessionManager).GetMethod("OnMessageReceivedEvent", BindingFlags.Instance | BindingFlags.NonPublic);
                if (target == null) target = typeof(SteamNetworkSessionManager).GetMethod("OnMessageReceivedEvent", BindingFlags.Instance | BindingFlags.Public);
                if (target != null)
                {
                    // 按第二参数实际类型选 postfix（BCL string 或 Il2CppSystem.String），避免 Harmony 类型不匹配静默失效
                    Type p1 = null;
                    try { ParameterInfo[] ps = target.GetParameters(); if (ps != null && ps.Length > 1) p1 = ps[1].ParameterType; } catch { }
                    MethodInfo postfix = null;
                    if (p1 != null && p1.FullName != null && p1.FullName.StartsWith("Il2CppSystem.", StringComparison.Ordinal))
                        postfix = typeof(PoseEditor).GetMethod("SyncOnMessageReceivedPostfixI2", BindingFlags.Static | BindingFlags.NonPublic);
                    else
                        postfix = typeof(PoseEditor).GetMethod("SyncOnMessageReceivedPostfix", BindingFlags.Static | BindingFlags.NonPublic);
                    _syncHarmony.Patch(target, postfix: new HarmonyLib.HarmonyMethod(postfix));
                    Log.Msg("[APE-SYNC] Harmony 已挂到 OnMessageReceivedEvent，第二参数类型=" + (p1 != null ? p1.FullName : "?"));
                }
                else
                {
                    Log.Warning("[APE-SYNC] 找不到 OnMessageReceivedEvent");
                    DumpSessionMethods();
                }
            }
            catch (Exception ex) { Log.Warning("[APE-SYNC] Harmony 初始化失败: " + ex.Message); }
        }

        private static void DumpSessionMethods()
        {
            try
            {
                MethodInfo[] ms = typeof(SteamNetworkSessionManager).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < ms.Length && i < 60; i++) sb.Append(ms[i].Name).Append(' ');
                Log.Msg("[APE-SYNC] SteamNetworkSessionManager 方法: " + sb.ToString());
            }
            catch { }
        }

        private static void SyncOnMessageReceivedPostfix(CSteamID __0, string __1)
        {
            SyncHandleRaw(__1);
        }

        private static void SyncOnMessageReceivedPostfixI2(CSteamID __0, Il2CppSystem.String __1)
        {
            SyncHandleRaw(__1 == null ? "" : __1.ToString());
        }

        private static void SyncHandleRaw(string raw)
        {
            try
            {
                if (string.IsNullOrEmpty(raw)) return;
                // 诊断：前 5 条把原始报文打出来，确认收包 + 信封 JSON 字段名
                if (_recvLogCount < 5)
                {
                    _recvLogCount++;
                    Log.Msg("[APE-SYNC] 收到报文 len=" + raw.Length + ": " + (raw.Length > 300 ? raw.Substring(0, 300) : raw));
                }
                string from = "";
                string payload = "";
                using (JsonDocument doc = JsonDocument.Parse(raw))
                {
                    JsonElement root = doc.RootElement;
                    from = GetJsonString(root, "From", "from");
                    payload = GetJsonString(root, "Payload", "payload");
                }
                if (string.IsNullOrEmpty(payload)) return;
                if (payload.IndexOf("\"v\":\"ape\"", StringComparison.Ordinal) < 0) return;
                if (_apeRecvLogCount < 5)
                {
                    _apeRecvLogCount++;
                    Log.Msg("[APE-SYNC] 收到 ape 报文: " + (payload.Length > 220 ? payload.Substring(0, 220) : payload));
                }
                _syncInstance?.HandleSyncPayload(payload, from);
            }
            catch (Exception ex) { Log.Warning("[APE-SYNC] 收包解析失败: " + ex.Message); }
        }

        private static string GetJsonString(JsonElement root, string a, string b)
        {
            if (root.TryGetProperty(a, out JsonElement e) && e.ValueKind == JsonValueKind.String) return e.GetString();
            if (root.TryGetProperty(b, out e) && e.ValueKind == JsonValueKind.String) return e.GetString();
            return "";
        }

        private void HandleSyncPayload(string payloadJson, string fromBaseId)
        {
            // 「同步」只控制广播自己；接收/渲染/跟跳对所有装 mod 的玩家都生效。
            SyncPayload p;
            try { p = JsonSerializer.Deserialize<SyncPayload>(payloadJson); } catch { return; }
            if (p == null || p.sid == 0) return;
            if (p.sid == _localSid) return;   // 忽略自己
            switch (p.op)
            {
                case "play": case "pause": case "heartbeat": case "stop":
                    OnRemoteDanceUpdate(p, fromBaseId);   // 所有观众都渲染同步者的动作
                    break;
                case "reqVmd":
                    OnVmdRequest(fromBaseId, p.vmd); break;   // 谁有文件谁服务
                case "vmdData":
                    OnVmdChunk(p); break;   // 文件分片始终接收
                case "reqSeek":
                    OnSeekRequest(fromBaseId, p.vmd); break;   // 跟跳精确进度请求
                case "seek":
                    OnSeekResponse(p); break;                  // 跟跳精确进度应答
            }
        }

        // ---------------- 远程舞蹈渲染 ----------------
        private void OnRemoteDanceUpdate(SyncPayload p, string fromBaseId)
        {
            RemoteDance rd = GetOrCreateRemoteDance(p.sid);
            rd.BaseId = fromBaseId;
            rd.Vmd = p.vmd;
            rd.T = p.t;
            rd.Playing = p.playing;
            rd.Music = p.music;
            rd.LastSeen = Time.unscaledTime;

            if (p.op == "stop")
            {
                rd.Motion = null; rd.LoadedVmd = ""; rd.Playing = false;
                ReleaseRemoteDance(rd);
                RefreshModelListIfOpen();
                return;
            }
            EnsureRemoteMotion(rd);
            if (rd.Mm != null) { rd.Mm.Time = p.t; rd.Mm.Playing = p.playing; rd.Mm.Paused = !p.playing; }
            if (p.op == "play") RefreshModelListIfOpen();

            // 软跟随：正在跟跳该玩家时，把本地跟跳模型也持续吸附到对方进度，消除跟跳延迟
            if (_followSid == p.sid)
            {
                ModelMotion cm = CurrentMotion();
                if (cm != null && cm.Motion != null && cm.BoneMap != null && cm.BoneMap.Count > 0)
                {
                    cm.Time = p.t;
                    cm.Playing = p.playing;
                    cm.Paused = !p.playing;
                }
            }
        }

        private RemoteDance GetOrCreateRemoteDance(ulong sid)
        {
            if (!_remoteDances.TryGetValue(sid, out RemoteDance rd)) { rd = new RemoteDance { Sid = sid }; _remoteDances[sid] = rd; }
            return rd;
        }

        private void EnsureRemoteMotion(RemoteDance rd)
        {
            if (string.IsNullOrEmpty(rd.Vmd)) return;
            // 找远程 SubAvatar_<sid>
            if (AvatarLocator.IsNull(rd.Root) || AvatarLocator.GetScopeName(rd.Root) != ("SubAvatar_" + rd.Sid))
            {
                rd.Root = null; rd.BoneMap = null; rd.Mm = null; rd.Motion = null; rd.LoadedVmd = "";
                List<Transform> roots = AvatarLocator.FindAllAvatarRoots();
                for (int i = 0; i < roots.Count; i++)
                {
                    if (AvatarLocator.GetScopeName(roots[i]) == ("SubAvatar_" + rd.Sid)) { rd.Root = roots[i]; break; }
                }
                if (AvatarLocator.IsNull(rd.Root))
                {
                    RemoteLog("远程渲染：找不到 SubAvatar_" + rd.Sid + "（当前场景有 " + roots.Count + " 个角色根）");
                    return;
                }
                RemoteLog("远程渲染：找到 SubAvatar_" + rd.Sid + " 根节点");
            }
            // 建骨骼映射 + ModelMotion
            if (rd.BoneMap == null || rd.BoneMap.Count == 0)
            {
                rd.BoneMap = BuildBoneMapFor(rd.Root);
                if (rd.BoneMap.Count == 0)
                {
                    RemoteLog("远程渲染：SubAvatar_" + rd.Sid + " 骨骼映射为空（可能非 humanoid）");
                    return;
                }
                rd.Mm = new ModelMotion { Root = rd.Root, BoneMap = rd.BoneMap, Animator = AvatarLocator.GetAnimator(rd.Root) };
                RemoteLog("远程渲染：SubAvatar_" + rd.Sid + " 骨骼映射 " + rd.BoneMap.Count + " 根");
            }
            // 加载 VMD(同名不重载)
            if (rd.Motion == null || rd.LoadedVmd != rd.Vmd)
            {
                string path = ResolveVmdPath(rd.Vmd);
                if (string.IsNullOrEmpty(path))
                {
                    // 本地没有 → 兜底请求(仅一次)
                    if (rd.PendingVmd != rd.Vmd && !string.IsNullOrEmpty(rd.BaseId))
                    {
                        rd.PendingVmd = rd.Vmd;
                        RemoteLog("远程渲染：本地无 " + rd.Vmd + "，向 " + rd.BaseId + " 请求兜底传输");
                        SendEnvelopeTo(rd.BaseId, "reqVmd", _localSid, rd.Vmd, 0f, false, "", 0, 0, null);
                    }
                    return;
                }
                try
                {
                    VmdMotion m = VmdParser.Load(path);
                    rd.Motion = m; rd.LoadedVmd = rd.Vmd; rd.PendingVmd = "";
                    rd.Mm.Motion = m; rd.Mm.MotionName = Path.GetFileName(path); rd.Mm.HasMotionData = true; rd.Mm.BaselineReady = false;
                    EnsureVmdBaseline(rd.Mm);
                    RemoteLog("远程渲染：已加载 " + rd.Vmd + "（帧 " + m.BoneFrames.Count + "）到 SubAvatar_" + rd.Sid);
                }
                catch (Exception ex) { Log.Warning("[APE-SYNC] 远程 VMD 加载失败: " + ex.Message); rd.Motion = null; }
            }
        }

        private void RemoteLog(string msg)
        {
            Log.Msg("[APE-SYNC] " + msg);
        }

        private void TickRemoteDances()
        {
            foreach (RemoteDance rd in _remoteDances.Values)
            {
                if (rd.Motion == null || rd.Mm == null || rd.BoneMap == null || rd.BoneMap.Count == 0) continue;
                if (!rd.Playing) continue;
                rd.Mm.Time += Time.unscaledDeltaTime;
                if (!AvatarLocator.IsNull(rd.Mm.Animator) && rd.Mm.Animator.enabled) rd.Mm.Animator.enabled = false;
                float last = rd.Motion.LastFrame;
                if (last > 0f && rd.Mm.Time * 30f >= last) { rd.Mm.Time = last / 30f; rd.Playing = false; rd.Mm.Playing = false; }
                try { ApplyVmdFrame(rd.Motion, rd.BoneMap, rd.Mm, rd.Mm.Time * 30f); } catch { }
            }
        }

        private void PruneRemoteDances()
        {
            List<ulong> stale = null;
            foreach (KeyValuePair<ulong, RemoteDance> kv in _remoteDances)
            {
                if (Time.unscaledTime - kv.Value.LastSeen > SyncDanceTimeout) { if (stale == null) stale = new List<ulong>(); stale.Add(kv.Key); }
            }
            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                {
                    RemoteDance rd = _remoteDances[stale[i]];
                    ReleaseRemoteDance(rd);
                    _remoteDances.Remove(stale[i]);
                }
                RefreshModelListIfOpen();
            }
        }

        private void ReleaseRemoteDance(RemoteDance rd)
        {
            if (rd.Mm != null)
            {
                rd.Mm.Playing = false; rd.Mm.Paused = false;
                if (!AvatarLocator.IsNull(rd.Mm.Animator) && !rd.Mm.Animator.enabled) rd.Mm.Animator.enabled = true;
                ResetFace(rd.Mm);   // 交还表情：否则远程角色 FaceProxy 保持关闭、表情冻结
            }
        }

        // 清理超时未完成的 VMD 兜底传输分片，避免断线残留占用内存
        private void PruneIncomingVmds()
        {
            const float timeout = 30f;
            List<string> stale = null;
            foreach (KeyValuePair<string, IncomingVmd> kv in _incomingVmds)
            {
                if (Time.unscaledTime - kv.Value.LastChunk > timeout) { if (stale == null) stale = new List<string>(); stale.Add(kv.Key); }
            }
            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++) _incomingVmds.Remove(stale[i]);
            }
        }

        private void ClearRemoteDances()
        {
            foreach (RemoteDance rd in _remoteDances.Values)
            {
                ReleaseRemoteDance(rd);
            }
            _remoteDances.Clear();
            _incomingVmds.Clear();
            if (_followSid != 0) _followSid = 0;
        }

        // ---------------- 跟跳 ----------------
        private bool StartFollow(ulong sid)
        {
            RemoteDance rd = GetOrCreateRemoteDance(sid);
            if (string.IsNullOrEmpty(rd.Vmd)) { SetStatus("跟跳失败：该玩家没在跳舞"); return false; }
            string path = ResolveVmdPath(rd.Vmd);
            if (string.IsNullOrEmpty(path))
            {
                if (!string.IsNullOrEmpty(rd.BaseId)) SendEnvelopeTo(rd.BaseId, "reqVmd", _localSid, rd.Vmd, 0f, false, "", 0, 0, null);
                _followSid = sid;   // 先记下，等文件到了再起跳
                SetStatus("正在请求 VMD: " + rd.Vmd + " ...");
                return true;
            }
            return DoFollowWithPath(sid, rd, path);
        }

        private bool DoFollowWithPath(ulong sid, RemoteDance rd, string path)
        {
            Transform own = FindLocalAvatarRootForSync();
            if (AvatarLocator.IsNull(own)) { SetStatus("未找到自己的角色"); _followSid = 0; return false; }
            SelectModelRoot(own, AvatarLocator.GetAvatarDisplayName(own));
            ModelMotion cm = CurrentMotion();
            if (cm == null) { _followSid = 0; return false; }
            try
            {
                ClearMotionFor(cm);
                VmdMotion m = VmdParser.Load(path);
                cm.Motion = m; cm.MotionName = Path.GetFileName(path); cm.HasMotionData = true;
                cm.BaselineReady = false; cm.Time = rd.T; cm.Playing = true; cm.Paused = false;
                if (!AvatarLocator.IsNull(cm.Animator)) cm.Animator.enabled = false;
                EnsureRetargetLoaded();
                EnsureVmdBaseline(cm);
                TryLoadMusicForSync(rd.Music);
                _followSid = sid;
                // 请求对方精确进度，拿到后吸附对齐（消除首帧延迟）
                if (!string.IsNullOrEmpty(rd.BaseId)) SendEnvelopeTo(rd.BaseId, "reqSeek", _localSid, rd.Vmd, 0f, false, "", 0, 0, null);
                SetStatus("跟跳: " + cm.MotionName + " @" + rd.T.ToString("0.0") + "s");
                return true;
            }
            catch (Exception ex) { Log.Warning("[APE-SYNC] 跟跳失败: " + ex.Message); SetStatus("跟跳失败"); _followSid = 0; return false; }
        }

        // ---------------- 兜底传输 ----------------
        private void OnVmdRequest(string fromBaseId, string vmd)
        {
            string path = ResolveVmdPath(vmd);
            if (string.IsNullOrEmpty(path))
            {
                Log.Warning("[APE-SYNC] reqVmd: 本地找不到 VMD 文件（无法服务）: " + vmd);
                return;
            }
            if (string.IsNullOrEmpty(fromBaseId)) return;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                int total = bytes.Length == 0 ? 0 : (bytes.Length + SyncChunkSize - 1) / SyncChunkSize;
                Log.Msg("[APE-SYNC] 发送 VMD 分片 " + total + " 片给 " + fromBaseId + "（" + bytes.Length + " 字节）: " + Path.GetFileName(path));
                for (int i = 0; i < total; i++)
                {
                    int off = i * SyncChunkSize;
                    int len = Math.Min(SyncChunkSize, bytes.Length - off);
                    byte[] part = new byte[len];
                    Array.Copy(bytes, off, part, 0, len);
                    SendEnvelopeTo(fromBaseId, "vmdData", _localSid, vmd, 0f, false, "", i, total, Convert.ToBase64String(part));
                }
            }
            catch (Exception ex) { Log.Warning("[APE-SYNC] 发送 VMD 失败: " + ex.Message); }
        }

        private void OnVmdChunk(SyncPayload p)
        {
            if (string.IsNullOrEmpty(p.vmd) || string.IsNullOrEmpty(p.data) || p.n <= 0) return;
            string key = p.vmd + "|" + p.sid;
            if (!_incomingVmds.TryGetValue(key, out IncomingVmd iv)) { iv = new IncomingVmd { File = p.vmd, Total = p.n }; _incomingVmds[key] = iv; }
            if (p.i >= 0 && p.i < p.n) iv.Chunks[p.i] = p.data;
            iv.LastChunk = Time.unscaledTime;
            if (iv.Chunks.Count < iv.Total) return;
            try
            {
                EnsurePoseDir();
                string dest = Path.Combine(_poseDir, Path.GetFileName(p.vmd));
                using (FileStream fs = new FileStream(dest, FileMode.Create, FileAccess.Write))
                {
                    for (int i = 0; i < iv.Total; i++)
                    {
                        byte[] part = Convert.FromBase64String(iv.Chunks[i]);
                        fs.Write(part, 0, part.Length);
                    }
                }
                _incomingVmds.Remove(key);
                SetStatus("已接收 VMD: " + p.vmd);
                // 有等待它的远程渲染/跟跳 → 立刻应用
                if (_followSid == p.sid)
                {
                    RemoteDance rd = GetOrCreateRemoteDance(p.sid);
                    if (!string.IsNullOrEmpty(rd.Vmd)) DoFollowWithPath(p.sid, rd, dest);
                }
                else if (_remoteDances.TryGetValue(p.sid, out RemoteDance r2) && r2.Vmd == p.vmd)
                {
                    r2.LoadedVmd = ""; r2.Motion = null;   // 强制重载
                    EnsureRemoteMotion(r2);
                }
            }
            catch (Exception ex) { Log.Warning("[APE-SYNC] VMD 重组失败: " + ex.Message); }
        }

        // ---------------- 跟跳精确进度握手 ----------------
        // B 跟跳 A 时请求 A 的精确进度；A 回一条 seek；B 收到后吸附对齐，把首帧延迟压到网络延迟级别。

        private void OnSeekRequest(string fromBaseId, string vmd)
        {
            if (string.IsNullOrEmpty(fromBaseId)) return;
            ModelMotion cm = CurrentMotion();
            if (cm == null || cm.Motion == null) return;   // 没在跳舞，不回
            string curVmd = string.IsNullOrEmpty(cm.MotionName) ? vmd : cm.MotionName;
            string music = MusicReady ? _musicName : "";
            SendEnvelopeTo(fromBaseId, "seek", _localSid, curVmd, cm.Time, cm.Playing, music, 0, 0, null);
        }

        private void OnSeekResponse(SyncPayload p)
        {
            if (_followSid == 0 || p.sid != _followSid) return;   // 只接受正在跟跳的玩家回应
            RemoteDance rd = GetOrCreateRemoteDance(p.sid);
            rd.T = p.t;
            rd.Playing = p.playing;
            rd.LastSeen = Time.unscaledTime;
            ModelMotion cm = CurrentMotion();
            if (cm != null && cm.Motion != null && cm.BoneMap != null && cm.BoneMap.Count > 0)
            {
                cm.Time = p.t;
                cm.Playing = p.playing;
                cm.Paused = !p.playing;
            }
        }

        // ---------------- 文件/音乐/骨骼辅助 ----------------
        private string ResolveVmdPath(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            EnsurePoseDir();
            string p = Path.Combine(_poseDir, name);
            if (File.Exists(p)) return p;
            try
            {
                // VMD 常放在 vmd/<分类>/<文件>.vmd 子目录里，递归搜整个 pose 目录（忽略大小写）
                string[] files = Directory.GetFiles(_poseDir, "*", SearchOption.AllDirectories);
                for (int i = 0; i < files.Length; i++)
                {
                    if (string.Equals(Path.GetFileName(files[i]), name, StringComparison.OrdinalIgnoreCase)) return files[i];
                }
            }
            catch { }
            return null;
        }

        private void TryLoadMusicForSync(string musicName)
        {
            if (string.IsNullOrEmpty(musicName) || MusicReady) return;
            string path = ResolveMusicPath(musicName);
            if (string.IsNullOrEmpty(path)) { Log.Msg("[APE-SYNC] 无同名音乐，跳过音乐同步: " + musicName); return; }
            LoadMusicFileForSync(path, musicName);
        }

        private void LoadMusicFileForSync(string sourcePath, string name)
        {
            if (_musicLoading) return;
            try
            {
                _musicLoaded = false; _musicPaused = false;
                if (!AvatarLocator.IsNull(_musicSource)) { try { _musicSource.Stop(); _musicSource.clip = null; } catch { } }
                DisposeMusicHandle();
                _musicDiscardResult = false;
                _musicName = name;
                CleanupMusicTemp();
                CleanupMusicCacheDir();
                string loadPath = PrepareMusicTempPath(sourcePath);
                if (loadPath != sourcePath) _musicTempPath = loadPath;
                Il2CppProject.IExternalAudioClipLoader loader = ResolveAudioLoader();
                if (loader != null) _musicLoadTask = loader.LoadAudioClipFromFileAsync(loadPath, Il2CppSystem.Threading.CancellationToken.None);
                else { Il2CppProject.ExternalAudioClipLoader concrete = new Il2CppProject.ExternalAudioClipLoader(); _musicLoadTask = concrete.LoadAudioClipFromFileAsync(loadPath, Il2CppSystem.Threading.CancellationToken.None); }
                _musicLoading = true;
            }
            catch (Exception ex) { Log.Warning("[APE-SYNC] 音乐同步加载失败: " + ex.Message); }
        }

        private string ResolveMusicPath(string name)
        {
            EnsurePoseDir();
            string dir = Path.Combine(_poseDir, "music");
            if (!Directory.Exists(dir)) return null;
            string p = Path.Combine(dir, name);
            if (File.Exists(p)) return p;
            try
            {
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    if (string.Equals(Path.GetFileName(files[i]), name, StringComparison.OrdinalIgnoreCase)) return files[i];
                }
            }
            catch { }
            return null;
        }

        private Transform FindLocalAvatarRootForSync()
        {
            foreach (Transform r in AvatarLocator.FindAllAvatarRoots())
            {
                if (AvatarLocator.GetScopeName(r) == ("SubAvatar_" + _localSid)) return r;
            }
            return AvatarLocator.FindLocalAvatarRoot();
        }

        private Dictionary<HumanBodyBones, Transform> BuildBoneMapFor(Transform root)
        {
            Dictionary<HumanBodyBones, Transform> map = new Dictionary<HumanBodyBones, Transform>();
            Animator anim = AvatarLocator.GetAnimator(root);
            if (!AvatarLocator.IsNull(anim) && anim.isHuman)
            {
                foreach (HumanBodyBones b in Enum.GetValues(typeof(HumanBodyBones)))
                {
                    if (b == HumanBodyBones.LastBone) continue;
                    Transform t = anim.GetBoneTransform(b);
                    if (!AvatarLocator.IsNull(t)) map[b] = t;
                }
            }
            if (!map.ContainsKey(HumanBodyBones.LeftToes) && map.TryGetValue(HumanBodyBones.LeftFoot, out Transform lf) && !AvatarLocator.IsNull(lf) && lf.childCount > 0) map[HumanBodyBones.LeftToes] = lf.GetChild(0);
            if (!map.ContainsKey(HumanBodyBones.RightToes) && map.TryGetValue(HumanBodyBones.RightFoot, out Transform rf) && !AvatarLocator.IsNull(rf) && rf.childCount > 0) map[HumanBodyBones.RightToes] = rf.GetChild(0);
            return map;
        }

        // ---------------- 模型列表 UI 增强(由 RefreshModelList 调用) ----------------
        public void SyncOnModelListRefreshed(List<(Transform Root, string Name)> items)
        {
            ClearSyncRowButtons();
            if (_modelListRoot == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                Transform root = items[i].Root;
                string name = items[i].Name;
                ulong sid = SidOfRoot(root);
                bool isLocal = sid == _localSid || AvatarLocator.IsLocalAvatar(root);

                // 置灰逻辑
                bool grayed = false;
                if (_syncEnabled) grayed = !isLocal;
                else if (_followSid != 0) grayed = !(isLocal || sid == _followSid);
                if (i < _modelButtons.Count)
                {
                    Button nb = _modelButtons[i].GetComponent<Button>();
                    if (nb != null) nb.interactable = !grayed;
                    // 只在置灰时改色；不置灰时保留 CreateButton 按 primary(有动作=白底黑字) 设的字色
                    if (grayed)
                    {
                        TextMeshProUGUI lbl = _modelButtons[i].GetComponentInChildren<TextMeshProUGUI>();
                        if (lbl != null) lbl.color = new Color(0.5f, 0.52f, 0.56f, 1f);
                    }
                }

                // 同步按钮(自己) / 跟跳按钮(广播中的远程)
                if (isLocal)
                {
                    AddSyncRowButton(i, "同步", _syncEnabled ? "结束" : "同步", () => ToggleSync());
                }
                else
                {
                    RemoteDance rd = _remoteDances.TryGetValue(sid, out RemoteDance d) ? d : null;
                    if (rd != null && !string.IsNullOrEmpty(rd.Vmd) && Time.unscaledTime - rd.LastSeen <= SyncDanceTimeout)
                    {
                        AddSyncRowButton(i, "跟跳", _followSid == sid ? "结束" : "跟跳", () => ToggleFollow(sid));
                    }
                }
            }
        }

        private void AddSyncRowButton(int slot, string goName, string label, Action onClick)
        {
            float x = ModelListWidth - 2f;   // 名字按钮右侧单独一列，不挤压名字
            Button b = NativeUi.CreateButton(_modelListRoot.transform, true, goName + slot, label, 13f, new Vector2(x, -slot * 34f), new Vector2(SyncBtnWidth, 32f), onClick, out _);
            _syncRowButtons.Add(b.gameObject);
        }

        private void ClearSyncRowButtons()
        {
            for (int i = 0; i < _syncRowButtons.Count; i++)
            {
                if (!Ui.IsNull(_syncRowButtons[i])) UnityEngine.Object.Destroy(_syncRowButtons[i]);
            }
            _syncRowButtons.Clear();
        }

        private ulong SidOfRoot(Transform root)
        {
            string scope = AvatarLocator.GetScopeName(root);
            if (scope.StartsWith("SubAvatar_", StringComparison.Ordinal) && ulong.TryParse(scope.Substring("SubAvatar_".Length), out ulong sid)) return sid;
            return _localSid;
        }

        private void RefreshModelListIfOpen()
        {
            if (_modelListRoot != null && _modelListRoot.activeSelf) RefreshModelList();
        }

        // 联机同步：浮动小窗(表情/重定向/映射等)打开时向右避让，别挡住模型列表里的同步/跟跳按钮
        private void AvoidSyncButtonsOnOpen(GameObject panel)
        {
            if (panel == null) return;
            RectTransform rt = panel.GetComponent<RectTransform>();
            if (rt == null) return;
            float right = DockMargin + GroupWModel + DockGap + ModelListWidth + SyncColWidth + 6f;
            Vector2 pos = rt.anchoredPosition;
            if (pos.x < right) pos.x = right;
            rt.anchoredPosition = pos;
        }
    }
}
