using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// City leadership editor and manually designated successor storage.
    /// City.setLeader(Actor, bool) is used so CityData.leaderID, ruler history,
    /// profession and the game's ruler bookkeeping remain in sync.
    /// </summary>
    internal static class TownLeadershipService
    {
        private const string SuccessorDataKey = "dynasty_warfare_v1_city_successor_id";
        private static readonly Dictionary<long, long> SessionSuccessorIds = new Dictionary<long, long>();

        internal static long GetDesignatedSuccessorId(object city)
        {
            if (city == null) return 0L;
            long persisted = DynastyReflection.GetLong(DynastyReflection.GetData(city), SuccessorDataKey, 0L);
            if (persisted != 0L)
            {
                long cityId = DynastyReflection.GetId(city);
                if (cityId != 0L) SessionSuccessorIds[cityId] = persisted;
                return persisted;
            }

            long id = DynastyReflection.GetId(city);
            long session;
            return id != 0L && SessionSuccessorIds.TryGetValue(id, out session) ? session : 0L;
        }

        internal static object GetDesignatedSuccessor(object city, IList<object> actors)
        {
            long id = GetDesignatedSuccessorId(city);
            if (id == 0L || actors == null) return null;
            return DynastyReflection.FindById(actors, id);
        }

        internal static bool IsEligibleCandidate(object city, object actor, object excludedLeader)
        {
            if (city == null || actor == null) return false;
            if (!DynastyReflection.IsAlive(actor) || !DynastyReflection.IsSapient(actor))
                return false;
            if (excludedLeader != null && DynastyReflection.SameObject(actor, excludedLeader)) return false;

            // The vanilla City.setLeader implementation refuses to appoint the
            // kingdom's current king. Check this before the button is enabled.
            object kingdom = DynastyReflection.GetCityKingdom(city);
            if (kingdom == null) return false;
            object king = DynastyReflection.GetKing(kingdom);
            if (king != null && DynastyReflection.SameObject(actor, king)) return false;

            // Candidate eligibility is kingdom-wide, not limited to current
            // residents of this city. A non-resident is moved through the
            // vanilla Actor.joinCity(City) path at the moment they take office.
            object actorKingdom = DynastyReflection.GetKingdom(actor);
            return actorKingdom != null && DynastyReflection.SameObject(actorKingdom, kingdom);
        }

        internal static bool DesignateSuccessor(object city, object actor, out string message)
        {
            message = null;
            object currentLeader = DynastyReflection.GetCityLeader(city);
            if (!IsEligibleCandidate(city, actor, currentLeader))
            {
                message = "후계자는 해당 왕국 소속의 생존 지성체여야 하며, 현재 왕이나 지도자일 수 없습니다. 미성년자도 지정할 수 있습니다.";
                return false;
            }

            long cityId = DynastyReflection.GetId(city);
            long actorId = DynastyReflection.GetId(actor);
            if (cityId == 0L || actorId == 0L)
            {
                message = "마을 또는 개체 ID를 읽지 못했습니다.";
                return false;
            }

            bool written = DynastyReflection.TrySetLong(DynastyReflection.GetData(city), SuccessorDataKey, actorId);
            long readBack = DynastyReflection.GetLong(DynastyReflection.GetData(city), SuccessorDataKey, 0L);
            if (!written && readBack != actorId)
            {
                message = "마을 세이브 데이터에 후계자 ID를 저장하지 못했습니다. Player.log를 확인하세요.";
                Debug.LogError("[DynastyWarfare] City successor write failed: city=" + cityId + ", actor=" + actorId);
                return false;
            }
            SessionSuccessorIds[cityId] = actorId;

            message = DynastyReflection.GetName(actor) + "을(를) " + DynastyReflection.GetName(city) + "의 지도자 후계자로 지정했습니다.";
            Debug.Log("[DynastyWarfare] City successor designated: city=" + cityId + ", actor=" + actorId + ", name=" + DynastyReflection.GetName(actor));
            return true;
        }

        internal static void ClearSuccessor(object city)
        {
            if (city == null) return;
            long cityId = DynastyReflection.GetId(city);
            if (cityId != 0L) SessionSuccessorIds.Remove(cityId);
            DynastyReflection.RemoveLong(DynastyReflection.GetData(city), SuccessorDataKey);
        }

        internal static bool AppointLeader(object city, object actor, out string message)
        {
            message = null;
            object currentLeader = DynastyReflection.GetCityLeader(city);
            if (!IsEligibleCandidate(city, actor, currentLeader))
            {
                message = "지도자는 해당 왕국 소속의 생존 지성체여야 합니다. 미성년자와 다른 마을 및 다른 가문 출신도 임명할 수 있습니다.";
                return false;
            }

            object previousCity = DynastyReflection.GetCity(actor);
            bool residenceMoved = false;
            try
            {
                // Move the candidate first. If the game's city-transfer method
                // fails, the current leader remains untouched.
                string moveError;
                if (!DynastyReflection.TryMoveActorToCity(actor, city, out moveError))
                {
                    message = "지도자 임명 전에 거주지 이전에 실패했습니다: " + moveError;
                    Debug.LogError("[DynastyWarfare] Leader residence transfer failed: city=" +
                                   DynastyReflection.GetId(city) + ", actor=" + DynastyReflection.GetId(actor) + ", reason=" + moveError);
                    return false;
                }
                residenceMoved = previousCity != null && !DynastyReflection.SameObject(previousCity, city);

                // Remove the old office holder only after the candidate has
                // successfully joined this city, then record the new ruler.
                if (currentLeader != null)
                {
                    MethodInfo remove = DynastyReflection.FindMethod(city.GetType(), "removeLeader",
                        delegate(ParameterInfo[] p) { return p.Length == 0; });
                    if (remove == null) throw new MissingMethodException("City.removeLeader()");
                    remove.Invoke(city, null);

                    // If the old holder was already dead, the succession postfix
                    // may have appointed the pre-designated successor during the
                    // removal call. Remove that interim ruler before applying the
                    // player's explicitly selected replacement.
                    object interimLeader = DynastyReflection.GetCityLeader(city);
                    if (interimLeader != null && !DynastyReflection.SameObject(interimLeader, actor))
                        remove.Invoke(city, null);
                    else if (interimLeader != null && DynastyReflection.SameObject(interimLeader, actor))
                    {
                        message = DynastyReflection.GetName(actor) + "은(는) 이미 해당 마을의 지도자입니다.";
                        return true;
                    }
                }

                SetLeader(city, actor, true);
                if (!DynastyReflection.SameObject(DynastyReflection.GetCityLeader(city), actor))
                    throw new InvalidOperationException("City.setLeader completed but City.leader did not match the selected actor.");

                message = DynastyReflection.GetName(actor) + "을(를) " + DynastyReflection.GetName(city) + "의 새 지도자로 임명하고 해당 마을로 거주지를 이전했습니다.";
                Debug.Log("[DynastyWarfare] City leader appointed: city=" + DynastyReflection.GetId(city) +
                          ", actor=" + DynastyReflection.GetId(actor) + ", clan=" + DynastyReflection.GetName(DynastyReflection.GetClan(actor)) +
                          ", residence=" + DynastyReflection.GetName(DynastyReflection.GetCity(actor)));
                return true;
            }
            catch (Exception ex)
            {
                if (residenceMoved && previousCity != null)
                {
                    string rollbackError;
                    if (!DynastyReflection.TryMoveActorToCity(actor, previousCity, out rollbackError))
                        Debug.LogError("[DynastyWarfare] City transfer rollback failed: " + rollbackError);
                }
                message = "지도자 임명 실패: " + ex.GetBaseException().Message;
                Debug.LogError("[DynastyWarfare] City leader appointment failed: " + ex);
                return false;
            }
        }

        internal static void HandleLeaderDeath(object city, object deadLeader)
        {
            if (city == null || deadLeader == null) return;
            long successorId = GetDesignatedSuccessorId(city);
            if (successorId == 0L) return;

            object successor = DynastyReflection.FindById(DynastyReflection.GetActors(), successorId);
            if (!IsEligibleCandidate(city, successor, deadLeader))
            {
                Debug.LogWarning("[DynastyWarfare] City successor is no longer eligible; manual designation cleared. city=" +
                                 DynastyReflection.GetId(city) + ", successor=" + successorId);
                ClearSuccessor(city);
                return;
            }

            try
            {
                if (DynastyReflection.GetCityLeader(city) != null) return;
                string moveError;
                if (!DynastyReflection.TryMoveActorToCity(successor, city, out moveError))
                    Debug.LogError("[DynastyWarfare] Successor residence transfer failed; continuing leadership succession: city=" +
                                   DynastyReflection.GetId(city) + ", actor=" + successorId + ", reason=" + moveError);

                SetLeader(city, successor, true);
                if (!DynastyReflection.SameObject(DynastyReflection.GetCityLeader(city), successor))
                    throw new InvalidOperationException("City leader field was not updated after succession.");

                ClearSuccessor(city);
                Debug.Log("[DynastyWarfare] City leadership succession completed: city=" +
                          DynastyReflection.GetId(city) + ", successor=" + successorId +
                          ", name=" + DynastyReflection.GetName(successor));
            }
            catch (Exception ex)
            {
                Debug.LogError("[DynastyWarfare] City leadership succession failed: " + ex.GetBaseException().Message);
            }
        }

        private static void SetLeader(object city, object actor, bool recordRulerHistory)
        {
            MethodInfo method = DynastyReflection.FindMethod(city.GetType(), "setLeader", delegate(ParameterInfo[] p)
            {
                return p.Length == 2 && p[0].ParameterType.IsInstanceOfType(actor) && p[1].ParameterType == typeof(bool);
            });
            if (method == null) throw new MissingMethodException("City.setLeader(Actor, bool)");

            // In the inspected game IL, true increments total_leaders, updates
            // happiness, and calls City.addRuler(actor); false is used by loadLeader.
            method.Invoke(city, new object[] { actor, recordRulerHistory });
        }
    }
}
