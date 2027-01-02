using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppProject.NetWork;
using Il2CppSteamworks;
using UnityEngine;
using UnityEngine.UI;

namespace AvatarPoseEditor
{
    /// <summary>
    /// 角色定位：视角相机、本地头像根节点、Animator、骨骼收集。
    /// 实现思路照搬 FreeAccessory（已验证的 IL2CPP 反射/遍历套路）。
    /// </summary>
    public static class AvatarLocator
    {
        public static bool IsNull(UnityEngine.Object o)
        {
            return (UnityEngine.Object)(object)o == (UnityEngine.Object)null;
        }

        public static bool IsNull(object o)
        {
            return o == null;
        }

        /// <summary>取当前用于渲染头像的相机：优先 Camera.main，其次带 MainCamera 标签的启用相机。</summary>
        public static Camera GetViewCamera()
        {
            Camera cam = Camera.main;
            if (!IsNull(cam) && cam.enabled && cam.gameObject.activeInHierarchy)
            {
                return cam;
            }
            Il2CppArrayBase<Camera> all = Resources.FindObjectsOfTypeAll<Camera>();
            if (all == null)
            {
                return cam;
            }
            Camera fallback = null;
            for (int i = 0; i < all.Length; i++)
            {
                Camera c = all[i];
                if (IsNull(c) || !c.enabled || !c.gameObject.activeInHierarchy)
                {
                    continue;
                }
                if (c.tag == "MainCamera")
                {
                    return c;
                }
                if (IsNull(fallback))
                {
                    fallback = c;
                }
            }
            return fallback;
        }

        /// <summary>本地头像根节点 ProjectAvatar（单机 ProjectContext 下 / 联机 SubAvatar_&lt;id&gt; 下）。</summary>
        public static Transform FindLocalAvatarRoot()
        {
            GameObject g = GameObject.Find("ProjectContext(Clone)/P_ProjectAvatar/ProjectAvatar");
            if (!IsNull(g))
            {
                return g.transform;
            }
            g = GameObject.Find("ProjectContext/P_ProjectAvatar/ProjectAvatar");
            if (!IsNull(g))
            {
                return g.transform;
            }
            Il2CppArrayBase<Transform> all = Resources.FindObjectsOfTypeAll<Transform>();
            if (all == null)
            {
                return null;
            }
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (IsNull(t) || t.name != "ProjectAvatar")
                {
                    continue;
                }
                if (!IsNull(t.parent) && t.parent.name == "P_ProjectAvatar")
                {
                    return t;
                }
            }
            return null;
        }

        /// <summary>枚举房间内所有「激活中」的头像根节点（本地 ProjectContext(Clone) + 联机 SubAvatar_&lt;id&gt;），排除未激活的模板/副本。</summary>
        public static List<Transform> FindAllAvatarRoots()
        {
            List<Transform> result = new List<Transform>();
            Il2CppArrayBase<Transform> all = Resources.FindObjectsOfTypeAll<Transform>();
            if (all == null)
            {
                return result;
            }
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (IsNull(t) || t.name != "ProjectAvatar")
                {
                    continue;
                }
                if (IsNull(t.parent) || t.parent.name != "P_ProjectAvatar")
                {
                    continue;
                }
                // 只保留激活中的（排除未激活的模板/隐藏副本）
                if (!t.gameObject.activeInHierarchy)
                {
                    continue;
                }
                result.Add(t);
            }
            return result;
        }

        // ---- 名字解析缓存（反射，避免每帧重复） ----
        private static object _installerReal;
        private static object _avatarNameReader;
        private static object _subAvatarInfoGetter;
        private static MonoBehaviour _installerBehaviour;
        private static MonoBehaviour _subAvatarSource;
        private static float _nextInstallerFind;
        private static float _nextInfoGetterFind;
        private static object _networkSession;
        private static MonoBehaviour _networkSource;
        private static float _nextNetworkFind;
        private static readonly HashSet<string> _loggedScopes = new HashSet<string>();
        private static int _nameLogCount;
        private static int _localNameLogCount;

        /// <summary>头像的显示名：模型名优先（反射），退回名字标签 / 「玩家 &lt;id&gt;」/「本地角色」。</summary>
        public static string GetAvatarDisplayName(Transform root)
        {
            string result = "?";
            if (!IsNull(root))
            {
                string scope = GetScopeName(root);
                if (scope.StartsWith("SubAvatar_", StringComparison.Ordinal))
                {
                    string id = scope.Substring("SubAvatar_".Length);
                    string name = "";
                    if (ulong.TryParse(id, out ulong sid))
                    {
                        name = ReadSubAvatarName(sid);
                    }
                    if (string.IsNullOrEmpty(name))
                    {
                        name = ReadNameplateText(root);
                    }
                    if (string.IsNullOrEmpty(name))
                    {
                        name = "玩家 " + id;
                    }
                    result = name;
                }
                else
                {
                    // 单机主模型（ProjectContext(Clone)）
                    string local = ReadLocalAvatarName();
                    if (!string.IsNullOrEmpty(local))
                    {
                        result = local;
                    }
                    else
                    {
                        // 联机时本地玩家：拿自己的 SteamID 查副模型名（和远程玩家一致），查不到再退回 Steam 昵称
                        ulong myId = GetLocalSteamId();
                        string mine = (myId != 0) ? ReadSubAvatarName(myId) : "";
                        if (string.IsNullOrEmpty(mine))
                        {
                            mine = GetLocalSteamName();
                        }
                        result = string.IsNullOrEmpty(mine) ? root.name : mine;
                    }
                }
            }
            // 诊断日志：每种 scope+结果只记一次
            string sc = GetScopeName(root);
            if (_nameLogCount < 40 && _loggedScopes.Add(sc + "|" + result))
            {
                _nameLogCount++;
                Log.Msg("[APE-NAME] scope='" + sc + "' -> '" + result + "'");
            }
            return result;
        }

        /// <summary>角色根所在作用域名：单机 = "ProjectContext(Clone)"，联机 = "SubAvatar_&lt;id&gt;"。</summary>
        public static string GetScopeName(Transform root)
        {
            if (IsNull(root) || IsNull(root.parent) || IsNull(root.parent.parent))
            {
                return "";
            }
            return root.parent.parent.name;
        }

        /// <summary>是否本地/主角（单机 ProjectContext 下的本地头像）。联机的主角（本地玩家）识别后续再补。</summary>
        public static bool IsLocalAvatar(Transform root)
        {
            string scope = GetScopeName(root);
            return scope == "ProjectContext" || scope == "ProjectContext(Clone)";
        }

        private static bool _nameplateLogged;

        /// <summary>头顶名字标签文本（TMP / legacy Text，反射读 text / m_text）。</summary>
        private static string ReadNameplateText(Transform root)
        {
            try
            {
                Transform scope = root;
                if (!IsNull(root.parent) && !IsNull(root.parent.parent))
                {
                    scope = root.parent.parent;
                }
                // 只扫描联机的 SubAvatar_<id> 子树（单机的 ProjectContext(Clone) 太大，交给反射读角色名）
                if (!scope.name.StartsWith("SubAvatar_", StringComparison.Ordinal))
                {
                    return "";
                }
                Il2CppArrayBase<MonoBehaviour> comps = scope.GetComponentsInChildren<MonoBehaviour>(true);
                if (comps == null)
                {
                    return "";
                }
                string fallback = "";
                HashSet<string> typeNames = new HashSet<string>();
                for (int i = 0; i < comps.Length; i++)
                {
                    MonoBehaviour c = comps[i];
                    if (IsNull(c))
                    {
                        continue;
                    }
                    string tn = GameReflect.GetTrueTypeName(c);
                    if (!string.IsNullOrEmpty(tn) && typeNames.Count < 60)
                    {
                        typeNames.Add(tn);
                    }
                    string s = TryReadText(c);
                    if (string.IsNullOrEmpty(s))
                    {
                        continue;
                    }
                    s = s.Trim();
                    if (s.Length == 0 || s.Length > 64)
                    {
                        continue;
                    }
                    string goName = c.gameObject.name;
                    if (goName.IndexOf("Name", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        goName.IndexOf("Label", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return s;
                    }
                    if (fallback.Length == 0)
                    {
                        fallback = s;
                    }
                }
                if (!_nameplateLogged)
                {
                    _nameplateLogged = true;
                    Log.Msg("[AvatarPoseEditor] 名字标签扫描 (" + scope.name + "): 组件=" + string.Join(",", typeNames));
                }
                return fallback;
            }
            catch
            {
            }
            return "";
        }

        private static string TryReadText(MonoBehaviour c)
        {
            try
            {
                object t = GameReflect.GetMember(c, "text");
                if (t == null)
                {
                    t = GameReflect.GetMember(c, "m_text");
                }
                if (t != null)
                {
                    string s = t.ToString();
                    if (!string.IsNullOrEmpty(s))
                    {
                        return s;
                    }
                }
            }
            catch
            {
            }
            return "";
        }

        private static void ResolveInstaller()
        {
            if (_installerReal != null)
            {
                if (!IsNull(_installerBehaviour))
                {
                    return;
                }
                _installerReal = null;
                _avatarNameReader = null;
                _installerBehaviour = null;
                _nextInstallerFind = 0f;
            }
            if (Time.unscaledTime < _nextInstallerFind)
            {
                return;
            }
            _nextInstallerFind = Time.unscaledTime + 5f;
            string[] mbNames = new string[] { "RoomMultiSceneInstaller", "RoomSceneInstaller", "AvatarCustomSceneInstaller" };
            string[] typeNames = new string[]
            {
                "Il2CppProject.HomeScene.RoomMultiScene.RoomMultiSceneInstaller",
                "Il2CppProject.RoomScene.RoomSceneInstaller",
                "Il2CppProject.AvatarCustomScene.AvatarCustomSceneInstaller",
            };
            for (int i = 0; i < mbNames.Length; i++)
            {
                MonoBehaviour mb = GameReflect.FindBehaviourByTrueName(mbNames[i]);
                if (IsNull(mb))
                {
                    continue;
                }
                Type t = GameReflect.SyncFindType(typeNames[i]);
                object real = GameReflect.SyncCastToReal(mb, t);
                if (real == null)
                {
                    continue;
                }
                _installerReal = real;
                _installerBehaviour = mb;
                object reader = GameReflect.GetMember(real, "_customAvatarNameVariableReader");
                _avatarNameReader = reader;
                Log.Msg("[APE-NAME] ResolveInstaller 找到 " + mbNames[i] + " (reader=" + (reader != null ? "有" : "无") + ")");
                return;
            }
        }

        private static string ReadLocalAvatarName()
        {
            try
            {
                ResolveInstaller();
                string s = TryReadLocalAvatarName();
                if (string.IsNullOrEmpty(s))
                {
                    // 缓存可能已失效（换房），强制重解析一次再试
                    _installerReal = null;
                    _avatarNameReader = null;
                    _installerBehaviour = null;
                    _nextInstallerFind = 0f;
                    ResolveInstaller();
                    s = TryReadLocalAvatarName();
                }
                if (_localNameLogCount < 20)
                {
                    _localNameLogCount++;
                    Log.Msg("[APE-NAME] ReadLocalAvatarName='" + (string.IsNullOrEmpty(s) ? "(空)" : s) + "'");
                }
                return s;
            }
            catch
            {
            }
            return "";
        }

        private static string TryReadLocalAvatarName()
        {
            if (_avatarNameReader == null)
            {
                return "";
            }
            object val = GameReflect.InvokeReaderRead(_avatarNameReader);
            if (val == null)
            {
                return "";
            }
            object name = GameReflect.GetMember(val, "AvatarName");
            return name != null ? name.ToString() : "";
        }

        /// <summary>ISubAvatarInfoGetter.GetAvatarName(ulong)：大小 id（房主自己的副模型小 id / 远程玩家 SteamID）都适用。取不到时退回自定义 JSON 解析名字。</summary>
        private static string ReadSubAvatarName(ulong id)
        {
            try
            {
                ResolveSubAvatarInfoGetter();
                if (_subAvatarInfoGetter == null)
                {
                    Log.Warning("[APE-NAME] 无 ISubAvatarInfoGetter，无法查 id=" + id);
                    return "";
                }
                object o = GameReflect.CallMethod(_subAvatarInfoGetter, "GetAvatarName", new object[] { id });
                string s = o != null ? o.ToString() : "";
                if (!string.IsNullOrEmpty(s))
                {
                    return s.Trim();
                }
                Log.Msg("[APE-NAME] GetAvatarName 空，走 JSON 兜底 id=" + id);
                return ReadSubAvatarNameViaJson(id);
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-NAME] ReadSubAvatarName 异常: " + ex.Message);
            }
            return "";
        }

        /// <summary>GetAvatarCustomJsonString(id) → UploadAvatarSceneInstaller.TryGetAvatarName(json) 解析名字（远程玩家兜底）。</summary>
        private static string ReadSubAvatarNameViaJson(ulong id)
        {
            try
            {
                ResolveSubAvatarInfoGetter();
                if (_subAvatarInfoGetter == null)
                {
                    return "";
                }
                object json = GameReflect.CallMethod(_subAvatarInfoGetter, "GetAvatarCustomJsonString", new object[] { id });
                string jsonStr = json != null ? json.ToString() : "";
                Log.Msg("[APE-NAME] GetAvatarCustomJsonString id=" + id + " len=" + (jsonStr == null ? 0 : jsonStr.Length));
                if (string.IsNullOrEmpty(jsonStr))
                {
                    return "";
                }
                object name = GameReflect.CallStaticMethod("Il2CppProject.HomeScene.RoomScene.WorkshopItemsScene.UploadAvatarScene.UploadAvatarSceneInstaller", "TryGetAvatarName", new object[] { jsonStr });
                string s = name != null ? name.ToString() : "";
                return string.IsNullOrEmpty(s) ? "" : s.Trim();
            }
            catch
            {
            }
            return "";
        }

        private static void ResolveNetworkSession()
        {
            if (_networkSession != null)
            {
                if (!IsNull(_networkSource))
                {
                    return;
                }
                _networkSession = null;
                _networkSource = null;
                _nextNetworkFind = 0f;
            }
            if (Time.unscaledTime < _nextNetworkFind)
            {
                return;
            }
            _nextNetworkFind = Time.unscaledTime + 10f;
            try
            {
                Il2CppArrayBase<MonoBehaviour> all = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        MonoBehaviour mb = all[i];
                        if (IsNull(mb))
                        {
                            continue;
                        }
                        object g = GameReflect.GetMember(mb, "_networkSessionManager");
                        if (g == null)
                        {
                            continue;
                        }
                        object myId = GameReflect.CallMethod(g, "GetMyId", null);
                        if (myId != null)
                        {
                            _networkSession = g;
                            _networkSource = mb;
                            Log.Msg("[APE-NAME] 找到 IRoomNetworkSession (GetMyId=" + myId + ", 来自 " + GameReflect.GetTrueTypeName(mb) + ")");
                            return;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        public static ulong GetLocalSteamId()
        {
            try
            {
                CSteamID sid = SteamUser.GetSteamID();
                ulong myId = sid.m_SteamID;
                if (myId != 0)
                {
                    Log.Msg("[APE-NAME] 本地 SteamID=" + myId);
                    return myId;
                }
                Log.Warning("[APE-NAME] SteamUser.GetSteamID 返回 0");
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-NAME] SteamUser.GetSteamID 异常: " + ex.Message);
            }
            return 0;
        }
        /// <summary>本地玩家自己的 Steam 昵称（SteamFriends.GetPersonaName）。</summary>
        private static string GetLocalSteamName()
        {
            try
            {
                string s = SteamFriends.GetPersonaName();
                if (!string.IsNullOrEmpty(s))
                {
                    Log.Msg("[APE-NAME] 本地 Steam 昵称=" + s);
                    return s;
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-NAME] GetPersonaName 异常: " + ex.Message);
            }
            return "";
        }

        /// <summary>联机同步：暴露房间网络会话 SteamNetworkSessionManager（PoseEditor.Sync.cs 使用）。
        /// 必须 TryCast 到具体类型，否则 GetType() 只会返回 UnityEngine.MonoBehaviour 基类型，
        /// 反射找不到 SendMessageToAll/SendMessageToUser/GetMyId/IsJoinedRoom。</summary>
        public static object GetRoomNetworkSession()
        {
            // 已有有效缓存（具体类型包装）直接返回
            if (_networkSession != null && !IsNull(_networkSource)) return _networkSession;
            // 首选：按真实类型名找，并 cast 到具体类型
            try
            {
                MonoBehaviour mb = GameReflect.FindBehaviourByTrueName("SteamNetworkSessionManager");
                if (!IsNull(mb))
                {
                    SteamNetworkSessionManager real = mb.TryCast<SteamNetworkSessionManager>();
                    if (real != null)
                    {
                        _networkSession = real;
                        _networkSource = mb;
                        Log.Msg("[APE-SYNC] 已解析到 SteamNetworkSessionManager 会话（cast 成功）");
                        return _networkSession;
                    }
                    Log.Warning("[APE-SYNC] TryCast<SteamNetworkSessionManager> 失败");
                }
            }
            catch (Exception ex) { Log.Warning("[APE-SYNC] 解析 SteamNetworkSessionManager 异常: " + ex.Message); }
            // 兜底：旧的 _networkSessionManager 字段扫描
            ResolveNetworkSession();
            return _networkSession;
        }

        private static void ResolveSubAvatarInfoGetter()
        {
            if (_subAvatarInfoGetter != null)
            {
                if (!IsNull(_subAvatarSource))
                {
                    return;
                }
                _subAvatarInfoGetter = null;
                _subAvatarSource = null;
                _nextInfoGetterFind = 0f;
            }
            if (Time.unscaledTime < _nextInfoGetterFind)
            {
                return;
            }
            _nextInfoGetterFind = Time.unscaledTime + 10f;
            try
            {
                // 1) 已知 Installer（MonoBehaviour）上挂着 ISubAvatarInfoGetter
                string[] mbNames = new string[] { "RoomRaycastManagerObjectInstaller", "RoomSceneInstaller", "AvatarCustomSceneInstaller", "SubAvatarObjectInstaller" };
                string[] typeNames = new string[]
                {
                    "Il2CppProject.HomeScene.RoomScene.RoomRaycastManagerObject.RoomRaycastManagerObjectInstaller",
                    "Il2CppProject.RoomScene.RoomSceneInstaller",
                    "Il2CppProject.AvatarCustomScene.AvatarCustomSceneInstaller",
                    "Il2CppProject.HomeScene.RoomScene.SubAvatarObject.SubAvatarObjectInstaller",
                };
                for (int i = 0; i < mbNames.Length; i++)
                {
                    MonoBehaviour mb = GameReflect.FindBehaviourByTrueName(mbNames[i]);
                    if (IsNull(mb))
                    {
                        continue;
                    }
                    Type t = GameReflect.SyncFindType(typeNames[i]);
                    object real = GameReflect.SyncCastToReal(mb, t);
                    object g = GameReflect.GetMember(real, "_subAvatarInfoGetter");
                    if (g != null)
                    {
                        _subAvatarInfoGetter = g;
                        _subAvatarSource = mb;
                        Log.Msg("[AvatarPoseEditor] 通过 " + mbNames[i] + " 解析到 ISubAvatarInfoGetter");
                        return;
                    }
                }
                // 2) 兜底：扫场景里任意 MonoBehaviour 的 SubAvatarInfoGetter 属性
                Il2CppArrayBase<MonoBehaviour> all = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
                if (all != null)
                {
                    for (int j = 0; j < all.Length; j++)
                    {
                        MonoBehaviour mb = all[j];
                        if (IsNull(mb))
                        {
                            continue;
                        }
                        object g = GameReflect.GetMember(mb, "_subAvatarInfoGetter");
                        if (g != null)
                        {
                            _subAvatarInfoGetter = g;
                            _subAvatarSource = mb;
                            Log.Msg("[AvatarPoseEditor] 通过全场景扫描解析到 ISubAvatarInfoGetter (" + GameReflect.GetTrueTypeName(mb) + ")");
                            return;
                        }
                    }
                }
                Log.Warning("[AvatarPoseEditor] 未能解析 ISubAvatarInfoGetter，副模型名将退回「玩家 <id>」");
            }
            catch (Exception ex)
            {
                Log.Warning("[AvatarPoseEditor] 解析 ISubAvatarInfoGetter 失败: " + ex.Message);
            }
        }

        public static Animator GetAnimator(Transform root)
        {
            if (IsNull(root))
            {
                return null;
            }
            Animator a = root.GetComponentInParent<Animator>();
            if (IsNull(a))
            {
                a = root.GetComponentInChildren<Animator>(true);
            }
            return a;
        }

        /// <summary>收集 humanoid 语义骨骼；非 humanoid 时退化为 SkinnedMeshRenderer 的绑定骨骼。</summary>
        public static List<Transform> CollectBones(Animator anim, Transform root)
        {
            HashSet<Transform> set = new HashSet<Transform>();
            if (!IsNull(anim) && anim.isHuman)
            {
                foreach (HumanBodyBones b in Enum.GetValues(typeof(HumanBodyBones)))
                {
                    if (b == HumanBodyBones.LastBone)
                    {
                        continue;
                    }
                    Transform t = anim.GetBoneTransform(b);
                    if (!IsNull(t))
                    {
                        set.Add(t);
                    }
                }
            }
            if (set.Count == 0 && !IsNull(root))
            {
                Il2CppArrayBase<SkinnedMeshRenderer> smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (smrs != null)
                {
                    for (int i = 0; i < smrs.Length; i++)
                    {
                        SkinnedMeshRenderer smr = smrs[i];
                        if (IsNull(smr) || smr.bones == null)
                        {
                            continue;
                        }
                        Il2CppReferenceArray<Transform> bones = smr.bones;
                        for (int j = 0; j < bones.Length; j++)
                        {
                            if (!IsNull(bones[j]))
                            {
                                set.Add(bones[j]);
                            }
                        }
                    }
                }
            }
            return new List<Transform>(set);
        }
    }
}
