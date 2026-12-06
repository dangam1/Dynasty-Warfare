using System;
using System.Reflection;
using UnityEngine;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// Changes an actor's kingdom affiliation using the game's Actor.joinKingdom(Kingdom)
    /// API. It deliberately does not move the actor to a different city or alter clan membership.
    /// </summary>
    internal static class KingdomIntegrationService
    {
        internal static bool TryIntegrate(object actor, object targetKingdom, out string message)
        {
            message = null;
            if (actor == null || targetKingdom == null)
            {
                message = "주민 또는 대상 국가를 찾을 수 없습니다.";
                return false;
            }
            if (!DynastyReflection.IsAlive(actor) || !DynastyReflection.IsSapient(actor))
            {
                message = "국가 편입 대상은 생존한 지성체여야 합니다.";
                return false;
            }
            if (DynastyReflection.IsKing(actor))
            {
                message = "현재 왕은 일반 주민 편입 기능으로 이동할 수 없습니다. 왕위 계승 및 통치 관계를 먼저 정리해야 합니다.";
                return false;
            }

            object oldKingdom = DynastyReflection.GetKingdom(actor);
            if (oldKingdom != null && DynastyReflection.SameObject(oldKingdom, targetKingdom))
            {
                message = "이미 해당 국가에 소속되어 있습니다.";
                return false;
            }

            MethodInfo joinKingdom = DynastyReflection.FindMethod(actor.GetType(), "joinKingdom", delegate(ParameterInfo[] p)
            {
                return p.Length == 1 && p[0].ParameterType.Name == "Kingdom" &&
                       p[0].ParameterType.IsInstanceOfType(targetKingdom);
            });
            if (joinKingdom == null)
            {
                message = "현재 게임 빌드에서 Actor.joinKingdom(Kingdom)을 찾지 못했습니다. 안전하지 않은 마을 강제 이전은 실행하지 않았습니다.";
                Debug.LogError("[DynastyWarfare] Kingdom integration API missing: actorType=" + actor.GetType().FullName +
                               ", kingdomType=" + targetKingdom.GetType().FullName);
                return false;
            }

            long actorId = DynastyReflection.GetId(actor);
            long oldKingdomId = DynastyReflection.GetId(oldKingdom);
            long targetKingdomId = DynastyReflection.GetId(targetKingdom);
            object oldCity = DynastyReflection.GetCity(actor);
            object oldClan = DynastyReflection.GetClan(actor);
            try
            {
                DynastyReflection.SafeInvoke(joinKingdom, actor, new object[] { targetKingdom });
                object actualKingdom = DynastyReflection.GetKingdom(actor);
                if (actualKingdom == null || !DynastyReflection.SameObject(actualKingdom, targetKingdom))
                {
                    message = "게임의 국가 가입 메서드는 호출됐지만 주민의 국가 소속이 대상 국가로 바뀌지 않았습니다. 원래 소속을 유지했는지 확인하고 Player.log를 확인하세요.";
                    Debug.LogError("[DynastyWarfare] Kingdom integration verification failed: actor=" + actorId +
                                   ", expectedKingdom=" + targetKingdomId + ", actualKingdom=" + DynastyReflection.GetId(actualKingdom));
                    return false;
                }

                object resultingCity = DynastyReflection.GetCity(actor);
                object resultingClan = DynastyReflection.GetClan(actor);
                bool cityPreserved = oldCity == null || DynastyReflection.SameObject(oldCity, resultingCity);
                bool clanPreserved = oldClan == null || DynastyReflection.SameObject(oldClan, resultingClan);
                message = DynastyReflection.GetName(actor) + "을(를) " + DynastyReflection.GetName(targetKingdom) +
                          " 국가에 편입했습니다.";
                if (cityPreserved) message += " 거주 마을을 유지했습니다.";
                if (clanPreserved) message += " 가문 소속을 유지했습니다.";
                Debug.Log("[DynastyWarfare] Actor integrated into kingdom: actor=" + actorId +
                          ", oldKingdom=" + oldKingdomId + ", newKingdom=" + targetKingdomId +
                          ", cityPreserved=" + cityPreserved + ", clanPreserved=" + clanPreserved);
                return true;
            }
            catch (Exception ex)
            {
                message = "국가 편입 실패: " + ex.GetBaseException().Message;
                Debug.LogError("[DynastyWarfare] Kingdom integration failed: actor=" + actorId +
                               ", oldKingdom=" + oldKingdomId + ", targetKingdom=" + targetKingdomId + ", exception=" + ex);
                return false;
            }
        }
    }
}
