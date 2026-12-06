using System.Collections.Generic;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// Last-resort succession detector used only if the dynamic Harmony hook
    /// could not be installed. It compares each kingdom's last observed king
    /// with its current king and reacts only when the former ruler has died.
    /// </summary>
    internal static class KingdomSuccessionMonitor
    {
        private static readonly Dictionary<long, object> LastKings = new Dictionary<long, object>();
        private static readonly HashSet<long> ProcessedVacancies = new HashSet<long>();
        private static int _tick;
        private static bool _seeded;

        internal static void Update()
        {
            _tick++;
            if (_tick < 30) return;
            _tick = 0;

            List<object> kingdoms = DynastyReflection.GetKingdoms();
            if (kingdoms.Count == 0) return;

            if (!_seeded)
            {
                for (int i = 0; i < kingdoms.Count; i++)
                {
                    object kingdom = kingdoms[i];
                    long id = DynastyReflection.GetId(kingdom);
                    object king = DynastyReflection.GetKing(kingdom);
                    if (id != 0L && king != null)
                    {
                        LastKings[id] = king;
                        if (DynastyReflection.HasDied(king))
                        {
                            object clan = DynastyReflection.GetClan(king);
                            if (clan != null) ClanSuccessionService.HandleKingDeath(kingdom, king, clan);
                            object successor = DynastyReflection.GetKing(kingdom);
                            if (successor != null) LastKings[id] = successor;
                            else ProcessedVacancies.Add(id);
                        }
                    }
                }
                _seeded = true;
                return;
            }

            for (int i = 0; i < kingdoms.Count; i++)
            {
                object kingdom = kingdoms[i];
                long id = DynastyReflection.GetId(kingdom);
                if (id == 0L) continue;

                object currentKing = DynastyReflection.GetKing(kingdom);
                object previousKing;
                LastKings.TryGetValue(id, out previousKing);

                if (previousKing != null && !ReferenceEquals(previousKing, currentKing) && DynastyReflection.HasDied(previousKing))
                {
                    if (!ProcessedVacancies.Contains(id))
                    {
                        ProcessedVacancies.Add(id);
                        object oldClan = DynastyReflection.GetClan(previousKing);
                        if (oldClan != null) ClanSuccessionService.HandleKingDeath(kingdom, previousKing, oldClan);
                    }
                    currentKing = DynastyReflection.GetKing(kingdom);
                }

                if (currentKing != null)
                {
                    LastKings[id] = currentKing;
                    ProcessedVacancies.Remove(id);
                }
            }
        }
    }
}
