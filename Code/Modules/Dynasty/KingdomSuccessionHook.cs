using System;
using System.Reflection;
using UnityEngine;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// Patches Kingdom.removeKing rather than only kingLeftEvent. The vanilla
    /// hasKing() method can itself call removeKing when it discovers a dead king.
    /// </summary>
    internal static class KingdomSuccessionHook
    {
        private const string HarmonyId = "ModAuthor.DynastyWarfare.Succession";
        private static object _harmonyInstance;
        private static bool _installed;

        internal static bool IsInstalled { get { return _installed; } }

        internal static bool TryInstall()
        {
            if (_installed) return true;
            try
            {
                Type kingdomType = DynastyReflection.FindGameType("Kingdom");
                if (kingdomType == null) throw new TypeLoadException("Kingdom type not found");

                MethodInfo original = kingdomType.GetMethod("removeKing",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, Type.EmptyTypes, null);
                if (original == null) throw new MissingMethodException("Kingdom.removeKing()");

                Type harmonyType = FindLoadedType("HarmonyLib.Harmony");
                Type harmonyMethodType = FindLoadedType("HarmonyLib.HarmonyMethod");
                if (harmonyType == null || harmonyMethodType == null)
                    throw new TypeLoadException("HarmonyLib types are not loaded");

                ConstructorInfo harmonyCtor = harmonyType.GetConstructor(new Type[] { typeof(string) });
                ConstructorInfo harmonyMethodCtor = harmonyMethodType.GetConstructor(new Type[] { typeof(MethodInfo) });
                if (harmonyCtor == null || harmonyMethodCtor == null)
                    throw new MissingMethodException("Harmony constructors not found");

                MethodInfo prefix = typeof(KingdomSuccessionHook).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo postfix = typeof(KingdomSuccessionHook).GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic);
                object prefixPatch = harmonyMethodCtor.Invoke(new object[] { prefix });
                object postfixPatch = harmonyMethodCtor.Invoke(new object[] { postfix });

                object harmony = harmonyCtor.Invoke(new object[] { HarmonyId });
                MethodInfo patchMethod = null;
                MethodInfo[] candidates = harmonyType.GetMethods(BindingFlags.Instance | BindingFlags.Public);
                for (int i = 0; i < candidates.Length; i++)
                {
                    ParameterInfo[] parameters = candidates[i].GetParameters();
                    if (candidates[i].Name == "Patch" && parameters.Length == 5 &&
                        typeof(MethodBase).IsAssignableFrom(parameters[0].ParameterType))
                    {
                        patchMethod = candidates[i];
                        break;
                    }
                }
                if (patchMethod == null) throw new MissingMethodException("Harmony.Patch(MethodBase, prefix, postfix, transpiler, finalizer)");

                patchMethod.Invoke(harmony, new object[] { original, prefixPatch, postfixPatch, null, null });
                _harmonyInstance = harmony;
                _installed = true;
                Debug.Log("[DynastyWarfare] Kingdom.removeKing succession hook installed.");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DynastyWarfare] Harmony succession hook could not be installed; polling fallback will be used. " + ex.GetBaseException().Message);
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

        // Harmony injects the pre-call values through __state.
        private static void Prefix(object __instance, out object __state)
        {
            __state = null;
            object oldKing = DynastyReflection.GetKing(__instance);
            if (oldKing == null || !DynastyReflection.HasDied(oldKing)) return;
            object oldClan = DynastyReflection.GetClan(oldKing);
            if (oldClan == null) return;
            __state = new SuccessionSnapshot(oldKing, oldClan);
        }

        private static void Postfix(object __instance, object __state)
        {
            SuccessionSnapshot snapshot = __state as SuccessionSnapshot;
            if (snapshot == null) return;
            // removeKing must have cleared the former ruler before a successor is installed.
            if (DynastyReflection.GetKing(__instance) != null) return;
            ClanSuccessionService.HandleKingDeath(__instance, snapshot.DeadKing, snapshot.RoyalClan);
        }

        private sealed class SuccessionSnapshot
        {
            internal readonly object DeadKing;
            internal readonly object RoyalClan;

            internal SuccessionSnapshot(object deadKing, object royalClan)
            {
                DeadKing = deadKing;
                RoyalClan = royalClan;
            }
        }
    }
}
