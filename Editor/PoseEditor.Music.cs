using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppProject.AvatarCustomScene;
using Il2CppTMPro;
using AvatarPoseEditor.MMDLoader;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using FaceProxy = Il2CppProject.AvatarCustomScene.AvatarBlendShapeProxy.AvatarBlendShapeProxy;
using Object = UnityEngine.Object;

namespace AvatarPoseEditor.Editor
{
    public partial class PoseEditor
    {
// 音乐同步
        private AudioSource _musicSource;
private bool _musicLoaded;
private bool _musicLoading;
private bool _musicDiscardResult;
private bool _musicPaused;
private string _musicName = "";
private string _musicTempPath = "";
private Il2CppProject.IExternalAudioClipHandle _musicHandle;
private Il2CppCysharp.Threading.Tasks.UniTask<Il2CppProject.IExternalAudioClipHandle> _musicLoadTask;
private float _musicOffset;
private float _musicVolume = 1f;
private InputField _musicOffsetInput;
private void SyncMusicOffsetUI()
{
    if ((Object)(object)_musicOffsetInput != (Object)null && !_musicOffsetInput.isFocused)
    {
        SafeSetInputText(_musicOffsetInput, _musicOffset.ToString("0.00", CultureInfo.InvariantCulture));
    }
}
private void OnMusicOffsetInputEnd(string text)
{
    if (MmdFaceMap.TryParseScale(text, out var value))
    {
        SetMusicOffset(value);
    }
    else
    {
        SyncMusicOffsetUI();
    }
}
private void SyncMusicVolumeUI()
{
    if ((Object)(object)_musicVolumeInput != (Object)null && !_musicVolumeInput.isFocused)
    {
        SafeSetInputText(_musicVolumeInput, Mathf.RoundToInt(_musicVolume * 100f).ToString());
    }
}
private void AdjustMusicVolume(float delta)
{
    SetMusicVolume(_musicVolume + delta);
}
private void SetMusicVolume(float value)
{
    _musicVolume = Mathf.Clamp01(value);
    ApplyMusicVolume();
    SyncMusicVolumeUI();
    SetStatus("音乐音量: " + Mathf.RoundToInt(_musicVolume * 100f) + "%");
}
private void ApplyMusicVolume()
{
    if (!AvatarLocator.IsNull(_musicSource))
    {
        try { _musicSource.volume = _musicVolume; } catch { }
    }
}
private void OnMusicVolumeInputEnd(string text)
{
    if (TryParseMusicNumber(text, out float value))
    {
        int percent = Mathf.Clamp(Mathf.RoundToInt(value), 0, 100);
        SetMusicVolume(percent / 100f);
    }
    else
    {
        SetStatus("音量输入无效");
        SyncMusicVolumeUI();
    }
}
private static bool TryParseMusicNumber(string text, out float value)
{
    value = 0f;
    if (string.IsNullOrEmpty(text))
    {
        return false;
    }
    string s = text.Trim()
        .Replace("，", ".")
        .Replace(",", ".")
        .Replace("s", "")
        .Replace("S", "")
        .Replace("秒", "")
        .Replace("%", "")
        .Replace("％", "");
    return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
private void StepMusicOffset(float delta)
{
    SetMusicOffset(_musicOffset + delta);
}
private void SetMusicOffset(float value)
{
    EnsureRetargetLoaded();
    _musicOffset = Mathf.Clamp(value, -30f, 30f);
    SaveRetargetConfig();
    SyncMusicOffsetUI();
    ApplyMusicOffsetNow();
    SetStatus("歌曲偏移: " + _musicOffset.ToString("0.00", CultureInfo.InvariantCulture) + " s (" + ((_musicOffset > 0f) ? "音乐延后" : (_musicOffset < 0f ? "音乐提前" : "无偏移")) + ")");
}
private float AudioTimeForMotion(float motionTime)
{
    return motionTime - _musicOffset;
}
/// <summary>按动作时间开始音乐：音频时间 = 动作时间 - offset；负值表示还没到音乐起点，先静音等待。</summary>
private void StartMusicForMotion(float motionTime)
{
    if (!MusicReady)
    {
        return;
    }
    float audioTime = AudioTimeForMotion(motionTime);
    if (audioTime >= 0f)
    {
        StartMusicAt(audioTime);
    }
    else
    {
        StopMusicPlayback();
        try
        {
            if (!AvatarLocator.IsNull(_musicSource))
            {
                _musicSource.time = 0f;
            }
        }
        catch { }
    }
}
private void SeekMusicForMotion(float motionTime)
{
    if (!MusicReady)
    {
        return;
    }
    float audioTime = AudioTimeForMotion(motionTime);
    if (audioTime >= 0f)
    {
        SeekMusicTo(audioTime);
    }
    else
    {
        StopMusicPlayback();
        try
        {
            if (!AvatarLocator.IsNull(_musicSource))
            {
                _musicSource.time = 0f;
            }
        }
        catch { }
    }
}
private void ApplyMusicOffsetNow()
{
    if (!MusicReady)
    {
        return;
    }
    ModelMotion cm = CurrentMotion();
    bool anyPlaying = false;
    bool anyPaused = false;
    foreach (ModelMotion m in _modelMotions.Values)
    {
        if (m != null && m.Playing)
        {
            anyPlaying = true;
            if (m.Paused) anyPaused = true;
        }
    }
    if (!anyPlaying)
    {
        if (cm != null && cm.Motion != null)
        {
            SeekMusicForMotion(cm.Time);
        }
    }
    else if (anyPaused)
    {
        SeekMusicForMotion((cm != null) ? cm.Time : 0f);
    }
    else
    {
        StartMusicForMotion((cm != null) ? cm.Time : 0f);
    }
}
private void SeekFrame(int frame)
        {
            ModelMotion cm = CurrentMotion();
            if (cm == null || cm.Motion == null)
            {
                SetStatus("请先导入动作数据");
                return;
            }
            float last = cm.Motion.LastFrame;
            if (last <= 0f)
            {
                return;
            }
            frame = Mathf.Clamp(frame, 0, (int)last);
            if (!EditMode)
            {
                EnterEditMode();
            }
            if (!AvatarLocator.IsNull(cm.Animator))
            {
                cm.Animator.enabled = false;
            }
            EnsureVmdBaseline(cm);
            if (frame <= 0)
            {
                ResetAllMapLegTemporalState(cm);
            }
            cm.Time = frame / 30f;
            ApplyVmdFrame(cm.Motion, cm.BoneMap, cm, frame);
            if (MusicReady)
            {
                SeekMusicForMotion(frame / 30f);
            }
            SetStatus("帧: " + frame + " / " + (int)last);
            RefreshFrameDisplay();
        }
private void PlayAllMotion()
        {
            int n = 0;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Motion == null || m.BoneMap == null)
                {
                    continue;
                }
                if (!AvatarLocator.IsNull(m.Animator))
                {
                    m.Animator.enabled = false;
                }
                EnsureVmdBaseline(m);
                ResetAllMapLegTemporalState(m);
                m.Time = 0f;
                m.Paused = false;
                m.Playing = true;
                n++;
            }
            if (MusicReady)
            {
                StartMusicForMotion(0f);
            }
            SetStatus("已开始播放 " + n + " 个模型的动作");
        }
private void ReplayAllMotion()
        {
            int n = 0;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Motion == null)
                {
                    continue;
                }
                m.Time = 0f;
                m.Paused = false;
                m.Playing = true;
                n++;
            }
            if (MusicReady)
            {
                StartMusicForMotion(0f);
            }
            SetStatus("重新播放 " + n + " 个模型的动作");
        }
private void TogglePause()
        {
            bool anyPlaying = false;
            bool anyUnpaused = false;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Playing)
                {
                    anyPlaying = true;
                    if (!m.Paused) anyUnpaused = true;
                }
            }
            if (!anyPlaying)
            {
                SetStatus("没有在播放");
                return;
            }
            bool pause = anyUnpaused;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Playing) m.Paused = pause;
            }
            if (MusicReady)
            {
                if (pause) PauseMusic(); else ResumeMusic();
            }
            SetStatus(pause ? "已全部暂停" : "已全部继续");
            RefreshTexts();
        }
// ---------------- 音乐同步 ----------------

        private bool MusicReady
        {
            get
            {
                return _musicLoaded
                    && !AvatarLocator.IsNull(_musicSource)
                    && !AvatarLocator.IsNull(_musicSource.clip);
            }
        }
private void EnsureMusicSource()
        {
            if (!AvatarLocator.IsNull(_musicSource))
            {
                return;
            }
            GameObject go = new GameObject("AvatarPoseEditorAudio");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _musicSource = go.AddComponent<AudioSource>();
            _musicSource.playOnAwake = false;
            _musicSource.loop = false;
            _musicSource.spatialBlend = 0f;
            _musicSource.volume = _musicVolume;
        }
private void CleanupMusicTemp()
        {
            if (string.IsNullOrEmpty(_musicTempPath))
            {
                return;
            }
            try
            {
                if (File.Exists(_musicTempPath)) File.Delete(_musicTempPath);
            }
            catch { }
            _musicTempPath = "";
        }
private void CleanupMusicCacheDir()
        {
            try
            {
                if (string.IsNullOrEmpty(_poseDir)) return;
                string dir = Path.Combine(_poseDir, "music_cache");
                if (!Directory.Exists(dir)) return;
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    try { File.Delete(files[i]); } catch { }
                }
            }
            catch { }
        }
/// <summary>释放游戏返回的音频句柄，UnityWebRequest / MiniAudio 两种实现通过反射调用 Dispose。</summary>
        private void DisposeMusicHandle()
        {
            if (_musicHandle == null)
            {
                return;
            }
            try
            {
                object h = _musicHandle;
                MethodInfo dispose = h.GetType().GetMethod("Dispose", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (dispose != null)
                {
                    dispose.Invoke(h, null);
                }
                else
                {
                    object casted = GameReflect.SyncCastToReal(h, typeof(Il2CppProject.UnityWebRequestExternalAudioClipHandle));
                    if (casted != null && !ReferenceEquals(casted, h))
                    {
                        dispose = casted.GetType().GetMethod("Dispose", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        if (dispose != null) dispose.Invoke(casted, null);
                    }
                    else
                    {
                        casted = GameReflect.SyncCastToReal(h, typeof(Il2CppProject.MiniAudioExternalAudioClipHandle));
                        if (casted != null && !ReferenceEquals(casted, h))
                        {
                            dispose = casted.GetType().GetMethod("Dispose", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                            if (dispose != null) dispose.Invoke(casted, null);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-MUSIC] 释放音频句柄失败: " + ex.Message);
            }
            _musicHandle = null;
        }
private string PrepareMusicTempPath(string sourcePath)
        {
            try
            {
                string ext = Path.GetExtension(sourcePath);
                if (string.IsNullOrEmpty(ext)) ext = ".mp3";
                string dir = Path.Combine(_poseDir, "music_cache");
                Directory.CreateDirectory(dir);
                string temp = Path.Combine(dir, "music_" + Guid.NewGuid().ToString("N") + ext);
                File.Copy(sourcePath, temp, true);
                return temp;
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-MUSIC] 复制临时路径失败: " + ex.Message);
                return sourcePath;
            }
        }
private void ImportMusic()
        {
            if (_musicLoading)
            {
                SetStatus("音乐正在加载...");
                return;
            }
            EnsurePoseDir();
            string path = NativeFileDialogs.OpenAudioFile(_poseDir);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            Log.Msg("[APE-MUSIC] 选择音乐: " + path);
            // 旧的音乐先停掉
            _musicLoaded = false;
            _musicPaused = false;
            if (!AvatarLocator.IsNull(_musicSource))
            {
                try { _musicSource.Stop(); _musicSource.clip = null; } catch { }
            }
            DisposeMusicHandle();
            _musicDiscardResult = false;
            _musicName = Path.GetFileName(path);
            KeepMusicCopy(path);   // 联机同步：留一份到 music/ 供按名匹配（PoseEditor.Sync.cs）
            try
            {
                // 复制到纯 ASCII 临时路径再加载，避开路径里的特殊/私有区字符
                CleanupMusicTemp();
                CleanupMusicCacheDir();
                string loadPath = PrepareMusicTempPath(path);
                if (loadPath != path)
                {
                    _musicTempPath = loadPath;
                    Log.Msg("[APE-MUSIC] 复制到临时路径: " + loadPath);
                }
                Il2CppProject.IExternalAudioClipLoader loader = ResolveAudioLoader();
                if (loader != null)
                {
                    Log.Msg("[APE-MUSIC] 使用游戏容器里的 IExternalAudioClipLoader");
                    _musicLoadTask = loader.LoadAudioClipFromFileAsync(loadPath, Il2CppSystem.Threading.CancellationToken.None);
                }
                else
                {
                    Log.Warning("[APE-MUSIC] 容器解析失败，尝试直接 new ExternalAudioClipLoader");
                    Il2CppProject.ExternalAudioClipLoader concrete = new Il2CppProject.ExternalAudioClipLoader();
                    _musicLoadTask = concrete.LoadAudioClipFromFileAsync(loadPath, Il2CppSystem.Threading.CancellationToken.None);
                }
                _musicLoading = true;
                SetStatus("正在加载音乐: " + _musicName);
            }
            catch (Exception ex)
            {
                _musicLoading = false;
                _musicDiscardResult = false;
                CleanupMusicTemp();
                CleanupMusicCacheDir();
                Log.Error("[APE-MUSIC] ImportMusic 异常: " + ex);
                SetStatus("音乐加载失败: " + ex.Message);
            }
        }
/// <summary>从游戏 DiContainer 里取 IExternalAudioClipLoader（直接 new 缺内部注入）。</summary>
        private static Il2CppProject.IExternalAudioClipLoader ResolveAudioLoader()
        {
            // 1. 项目根容器（ProjectContext）
            try
            {
                Il2CppZenject.ProjectContext pc = Il2CppZenject.ProjectContext.Instance;
                if (pc != null && pc.Container != null)
                {
                    Log.Msg("[APE-MUSIC] 尝试从 ProjectContext 容器解析");
                    Il2CppProject.IExternalAudioClipLoader loader = pc.Container.Resolve<Il2CppProject.IExternalAudioClipLoader>();
                    if (loader != null) return loader;
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-MUSIC] ProjectContext 解析失败: " + ex.Message);
            }

            // 2. 场景容器（SceneContext）
            try
            {
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<Il2CppZenject.SceneContext> scenes =
                    Resources.FindObjectsOfTypeAll<Il2CppZenject.SceneContext>();
                if (scenes != null)
                {
                    for (int i = 0; i < scenes.Length; i++)
                    {
                        Il2CppZenject.SceneContext sc = scenes[i];
                        if (sc == null || sc.Container == null) continue;
                        try
                        {
                            Log.Msg("[APE-MUSIC] 尝试从 SceneContext 容器解析");
                            Il2CppProject.IExternalAudioClipLoader loader = sc.Container.Resolve<Il2CppProject.IExternalAudioClipLoader>();
                            if (loader != null) return loader;
                        }
                        catch (Exception ex)
                        {
                            Log.Warning("[APE-MUSIC] SceneContext 解析失败: " + ex.Message);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-MUSIC] 查找 SceneContext 失败: " + ex.Message);
            }
            return null;
        }
/// <summary>联机同步：把导入的音乐额外留一份到 music/ 目录，供按文件名匹配（PoseEditor.Sync.cs 使用）。</summary>
private void KeepMusicCopy(string sourcePath)
{
    try
    {
        EnsurePoseDir();
        string dir = Path.Combine(_poseDir, "music");
        Directory.CreateDirectory(dir);
        string dest = Path.Combine(dir, Path.GetFileName(sourcePath));
        if (!string.Equals(dest, sourcePath, StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(sourcePath, dest, true);
        }
    }
    catch { }
}
private void ClearMusic()
        {
            // 若仍在异步加载，不丢弃任务：等它完成后由 TickMusicLoad 释放句柄并丢弃结果。
            _musicDiscardResult = _musicLoading;
            _musicLoaded = false;
            _musicPaused = false;
            _musicName = "";
            if (!AvatarLocator.IsNull(_musicSource))
            {
                try { _musicSource.Stop(); _musicSource.clip = null; } catch { }
            }
            DisposeMusicHandle();
            // 正在异步加载时保留缓存文件，等加载完成丢弃结果后再删除，避免读取中的文件被删。
            if (!_musicLoading)
            {
                CleanupMusicTemp();
                CleanupMusicCacheDir();
            }
            Log.Msg("[APE-MUSIC] 已清除音乐");
            SetStatus("已清除音乐");
            RefreshTexts();
        }
private void TickMusicLoad()
        {
            if (!_musicLoading)
            {
                return;
            }
            try
            {
                Il2CppCysharp.Threading.Tasks.UniTaskStatus st = _musicLoadTask.Status;
                if (st == Il2CppCysharp.Threading.Tasks.UniTaskStatus.Pending)
                {
                    return;
                }
                _musicLoading = false;
                Log.Msg("[APE-MUSIC] 加载结果: " + st + " (" + _musicName + ")");
                if (st == Il2CppCysharp.Threading.Tasks.UniTaskStatus.Succeeded)
                {
                    Il2CppProject.IExternalAudioClipHandle handle = _musicLoadTask.GetAwaiter().GetResult();
                    if (_musicDiscardResult)
                    {
                        _musicDiscardResult = false;
                        _musicHandle = handle;
                        DisposeMusicHandle();
                        CleanupMusicTemp();
                        CleanupMusicCacheDir();
                        return;
                    }
                    _musicHandle = handle;
                    AudioClip clip = (handle != null) ? handle.AudioClip : null;
                    Log.Msg("[APE-MUSIC] handle=" + (handle != null ? handle.GetType().FullName : "null")
                        + " clip=" + (clip != null ? clip.name + " (" + clip.length.ToString("0.00") + "s)" : "null"));
                    if (!AvatarLocator.IsNull(clip))
                    {
                        EnsureMusicSource();
                        _musicSource.clip = clip;
                        _musicLoaded = true;
                        _musicPaused = false;
                        Log.Msg("[APE-MUSIC] 已加载: " + _musicName + " length=" + clip.length.ToString("0.00"));
                        SetStatus("音乐已加载: " + _musicName + " (" + clip.length.ToString("0.0") + "s)");
                        RefreshTexts();
                        // 如果动作已经在播放，从当前动作帧开始同步音乐
                        TryStartMusicForPlayingMotions();
                        return;
                    }
                    LogMusicHandleRequestError(handle);
                    DisposeMusicHandle();
                }
                if (_musicDiscardResult)
                {
                    _musicDiscardResult = false;
                    CleanupMusicTemp();
                    CleanupMusicCacheDir();
                    return;
                }
                CleanupMusicTemp();
                CleanupMusicCacheDir();
                SetStatus("音乐加载失败");
            }
            catch (Exception ex)
            {
                _musicLoading = false;
                _musicDiscardResult = false;
                _musicLoaded = false;
                if (!AvatarLocator.IsNull(_musicSource))
                {
                    try { _musicSource.Stop(); _musicSource.clip = null; } catch { }
                }
                DisposeMusicHandle();
                CleanupMusicTemp();
                CleanupMusicCacheDir();
                Log.Error("[APE-MUSIC] TickMusicLoad 异常: " + ex);
                SetStatus("音乐加载失败: " + ex.Message);
            }
        }
/// <summary>若 handle 是 UnityWebRequest 结果且音频为空，尽量把请求错误打印出来。</summary>
        private static void LogMusicHandleRequestError(object handle)
        {
            try
            {
                if (handle == null) return;
                object concrete = GameReflect.SyncCastToReal(handle, typeof(Il2CppProject.UnityWebRequestExternalAudioClipHandle));
                if (concrete == null) return;
                object request = GameReflect.GetMember(concrete, "_request");
                if (request == null) return;
                object result = GameReflect.GetMember(request, "result");
                object code = GameReflect.GetMember(request, "responseCode");
                object err = GameReflect.GetMember(request, "error");
                object url = GameReflect.GetMember(request, "url");
                Log.Warning("[APE-MUSIC] 请求错误: result=" + result + " code=" + code
                    + " error=" + err + " url=" + url);
            }
            catch { }
        }
/// <summary>音乐加载完成时，如果动作已经在播放，就从当前动作帧开始同步音乐。</summary>
        private void TryStartMusicForPlayingMotions()
        {
            if (!MusicReady)
            {
                return;
            }
            bool anyPlaying = false;
            bool anyPaused = false;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Playing)
                {
                    anyPlaying = true;
                    if (m.Paused) anyPaused = true;
                }
            }
            if (!anyPlaying || anyPaused)
            {
                return;
            }
            ModelMotion cm = CurrentMotion();
            float t = (cm != null) ? cm.Time : 0f;
            StartMusicForMotion(t);
        }
private void StartMusicAt(float seconds)
        {
            if (!MusicReady)
            {
                return;
            }
            try
            {
                _musicPaused = false;
                _musicSource.Stop();
                float len = _musicSource.clip.length;
                if (len > 0f)
                {
                    seconds = Mathf.Clamp(seconds, 0f, len);
                }
                _musicSource.time = seconds;
                _musicSource.Play();
            }
            catch { }
        }
private void StopMusicPlayback()
        {
            if (!AvatarLocator.IsNull(_musicSource))
            {
                try { _musicSource.Stop(); } catch { }
            }
            _musicPaused = false;
        }
private void PauseMusic()
        {
            if (!MusicReady)
            {
                return;
            }
            try
            {
                if (_musicSource.isPlaying)
                {
                    _musicSource.Pause();
                    _musicPaused = true;
                }
            }
            catch { }
        }
private void ResumeMusic()
        {
            if (!MusicReady)
            {
                return;
            }
            try
            {
                if (_musicPaused)
                {
                    _musicSource.UnPause();
                    _musicPaused = false;
                }
                else if (!_musicSource.isPlaying)
                {
                    _musicSource.Play();
                }
            }
            catch { }
        }
private void SeekMusicTo(float seconds)
        {
            if (!MusicReady)
            {
                return;
            }
            try
            {
                float len = _musicSource.clip.length;
                if (len > 0f)
                {
                    seconds = Mathf.Clamp(seconds, 0f, len);
                }
                _musicSource.time = seconds;
            }
            catch { }
        }
private float MusicTime()
        {
            if (!MusicReady)
            {
                return 0f;
            }
            try { return _musicSource.time; }
            catch { return 0f; }
        }
private void TickVmdPlayback()
        {
            if (_modelMotions.Count == 0)
            {
                return;
            }
            bool anyPlaying = false;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Playing)
                {
                    anyPlaying = true;
                    break;
                }
            }
            if (!anyPlaying)
            {
                if (MusicReady && _musicSource.isPlaying)
                {
                    try { _musicSource.Pause(); } catch { }
                }
                return;
            }

            bool musicReady = MusicReady;
            bool musicSync = false;
            float musicTime = 0f;
            if (musicReady)
            {
                // 正偏移等待阶段：音乐还没开始，等选中模型的动作时间到达偏移点再启动音乐
                if (!_musicSource.isPlaying && !_musicPaused)
                {
                    ModelMotion cmWait = CurrentMotion();
                    if (cmWait != null && cmWait.Motion != null && !cmWait.Paused && cmWait.Time >= _musicOffset - 0.0001f)
                    {
                        float waitAudio = AudioTimeForMotion(cmWait.Time);
                        if (waitAudio >= 0f)
                        {
                            StartMusicAt(waitAudio);
                        }
                    }
                }
                musicTime = MusicTime();
                musicSync = _musicSource.isPlaying || _musicPaused || musicTime > 0.0001f;
                if (musicSync)
                {
                    // 音乐播完了：循环就从头再来，否则结束
                    bool audioEnded = !_musicSource.isPlaying && !_musicPaused
                        && _musicSource.clip.length > 0f
                        && musicTime >= _musicSource.clip.length - 0.05f;
                    if (audioEnded)
                    {
                        if (_vmdLoop)
                        {
                            StartMusicForMotion(0f);
                            foreach (ModelMotion mReset in _modelMotions.Values)
                            {
                                if (mReset != null && mReset.Motion != null) mReset.Time = 0f;
                            }
                            musicTime = MusicTime();
                            musicSync = _musicSource.isPlaying || _musicPaused || musicTime > 0.0001f;
                        }
                        else
                        {
                            if (_musicSource.isPlaying) _musicSource.Pause();
                            StopAllMotionAtEnd();
                            return;
                        }
                    }

                    // 以当前选中模型的动作长度作为循环/结束基准（动作时间 = 音频时间 + offset）
                    ModelMotion cmCur = CurrentMotion();
                    if (cmCur != null && cmCur.Motion != null && cmCur.Motion.LastFrame > 0f
                        && (musicTime + _musicOffset) * 30f >= cmCur.Motion.LastFrame)
                    {
                        if (_vmdLoop)
                        {
                            StartMusicForMotion(0f);
                            foreach (ModelMotion mReset in _modelMotions.Values)
                            {
                                if (mReset != null && mReset.Motion != null) mReset.Time = 0f;
                            }
                            musicTime = MusicTime();
                            musicSync = _musicSource.isPlaying || _musicPaused || musicTime > 0.0001f;
                        }
                        else
                        {
                            if (_musicSource.isPlaying) _musicSource.Pause();
                            StopAllMotionAtEnd();
                            return;
                        }
                    }
                }
            }

            foreach (KeyValuePair<Transform, ModelMotion> kv in _modelMotions)
            {
                ModelMotion st = kv.Value;
                if (!st.Playing || st.Motion == null || st.BoneMap == null || st.BoneMap.Count == 0)
                {
                    continue;
                }
                // 播放中的模型关闭 Animator，姿势才不会被覆盖
                if (!AvatarLocator.IsNull(st.Animator) && st.Animator.enabled)
                {
                    st.Animator.enabled = false;
                }
                if (musicSync)
                {
                    // 音乐是主时钟：动作时间 = 音频时间 + 偏移
                    st.Time = musicTime + _musicOffset;
                    if (st.Time < 0f)
                    {
                        st.Time = 0f;
                    }
                }
                else if (!st.Paused)
                {
                    st.Time += Time.unscaledDeltaTime;
                }
                float last = st.Motion.LastFrame;
                if (last <= 0f)
                {
                    st.Playing = false;
                    continue;
                }
                float frame = st.Time * 30f;
                if (_vmdLoop)
                {
                    while (frame > last)
                    {
                        frame -= last;
                        st.Time -= last / 30f;
                    }
                }
                else if (frame >= last)
                {
                    frame = last;
                    st.Time = last / 30f;
                    st.Playing = false;
                    st.Paused = false;
                    ApplyVmdFrame(st.Motion, st.BoneMap, st, frame);
                    continue;
                }
                ApplyVmdFrame(st.Motion, st.BoneMap, st, frame);
            }
            // 当前模型帧显示
            ModelMotion cm = CurrentMotion();
            if (cm != null)
            {
                int cur = (int)Mathf.Round(cm.Time * 30f);
                if (cur != _lastShownFrame)
                {
                    _lastShownFrame = cur;
                    RefreshFrameDisplay();
                }
            }
        }
    }
}
