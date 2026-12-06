using System;
using System.Collections.Generic;
using UnityEngine;

namespace DynastyWarfare.Modules.Dynasty
{
    internal static class ClanSuccessionService
    {
        private const string HeirDataKey = "dynasty_warfare_v1_designated_heir_id";
        private const string RoyalClanDataKey = "dynasty_warfare_v1_royal_clan_id";
        private static readonly Dictionary<long, long> SessionHeirIds = new Dictionary<long, long>();
        // Keep the Actor reference selected in this session so the vanilla heir-row
        // postfix does not enumerate every world actor each time the kingdom UI rebuilds.
        private static readonly Dictionary<long, object> SessionHeirActors = new Dictionary<long, object>();

        internal static List<object> GetLivingClanMembers(object clan)
        {
            return GetLivingClanMembers(clan, DynastyReflection.GetActors());
        }

        // UI callers pass a world snapshot so opening/repainting a window does
        // not repeatedly enumerate the global actor manager.
        internal static List<object> GetLivingClanMembers(object clan, IList<object> actors)
        {
            List<object> result = new List<object>();
            if (clan == null || actors == null) return result;
            for (int i = 0; i < actors.Count; i++)
            {
                object actor = actors[i];
                if (DynastyReflection.SameObject(DynastyReflection.GetClan(actor), clan) && DynastyReflection.IsAlive(actor))
                    result.Add(actor);
            }
            result.Sort(CompareActorNames);
            return result;
        }

        internal static List<object> GetEligibleHeirs(object kingdom, object clan)
        {
            return GetEligibleHeirs(kingdom, clan, DynastyReflection.GetActors());
        }

        internal static List<object> GetEligibleHeirs(object kingdom, object clan, IList<object> actors)
        {
            List<object> result = new List<object>();
            if (kingdom == null || clan == null || actors == null) return result;
            object currentKing = DynastyReflection.GetKing(kingdom);
            for (int i = 0; i < actors.Count; i++)
            {
                object actor = actors[i];
                if (!DynastyReflection.SameObject(DynastyReflection.GetClan(actor), clan)) continue;
                if (!DynastyReflection.IsAlive(actor) || !DynastyReflection.IsSapient(actor)) continue;
                if (ReferenceEquals(actor, currentKing)) continue;
                object actorKingdom = DynastyReflection.GetKingdom(actor);
                if (actorKingdom != null && !ReferenceEquals(actorKingdom, kingdom)) continue;
                result.Add(actor);
            }
            result.Sort(CompareOldestFirst);
            return result;
        }

        internal static object GetRoyalClan(object kingdom)
        {
            object livingKingClan = DynastyReflection.GetRoyalClan(kingdom);
            if (livingKingClan != null) return livingKingClan;

            object data = DynastyReflection.GetData(kingdom);
            long savedClanId = DynastyReflection.GetLong(data, RoyalClanDataKey, 0L);
            if (savedClanId == 0L) return null;
            return DynastyReflection.FindById(DynastyReflection.GetClans(), savedClanId);
        }

        internal static long GetDesignatedHeirId(object kingdom)
        {
            if (kingdom == null) return 0L;
            long persisted = DynastyReflection.GetLong(DynastyReflection.GetData(kingdom), HeirDataKey, 0L);
            if (persisted != 0L)
            {
                long persistedKingdomId = DynastyReflection.GetId(kingdom);
                if (persistedKingdomId != 0L) SessionHeirIds[persistedKingdomId] = persisted;
                return persisted;
            }

            long kingdomId = DynastyReflection.GetId(kingdom);
            long sessionValue;
            if (kingdomId != 0L && SessionHeirIds.TryGetValue(kingdomId, out sessionValue)) return sessionValue;
            return 0L;
        }

        internal static object GetDesignatedHeir(object kingdom)
        {
            long id = GetDesignatedHeirId(kingdom);
            if (id == 0L) return null;

            long kingdomId = DynastyReflection.GetId(kingdom);
            object cached;
            if (kingdomId != 0L && SessionHeirActors.TryGetValue(kingdomId, out cached) &&
                DynastyReflection.GetId(cached) == id)
                return cached;

            object found = DynastyReflection.FindById(DynastyReflection.GetActors(), id);
            if (found != null && kingdomId != 0L) SessionHeirActors[kingdomId] = found;
            return found;
        }

        internal static object GetDesignatedHeir(object kingdom, IList<object> actors)
        {
            long id = GetDesignatedHeirId(kingdom);
            if (id == 0L) return null;

            long kingdomId = DynastyReflection.GetId(kingdom);
            object cached;
            if (kingdomId != 0L && SessionHeirActors.TryGetValue(kingdomId, out cached) &&
                DynastyReflection.GetId(cached) == id)
                return cached;

            object found = actors == null ? null : DynastyReflection.FindById(actors, id);
            if (found != null && kingdomId != 0L) SessionHeirActors[kingdomId] = found;
            return found;
        }

        internal static bool IsValidDesignatedHeir(object kingdom, object actor, object currentKing)
        {
            if (kingdom == null || actor == null) return false;
            if (currentKing != null && DynastyReflection.SameObject(actor, currentKing)) return false;
            if (!DynastyReflection.IsAlive(actor) || !DynastyReflection.IsSapient(actor))
                return false;

            object royalClan = GetRoyalClan(kingdom);
            if (royalClan == null || !DynastyReflection.SameObject(DynastyReflection.GetClan(actor), royalClan))
                return false;

            object actorKingdom = DynastyReflection.GetKingdom(actor);
            return actorKingdom == null || DynastyReflection.SameObject(actorKingdom, kingdom);
        }

        internal static bool DesignateHeir(object kingdom, object actor, out string message)
        {
            message = null;
            if (kingdom == null || actor == null) { message = "왕국과 후계자를 먼저 선택하세요."; return false; }
            if (!DynastyReflection.IsAlive(actor) || !DynastyReflection.IsSapient(actor) ||
                DynastyReflection.SameObject(actor, DynastyReflection.GetKing(kingdom)))
            {
                message = "후계자는 생존한 지성체여야 합니다. 미성년자도 지정할 수 있습니다.";
                return false;
            }

            object royalClan = GetRoyalClan(kingdom);
            if (royalClan == null) { message = "왕족 가문을 찾을 수 없습니다. 먼저 왕을 확인하세요."; return false; }
            if (!ReferenceEquals(DynastyReflection.GetClan(actor), royalClan))
            {
                message = "후계자는 현재 왕족 가문의 구성원이어야 합니다.";
                return false;
            }
            object actorKingdom = DynastyReflection.GetKingdom(actor);
            if (actorKingdom != null && !ReferenceEquals(actorKingdom, kingdom))
            {
                message = "다른 왕국에 속한 개체는 후계자로 지정할 수 없습니다.";
                return false;
            }

            object data = DynastyReflection.GetData(kingdom);
            long actorId = DynastyReflection.GetId(actor);
            long clanId = DynastyReflection.GetId(royalClan);
            long kingdomId = DynastyReflection.GetId(kingdom);
            if (actorId == 0L || kingdomId == 0L)
            {
                message = "왕국 또는 개체 ID를 확인할 수 없어 후계자를 저장하지 못했습니다.";
                return false;
            }

            bool heirWritten = DynastyReflection.TrySetLong(data, HeirDataKey, actorId);
            bool clanWritten = clanId == 0L || DynastyReflection.TrySetLong(data, RoyalClanDataKey, clanId);
            long readBack = DynastyReflection.GetLong(data, HeirDataKey, 0L);
            if (!heirWritten || (readBack != actorId && readBack != 0L) || !clanWritten)
            {
                message = "왕국 저장 데이터에 후계자 정보를 기록하지 못했습니다. 로그를 확인하세요.";
                Debug.LogError("[DynastyWarfare] Heir data write verification failed: kingdom=" + kingdomId +
                               ", requested=" + actorId + ", readBack=" + readBack + ", data=" +
                               (data == null ? "null" : data.GetType().FullName));
                return false;
            }

            // Keep the selected heir readable in the current session even on
            // builds where KingdomData's serializer delays its backing-field update.
            SessionHeirIds[kingdomId] = actorId;
            SessionHeirActors[kingdomId] = actor;
            if (readBack != actorId)
                Debug.LogWarning("[DynastyWarfare] Heir ID is available from session cache but was not immediately visible through KingdomData getter. kingdom=" + kingdomId + ", heir=" + actorId);
            else
                Debug.Log("[DynastyWarfare] Heir data write verified: kingdom=" + kingdomId + ", heir=" + actorId);
            message = DynastyReflection.GetName(actor) + "을(를) 후계자로 지정했습니다. 왕국 정보를 닫았다 다시 열면 바닐라 후계자 항목에도 반영됩니다.";
            Debug.Log("[DynastyWarfare] " + message);
            KingdomMainInfoHook.NotifyKingdomDataChanged(kingdom);
            return true;
        }

        internal static void ClearDesignatedHeir(object kingdom)
        {
            if (kingdom == null) return;
            long kingdomId = DynastyReflection.GetId(kingdom);
            if (kingdomId != 0L)
            {
                SessionHeirIds.Remove(kingdomId);
                SessionHeirActors.Remove(kingdomId);
            }
            object data = DynastyReflection.GetData(kingdom);
            DynastyReflection.RemoveLong(data, HeirDataKey);
            KingdomMainInfoHook.NotifyKingdomDataChanged(kingdom);
        }

        internal static void HandleKingDeath(object kingdom, object deadKing, object royalClan)
        {
            if (kingdom == null || deadKing == null || royalClan == null || !DynastyReflection.HasDied(deadKing)) return;

            // Remember the dynasty branch even after Kingdom.king is cleared by the vanilla method.
            object data = DynastyReflection.GetData(kingdom);
            long clanId = DynastyReflection.GetId(royalClan);
            if (clanId != 0L) DynastyReflection.TrySetLong(data, RoyalClanDataKey, clanId);

            long heirId = GetDesignatedHeirId(kingdom);
            object successor = null;
            if (heirId != 0L)
            {
                object possibleHeir = DynastyReflection.FindById(DynastyReflection.GetActors(), heirId);
                if (IsValidSuccessor(possibleHeir, kingdom, royalClan)) successor = possibleHeir;
            }

            // No valid manually designated heir: use the oldest living sapient member of the royal clan, regardless of age.
            if (successor == null)
            {
                List<object> eligible = GetEligibleHeirs(kingdom, royalClan);
                for (int i = 0; i < eligible.Count; i++)
                {
                    if (!ReferenceEquals(eligible[i], deadKing))
                    {
                        successor = eligible[i];
                        break;
                    }
                }
            }

            if (successor == null)
            {
                Debug.LogWarning("[DynastyWarfare] " + DynastyReflection.GetName(kingdom) +
                                 ": 왕족 가문에 계승 가능한 생존 지성체 구성원이 없습니다.");
                return;
            }

            try
            {
                DynastyReflection.SetKing(kingdom, successor);
                ClearDesignatedHeir(kingdom);
                object successorClan = DynastyReflection.GetClan(successor);
                long successorClanId = DynastyReflection.GetId(successorClan);
                if (successorClanId != 0L) DynastyReflection.TrySetLong(data, RoyalClanDataKey, successorClanId);
                Debug.Log("[DynastyWarfare] 왕위 계승 완료: " + DynastyReflection.GetName(successor) +
                          " (" + DynastyReflection.GetName(kingdom) + ")");
                KingdomMainInfoHook.NotifyKingdomDataChanged(kingdom);
            }
            catch (Exception ex)
            {
                Debug.LogError("[DynastyWarfare] 왕위 계승 처리 실패: " + ex);
            }
        }

        private static bool IsValidSuccessor(object actor, object kingdom, object royalClan)
        {
            if (actor == null || DynastyReflection.SameObject(actor, DynastyReflection.GetKing(kingdom))) return false;
            if (!DynastyReflection.IsAlive(actor) || !DynastyReflection.IsSapient(actor)) return false;
            if (!DynastyReflection.SameObject(DynastyReflection.GetClan(actor), royalClan)) return false;
            object actorKingdom = DynastyReflection.GetKingdom(actor);
            return actorKingdom == null || DynastyReflection.SameObject(actorKingdom, kingdom);
        }

        private static int CompareOldestFirst(object left, object right)
        {
            int ageCompare = DynastyReflection.GetAge(right).CompareTo(DynastyReflection.GetAge(left));
            if (ageCompare != 0) return ageCompare;
            return DynastyReflection.GetId(left).CompareTo(DynastyReflection.GetId(right));
        }

        private static int CompareActorNames(object left, object right)
        {
            return string.Compare(DynastyReflection.GetName(left), DynastyReflection.GetName(right), StringComparison.OrdinalIgnoreCase);
        }
    }
}
