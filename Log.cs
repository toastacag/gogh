using System;
using System.Diagnostics;

namespace AvatarPoseEditor
{
    /// <summary>
    /// 日志统一入口。debug 构建输出到 MelonLoader 日志；release 构建（APE_RELEASE）既不输出也会在编译期移除调用。
    /// </summary>
    internal static class Log
    {
        [Conditional("APE_DEBUG")]
        public static void Msg(string message)
        {
#if !APE_RELEASE
            MelonLoader.MelonLogger.Msg(message);
#endif
        }

        [Conditional("APE_DEBUG")]
        public static void Warning(string message)
        {
#if !APE_RELEASE
            MelonLoader.MelonLogger.Warning(message);
#endif
        }

        [Conditional("APE_DEBUG")]
        public static void Error(string message)
        {
#if !APE_RELEASE
            MelonLoader.MelonLogger.Error(message);
#endif
        }
    }
}
