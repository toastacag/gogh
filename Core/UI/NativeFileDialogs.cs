using System;
using System.IO;
using System.Runtime.InteropServices;

namespace AvatarPoseEditor
{
    /// <summary>Win32 原生打开文件对话框。结构体用全 IntPtr（可 blit），字符串手动 marshal，避免 StringBuilder 导致 Marshal.SizeOf 失败。</summary>
    public static class NativeFileDialogs
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OpenFileName
        {
            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            public IntPtr lpstrFilter;
            public IntPtr lpstrCustomFilter;
            public int nMaxCustFilter;
            public int nFilterIndex;
            public IntPtr lpstrFile;
            public int nMaxFile;
            public IntPtr lpstrFileTitle;
            public int nMaxFileTitle;
            public IntPtr lpstrInitialDir;
            public IntPtr lpstrTitle;
            public int Flags;
            public short nFileOffset;
            public short nFileExtension;
            public IntPtr lpstrDefExt;
            public IntPtr lCustData;
            public IntPtr lpfnHook;
            public IntPtr lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved;
            public int flagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetOpenFileNameW(ref OpenFileName ofn);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        /// <summary>弹出「打开文件」对话框选动作数据文件，返回路径（取消/失败返回空字符串）。</summary>
        public static string OpenMotionFile(string initialDir)
        {
            return OpenFile(initialDir,
                "动作数据 (*.vmd;*.json)\0*.vmd;*.json\0所有文件 (*.*)\0*.*\0\0",
                "选择动作数据文件", "vmd");
        }

        /// <summary>弹出「打开文件」对话框选镜头数据文件（含相机段的 VMD），返回路径（取消/失败返回空字符串）。</summary>
        public static string OpenCameraFile(string initialDir)
        {
            return OpenFile(initialDir,
                "镜头数据 (*.vmd)\0*.vmd\0所有文件 (*.*)\0*.*\0\0",
                "选择镜头文件", "vmd");
        }

        /// <summary>弹出「打开文件」对话框选音乐文件，返回路径（取消/失败返回空字符串）。</summary>
        public static string OpenAudioFile(string initialDir)
        {
            return OpenFile(initialDir,
                "音频 (*.mp3;*.wav;*.ogg;*.flac)\0*.mp3;*.wav;*.ogg;*.flac\0所有文件 (*.*)\0*.*\0\0",
                "选择音乐文件", "mp3");
        }

        private static string OpenFile(string initialDir, string filterText, string titleText, string defExtText)
        {
            IntPtr filter = IntPtr.Zero;
            IntPtr file = IntPtr.Zero;
            IntPtr fileTitle = IntPtr.Zero;
            IntPtr initDir = IntPtr.Zero;
            IntPtr title = IntPtr.Zero;
            IntPtr defExt = IntPtr.Zero;
            try
            {
                filter = Marshal.StringToHGlobalUni(filterText);
                file = Marshal.AllocHGlobal(1024 * 2);
                fileTitle = Marshal.AllocHGlobal(256 * 2);
                initDir = Marshal.StringToHGlobalUni(Directory.Exists(initialDir) ? initialDir : Environment.CurrentDirectory);
                title = Marshal.StringToHGlobalUni(titleText);
                defExt = Marshal.StringToHGlobalUni(defExtText);

                // 清空 lpstrFile 缓冲区
                for (int i = 0; i < 1024; i++)
                {
                    Marshal.WriteInt16(file, i * 2, 0);
                }

                OpenFileName ofn = new OpenFileName
                {
                    lStructSize = Marshal.SizeOf(typeof(OpenFileName)),
                    hwndOwner = GetActiveWindow(),
                    lpstrFilter = filter,
                    nFilterIndex = 1,
                    lpstrFile = file,
                    nMaxFile = 1024,
                    lpstrFileTitle = fileTitle,
                    nMaxFileTitle = 256,
                    lpstrInitialDir = initDir,
                    lpstrTitle = title,
                    lpstrDefExt = defExt,
                    Flags = 530440
                };

                Log.Msg("[AvatarPoseEditor] 打开文件对话框, owner=" + ofn.hwndOwner);
                if (GetOpenFileNameW(ref ofn))
                {
                    string p = Marshal.PtrToStringUni(file);
                    Log.Msg("[AvatarPoseEditor] 已选文件: " + p);
                    return p ?? "";
                }
                Log.Warning("[AvatarPoseEditor] 文件对话框未返回文件 (可能取消), Win32Error=" + Marshal.GetLastWin32Error());
            }
            catch (Exception ex)
            {
                Log.Error("[AvatarPoseEditor] 打开文件对话框异常: " + ex);
            }
            finally
            {
                if (filter != IntPtr.Zero) Marshal.FreeHGlobal(filter);
                if (file != IntPtr.Zero) Marshal.FreeHGlobal(file);
                if (fileTitle != IntPtr.Zero) Marshal.FreeHGlobal(fileTitle);
                if (initDir != IntPtr.Zero) Marshal.FreeHGlobal(initDir);
                if (title != IntPtr.Zero) Marshal.FreeHGlobal(title);
                if (defExt != IntPtr.Zero) Marshal.FreeHGlobal(defExt);
            }
            return "";
        }
    }
}
