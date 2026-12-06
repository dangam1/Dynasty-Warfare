using System;
using System.Collections.Generic;
using UnityEngine;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// Stores a manually designated successor for each clan in ClanData.
    /// The designated heir is metadata managed by this mod; it does not
    /// replace WorldBox's native clan membership or kingdom succession rules.
    /// </summary>
    internal static class ClanHeirService
    {
        private const string DesignatedHeirDataKey = "dynasty_warfare_v1_clan_designated_heir_id";

        internal static long GetDesignatedHeirId(object clan)
        {
            if (clan == null) return 0L;
            return DynastyReflection.GetLong(DynastyReflection.GetData(clan), DesignatedHeirDataKey, 0L);
        }

        internal static object GetDesignatedHeir(object clan)
        {
            return GetDesignatedHeir(clan, DynastyReflection.GetActors());
        }

        internal static object GetDesignatedHeir(object clan, IList<object> actors)
        {
            long heirId = GetDesignatedHeirId(clan);
            if (heirId <= 0L || actors == null) return null;

            object heir = DynastyReflection.FindById(actors, heirId);
            return IsEligibleHeir(clan, heir) ? heir : null;
        }

        internal static bool IsEligibleHeir(object clan, object actor)
        {
            if (clan == null || actor == null) return false;
            if (!DynastyReflection.IsAlive(actor) || !DynastyReflection.IsSapient(actor)) return false;
            return DynastyReflection.SameObject(DynastyReflection.GetClan(actor), clan);
        }

        internal static bool TryDesignateHeir(object clan, object actor, out string message)
        {
            message = null;
            if (clan == null || DynastyReflection.GetId(clan) <= 0L)
            {
                message = "가문 정보를 확인할 수 없습니다.";
                return false;
            }
            if (!IsEligibleHeir(clan, actor))
            {
                message = "가문 후계자는 해당 가문의 생존한 지성체 구성원이어야 합니다. 미성년자도 지정할 수 있습니다.";
                return false;
            }

            long actorId = DynastyReflection.GetId(actor);
            if (actorId <= 0L)
            {
                message = "선택한 구성원의 고유 ID를 확인할 수 없습니다.";
                return false;
            }

            object data = DynastyReflection.GetData(clan);
            bool written = DynastyReflection.TrySetLong(data, DesignatedHeirDataKey, actorId);
            long readBack = DynastyReflection.GetLong(data, DesignatedHeirDataKey, 0L);
            if (!written || readBack != actorId)
            {
                message = "가문 저장 데이터에 후계자 정보를 기록하지 못했습니다. Player.log를 확인하세요.";
                Debug.LogError("[DynastyWarfare] Clan heir write verification failed: clan=" +
                               DynastyReflection.GetId(clan) + ", requested=" + actorId + ", readBack=" + readBack);
                return false;
            }

            message = DynastyReflection.GetName(actor) + "을(를) " + DynastyReflection.GetName(clan) + " 가문의 후계자로 지정했습니다.";
            Debug.Log("[DynastyWarfare] " + message + " clanId=" + DynastyReflection.GetId(clan) +
                      ", heirId=" + actorId);
            return true;
        }

        internal static bool ClearDesignatedHeir(object clan, out string message)
        {
            message = null;
            if (clan == null)
            {
                message = "가문 정보를 확인할 수 없습니다.";
                return false;
            }

            object data = DynastyReflection.GetData(clan);
            long existing = DynastyReflection.GetLong(data, DesignatedHeirDataKey, 0L);
            if (existing == 0L)
            {
                message = "이미 지정된 가문 후계자가 없습니다.";
                return true;
            }

            DynastyReflection.RemoveLong(data, DesignatedHeirDataKey);
            long readBack = DynastyReflection.GetLong(data, DesignatedHeirDataKey, 0L);
            if (readBack != 0L)
            {
                message = "가문 후계자 정보를 삭제하지 못했습니다.";
                Debug.LogError("[DynastyWarfare] Clan heir clear verification failed: clan=" +
                               DynastyReflection.GetId(clan) + ", heirId=" + readBack);
                return false;
            }

            message = DynastyReflection.GetName(clan) + " 가문의 후계자 지정을 해제했습니다.";
            Debug.Log("[DynastyWarfare] " + message);
            return true;
        }
    }
}
