using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// Tracks the currently open vanilla KingdomWindow and supplies a compact
    /// heir-information companion panel. Kingdom resolution is deliberately
    /// tolerant of wrapper/inherited fields used by different UI builds.
    /// </summary>
    internal static class KingdomMainInfoHook
    {
        private const string HarmonyId = "ModAuthor.DynastyWarfare.KingdomMainInfo";
        private static object _harmonyInstance;
        private static object _activeWindow;
        private static object _activeKingdom;
        private static object _cachedHeirActor;
        private static long _cachedHeirId = long.MinValue;
        private static long _activeKingdomId;
        private static bool _installed;
        private static bool _loggedResolveFailure;
        private static string _kingdomName = "(왕국 확인 중)";
        private static string _kingName = "(왕 확인 중)";
        private static string _royalClanName = "(왕족 가문 확인 중)";
        private static string _designatedHeirName = "(후계자 확인 중)";
        private static string _diagnostic = string.Empty;

        internal static bool IsInstalled { get { return _installed; } }

        internal static bool IsActive
        {
            get
            {
                if (_activeWindow == null || _activeKingdom == null) return false;
                Component component = _activeWindow as Component;
                if (component != null && (component.gameObject == null || !component.gameObject.activeInHierarchy))
                {
                    ClearActiveWindow();
                    return false;
                }
                return true;
            }
        }

        internal static string KingdomName { get { return _kingdomName; } }
        internal static string KingName { get { return _kingName; } }
        internal static string RoyalClanName { get { return _royalClanName; } }
        internal static string DesignatedHeirName { get { return _designatedHeirName; } }
        internal static string Diagnostic { get { return _diagnostic; } }

        internal static bool TryInstall()
        {
            if (_installed) return true;
            try
            {
                Type windowType = DynastyReflection.FindGameType("KingdomWindow");
                if (windowType == null) throw new TypeLoadException("KingdomWindow type not found");

                MethodInfo showTop = FindNoArgMethod(windowType, "showTopPartInformation");
                if (showTop == null) throw new MissingMethodException("KingdomWindow.showTopPartInformation()");

                MethodInfo onDisable = FindNoArgMethod(windowType, "OnDisable");
                Type harmonyType = FindLoadedType("HarmonyLib.Harmony");
                Type harmonyMethodType = FindLoadedType("HarmonyLib.HarmonyMethod");
                if (harmonyType == null || harmonyMethodType == null)
                    throw new TypeLoadException("HarmonyLib types are not loaded");

                ConstructorInfo harmonyCtor = harmonyType.GetConstructor(new Type[] { typeof(string) });
                ConstructorInfo harmonyMethodCtor = harmonyMethodType.GetConstructor(new Type[] { typeof(MethodInfo) });
                if (harmonyCtor == null || harmonyMethodCtor == null)
                    throw new MissingMethodException("Harmony constructors not found");

                object harmony = harmonyCtor.Invoke(new object[] { HarmonyId });
                MethodInfo patchMethod = FindPatchMethod(harmonyType);
                if (patchMethod == null) throw new MissingMethodException("Harmony.Patch five-argument overload not found");

                MethodInfo showPostfix = typeof(KingdomMainInfoHook).GetMethod(
                    "PostfixShowTopPartInformation", BindingFlags.Static | BindingFlags.NonPublic);
                object showPatch = harmonyMethodCtor.Invoke(new object[] { showPostfix });
                patchMethod.Invoke(harmony, new object[] { showTop, null, showPatch, null, null });

                if (onDisable != null)
                {
                    MethodInfo disablePostfix = typeof(KingdomMainInfoHook).GetMethod(
                        "PostfixOnDisable", BindingFlags.Static | BindingFlags.NonPublic);
                    object disablePatch = harmonyMethodCtor.Invoke(new object[] { disablePostfix });
                    patchMethod.Invoke(harmony, new object[] { onDisable, null, disablePatch, null, null });
                }

                _harmonyInstance = harmony;
                _installed = true;
                Debug.Log("[DynastyWarfare] KingdomWindow main-info heir display hook installed. target=" +
                          showTop.DeclaringType.FullName + "." + showTop.Name +
                          ", onDisable=" + (onDisable == null ? "not found" : onDisable.DeclaringType.FullName + ".OnDisable"));
                LogWindowShape(windowType);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DynastyWarfare] KingdomWindow heir display hook failed: " + ex.GetBaseException().Message);
                return false;
            }
        }

        internal static void NotifyKingdomDataChanged(object kingdom)
        {
            if (kingdom == null || _activeKingdom == null || !DynastyReflection.SameObject(kingdom, _activeKingdom)) return;
            _cachedHeirId = long.MinValue;
            RefreshDisplayCache();
        }

        internal static void RefreshDisplayCache()
        {
            if (_activeKingdom == null) return;

            try
            {
                _activeKingdomId = DynastyReflection.GetId(_activeKingdom);
                _kingdomName = DynastyReflection.GetName(_activeKingdom);
                object king = DynastyReflection.GetKing(_activeKingdom);
                _kingName = king == null ? "공석" : DynastyReflection.GetName(king);

                object royalClan = ClanSuccessionService.GetRoyalClan(_activeKingdom);
                _royalClanName = royalClan == null ? "확인 불가" : DynastyReflection.GetName(royalClan);

                long heirId = ClanSuccessionService.GetDesignatedHeirId(_activeKingdom);
                if (heirId != _cachedHeirId || (_cachedHeirActor == null && heirId != 0L))
                {
                    _cachedHeirId = heirId;
                    _cachedHeirActor = null;
                    if (heirId != 0L)
                    {
                        List<object> actors = DynastyReflection.GetActors();
                        _cachedHeirActor = DynastyReflection.FindById(actors, heirId);
                    }
                }

                if (heirId == 0L)
                {
                    _designatedHeirName = "미지정 · 최연장자 자동 계승";
                    _diagnostic = "왕국 ID=" + _activeKingdomId + ", 후계자 저장 ID=0";
                }
                else if (_cachedHeirActor == null)
                {
                    _designatedHeirName = "후계자 개체 조회 실패 (ID " + heirId + ")";
                    _diagnostic = "왕국 ID=" + _activeKingdomId + ", 저장 ID=" + heirId + ", Actor 조회 실패";
                }
                else if (!DynastyReflection.IsAlive(_cachedHeirActor))
                {
                    _designatedHeirName = DynastyReflection.GetName(_cachedHeirActor) + " · 사망/부적격";
                    _diagnostic = "왕국 ID=" + _activeKingdomId + ", 저장 ID=" + heirId + ", 개체 사망";
                }
                else
                {
                    _designatedHeirName = DynastyReflection.GetName(_cachedHeirActor);
                    _diagnostic = "왕국 ID=" + _activeKingdomId + ", 후계자 ID=" + heirId + ", 데이터=" +
                                  (DynastyReflection.GetData(_activeKingdom) == null ? "없음" : DynastyReflection.GetData(_activeKingdom).GetType().Name);
                }
            }
            catch (Exception ex)
            {
                _diagnostic = "정보 갱신 오류: " + ex.GetBaseException().Message;
                Debug.LogWarning("[DynastyWarfare] Kingdom main-info cache refresh failed: " + ex.GetBaseException().Message);
            }
        }

        private static object ResolveKingdomFromWindow(object window)
        {
            if (window == null) return null;
            Type kingdomType = DynastyReflection.FindGameType("Kingdom");
            if (kingdomType == null) return null;

            string[] methodNames = { "get_meta_object", "getMetaObject", "get_kingdom", "getKingdom" };
            for (int i = 0; i < methodNames.Length; i++)
            {
                object value = DynastyReflection.InvokeNoArgs(window, methodNames[i]);
                object found = UnwrapKingdom(value, kingdomType, 0);
                if (found != null) return found;
            }

            string[] memberNames = { "meta_object", "_meta_object", "metaObject", "kingdom", "_kingdom", "_metaObject", "target_meta_object" };
            for (int i = 0; i < memberNames.Length; i++)
            {
                object value = SafeGetMember(window, memberNames[i]);
                object found = UnwrapKingdom(value, kingdomType, 0);
                if (found != null) return found;
            }

            // Last resort: inspect non-static fields and readable properties in
            // the window's inheritance chain for a Kingdom or wrapper reference.
            Type current = window.GetType();
            while (current != null)
            {
                FieldInfo[] fields = current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int i = 0; i < fields.Length; i++)
                {
                    object value = null;
                    try { value = fields[i].GetValue(window); } catch { }
                    object found = UnwrapKingdom(value, kingdomType, 0);
                    if (found != null) return found;
                }
                PropertyInfo[] properties = current.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int i = 0; i < properties.Length; i++)
                {
                    if (properties[i].GetIndexParameters().Length != 0) continue;
                    MethodInfo getter = properties[i].GetGetMethod(true);
                    if (getter == null || getter.GetParameters().Length != 0) continue;
                    object value = null;
                    try { value = getter.Invoke(window, null); } catch { }
                    object found = UnwrapKingdom(value, kingdomType, 0);
                    if (found != null) return found;
                }
                current = current.BaseType;
            }
            return null;
        }

        private static object UnwrapKingdom(object value, Type kingdomType, int depth)
        {
            if (value == null || depth > 2) return null;
            if (kingdomType.IsInstanceOfType(value)) return value;
            string[] nestedNames = { "meta_object", "_meta_object", "metaObject", "kingdom", "_kingdom", "value", "Value", "target", "Target" };
            for (int i = 0; i < nestedNames.Length; i++)
            {
                object nested = SafeGetMember(value, nestedNames[i]);
                if (nested == null || ReferenceEquals(nested, value)) continue;
                object found = UnwrapKingdom(nested, kingdomType, depth + 1);
                if (found != null) return found;
            }
            return null;
        }


        private static object SafeGetMember(object target, string memberName)
        {
            try { return DynastyReflection.GetMember(target, memberName); }
            catch { return null; }
        }

        private static void LogWindowShape(Type windowType)
        {
            try
            {
                List<string> members = new List<string>();
                Type current = windowType;
                while (current != null)
                {
                    FieldInfo[] fields = current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    for (int i = 0; i < fields.Length; i++)
                        members.Add(fields[i].Name + ":" + fields[i].FieldType.Name);
                    current = current.BaseType;
                }
                Debug.Log("[DynastyWarfare] KingdomWindow fields: " + string.Join(", ", members.ToArray()));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DynastyWarfare] Could not inspect KingdomWindow fields: " + ex.GetBaseException().Message);
            }
        }

        private static MethodInfo FindNoArgMethod(Type type, string name)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            while (type != null)
            {
                MethodInfo method = type.GetMethod(name, flags | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (method != null) return method;
                type = type.BaseType;
            }
            return null;
        }

        private static MethodInfo FindPatchMethod(Type harmonyType)
        {
            MethodInfo[] methods = harmonyType.GetMethods(BindingFlags.Instance | BindingFlags.Public);
            for (int i = 0; i < methods.Length; i++)
            {
                ParameterInfo[] parameters = methods[i].GetParameters();
                if (methods[i].Name == "Patch" && parameters.Length == 5 &&
                    typeof(MethodBase).IsAssignableFrom(parameters[0].ParameterType)) return methods[i];
            }
            return null;
        }

        private static Type FindLoadedType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(fullName, false);
                if (type != null) return type;
            }
            return Type.GetType(fullName + ", 0Harmony", false);
        }

        private static void PostfixShowTopPartInformation(object __instance)
        {
            try
            {
                object kingdom = ResolveKingdomFromWindow(__instance);
                if (kingdom == null)
                {
                    if (!_loggedResolveFailure)
                    {
                        _loggedResolveFailure = true;
                        Debug.LogWarning("[DynastyWarfare] KingdomWindow opened but its Kingdom reference could not be resolved. Window type=" +
                                         (__instance == null ? "null" : __instance.GetType().FullName));
                    }
                    return;
                }

                _activeWindow = __instance;
                _activeKingdom = kingdom;
                _activeKingdomId = DynastyReflection.GetId(kingdom);
                _cachedHeirId = long.MinValue;
                RefreshDisplayCache();
                Debug.Log("[DynastyWarfare] Kingdom main-info overlay active: " + _kingdomName +
                          ", kingdomId=" + _activeKingdomId + ", heir=" + _designatedHeirName +
                          ", " + _diagnostic);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DynastyWarfare] Could not attach kingdom main-info overlay: " + ex.GetBaseException().Message);
            }
        }

        private static void PostfixOnDisable(object __instance)
        {
            if (ReferenceEquals(__instance, _activeWindow)) ClearActiveWindow();
        }

        private static void ClearActiveWindow()
        {
            _activeWindow = null;
            _activeKingdom = null;
            _cachedHeirActor = null;
            _cachedHeirId = long.MinValue;
            _activeKingdomId = 0L;
            _kingdomName = "(왕국 확인 중)";
            _kingName = "(왕 확인 중)";
            _royalClanName = "(왕족 가문 확인 중)";
            _designatedHeirName = "(후계자 확인 중)";
            _diagnostic = string.Empty;
        }
    }
}
