using System;
using System.Reflection;
using UnityEngine;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// Uses the manually designated clan heir when vanilla asks Clan.getNextChief()
    /// to select a successor. The original return is preserved whenever the
    /// designated member is missing, dead, or no longer belongs to the clan.
    /// </summary>
    internal static class ClanChiefSuccessionHook
    {
        private const string HarmonyId = "ModAuthor.DynastyWarfare.ClanChiefSuccession";
        private static object _harmonyInstance;
        private static bool _installed;

        internal static bool IsInstalled { get { return _installed; } }

        internal static bool TryInstall()
        {
            if (_installed) return true;
            try
            {
                Type clanType = DynastyReflection.FindGameType("Clan");
                Type actorType = DynastyReflection.FindGameType("Actor");
                if (clanType == null || actorType == null)
                    throw new TypeLoadException("Clan or Actor type not found");

                MethodInfo original = clanType.GetMethod("getNextChief",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, Type.EmptyTypes, null);
                if (original == null)
                    throw new MissingMethodException("Clan.getNextChief()");
                if (original.IsStatic || original.ReturnType != actorType)
                    throw new InvalidOperationException("Unexpected Clan.getNextChief signature: " + original);

                Type harmonyType = FindLoadedType("HarmonyLib.Harmony");
                Type harmonyMethodType = FindLoadedType("HarmonyLib.HarmonyMethod");
                if (harmonyType == null || harmonyMethodType == null)
                    throw new TypeLoadException("HarmonyLib types are not loaded");

                ConstructorInfo harmonyCtor = harmonyType.GetConstructor(new Type[] { typeof(string) });
                ConstructorInfo harmonyMethodCtor = harmonyMethodType.GetConstructor(new Type[] { typeof(MethodInfo) });
                if (harmonyCtor == null || harmonyMethodCtor == null)
                    throw new MissingMethodException("Harmony constructors not found");

                MethodInfo postfix = typeof(ClanChiefSuccessionHook).GetMethod(
                    "PostfixGetNextChief", BindingFlags.Static | BindingFlags.NonPublic);
                if (postfix == null) throw new MissingMethodException("PostfixGetNextChief");

                object harmony = harmonyCtor.Invoke(new object[] { HarmonyId });
                MethodInfo patchMethod = FindPatchMethod(harmonyType);
                if (patchMethod == null)
                    throw new MissingMethodException("Harmony.Patch five-argument overload not found");

                object postfixPatch = harmonyMethodCtor.Invoke(new object[] { postfix });
                patchMethod.Invoke(harmony, new object[] { original, null, postfixPatch, null, null });

                _harmonyInstance = harmony;
                _installed = true;
                Debug.Log("[DynastyWarfare] Clan chief succession hook installed. target=" +
                          original.DeclaringType.FullName + "." + original.Name + "() -> " + original.ReturnType.Name);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DynastyWarfare] Clan chief succession hook unavailable; manual clan heir designation remains enabled. " +
                                 ex.GetBaseException().Message);
                return false;
            }
        }

        private static void PostfixGetNextChief(object __instance, ref Actor __result)
        {
            try
            {
                if (__instance == null) return;
                object designated = ClanHeirService.GetDesignatedHeir(__instance);
                Actor selected = designated as Actor;
                if (selected == null) return;

                __result = selected;
                Debug.Log("[DynastyWarfare] Clan designated successor selected: clanId=" +
                          DynastyReflection.GetId(__instance) + ", heirId=" + DynastyReflection.GetId(selected) +
                          ", name=" + DynastyReflection.GetName(selected));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DynastyWarfare] Clan successor postfix failed; keeping vanilla result. " +
                                 ex.GetBaseException().Message);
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

        private static MethodInfo FindPatchMethod(Type harmonyType)
        {
            MethodInfo[] methods = harmonyType.GetMethods(BindingFlags.Instance | BindingFlags.Public);
            for (int i = 0; i < methods.Length; i++)
            {
                ParameterInfo[] parameters = methods[i].GetParameters();
                if (methods[i].Name == "Patch" && parameters.Length == 5 &&
                    typeof(MethodBase).IsAssignableFrom(parameters[0].ParameterType))
                    return methods[i];
            }
            return null;
        }
    }
}
