using System;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace AvatarPoseEditor
{
    /// <summary>
    /// IL2CPP 反射工具箱：照搬 FreeAccessory 已验证的套路（SyncFindType / SyncCastToReal / GetMember / InvokeReaderRead / GetTrueTypeName）。
    /// gogh 很多游戏类型是 MonoBehaviour/普通类，无法直接引用（被裁剪或不在引用集），只能用反射按真实类型名找。
    /// </summary>
    public static class GameReflect
    {
        private static MethodInfo _getIl2CppTypeMethod;
        private static PropertyInfo _il2CppTypeNameProp;

        public static bool IsNull(UnityEngine.Object o)
        {
            return (UnityEngine.Object)(object)o == (UnityEngine.Object)null;
        }

        public static bool IsNull(object o)
        {
            return o == null;
        }

        /// <summary>跨程序集按全名找类型（先全程序集扫，再按 Il2Cpp 程序集名拼接）。</summary>
        public static Type SyncFindType(string fullName)
        {
            if (string.IsNullOrEmpty(fullName))
            {
                return null;
            }
            try
            {
                Type t = Type.GetType(fullName);
                if (t != null)
                {
                    return t;
                }
            }
            catch
            {
            }
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    try
                    {
                        Type t = asms[i].GetType(fullName);
                        if (t != null)
                        {
                            return t;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            string[] names = new string[]
            {
                "Il2CppDomainAssemblyDefinition",
                "Il2CppBehaviourAssemblyDefinition",
                "Il2CppStateVariable",
                "Il2CppZenject",
                "Il2CppViewAssemblyDefinition",
                "Il2CppPresenterAssemblyDefinition",
                "Il2CppInstallerAssemblyDefinition",
                "Il2CppSequenceAssemblyDefinition",
                "Assembly-CSharp",
                "Assembly-CSharp-firstpass",
            };
            for (int j = 0; j < names.Length; j++)
            {
                try
                {
                    Type t = Type.GetType(fullName + ", " + names[j]);
                    if (t != null)
                    {
                        return t;
                    }
                }
                catch
                {
                }
            }
            return null;
        }

        /// <summary>把 Il2Cpp 对象按真实类型 cast（用 Il2CppInterop 的 TryCast&lt;T&gt;）。cast 失败返回原对象。</summary>
        public static object SyncCastToReal(object obj, Type realType)
        {
            if (obj == null || realType == null)
            {
                return obj;
            }
            try
            {
                MethodInfo[] methods = obj.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo m = methods[i];
                    if (m.Name == "TryCast" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0)
                    {
                        object casted = m.MakeGenericMethod(realType).Invoke(obj, null);
                        if (casted != null)
                        {
                            return casted;
                        }
                    }
                }
            }
            catch
            {
            }
            return obj;
        }

        /// <summary>读实例属性/字段（公开或私有）。</summary>
        public static object GetMember(object obj, string name)
        {
            if (obj == null)
            {
                return null;
            }
            try
            {
                Type t = obj.GetType();
                PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p != null)
                {
                    return p.GetValue(obj);
                }
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null)
                {
                    return f.GetValue(obj);
                }
            }
            catch
            {
            }
            return null;
        }

        /// <summary>按简单名调实例方法（公开/私有，支持接口实现名如 xxx.Yyy）。</summary>
        public static object CallMethod(object obj, string simpleName, object[] args)
        {
            if (obj == null)
            {
                return null;
            }
            try
            {
                BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo[] methods = obj.GetType().GetMethods(flags);
                MethodInfo found = null;
                for (int i = 0; i < methods.Length; i++)
                {
                    if (NameMatches(methods[i].Name, simpleName))
                    {
                        found = methods[i];
                        break;
                    }
                }
                if (found == null)
                {
                    Type[] ifs = obj.GetType().GetInterfaces();
                    for (int j = 0; j < ifs.Length && found == null; j++)
                    {
                        MethodInfo[] ims = ifs[j].GetMethods(flags);
                        for (int k = 0; k < ims.Length; k++)
                        {
                            if (NameMatches(ims[k].Name, simpleName))
                            {
                                found = ims[k];
                                break;
                            }
                        }
                    }
                }
                if (found != null)
                {
                    return found.Invoke(obj, args);
                }
            }
            catch
            {
            }
            return null;
        }

        /// <summary>同 CallMethod，但成功返回 null，失败/异常返回错误描述字符串（用于需要确认是否真的调通的场景，如联机发送）。</summary>
        public static string CallMethodError(object obj, string simpleName, object[] args)
        {
            if (obj == null)
            {
                return "对象为 null";
            }
            try
            {
                BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo found = null;
                MethodInfo[] methods = obj.GetType().GetMethods(flags);
                for (int i = 0; i < methods.Length; i++)
                {
                    if (NameMatches(methods[i].Name, simpleName)) { found = methods[i]; break; }
                }
                if (found == null)
                {
                    Type[] ifs = obj.GetType().GetInterfaces();
                    for (int j = 0; j < ifs.Length && found == null; j++)
                    {
                        MethodInfo[] ims = ifs[j].GetMethods(flags);
                        for (int k = 0; k < ims.Length; k++)
                        {
                            if (NameMatches(ims[k].Name, simpleName)) { found = ims[k]; break; }
                        }
                    }
                }
                if (found == null)
                {
                    return "找不到方法 " + simpleName + "（类型=" + obj.GetType().FullName + "）";
                }
                found.Invoke(obj, args);
                return null;
            }
            catch (Exception ex)
            {
                string inner = ex.InnerException != null ? " / inner: " + ex.InnerException.GetType().Name + ": " + ex.InnerException.Message : "";
                return "异常 " + ex.GetType().Name + ": " + ex.Message + inner;
            }
        }

        private static bool NameMatches(string name, string simpleName)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            return name == simpleName || name.EndsWith("." + simpleName, StringComparison.Ordinal);
        }

        /// <summary>按全名找类型，再按简单名调静态方法（公开/私有）。</summary>
        public static object CallStaticMethod(string typeFullName, string simpleName, object[] args)
        {
            if (string.IsNullOrEmpty(typeFullName))
            {
                return null;
            }
            try
            {
                Type t = SyncFindType(typeFullName);
                if (t == null)
                {
                    return null;
                }
                BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo[] methods = t.GetMethods(flags);
                for (int i = 0; i < methods.Length; i++)
                {
                    if (NameMatches(methods[i].Name, simpleName))
                    {
                        return methods[i].Invoke(null, args);
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        /// <summary>调 IVariableReader&lt;T&gt;.Read()。</summary>
        public static object InvokeReaderRead(object reader)
        {
            if (reader == null)
            {
                return null;
            }
            try
            {
                MethodInfo m = reader.GetType().GetMethod("Read", BindingFlags.Instance | BindingFlags.Public);
                if (m != null)
                {
                    return m.Invoke(reader, null);
                }
            }
            catch
            {
            }
            return CallMethod(reader, "Read", null);
        }

        /// <summary>取 Il2Cpp MonoBehaviour/Component 的真实类型名（用于按名字找组件）。</summary>
        public static string GetTrueTypeName(Component c)
        {
            if (IsNull((UnityEngine.Object)(object)c))
            {
                return "?";
            }
            try
            {
                if (_getIl2CppTypeMethod == null)
                {
                    _getIl2CppTypeMethod = c.GetType().GetMethod("GetIl2CppType", BindingFlags.Instance | BindingFlags.Public);
                }
                if (_getIl2CppTypeMethod != null)
                {
                    object t = _getIl2CppTypeMethod.Invoke(c, null);
                    if (t != null)
                    {
                        if (_il2CppTypeNameProp == null)
                        {
                            _il2CppTypeNameProp = t.GetType().GetProperty("Name");
                        }
                        if (_il2CppTypeNameProp != null)
                        {
                            string s = _il2CppTypeNameProp.GetValue(t) as string;
                            if (!string.IsNullOrEmpty(s))
                            {
                                return s;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            try
            {
                return c.GetType().Name;
            }
            catch
            {
                return "?";
            }
        }

        /// <summary>在 ProjectContext / SceneContext 及其子级里按真实类型名找 MonoBehaviour，找不到再全量扫。</summary>
        public static MonoBehaviour FindBehaviourByTrueName(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
            {
                return null;
            }
            string[] roots = new string[] { "ProjectContext(Clone)", "SceneContext", "ProjectContext" };
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject g = GameObject.Find(roots[i]);
                if (IsNull(g))
                {
                    continue;
                }
                Il2CppArrayBase<MonoBehaviour> arr = g.GetComponentsInChildren<MonoBehaviour>(true);
                if (arr == null)
                {
                    continue;
                }
                for (int j = 0; j < arr.Length; j++)
                {
                    MonoBehaviour mb = arr[j];
                    if (!IsNull((UnityEngine.Object)(object)mb) && GetTrueTypeName(mb) == typeName)
                    {
                        return mb;
                    }
                }
            }
            Il2CppArrayBase<MonoBehaviour> all = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
            if (all == null)
            {
                return null;
            }
            for (int k = 0; k < all.Length; k++)
            {
                MonoBehaviour mb = all[k];
                if (!IsNull((UnityEngine.Object)(object)mb) && GetTrueTypeName(mb) == typeName)
                {
                    return mb;
                }
            }
            return null;
        }

    }
}
