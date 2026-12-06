using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// Creates branch clans through the game's ClanManager API and stores
    /// parent/root/founder lineage IDs in ClanData custom long fields.
    /// </summary>
    internal static class BranchClanService
    {
        private const string ParentClanKey = "dynasty_warfare_v1_clan_parent_id";
        private const string RootClanKey = "dynasty_warfare_v1_clan_root_id";
        private const string FounderActorKey = "dynasty_warfare_v1_clan_founder_id";

        internal static long GetParentClanId(object clan)
        {
            return DynastyReflection.GetLong(DynastyReflection.GetData(clan), ParentClanKey, 0L);
        }

        internal static long GetFounderActorId(object clan)
        {
            long id = DynastyReflection.GetLong(DynastyReflection.GetData(clan), FounderActorKey, 0L);
            if (id != 0L) return id;

            // Fall back to the game's native founder field when available.
            object data = DynastyReflection.GetData(clan);
            object nativeId = DynastyReflection.GetMember(data, "founder_actor_id");
            try { return nativeId == null ? 0L : Convert.ToInt64(nativeId); }
            catch { return 0L; }
        }

        internal static long GetRootClanId(object clan)
        {
            long rootId = DynastyReflection.GetLong(DynastyReflection.GetData(clan), RootClanKey, 0L);
            if (rootId != 0L) return rootId;

            long parentId = GetParentClanId(clan);
            if (parentId == 0L) return DynastyReflection.GetId(clan);
            return parentId;
        }

        internal static object FindClanById(IList<object> clans, long id)
        {
            if (clans == null || id == 0L) return null;
            for (int i = 0; i < clans.Count; i++)
            {
                object clan = clans[i];
                if (clan != null && DynastyReflection.GetId(clan) == id) return clan;
            }
            return null;
        }

        internal static object FindActorById(IDictionary<long, object> actors, long id)
        {
            if (actors == null || id == 0L) return null;
            object actor;
            return actors.TryGetValue(id, out actor) ? actor : null;
        }

        internal static bool TryCreateBranch(object parentClan, object founder, string branchName,
            IList<object> existingClans, IList<object> worldActors, out object createdClan, out string message)
        {
            createdClan = null;
            message = null;

            if (parentClan == null || founder == null)
            {
                message = "본가와 창설자를 먼저 선택하세요.";
                return false;
            }

            branchName = (branchName ?? string.Empty).Trim();
            if (branchName.Length == 0)
            {
                message = "새 방계 가문의 이름을 입력하세요.";
                return false;
            }
            if (branchName.Length > 32) branchName = branchName.Substring(0, 32);

            long parentId = DynastyReflection.GetId(parentClan);
            long founderId = DynastyReflection.GetId(founder);
            if (parentId <= 0L || founderId <= 0L)
            {
                message = "본가 또는 창설자의 고유 ID를 읽지 못했습니다.";
                return false;
            }
            if (!DynastyReflection.IsAlive(founder) || !DynastyReflection.IsSapient(founder))
            {
                message = "창설자는 생존한 지성체여야 합니다.";
                return false;
            }
            if (DynastyReflection.IsKing(founder))
            {
                message = "현재 왕은 왕위 계승 가문에 영향을 줄 수 있으므로 방계 창설자로 지정할 수 없습니다.";
                return false;
            }
            if (!DynastyReflection.SameObject(DynastyReflection.GetClan(founder), parentClan))
            {
                message = "선택한 창설자가 현재 본가의 구성원이 아닙니다.";
                return false;
            }

            if (existingClans != null)
            {
                for (int i = 0; i < existingClans.Count; i++)
                {
                    object existing = existingClans[i];
                    if (existing != null && string.Equals(DynastyReflection.GetName(existing).Trim(), branchName,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        message = "같은 이름의 가문이 이미 존재합니다. 다른 이름을 입력하세요.";
                        return false;
                    }
                }
            }

            object world = DynastyReflection.GetWorld();
            object clanManager = DynastyReflection.GetMember(world, "clans");
            if (clanManager == null)
            {
                message = "월드의 ClanManager를 찾지 못했습니다.";
                return false;
            }

            MethodInfo createMethod = DynastyReflection.FindMethod(clanManager.GetType(), "newClan", delegate(ParameterInfo[] p)
            {
                return p.Length == 2 && p[0].ParameterType.IsAssignableFrom(founder.GetType()) &&
                       p[1].ParameterType == typeof(bool) && p[0].ParameterType.Name == "Actor";
            });
            if (createMethod == null || createMethod.ReturnType.Name != "Clan")
            {
                message = "현재 게임 버전에서 ClanManager.newClan(Actor, bool) API를 찾지 못했습니다.";
                Debug.LogError("[DynastyWarfare] Branch clan creation API missing. manager=" + clanManager.GetType().FullName);
                return false;
            }

            MethodInfo renameMethod = DynastyReflection.FindMethod(parentClan.GetType(), "set_name", delegate(ParameterInfo[] p)
            {
                return p.Length == 1 && p[0].ParameterType == typeof(string);
            });
            if (renameMethod == null)
            {
                message = "가문 이름을 설정하는 set_name(string) API를 찾지 못했습니다. 새 가문을 만들지 않았습니다.";
                return false;
            }

            object pendingClan = null;
            try
            {
                // The inspected game API is ClanManager.newClan(Actor, bool).
                // true asks vanilla to add the clan's default trait set.
                object clan = DynastyReflection.SafeInvoke(createMethod, clanManager, new object[] { founder, true });
                pendingClan = clan;
                if (clan == null || clan.GetType().Name != "Clan")
                    throw new InvalidOperationException("ClanManager.newClan returned no Clan instance.");
                if (DynastyReflection.GetId(clan) <= 0L)
                    throw new InvalidOperationException("새 가문의 고유 ID를 확인하지 못했습니다.");

                if (!DynastyReflection.SameObject(DynastyReflection.GetClan(founder), clan))
                {
                    string moveError;
                    if (!DynastyReflection.TrySetClan(founder, clan, out moveError))
                        throw new InvalidOperationException("새 가문은 생성됐지만 창설자를 이동하지 못했습니다: " + moveError);
                }

                DynastyReflection.SafeInvoke(renameMethod, clan, new object[] { branchName });
                string actualName = DynastyReflection.GetName(clan);
                if (!string.Equals(actualName, branchName, StringComparison.Ordinal))
                    throw new InvalidOperationException("게임이 새 가문 이름을 반영하지 않았습니다. 읽힌 이름: " + actualName);

                long rootId = GetRootClanId(parentClan);
                if (rootId == 0L) rootId = parentId;
                object data = DynastyReflection.GetData(clan);
                bool parentSaved = DynastyReflection.TrySetLong(data, ParentClanKey, parentId);
                bool rootSaved = DynastyReflection.TrySetLong(data, RootClanKey, rootId);
                bool founderSaved = DynastyReflection.TrySetLong(data, FounderActorKey, founderId);
                if (!parentSaved || !rootSaved || !founderSaved ||
                    DynastyReflection.GetLong(data, ParentClanKey, 0L) != parentId ||
                    DynastyReflection.GetLong(data, RootClanKey, 0L) != rootId ||
                    DynastyReflection.GetLong(data, FounderActorKey, 0L) != founderId)
                    throw new InvalidOperationException("가문은 생성됐지만 본가·계보·창설자 정보를 세이브 데이터에 기록하지 못했습니다.");

                createdClan = clan;
                message = "방계 가문 '" + branchName + "'을(를) 창설했습니다. 창설자는 새 가문으로 이동했으며, 창설자의 무소속 가족 구성원은 게임 기본 규칙에 따라 함께 편입될 수 있습니다.";
                Debug.Log("[DynastyWarfare] Branch clan created: id=" + DynastyReflection.GetId(clan) +
                          ", parent=" + parentId + ", root=" + rootId + ", founder=" + founderId +
                          ", name=" + branchName);
                return true;
            }
            catch (Exception ex)
            {
                // Do not leave a half-created branch behind if naming or lineage
                // persistence fails after ClanManager.newClan has succeeded.
                if (pendingClan != null)
                {
                    if (DynastyReflection.SameObject(DynastyReflection.GetClan(founder), pendingClan))
                    {
                        string rollbackMoveError;
                        if (!DynastyReflection.TrySetClan(founder, parentClan, out rollbackMoveError))
                            Debug.LogError("[DynastyWarfare] Branch creation rollback could not restore founder: " + rollbackMoveError);
                    }
                    if (worldActors != null)
                    {
                        for (int i = 0; i < worldActors.Count; i++)
                        {
                            object movedActor = worldActors[i];
                            if (movedActor == null || DynastyReflection.SameObject(movedActor, founder)) continue;
                            if (!DynastyReflection.SameObject(DynastyReflection.GetClan(movedActor), pendingClan)) continue;
                            string childRollbackError;
                            if (!DynastyReflection.TrySetClan(movedActor, null, out childRollbackError))
                                Debug.LogError("[DynastyWarfare] Branch creation rollback could not restore a moved family member: " + childRollbackError);
                        }
                    }

                    MethodInfo removeMethod = DynastyReflection.FindMethod(clanManager.GetType(), "removeObject", delegate(ParameterInfo[] p)
                    {
                        return p.Length == 1 && p[0].ParameterType.IsAssignableFrom(pendingClan.GetType());
                    });
                    if (removeMethod != null)
                    {
                        try { DynastyReflection.SafeInvoke(removeMethod, clanManager, new object[] { pendingClan }); }
                        catch (Exception rollbackError)
                        {
                            Debug.LogError("[DynastyWarfare] Branch creation rollback could not remove the partial clan: " + rollbackError.GetBaseException().Message);
                        }
                    }
                }
                message = "방계 가문 생성 중 오류: " + ex.GetBaseException().Message;
                Debug.LogError("[DynastyWarfare] Branch clan creation failed: " + ex);
                return false;
            }
        }
    }
}
