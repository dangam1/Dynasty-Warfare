using System;
using System.Reflection;
using UnityEngine;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// Overrides the exact vanilla method used by KingdomWindow.showStatsRows()
    /// to populate the kingdom's visible "Heir" row.
    ///
    /// Assembly-CSharp-Publicized.dll inspection confirmed:
    /// SuccessionTool.findNextHeir(Kingdom, Actor) -> Actor
    /// and KingdomWindow.showStatsRows() calls it for the displayed heir row.
    /// </summary>
    internal static class KingdomHeirRowHook
    {
        private const string HarmonyId = "ModAuthor.DynastyWarfare.VanillaHeirRow";
        private static object _harmonyInstance;
        private static bool _installed;
        private static long _lastLoggedKingdomId = long.MinValue;
        private static long _lastLoggedHeirId = long.MinValue;

        internal static bool IsInstalled { get { return _installed; } }

        internal static bool TryInstall()
        {
            if (_installed) return true;

            try
            {
                Type successionToolType = DynastyReflection.FindGameType("SuccessionTool");
                Type kingdomType = DynastyReflection.FindGameType("Kingdom");
                Type actorType = DynastyReflection.FindGameType("Actor");
                if (successionToolType == null || kingdomType == null || actorType == null)
                    throw new TypeLoadException("SuccessionTool, Kingdom, or Actor type not found");

                MethodInfo original = successionToolType.GetMethod(
                    "findNextHeir",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new Type[] { kingdomType, actorType },
                    null);

                if (original == null)
                    throw new MissingMethodException("SuccessionTool.findNextHeir(Kingdom, Actor)");
                if (!original.IsStatic || original.ReturnType != actorType)
                    throw new InvalidOperationException("Unexpected findNextHeir signature: " + original);

                Type harmonyType = FindLoadedType("HarmonyLib.Harmony");
                Type harmonyMethodType = FindLoadedType("HarmonyLib.HarmonyMethod");
                if (harmonyType == null || harmonyMethodType == null)
                    throw new TypeLoadException("HarmonyLib types are not loaded");

                ConstructorInfo harmonyCtor = harmonyType.GetConstructor(new Type[] { typeof(string) });
                ConstructorInfo harmonyMethodCtor = harmonyMethodType.GetConstructor(new Type[] { typeof(MethodInfo) });
                if (harmonyCtor == null || harmonyMethodCtor == null)
                    throw new MissingMethodException("Harmony constructors not found");

                MethodInfo postfix = typeof(KingdomHeirRowHook).GetMethod(
                    "PostfixFindNextHeir", BindingFlags.Static | BindingFlags.NonPublic);
                if (postfix == null) throw new MissingMethodException("PostfixFindNextHeir");

                object harmony = harmonyCtor.Invoke(new object[] { HarmonyId });
                MethodInfo patchMethod = FindPatchMethod(harmonyType);
                if (patchMethod == null)
                    throw new MissingMethodException("Harmony.Patch five-argument overload not found");

                object postfixPatch = harmonyMethodCtor.Invoke(new object[] { postfix });
                patchMethod.Invoke(harmony, new object[] { original, null, postfixPatch, null, null });

                _harmonyInstance = harmony;
                _installed = true;
                Debug.Log("[DynastyWarfare] Vanilla heir row override installed. target=" +
                          original.DeclaringType.FullName + "." + original.Name +
                          "(" + kingdomType.Name + ", " + actorType.Name + ") -> " + original.ReturnType.Name);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[DynastyWarfare] Vanilla heir row override could not be installed: " +
                               ex.GetBaseException().Message);
                return false;
            }
        }

        // The game method is static: findNextHeir(Kingdom kingdom, Actor currentKing).
        // Harmony maps __0/__1 to those parameters and __result to its Actor return value.
        private static void PostfixFindNextHeir(Kingdom __0, Actor __1, ref Actor __result)
        {
            try
            {
                if (__0 == null) return;

                object designated = ClanSuccessionService.GetDesignatedHeir(__0);
                if (designated == null) return;

                if (!ClanSuccessionService.IsValidDesignatedHeir(__0, designated, __1))
                    return; // Preserve vanilla fallback for an invalid/dead/out-of-clan manual heir.

                Actor selected = designated as Actor;
                if (selected == null) return;

                __result = selected;

                long kingdomId = DynastyReflection.GetId(__0);
                long heirId = DynastyReflection.GetId(selected);
                if (kingdomId != _lastLoggedKingdomId || heirId != _lastLoggedHeirId)
                {
                    _lastLoggedKingdomId = kingdomId;
                    _lastLoggedHeirId = heirId;
                    Debug.Log("[DynastyWarfare] Vanilla kingdom Heir row overridden: kingdomId=" +
                              kingdomId + ", heirId=" + heirId + ", name=" + DynastyReflection.GetName(selected));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DynastyWarfare] Vanilla heir row postfix failed; keeping vanilla result. " +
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
