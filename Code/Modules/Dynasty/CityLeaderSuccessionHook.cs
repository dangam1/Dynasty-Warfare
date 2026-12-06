using System;
using System.Reflection;
using UnityEngine;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// Applies a manually designated city leader successor after the vanilla
    /// City.removeLeader() has cleared a dead leader.
    /// </summary>
    internal static class CityLeaderSuccessionHook
    {
        private const string HarmonyId = "ModAuthor.DynastyWarfare.CitySuccession";
        private static object _harmonyInstance;
        private static bool _installed;

        internal static bool IsInstalled { get { return _installed; } }

        internal static bool TryInstall()
        {
            if (_installed) return true;
            try
            {
                Type cityType = DynastyReflection.FindGameType("City");
                if (cityType == null) throw new TypeLoadException("City type not found");
                MethodInfo original = cityType.GetMethod("removeLeader",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, Type.EmptyTypes, null);
                if (original == null) throw new MissingMethodException("City.removeLeader()");

                Type harmonyType = FindLoadedType("HarmonyLib.Harmony");
                Type harmonyMethodType = FindLoadedType("HarmonyLib.HarmonyMethod");
                if (harmonyType == null || harmonyMethodType == null)
                    throw new TypeLoadException("HarmonyLib types are not loaded");
                ConstructorInfo harmonyCtor = harmonyType.GetConstructor(new Type[] { typeof(string) });
                ConstructorInfo harmonyMethodCtor = harmonyMethodType.GetConstructor(new Type[] { typeof(MethodInfo) });
                if (harmonyCtor == null || harmonyMethodCtor == null)
                    throw new MissingMethodException("Harmony constructors not found");

                MethodInfo prefix = typeof(CityLeaderSuccessionHook).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo postfix = typeof(CityLeaderSuccessionHook).GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic);
                object harmony = harmonyCtor.Invoke(new object[] { HarmonyId });
                MethodInfo patchMethod = null;
                MethodInfo[] methods = harmonyType.GetMethods(BindingFlags.Instance | BindingFlags.Public);
                for (int i = 0; i < methods.Length; i++)
                {
                    ParameterInfo[] p = methods[i].GetParameters();
                    if (methods[i].Name == "Patch" && p.Length == 5 && typeof(MethodBase).IsAssignableFrom(p[0].ParameterType))
                    {
                        patchMethod = methods[i];
                        break;
                    }
                }
                if (patchMethod == null) throw new MissingMethodException("Harmony.Patch five-argument overload not found");

                object prefixPatch = harmonyMethodCtor.Invoke(new object[] { prefix });
                object postfixPatch = harmonyMethodCtor.Invoke(new object[] { postfix });
                patchMethod.Invoke(harmony, new object[] { original, prefixPatch, postfixPatch, null, null });
                _harmonyInstance = harmony;
                _installed = true;
                Debug.Log("[DynastyWarfare] City.removeLeader succession hook installed.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[DynastyWarfare] City leadership succession hook installation failed: " + ex.GetBaseException().Message);
                return false;
            }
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

        private static void Prefix(object __instance, out object __state)
        {
            __state = null;
            object oldLeader = DynastyReflection.GetCityLeader(__instance);
            if (oldLeader == null || DynastyReflection.IsAlive(oldLeader)) return;
            long successorId = TownLeadershipService.GetDesignatedSuccessorId(__instance);
            if (successorId == 0L) return;
            __state = new SuccessionState(oldLeader, successorId);
        }

        private static void Postfix(object __instance, object __state)
        {
            SuccessionState state = __state as SuccessionState;
            if (state == null) return;
            if (DynastyReflection.GetCityLeader(__instance) != null) return;
            TownLeadershipService.HandleLeaderDeath(__instance, state.DeadLeader);
        }

        private sealed class SuccessionState
        {
            internal readonly object DeadLeader;
            internal readonly long SuccessorId;

            internal SuccessionState(object deadLeader, long successorId)
            {
                DeadLeader = deadLeader;
                SuccessorId = successorId;
            }
        }
    }
}
