using System;
using DynastyWarfare.Modules.Dynasty;
using UnityEngine;

namespace DynastyWarfare.Core
{
    internal static class ModBootstrap
    {
        private static bool _initialized;

        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            bool patched = KingdomSuccessionHook.TryInstall();
            bool kingdomInfoPatched = KingdomMainInfoHook.TryInstall();
            bool vanillaHeirRowPatched = KingdomHeirRowHook.TryInstall();
            bool citySuccessionPatched = CityLeaderSuccessionHook.TryInstall();
            bool clanSuccessionPatched = ClanChiefSuccessionHook.TryInstall();
            Debug.Log("[DynastyWarfare] Dynasty module initialized. Kingdom succession: " +
                      (patched ? "Harmony" : "fallback monitor") +
                      ", kingdom info hook: " + (kingdomInfoPatched ? "Harmony" : "disabled") +
                      ", vanilla heir row hook: " + (vanillaHeirRowPatched ? "Harmony" : "disabled") +
                      ", city leader succession: " + (citySuccessionPatched ? "Harmony" : "disabled") +
                      ", clan chief succession: " + (clanSuccessionPatched ? "Harmony" : "manual designation only"));
        }
    }
}
