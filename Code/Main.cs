using System;
using System.Collections.Generic;
using NeoModLoader.api;
using UnityEngine;
using DynastyWarfare.Core;
using DynastyWarfare.Modules.Dynasty;

namespace DynastyWarfare
{
    /// <summary>
    /// Clan membership editor and royal heir editor.
    /// Expensive reflection queries are performed in Update only when the
    /// window opens, the selected kingdom/clan changes, or the user requests
    /// a refresh. OnGUI only renders cached rows.
    /// </summary>
    public sealed class Main : BasicMod<Main>
    {
        private const int WindowId = 734821;
        private const int RowsPerPage = 12;

        private sealed class ActorRow
        {
            internal readonly object Actor;
            internal readonly string Name;
            internal readonly int Age;
            internal readonly string Label;
            internal readonly object Clan;
            internal readonly object City;

            internal ActorRow(object actor, string name, int age, string label, object clan = null, object city = null)
            {
                Actor = actor;
                Name = name;
                Age = age;
                Label = label;
                Clan = clan;
                City = city;
            }
        }

        private sealed class KingdomActorRow
        {
            internal readonly object Actor;
            internal readonly string Name;
            internal readonly int Age;
            internal readonly object SourceKingdom;
            internal readonly object City;
            internal readonly string Label;

            internal KingdomActorRow(object actor, string name, int age, object sourceKingdom, object city, string label)
            {
                Actor = actor;
                Name = name;
                Age = age;
                SourceKingdom = sourceKingdom;
                City = city;
                Label = label;
            }
        }

        private bool _windowOpen;
        private int _page;
        private int _clanIndex;
        private int _kingdomIndex;
        private int _cityIndex;
        private int _cityCandidatePage;
        // 0 = current-city residents, 1 = all kingdom citizens, 2 = selected clan.
        private int _cityCandidateScope = 1;
        private int _cityCandidateClanIndex;
        private int _memberPage;
        private int _candidatePage;
        private int _heirPage;
        private object _selectedActor;
        private object _selectedHeir;
        private object _selectedCityCandidate;
        private string _actorSearch = string.Empty;
        private string _citySearch = string.Empty;
        private string _status = "F8 키를 눌러 왕조 관리 창을 엽니다.";
        private string _queryDiagnostics = "아직 조회하지 않았습니다.";

        private readonly List<object> _clansCache = new List<object>();
        private readonly List<object> _kingdomsCache = new List<object>();
        private readonly List<object> _citiesCache = new List<object>();
        private readonly List<object> _actorsCache = new List<object>();
        // Built once with the world cache. Switching towns then scans only citizens
        // of the selected kingdom rather than every actor in the world.
        private readonly Dictionary<string, List<object>> _actorsByKingdomKey = new Dictionary<string, List<object>>();
        private readonly Dictionary<long, object> _actorsById = new Dictionary<long, object>();
        private readonly List<object> _actorsWithUnindexedKingdom = new List<object>();
        private readonly List<object> _kingdomActorScratch = new List<object>();
        private readonly List<ActorRow> _memberRows = new List<ActorRow>();
        private readonly List<ActorRow> _candidateRows = new List<ActorRow>();
        private readonly List<ActorRow> _visibleCandidateRows = new List<ActorRow>();
        // Candidate actors are grouped by their current clan. A null entry is
        // the single normalized no-clan group; index -1 means show all groups.
        private readonly List<object> _candidateClanGroups = new List<object>();
        private int _candidateClanGroupIndex = -1;
        private readonly List<ActorRow> _heirRows = new List<ActorRow>();
        private readonly List<ActorRow> _cityCandidateRows = new List<ActorRow>();
        private readonly List<ActorRow> _visibleCityCandidateRows = new List<ActorRow>();
        private readonly List<object> _cityKingdomClans = new List<object>();
        private readonly List<object> _branchParentClans = new List<object>();
        private readonly List<ActorRow> _branchFounderRows = new List<ActorRow>();
        private readonly List<ActorRow> _visibleBranchFounderRows = new List<ActorRow>();
        private object _selectedBranchFounder;
        private string _branchNewName = "새 방계 가문";
        private string _branchSearch = string.Empty;
        private string _branchLineageText = "";
        private string _branchFounderText = "";
        private string _branchChildrenText = "";
        private int _branchClanIndex;
        private int _branchFounderPage;
        private bool _branchCacheDirty = true;
        private int _immigrationKingdomIndex;
        private int _immigrationCandidatePage;
        private int _immigrationSourceGroupIndex = -1;
        private object _selectedImmigrationActor;
        private string _immigrationSearch = string.Empty;
        private bool _immigrationCacheDirty = true;
        private readonly List<KingdomActorRow> _immigrationCandidateRows = new List<KingdomActorRow>();
        private readonly List<KingdomActorRow> _visibleImmigrationCandidateRows = new List<KingdomActorRow>();
        private readonly List<object> _immigrationSourceKingdomGroups = new List<object>();

        private object _cachedClan;
        private object _cachedKingdom;
        private object _cachedKing;
        private object _cachedRoyalClan;
        private object _cachedDesignatedHeir;
        private object _cachedCity;
        private object _cachedCityLeader;
        private object _cachedCitySuccessor;
        private bool _worldCacheDirty = true;
        private bool _clanCacheDirty = true;
        private bool _heirCacheDirty = true;
        private bool _cityCacheDirty = true;
        private bool _hasWorldCache;
        private Vector2 _contentScroll;
        private Rect _windowRect = new Rect(35f, 25f, 820f, 720f);
        private Rect _kingdomOverlayRect = new Rect(0f, 80f, 300f, 112f);
        private int _kingdomOverlayRefreshTick;

        protected override void OnModLoad()
        {
            Debug.Log("[DynastyWarfare] v0.5.3 loading (kingdom resident integration).");
            ModBootstrap.Initialize();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                _windowOpen = !_windowOpen;
                if (_windowOpen)
                {
                    _worldCacheDirty = true;
                    _status = "월드 목록을 한 번 조회하고 있습니다.";
                }
            }

            // Do not query actors/clans from OnGUI. Unity calls OnGUI several
            // times per frame (Layout, Repaint, input events), so those scans
            // must happen here only when invalidated.
            if (_windowOpen)
            {
                if (_worldCacheDirty) RefreshWorldCaches();
                else
                {
                    if (_clanCacheDirty) RefreshClanCache();
                    if (_heirCacheDirty) RefreshHeirCache();
                    if (_page == 2 && _cityCacheDirty) RefreshCityCache();
                    if (_page == 3 && _branchCacheDirty) RefreshBranchCache();
                    if (_page == 4 && _immigrationCacheDirty) RefreshImmigrationCache();
                }
            }

            // Keep the small kingdom info overlay current without re-enumerating
            // world actors every frame. The hook refreshes its actor-name cache
            // only when the designated heir ID changes.
            if (KingdomMainInfoHook.IsActive)
            {
                _kingdomOverlayRefreshTick++;
                if (_kingdomOverlayRefreshTick >= 20)
                {
                    _kingdomOverlayRefreshTick = 0;
                    KingdomMainInfoHook.RefreshDisplayCache();
                }
            }
            else
            {
                _kingdomOverlayRefreshTick = 0;
            }

            // Fallback succession polling is independent of the UI cache.
            if (!KingdomSuccessionHook.IsInstalled) KingdomSuccessionMonitor.Update();
        }

        private void RefreshWorldCaches()
        {
            try
            {
                List<object> clans = DynastyReflection.GetClans();
                List<object> kingdoms = DynastyReflection.GetKingdoms();
                List<object> cities = DynastyReflection.GetCities();
                List<object> actors = DynastyReflection.GetActors();

                _clansCache.Clear();
                _clansCache.AddRange(clans);
                _kingdomsCache.Clear();
                _kingdomsCache.AddRange(kingdoms);
                _citiesCache.Clear();
                _citiesCache.AddRange(cities);
                _actorsCache.Clear();
                _actorsCache.AddRange(actors);
                RebuildKingdomActorIndex();

                _clanIndex = _clansCache.Count == 0 ? 0 : Mathf.Clamp(_clanIndex, 0, _clansCache.Count - 1);
                _kingdomIndex = _kingdomsCache.Count == 0 ? 0 : Mathf.Clamp(_kingdomIndex, 0, _kingdomsCache.Count - 1);
                _cityIndex = _citiesCache.Count == 0 ? 0 : Mathf.Clamp(_cityIndex, 0, _citiesCache.Count - 1);
                _immigrationKingdomIndex = _kingdomsCache.Count == 0 ? 0 : Mathf.Clamp(_immigrationKingdomIndex, 0, _kingdomsCache.Count - 1);
                _selectedActor = null;
                _selectedImmigrationActor = null;
                _selectedHeir = null;
                _selectedCityCandidate = null;
                _hasWorldCache = true;
                _worldCacheDirty = false;
                _clanCacheDirty = true;
                _heirCacheDirty = true;
                _cityCacheDirty = true;
                _branchCacheDirty = true;
                _immigrationCacheDirty = true;

                Debug.Log("[DynastyWarfare] UI cache refreshed once: clans=" + _clansCache.Count +
                          ", kingdoms=" + _kingdomsCache.Count + ", cities=" + _citiesCache.Count +
                          ", actors=" + _actorsCache.Count);
                _status = "목록 갱신 완료: 가문 " + _clansCache.Count + "개, 왕국 " +
                          _kingdomsCache.Count + "개, 마을 " + _citiesCache.Count + "개, 개체 " + _actorsCache.Count + "명";
            }
            catch (Exception ex)
            {
                _worldCacheDirty = false;
                _status = "목록 조회 실패: " + ex.GetBaseException().Message;
                Debug.LogError("[DynastyWarfare] World cache refresh failed: " + ex);
            }
        }

        private void RebuildKingdomActorIndex()
        {
            _actorsByKingdomKey.Clear();
            _actorsById.Clear();
            _actorsWithUnindexedKingdom.Clear();

            for (int i = 0; i < _actorsCache.Count; i++)
            {
                object actor = _actorsCache[i];
                if (actor == null) continue;

                long actorId = DynastyReflection.GetId(actor);
                if (actorId != 0L && !_actorsById.ContainsKey(actorId))
                    _actorsById.Add(actorId, actor);

                object kingdom = DynastyReflection.GetKingdom(actor);
                if (kingdom == null) continue;

                string key = GetStableObjectKey(kingdom);
                if (key == null)
                {
                    _actorsWithUnindexedKingdom.Add(actor);
                    continue;
                }

                List<object> members;
                if (!_actorsByKingdomKey.TryGetValue(key, out members))
                {
                    members = new List<object>();
                    _actorsByKingdomKey.Add(key, members);
                }
                members.Add(actor);
            }
        }

        private static string GetStableObjectKey(object value)
        {
            if (value == null) return null;
            long id = DynastyReflection.GetId(value);
            if (id == 0L) return null;
            return value.GetType().FullName + ":" + id;
        }

        private List<object> GetActorsForKingdom(object kingdom)
        {
            string key = GetStableObjectKey(kingdom);
            List<object> members;
            if (key == null || !_actorsByKingdomKey.TryGetValue(key, out members))
            {
                // Rare fallback for game builds whose kingdom ID cannot be read.
                // Still return only this kingdom's citizens, not the whole world.
                _kingdomActorScratch.Clear();
                for (int i = 0; i < _actorsCache.Count; i++)
                {
                    object actor = _actorsCache[i];
                    object actorKingdom = DynastyReflection.GetKingdom(actor);
                    if (actorKingdom != null && DynastyReflection.SameObject(actorKingdom, kingdom))
                        _kingdomActorScratch.Add(actor);
                }
                return _kingdomActorScratch;
            }

            if (_actorsWithUnindexedKingdom.Count == 0) return members;
            _kingdomActorScratch.Clear();
            _kingdomActorScratch.AddRange(members);
            for (int i = 0; i < _actorsWithUnindexedKingdom.Count; i++)
            {
                object actor = _actorsWithUnindexedKingdom[i];
                object actorKingdom = DynastyReflection.GetKingdom(actor);
                if (actorKingdom != null && DynastyReflection.SameObject(actorKingdom, kingdom))
                    _kingdomActorScratch.Add(actor);
            }
            return _kingdomActorScratch;
        }

        private static object GetCityCandidateClan(object actor)
        {
            return NormalizeClanGroup(DynastyReflection.GetClan(actor));
        }

        private static object NormalizeClanGroup(object clan)
        {
            if (clan == null) return null;

            // WorldBox can expose an unassigned-clan placeholder rather than null.
            // Such placeholder objects are rendered as "-1" and must belong to
            // the single no-clan bucket, not appear as separate named clans.
            if (DynastyReflection.GetId(clan) < 0L) return null;
            string name = DynastyReflection.GetName(clan);
            if (string.Equals(name == null ? string.Empty : name.Trim(), "-1", StringComparison.Ordinal))
                return null;
            return clan;
        }

        private void RefreshClanCache()
        {
            _clanCacheDirty = false;
            _memberRows.Clear();
            _candidateRows.Clear();
            _candidateClanGroups.Clear();
            _candidateClanGroupIndex = -1;
            _memberPage = 0;
            _candidatePage = 0;
            _visibleCandidateRows.Clear();
            _cachedClan = null;

            if (!_hasWorldCache || _clansCache.Count == 0)
            {
                _queryDiagnostics = "현재 월드에서 가문을 찾을 수 없습니다.";
                return;
            }

            _clanIndex = Mathf.Clamp(_clanIndex, 0, _clansCache.Count - 1);
            object selectedClan = _clansCache[_clanIndex];
            _cachedClan = selectedClan;

            int aliveCount = 0;
            int clanReadableCount = 0;
            int sameClanCount = 0;
            long selectedClanId = DynastyReflection.GetId(selectedClan);
            long designatedClanHeirId = ClanHeirService.GetDesignatedHeirId(selectedClan);
            HashSet<string> candidateGroupKeys = new HashSet<string>();

            for (int i = 0; i < _actorsCache.Count; i++)
            {
                object actor = _actorsCache[i];
                if (actor == null) continue;

                bool alive = DynastyReflection.IsAlive(actor);
                if (alive) aliveCount++;

                object actorClan = DynastyReflection.GetClan(actor);
                if (actorClan != null) clanReadableCount++;
                bool isMember = IsSameClanFast(actorClan, selectedClan, selectedClanId);

                if (isMember)
                {
                    sameClanCount++;
                    if (alive)
                    {
                        string name = DynastyReflection.GetName(actor);
                        int age = DynastyReflection.GetAge(actor);
                        bool isClanHeir = DynastyReflection.GetId(actor) == designatedClanHeirId &&
                                          ClanHeirService.IsEligibleHeir(selectedClan, actor);
                        _memberRows.Add(new ActorRow(actor, name, age,
                            (isClanHeir ? "★ [가문 후계자] " : "") + name + "  | 나이 " + age));
                    }
                    continue;
                }

                if (alive && DynastyReflection.IsSapient(actor))
                {
                    string name = DynastyReflection.GetName(actor);
                    int age = DynastyReflection.GetAge(actor);
                    // Normalize null and ID/name -1 placeholders into one group.
                    object candidateClan = NormalizeClanGroup(actorClan);
                    string sourceName = candidateClan == null ? "무소속" : DynastyReflection.GetName(candidateClan);
                    _candidateRows.Add(new ActorRow(actor, name, age,
                        name + "  | " + sourceName + "  | 나이 " + age, candidateClan));

                    string candidateGroupKey = candidateClan == null
                        ? "\0NO_CLAN" : GetStableObjectKey(candidateClan);
                    if (candidateGroupKey == null)
                        candidateGroupKey = candidateClan.GetType().FullName + ":" + DynastyReflection.GetName(candidateClan);
                    if (candidateGroupKeys.Add(candidateGroupKey))
                        _candidateClanGroups.Add(candidateClan);
                }
            }

            _memberRows.Sort(delegate(ActorRow left, ActorRow right)
            {
                return string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });

            _candidateClanGroups.Sort(delegate(object left, object right)
            {
                if (ReferenceEquals(left, right)) return 0;
                if (left == null) return 1; // Keep 무소속 at the end.
                if (right == null) return -1;
                return string.Compare(DynastyReflection.GetName(left), DynastyReflection.GetName(right),
                    StringComparison.OrdinalIgnoreCase);
            });
            _candidateRows.Sort(delegate(ActorRow left, ActorRow right)
            {
                if (ReferenceEquals(left.Clan, right.Clan))
                    return string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
                if (left.Clan == null) return 1;
                if (right.Clan == null) return -1;
                int clanOrder = string.Compare(DynastyReflection.GetName(left.Clan),
                    DynastyReflection.GetName(right.Clan), StringComparison.OrdinalIgnoreCase);
                return clanOrder != 0 ? clanOrder :
                    string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });

            _queryDiagnostics = "전체 개체=" + _actorsCache.Count + ", 생존=" + aliveCount +
                                ", 클랜 읽기 성공=" + clanReadableCount + ", 선택 가문 일치=" + sameClanCount;
            RebuildVisibleCandidateRows();
            Debug.Log("[DynastyWarfare] Clan view cached: clan=" + DynastyReflection.GetName(selectedClan) +
                      ", members=" + _memberRows.Count + ", candidates=" + _candidateRows.Count +
                      ", " + _queryDiagnostics);
        }

        private void RefreshHeirCache()
        {
            _heirCacheDirty = false;
            _heirRows.Clear();
            _heirPage = 0;
            _cachedKingdom = null;
            _cachedKing = null;
            _cachedRoyalClan = null;
            _cachedDesignatedHeir = null;

            if (!_hasWorldCache || _kingdomsCache.Count == 0) return;

            _kingdomIndex = Mathf.Clamp(_kingdomIndex, 0, _kingdomsCache.Count - 1);
            object kingdom = _kingdomsCache[_kingdomIndex];
            _cachedKingdom = kingdom;
            _cachedKing = DynastyReflection.GetKing(kingdom);
            _cachedRoyalClan = ClanSuccessionService.GetRoyalClan(kingdom);
            _cachedDesignatedHeir = ClanSuccessionService.GetDesignatedHeir(kingdom, _actorsCache);

            List<object> eligible = ClanSuccessionService.GetEligibleHeirs(kingdom, _cachedRoyalClan, _actorsCache);
            for (int i = 0; i < eligible.Count; i++)
            {
                object actor = eligible[i];
                string name = DynastyReflection.GetName(actor);
                int age = DynastyReflection.GetAge(actor);
                _heirRows.Add(new ActorRow(actor, name, age, name + "  | 나이 " + age));
            }
        }

        private void RefreshCityCache()
        {
            _cityCacheDirty = false;
            _cityCandidateRows.Clear();
            _visibleCityCandidateRows.Clear();
            _cityKingdomClans.Clear();
            _cityCandidatePage = 0;
            _cityCandidateClanIndex = 0;
            _cachedCity = null;
            _cachedCityLeader = null;
            _cachedCitySuccessor = null;

            if (!_hasWorldCache || _citiesCache.Count == 0)
            {
                _queryDiagnostics = "현재 월드에서 마을을 찾을 수 없습니다.";
                return;
            }

            _cityIndex = Mathf.Clamp(_cityIndex, 0, _citiesCache.Count - 1);
            object city = _citiesCache[_cityIndex];
            _cachedCity = city;
            _cachedCityLeader = DynastyReflection.GetCityLeader(city);
            long designatedSuccessorId = TownLeadershipService.GetDesignatedSuccessorId(city);
            if (designatedSuccessorId != 0L && !_actorsById.TryGetValue(designatedSuccessorId, out _cachedCitySuccessor))
                _cachedCitySuccessor = DynastyReflection.FindById(_actorsCache, designatedSuccessorId);
            object kingdom = DynastyReflection.GetCityKingdom(city);
            if (kingdom == null)
            {
                _queryDiagnostics = "선택한 마을의 소속 왕국을 확인할 수 없습니다.";
                Debug.LogWarning("[DynastyWarfare] City cache refresh aborted: city kingdom not found. city=" +
                                 DynastyReflection.GetId(city) + ", name=" + DynastyReflection.GetName(city));
                return;
            }

            // This list was built once in RefreshWorldCaches. A town change no
            // longer needs to enumerate every actor in the entire world.
            List<object> kingdomActors = GetActorsForKingdom(kingdom);
            object kingdomKing = DynastyReflection.GetKing(kingdom);
            int residents = 0;
            int kingdomCitizens = 0;
            int eligible = 0;
            int normalizedUnassigned = 0;

            for (int i = 0; i < kingdomActors.Count; i++)
            {
                object actor = kingdomActors[i];
                if (actor == null) continue;

                // Recheck current allegiance because citizens can change kingdoms
                // after the initial world snapshot was indexed.
                object actorKingdom = DynastyReflection.GetKingdom(actor);
                if (actorKingdom == null || !DynastyReflection.SameObject(actorKingdom, kingdom)) continue;
                kingdomCitizens++;

                object actorCity = DynastyReflection.GetCity(actor);
                if (DynastyReflection.SameObject(actorCity, city)) residents++;

                object clan = GetCityCandidateClan(actor);
                if (clan == null)
                {
                    normalizedUnassigned++;
                    if (!_cityKingdomClans.Contains(null)) _cityKingdomClans.Add(null);
                }
                else if (!ContainsSameObject(_cityKingdomClans, clan))
                {
                    _cityKingdomClans.Add(clan);
                }

                // These are the same eligibility checks used by
                // TownLeadershipService.IsEligibleCandidate, but kingdom and king
                // have already been resolved once for this city.
                if (!DynastyReflection.IsAlive(actor) || !DynastyReflection.IsSapient(actor)) continue;
                if (_cachedCityLeader != null && DynastyReflection.SameObject(actor, _cachedCityLeader)) continue;
                if (kingdomKing != null && DynastyReflection.SameObject(actor, kingdomKing)) continue;

                eligible++;
                string name = DynastyReflection.GetName(actor);
                int age = DynastyReflection.GetAge(actor);
                string clanName = clan == null ? "무소속" : DynastyReflection.GetName(clan);
                _cityCandidateRows.Add(new ActorRow(actor, name, age,
                    name + "  | 가문 " + clanName + "  | 나이 " + age, clan, actorCity));
            }

            _cityKingdomClans.Sort(delegate(object left, object right)
            {
                if (left == null) return right == null ? 0 : 1;
                if (right == null) return -1;
                return string.Compare(DynastyReflection.GetName(left), DynastyReflection.GetName(right), StringComparison.OrdinalIgnoreCase);
            });

            _cityCandidateRows.Sort(delegate(ActorRow left, ActorRow right)
            {
                int ageOrder = right.Age.CompareTo(left.Age);
                return ageOrder != 0 ? ageOrder : string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });
            RebuildVisibleCityCandidateRows();
            _queryDiagnostics = "마을 주민=" + residents + ", 왕국 주민=" + kingdomCitizens +
                                ", 임명 가능 후보=" + eligible + ", 왕국 내 가문=" + _cityKingdomClans.Count +
                                ", 무소속 정규화=" + normalizedUnassigned +
                                ", 현재 지도자=" + (_cachedCityLeader == null ? "없음" : DynastyReflection.GetName(_cachedCityLeader));
            Debug.Log("[DynastyWarfare] City leadership view cached: city=" + DynastyReflection.GetName(city) +
                      ", candidates=" + _cityCandidateRows.Count + ", " + _queryDiagnostics);
        }

        private void RebuildVisibleCityCandidateRows()
        {
            _visibleCityCandidateRows.Clear();
            string search = _citySearch ?? string.Empty;
            object city = _cachedCity;
            object selectedClan = _cityKingdomClans.Count == 0 ? null :
                _cityKingdomClans[Mathf.Clamp(_cityCandidateClanIndex, 0, _cityKingdomClans.Count - 1)];
            for (int i = 0; i < _cityCandidateRows.Count; i++)
            {
                ActorRow row = _cityCandidateRows[i];
                if (_cityCandidateScope == 0 && !DynastyReflection.SameObject(row.City, city)) continue;
                if (_cityCandidateScope == 2)
                {
                    bool matchesClan = selectedClan == null
                        ? row.Clan == null
                        : DynastyReflection.SameObject(row.Clan, selectedClan);
                    if (!matchesClan) continue;
                }
                if (search.Length > 0 && row.Label.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _visibleCityCandidateRows.Add(row);
            }
            _cityCandidatePage = 0;
        }

        private static bool ContainsSameObject(List<object> values, object target)
        {
            for (int i = 0; i < values.Count; i++)
                if (DynastyReflection.SameObject(values[i], target)) return true;
            return false;
        }

        private static bool IsSameClanFast(object actorClan, object selectedClan, long selectedClanId)
        {
            if (ReferenceEquals(actorClan, selectedClan)) return true;
            if (actorClan == null || selectedClan == null || selectedClanId == 0L) return false;
            long actorClanId = DynastyReflection.GetId(actorClan);
            return actorClanId != 0L && actorClanId == selectedClanId && actorClan.GetType() == selectedClan.GetType();
        }

        private void RebuildVisibleCandidateRows()
        {
            _visibleCandidateRows.Clear();
            string search = _actorSearch ?? string.Empty;
            if (_candidateClanGroupIndex >= _candidateClanGroups.Count)
                _candidateClanGroupIndex = _candidateClanGroups.Count - 1;

            object selectedCandidateClan = _candidateClanGroupIndex < 0
                ? null : _candidateClanGroups[_candidateClanGroupIndex];
            for (int i = 0; i < _candidateRows.Count; i++)
            {
                ActorRow row = _candidateRows[i];
                if (_candidateClanGroupIndex >= 0)
                {
                    bool sameGroup = selectedCandidateClan == null
                        ? row.Clan == null
                        : DynastyReflection.SameObject(row.Clan, selectedCandidateClan);
                    if (!sameGroup) continue;
                }
                if (search.Length > 0 && row.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _visibleCandidateRows.Add(row);
            }
            _candidatePage = 0;
        }

        private void OnGUI()
        {
            if (_windowOpen)
            {
                // Keep the editor inside the current display bounds. The content
                // itself is scrollable, so a smaller screen no longer hides the
                // action buttons below the fold.
                float availableWidth = Mathf.Max(300f, Screen.width - 24f);
                float availableHeight = Mathf.Max(300f, Screen.height - 24f);
                _windowRect.width = Mathf.Min(880f, availableWidth);
                _windowRect.height = Mathf.Min(780f, availableHeight);
                _windowRect.x = Mathf.Clamp(_windowRect.x, 5f, Mathf.Max(5f, Screen.width - _windowRect.width - 5f));
                _windowRect.y = Mathf.Clamp(_windowRect.y, 5f, Mathf.Max(5f, Screen.height - _windowRect.height - 5f));
                _windowRect = GUI.Window(WindowId, _windowRect, DrawWindow, "Dynasty & Warfare - 왕조 관리");
            }

            // This panel is shown only while the vanilla KingdomWindow main
            // information view is active. It exposes the mod's designated heir
            // next to the game's own kingdom information without patching or
            // replacing the vanilla king/ruler fields.
            DrawKingdomMainInfoOverlay();
        }

        private void DrawWindow(int id)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_page == 0 ? "● 가문 구성원 편집" : "가문 구성원 편집",
                GUILayout.Height(32f), GUILayout.ExpandWidth(true))) _page = 0;
            if (GUILayout.Button(_page == 1 ? "● 왕위 후계자 지정" : "왕위 후계자 지정",
                GUILayout.Height(32f), GUILayout.ExpandWidth(true))) _page = 1;
            if (GUILayout.Button(_page == 2 ? "● 마을 지도자 관리" : "마을 지도자 관리",
                GUILayout.Height(32f), GUILayout.ExpandWidth(true)))
            {
                _page = 2;
                _cityCacheDirty = true;
            }
            if (GUILayout.Button(_page == 3 ? "● 방계 가문 관리" : "방계 가문 관리",
                GUILayout.Height(32f), GUILayout.ExpandWidth(true)))
            {
                _page = 3;
                _branchCacheDirty = true;
            }
            if (GUILayout.Button(_page == 4 ? "● 국가 주민 편입" : "국가 주민 편입",
                GUILayout.Height(32f), GUILayout.ExpandWidth(true)))
            {
                _page = 4;
                _immigrationCacheDirty = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(5f);

            // One outer scroll view owns the complete editor content. Nested
            // fixed-height scroll areas previously caused controls to be clipped
            // on short screens and made the edit buttons difficult to reach.
            float bodyHeight = Mathf.Max(150f, _windowRect.height - 112f);
            _contentScroll = GUILayout.BeginScrollView(_contentScroll,
                GUILayout.ExpandWidth(true), GUILayout.Height(bodyHeight));
            GUILayout.BeginVertical();

            if (!_hasWorldCache)
            {
                GUILayout.Label("월드 데이터를 준비하고 있습니다. 잠시 후 전체 목록 새로고침을 눌러 주세요.");
            }
            else if (_page == 0) DrawClanEditor();
            else if (_page == 1) DrawHeirEditor();
            else if (_page == 2) DrawCityLeaderEditor();
            else if (_page == 3) DrawBranchClanEditor();
            else DrawKingdomIntegrationEditor();

            GUILayout.EndVertical();
            GUILayout.EndScrollView();

            GUILayout.Space(4f);
            GUILayout.Label("상태: " + _status, GUILayout.MinHeight(24f));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("전체 목록 새로고침", GUILayout.Width(150f), GUILayout.Height(28f)))
            {
                _worldCacheDirty = true;
                _status = "다음 프레임에 목록을 한 번 갱신합니다.";
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("닫기 (F8)", GUILayout.Width(100f), GUILayout.Height(28f))) _windowOpen = false;
            GUILayout.EndHorizontal();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }

        private void DrawKingdomMainInfoOverlay()
        {
            if (!KingdomMainInfoHook.IsActive) return;

            float width = Mathf.Min(330f, Mathf.Max(230f, Screen.width - 20f));
            _kingdomOverlayRect.width = width;
            _kingdomOverlayRect.height = 168f;
            if (_kingdomOverlayRect.x <= 0f || _kingdomOverlayRect.x > Screen.width - width)
                _kingdomOverlayRect.x = Mathf.Max(5f, Screen.width - width - 12f);
            _kingdomOverlayRect.x = Mathf.Clamp(_kingdomOverlayRect.x, 5f, Mathf.Max(5f, Screen.width - width - 5f));
            _kingdomOverlayRect.y = Mathf.Clamp(_kingdomOverlayRect.y, 5f, Mathf.Max(5f, Screen.height - _kingdomOverlayRect.height - 5f));
            _kingdomOverlayRect = GUI.Window(WindowId + 1, _kingdomOverlayRect,
                DrawKingdomMainInfoOverlayWindow, "왕국 메인 정보 · 왕위 계승");
        }

        private void DrawKingdomMainInfoOverlayWindow(int id)
        {
            GUILayout.Label("왕국: " + KingdomMainInfoHook.KingdomName);
            GUILayout.Label("왕: " + KingdomMainInfoHook.KingName);
            GUILayout.Label("왕족 가문: " + KingdomMainInfoHook.RoyalClanName);
            GUILayout.Label("지정 후계자: " + KingdomMainInfoHook.DesignatedHeirName);
            GUILayout.Label(KingdomMainInfoHook.Diagnostic, GUI.skin.label);
            if (GUILayout.Button("후계자 정보 다시 읽기", GUILayout.Height(24f)))
                KingdomMainInfoHook.RefreshDisplayCache();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 22f));
        }

        private void DrawClanEditor()
        {
            if (_clansCache.Count == 0)
            {
                GUILayout.Label("현재 월드에서 가문을 찾을 수 없습니다.");
                return;
            }
            _clanIndex = Mathf.Clamp(_clanIndex, 0, _clansCache.Count - 1);
            object selectedClan = _clansCache[_clanIndex];

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ 이전 가문", GUILayout.Width(110f)))
            {
                _clanIndex = (_clanIndex + _clansCache.Count - 1) % _clansCache.Count;
                _selectedActor = null;
                _clanCacheDirty = true;
            }
            GUILayout.Label("가문: " + DynastyReflection.GetName(selectedClan) + "  (" + (_clanIndex + 1) + "/" + _clansCache.Count + ")");
            if (GUILayout.Button("다음 가문 ▶", GUILayout.Width(110f)))
            {
                _clanIndex = (_clanIndex + 1) % _clansCache.Count;
                _selectedActor = null;
                _clanCacheDirty = true;
            }
            GUILayout.EndHorizontal();

            GUILayout.Label("현재 가문 구성원 (생존 개체)");
            GUILayout.Label("조회 진단: " + _queryDiagnostics, GUILayout.MinHeight(30f));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("진단 새로고침", GUILayout.Height(24f))) _clanCacheDirty = true;
            if (GUILayout.Button("조회 진단을 Player.log에 기록", GUILayout.Height(24f)))
            {
                Debug.Log("[DynastyWarfare] Clan member query: " + _queryDiagnostics);
                _status = "조회 진단을 Player.log에 기록했습니다.";
            }
            GUILayout.EndHorizontal();

            DrawMemberPageControls();
            int memberStart = _memberPage * RowsPerPage;
            int memberEnd = Math.Min(_memberRows.Count, memberStart + RowsPerPage);
            for (int i = memberStart; i < memberEnd; i++)
            {
                ActorRow row = _memberRows[i];
                bool isSelected = ReferenceEquals(_selectedActor, row.Actor);
                if (GUILayout.Button((isSelected ? "▶ " : "") + row.Label, GUILayout.Height(27f), GUILayout.ExpandWidth(true)))
                    _selectedActor = row.Actor;
            }
            if (_memberRows.Count == 0) GUILayout.Label("구성원이 없습니다.");

            DrawClanHeirControls(selectedClan);

            GUILayout.Space(4f);
            GUILayout.Label("편입 후보를 가문별로 모아 보기");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("전체 가문", GUILayout.Width(95f)))
            {
                _candidateClanGroupIndex = -1;
                _selectedActor = null;
                RebuildVisibleCandidateRows();
            }
            if (_candidateClanGroups.Count > 0)
            {
                if (GUILayout.Button("◀ 이전 가문", GUILayout.Width(105f)))
                {
                    _candidateClanGroupIndex = _candidateClanGroupIndex < 0
                        ? _candidateClanGroups.Count - 1
                        : (_candidateClanGroupIndex + _candidateClanGroups.Count - 1) % _candidateClanGroups.Count;
                    _selectedActor = null;
                    RebuildVisibleCandidateRows();
                }
                string candidateGroupName = _candidateClanGroupIndex < 0
                    ? "전체 가문"
                    : (_candidateClanGroups[_candidateClanGroupIndex] == null
                        ? "무소속"
                        : DynastyReflection.GetName(_candidateClanGroups[_candidateClanGroupIndex]));
                GUILayout.Label(candidateGroupName + "  (" + _visibleCandidateRows.Count + "명)");
                if (GUILayout.Button("다음 가문 ▶", GUILayout.Width(105f)))
                {
                    _candidateClanGroupIndex = _candidateClanGroupIndex < 0
                        ? 0 : (_candidateClanGroupIndex + 1) % _candidateClanGroups.Count;
                    _selectedActor = null;
                    RebuildVisibleCandidateRows();
                }
            }
            else
            {
                GUILayout.Label("열람할 후보 가문이 없습니다.");
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("다른 가문 또는 무소속 개체 검색");
            string newSearch = GUILayout.TextField(_actorSearch);
            if (!string.Equals(newSearch, _actorSearch, StringComparison.Ordinal))
            {
                _actorSearch = newSearch;
                RebuildVisibleCandidateRows();
            }
            DrawCandidatePageControls();
            int candidateStart = _candidatePage * RowsPerPage;
            int candidateEnd = Math.Min(_visibleCandidateRows.Count, candidateStart + RowsPerPage);
            for (int i = candidateStart; i < candidateEnd; i++)
            {
                ActorRow row = _visibleCandidateRows[i];
                bool isSelected = ReferenceEquals(_selectedActor, row.Actor);
                if (GUILayout.Button((isSelected ? "▶ " : "") + row.Label, GUILayout.Height(26f), GUILayout.ExpandWidth(true)))
                    _selectedActor = row.Actor;
            }
            if (_visibleCandidateRows.Count == 0) GUILayout.Label("검색 결과가 없습니다.");

            DrawSelectedActorActions(selectedClan);
        }

        private void DrawClanHeirControls(object selectedClan)
        {
            object designatedHeir = ClanHeirService.GetDesignatedHeir(selectedClan, _actorsCache);
            long storedHeirId = ClanHeirService.GetDesignatedHeirId(selectedClan);

            GUILayout.Space(5f);
            GUILayout.Label("가문 후계자 지정");
            if (designatedHeir != null)
            {
                GUILayout.Label("현재 지정 후계자: " + DynastyReflection.GetName(designatedHeir) +
                                "  | 나이 " + DynastyReflection.GetAge(designatedHeir));
            }
            else if (storedHeirId != 0L)
            {
                GUILayout.Label("현재 지정 후계자: 유효하지 않음 (사망했거나 현재 가문 소속이 아님)");
            }
            else
            {
                GUILayout.Label("현재 지정 후계자: 없음");
            }

            GUILayout.Label("위 구성원 목록에서 인물을 선택한 뒤 후계자로 지정하세요. 미성년자도 지정할 수 있습니다.");
            if (_selectedActor != null)
                GUILayout.Label("선택한 인물: " + DynastyReflection.GetName(_selectedActor));
            else
                GUILayout.Label("선택한 인물: 없음");

            GUILayout.BeginHorizontal();
            GUI.enabled = ClanHeirService.IsEligibleHeir(selectedClan, _selectedActor);
            if (GUILayout.Button("선택 구성원을 가문 후계자로 지정", GUILayout.Height(30f)))
            {
                string message;
                if (ClanHeirService.TryDesignateHeir(selectedClan, _selectedActor, out message))
                    _clanCacheDirty = true;
                _status = message;
            }
            GUI.enabled = storedHeirId != 0L;
            if (GUILayout.Button("후계자 지정 해제", GUILayout.Width(130f), GUILayout.Height(30f)))
            {
                string message;
                if (ClanHeirService.ClearDesignatedHeir(selectedClan, out message))
                    _clanCacheDirty = true;
                _status = message;
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label("후계자 지정은 월드 저장 데이터에 기록됩니다. 가문원 편입·제외로 지정자가 가문을 떠나면 유효한 후계자로 표시되지 않습니다.");
        }

        private void DrawSelectedActorActions(object selectedClan)
        {
            if (_selectedActor == null)
            {
                GUILayout.Label("위 목록에서 개체를 선택하세요.");
                return;
            }
            if (!DynastyReflection.IsAlive(_selectedActor))
            {
                GUILayout.Label("선택한 개체가 사망했습니다. 전체 목록을 새로고침하세요.");
                return;
            }

            object currentClan = GetCityCandidateClan(_selectedActor);
            GUILayout.Label("선택 개체: " + DynastyReflection.GetName(_selectedActor));
            GUILayout.Label("현재 소속: " + (currentClan == null ? "무소속" : DynastyReflection.GetName(currentClan)));

            GUILayout.BeginHorizontal();
            GUI.enabled = !DynastyReflection.SameObject(currentClan, selectedClan);
            if (GUILayout.Button("선택 가문으로 편입 / 이동", GUILayout.Height(30f)))
            {
                string error;
                if (DynastyReflection.TrySetClan(_selectedActor, selectedClan, out error))
                {
                    _status = DynastyReflection.GetName(_selectedActor) + "을(를) " + DynastyReflection.GetName(selectedClan) + " 가문으로 이동했습니다.";
                    _worldCacheDirty = true;
                }
                else _status = error;
            }
            GUI.enabled = currentClan != null;
            if (GUILayout.Button("현재 가문에서 제외", GUILayout.Height(30f)))
            {
                string error;
                if (DynastyReflection.TrySetClan(_selectedActor, null, out error))
                {
                    _status = DynastyReflection.GetName(_selectedActor) + "을(를) 가문에서 제외했습니다.";
                    _worldCacheDirty = true;
                }
                else _status = error;
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }


        private void DrawMemberPageControls()
        {
            int pageCount = Math.Max(1, (_memberRows.Count + RowsPerPage - 1) / RowsPerPage);
            _memberPage = Mathf.Clamp(_memberPage, 0, pageCount - 1);
            GUILayout.BeginHorizontal();
            GUI.enabled = _memberPage > 0;
            if (GUILayout.Button("구성원 이전", GUILayout.Width(100f))) _memberPage--;
            GUI.enabled = true;
            GUILayout.Label("" + (_memberPage + 1) + " / " + pageCount + " 페이지  ·  총 " + _memberRows.Count + "명");
            GUI.enabled = _memberPage + 1 < pageCount;
            if (GUILayout.Button("구성원 다음", GUILayout.Width(100f))) _memberPage++;
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private void DrawCandidatePageControls()
        {
            int pageCount = Math.Max(1, (_visibleCandidateRows.Count + RowsPerPage - 1) / RowsPerPage);
            _candidatePage = Mathf.Clamp(_candidatePage, 0, pageCount - 1);
            GUILayout.BeginHorizontal();
            GUI.enabled = _candidatePage > 0;
            if (GUILayout.Button("후보 이전", GUILayout.Width(100f))) _candidatePage--;
            GUI.enabled = true;
            GUILayout.Label("" + (_candidatePage + 1) + " / " + pageCount + " 페이지  ·  검색 결과 " + _visibleCandidateRows.Count + "명");
            GUI.enabled = _candidatePage + 1 < pageCount;
            if (GUILayout.Button("후보 다음", GUILayout.Width(100f))) _candidatePage++;
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private void RefreshBranchCache()
        {
            _branchCacheDirty = false;
            _branchParentClans.Clear();
            _branchFounderRows.Clear();
            _visibleBranchFounderRows.Clear();
            _selectedBranchFounder = null;
            _branchFounderPage = 0;
            _branchLineageText = "";
            _branchFounderText = "";
            _branchChildrenText = "";

            for (int i = 0; i < _clansCache.Count; i++)
            {
                object clan = _clansCache[i];
                if (clan == null) continue;
                long id = DynastyReflection.GetId(clan);
                string name = DynastyReflection.GetName(clan);
                if (id <= 0L || string.Equals((name ?? "").Trim(), "-1", StringComparison.Ordinal)) continue;
                bool duplicate = false;
                for (int j = 0; j < _branchParentClans.Count; j++)
                {
                    if (DynastyReflection.SameObject(_branchParentClans[j], clan)) { duplicate = true; break; }
                }
                if (!duplicate) _branchParentClans.Add(clan);
            }

            _branchParentClans.Sort(delegate(object left, object right)
            {
                return string.Compare(DynastyReflection.GetName(left), DynastyReflection.GetName(right), StringComparison.OrdinalIgnoreCase);
            });

            if (_branchParentClans.Count == 0)
            {
                _branchClanIndex = 0;
                return;
            }

            _branchClanIndex = Mathf.Clamp(_branchClanIndex, 0, _branchParentClans.Count - 1);
            object selectedParent = _branchParentClans[_branchClanIndex];
            long selectedParentId = DynastyReflection.GetId(selectedParent);

            for (int i = 0; i < _actorsCache.Count; i++)
            {
                object actor = _actorsCache[i];
                if (actor == null || !DynastyReflection.IsAlive(actor) || !DynastyReflection.IsSapient(actor)) continue;
                if (!DynastyReflection.SameObject(DynastyReflection.GetClan(actor), selectedParent)) continue;
                if (DynastyReflection.IsKing(actor)) continue;
                string name = DynastyReflection.GetName(actor);
                int age = DynastyReflection.GetAge(actor);
                string cityName = DynastyReflection.GetName(DynastyReflection.GetCity(actor));
                _branchFounderRows.Add(new ActorRow(actor, name, age,
                    name + "  | 나이 " + age + "  | " + cityName));
            }
            _branchFounderRows.Sort(delegate(ActorRow left, ActorRow right)
            {
                return string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });
            RebuildVisibleBranchFounderRows();

            List<string> lineage = new List<string>();
            HashSet<long> seen = new HashSet<long>();
            object cursor = selectedParent;
            int guard = 0;
            while (cursor != null && guard++ < 20)
            {
                long id = DynastyReflection.GetId(cursor);
                if (id == 0L || !seen.Add(id)) break;
                lineage.Add(DynastyReflection.GetName(cursor));
                long parentId = BranchClanService.GetParentClanId(cursor);
                if (parentId == 0L) break;
                cursor = BranchClanService.FindClanById(_branchParentClans, parentId);
                if (cursor == null) break;
            }
            lineage.Reverse();
            _branchLineageText = "가문 계보: " + string.Join(" → ", lineage.ToArray());

            long founderId = BranchClanService.GetFounderActorId(selectedParent);
            object founder = BranchClanService.FindActorById(_actorsById, founderId);
            _branchFounderText = founder == null
                ? "창설자: 기록 없음 또는 현재 월드에서 찾을 수 없음"
                : "창설자: " + DynastyReflection.GetName(founder);

            List<string> children = new List<string>();
            for (int i = 0; i < _branchParentClans.Count; i++)
            {
                object possibleChild = _branchParentClans[i];
                if (BranchClanService.GetParentClanId(possibleChild) == selectedParentId)
                    children.Add(DynastyReflection.GetName(possibleChild));
            }
            _branchChildrenText = children.Count == 0
                ? "직계 방계: 아직 없음"
                : "직계 방계: " + string.Join(", ", children.ToArray());
        }

        private void RebuildVisibleBranchFounderRows()
        {
            _visibleBranchFounderRows.Clear();
            for (int i = 0; i < _branchFounderRows.Count; i++)
            {
                ActorRow row = _branchFounderRows[i];
                if (string.IsNullOrEmpty(_branchSearch) || row.Name.IndexOf(_branchSearch, StringComparison.OrdinalIgnoreCase) >= 0)
                    _visibleBranchFounderRows.Add(row);
            }
            _branchFounderPage = 0;
        }

        private static object NormalizeKingdomGroup(object kingdom)
        {
            if (kingdom == null) return null;
            if (DynastyReflection.GetId(kingdom) < 0L) return null;
            string name = DynastyReflection.GetName(kingdom);
            if (string.Equals((name ?? string.Empty).Trim(), "-1", StringComparison.Ordinal)) return null;
            return kingdom;
        }

        private void RefreshImmigrationCache()
        {
            _immigrationCacheDirty = false;
            _immigrationCandidateRows.Clear();
            _visibleImmigrationCandidateRows.Clear();
            _immigrationSourceKingdomGroups.Clear();
            _immigrationSourceGroupIndex = -1;
            _immigrationCandidatePage = 0;
            _selectedImmigrationActor = null;

            if (!_hasWorldCache || _kingdomsCache.Count == 0)
                return;

            _immigrationKingdomIndex = Mathf.Clamp(_immigrationKingdomIndex, 0, _kingdomsCache.Count - 1);
            object targetKingdom = _kingdomsCache[_immigrationKingdomIndex];
            if (targetKingdom == null) return;

            HashSet<string> groupKeys = new HashSet<string>();
            int excludedKings = 0;
            for (int i = 0; i < _actorsCache.Count; i++)
            {
                object actor = _actorsCache[i];
                if (actor == null || !DynastyReflection.IsAlive(actor) || !DynastyReflection.IsSapient(actor)) continue;

                object sourceKingdom = NormalizeKingdomGroup(DynastyReflection.GetKingdom(actor));
                if (sourceKingdom != null && DynastyReflection.SameObject(sourceKingdom, targetKingdom)) continue;

                // Moving a reigning king would leave the source kingdom without its ruler.
                // Keep kings out of the ordinary citizen-transfer list.
                if (DynastyReflection.IsKing(actor))
                {
                    excludedKings++;
                    continue;
                }

                object city = DynastyReflection.GetCity(actor);
                string sourceName = sourceKingdom == null ? "무소속" : DynastyReflection.GetName(sourceKingdom);
                string cityName = city == null ? "거주 마을 없음" : DynastyReflection.GetName(city);
                string name = DynastyReflection.GetName(actor);
                int age = DynastyReflection.GetAge(actor);
                _immigrationCandidateRows.Add(new KingdomActorRow(actor, name, age, sourceKingdom, city,
                    name + "  | 현재 국가: " + sourceName + "  | 거주지: " + cityName + "  | 나이 " + age));

                string groupKey = sourceKingdom == null ? "\0NO_KINGDOM" : GetStableObjectKey(sourceKingdom);
                if (groupKey == null && sourceKingdom != null)
                    groupKey = sourceKingdom.GetType().FullName + ":" + DynastyReflection.GetName(sourceKingdom);
                if (groupKeys.Add(groupKey)) _immigrationSourceKingdomGroups.Add(sourceKingdom);
            }

            _immigrationSourceKingdomGroups.Sort(delegate(object left, object right)
            {
                if (ReferenceEquals(left, right)) return 0;
                if (left == null) return 1;
                if (right == null) return -1;
                return string.Compare(DynastyReflection.GetName(left), DynastyReflection.GetName(right),
                    StringComparison.OrdinalIgnoreCase);
            });
            _immigrationCandidateRows.Sort(delegate(KingdomActorRow left, KingdomActorRow right)
            {
                if (ReferenceEquals(left.SourceKingdom, right.SourceKingdom))
                    return string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
                if (left.SourceKingdom == null) return 1;
                if (right.SourceKingdom == null) return -1;
                int kingdomOrder = string.Compare(DynastyReflection.GetName(left.SourceKingdom),
                    DynastyReflection.GetName(right.SourceKingdom), StringComparison.OrdinalIgnoreCase);
                return kingdomOrder != 0 ? kingdomOrder :
                    string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            });

            RebuildVisibleImmigrationRows();
            Debug.Log("[DynastyWarfare] Kingdom integration candidates cached: target=" +
                      DynastyReflection.GetName(targetKingdom) + ", candidates=" + _immigrationCandidateRows.Count +
                      ", sourceGroups=" + _immigrationSourceKingdomGroups.Count + ", excludedKings=" + excludedKings);
        }

        private void RebuildVisibleImmigrationRows()
        {
            _visibleImmigrationCandidateRows.Clear();
            if (_immigrationSourceGroupIndex >= _immigrationSourceKingdomGroups.Count)
                _immigrationSourceGroupIndex = _immigrationSourceKingdomGroups.Count - 1;

            object selectedSource = _immigrationSourceGroupIndex < 0
                ? null : _immigrationSourceKingdomGroups[_immigrationSourceGroupIndex];
            string search = _immigrationSearch ?? string.Empty;
            for (int i = 0; i < _immigrationCandidateRows.Count; i++)
            {
                KingdomActorRow row = _immigrationCandidateRows[i];
                if (_immigrationSourceGroupIndex >= 0)
                {
                    bool sameSource = selectedSource == null
                        ? row.SourceKingdom == null
                        : DynastyReflection.SameObject(row.SourceKingdom, selectedSource);
                    if (!sameSource) continue;
                }
                if (search.Length > 0 && row.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _visibleImmigrationCandidateRows.Add(row);
            }
            _immigrationCandidatePage = 0;
        }

        private void DrawKingdomIntegrationEditor()
        {
            if (_kingdomsCache.Count == 0)
            {
                GUILayout.Label("현재 월드에서 왕국을 찾을 수 없습니다.");
                return;
            }

            _immigrationKingdomIndex = Mathf.Clamp(_immigrationKingdomIndex, 0, _kingdomsCache.Count - 1);
            object targetKingdom = _kingdomsCache[_immigrationKingdomIndex];
            GUILayout.Label("다른 나라 주민 또는 무소속 주민을 선택한 국가의 구성원으로 편입합니다.");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ 이전 국가", GUILayout.Width(105f)))
            {
                _immigrationKingdomIndex = (_immigrationKingdomIndex + _kingdomsCache.Count - 1) % _kingdomsCache.Count;
                _immigrationCacheDirty = true;
            }
            GUILayout.Label("대상 국가: " + DynastyReflection.GetName(targetKingdom) +
                            "  (" + (_immigrationKingdomIndex + 1) + "/" + _kingdomsCache.Count + ")");
            if (GUILayout.Button("다음 국가 ▶", GUILayout.Width(105f)))
            {
                _immigrationKingdomIndex = (_immigrationKingdomIndex + 1) % _kingdomsCache.Count;
                _immigrationCacheDirty = true;
            }
            GUILayout.EndHorizontal();

            GUILayout.Label("후보 출신 국가별 열람");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("전체 출신", GUILayout.Width(95f)))
            {
                _immigrationSourceGroupIndex = -1;
                _selectedImmigrationActor = null;
                RebuildVisibleImmigrationRows();
            }
            if (_immigrationSourceKingdomGroups.Count > 0)
            {
                if (GUILayout.Button("◀ 이전", GUILayout.Width(75f)))
                {
                    _immigrationSourceGroupIndex = _immigrationSourceGroupIndex < 0
                        ? _immigrationSourceKingdomGroups.Count - 1
                        : (_immigrationSourceGroupIndex + _immigrationSourceKingdomGroups.Count - 1) % _immigrationSourceKingdomGroups.Count;
                    _selectedImmigrationActor = null;
                    RebuildVisibleImmigrationRows();
                }
                string groupName = _immigrationSourceGroupIndex < 0 ? "전체 출신" :
                    (_immigrationSourceKingdomGroups[_immigrationSourceGroupIndex] == null
                        ? "무소속" : DynastyReflection.GetName(_immigrationSourceKingdomGroups[_immigrationSourceGroupIndex]));
                GUILayout.Label(groupName + "  · " + _visibleImmigrationCandidateRows.Count + "명");
                if (GUILayout.Button("다음 ▶", GUILayout.Width(75f)))
                {
                    _immigrationSourceGroupIndex = _immigrationSourceGroupIndex < 0
                        ? 0 : (_immigrationSourceGroupIndex + 1) % _immigrationSourceKingdomGroups.Count;
                    _selectedImmigrationActor = null;
                    RebuildVisibleImmigrationRows();
                }
            }
            else GUILayout.Label("편입 후보가 없습니다.");
            GUILayout.EndHorizontal();

            GUILayout.Label("이름 검색");
            string search = GUILayout.TextField(_immigrationSearch);
            if (!string.Equals(search, _immigrationSearch, StringComparison.Ordinal))
            {
                _immigrationSearch = search;
                RebuildVisibleImmigrationRows();
            }
            int pageCount = Math.Max(1, (_visibleImmigrationCandidateRows.Count + RowsPerPage - 1) / RowsPerPage);
            _immigrationCandidatePage = Mathf.Clamp(_immigrationCandidatePage, 0, pageCount - 1);
            GUILayout.BeginHorizontal();
            GUI.enabled = _immigrationCandidatePage > 0;
            if (GUILayout.Button("후보 이전", GUILayout.Width(100f))) _immigrationCandidatePage--;
            GUI.enabled = true;
            GUILayout.Label((_immigrationCandidatePage + 1) + " / " + pageCount + " 페이지  · 후보 " + _visibleImmigrationCandidateRows.Count + "명");
            GUI.enabled = _immigrationCandidatePage + 1 < pageCount;
            if (GUILayout.Button("후보 다음", GUILayout.Width(100f))) _immigrationCandidatePage++;
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            int start = _immigrationCandidatePage * RowsPerPage;
            int end = Math.Min(_visibleImmigrationCandidateRows.Count, start + RowsPerPage);
            for (int i = start; i < end; i++)
            {
                KingdomActorRow row = _visibleImmigrationCandidateRows[i];
                bool selected = DynastyReflection.SameObject(_selectedImmigrationActor, row.Actor);
                if (GUILayout.Button((selected ? "▶ " : "") + row.Label, GUILayout.Height(28f), GUILayout.ExpandWidth(true)))
                    _selectedImmigrationActor = row.Actor;
            }
            if (_visibleImmigrationCandidateRows.Count == 0)
                GUILayout.Label("해당 출신 국가의 편입 후보가 없습니다. 생존 지성체와 현재 국가 소속을 확인하세요.");

            GUILayout.Space(5f);
            if (_selectedImmigrationActor == null)
            {
                GUILayout.Label("편입할 주민을 목록에서 선택하세요.");
                return;
            }

            object currentKingdom = NormalizeKingdomGroup(DynastyReflection.GetKingdom(_selectedImmigrationActor));
            object currentCity = DynastyReflection.GetCity(_selectedImmigrationActor);
            GUILayout.Label("선택 주민: " + DynastyReflection.GetName(_selectedImmigrationActor));
            GUILayout.Label("현재 국가: " + (currentKingdom == null ? "무소속" : DynastyReflection.GetName(currentKingdom)));
            GUILayout.Label("현재 거주지: " + (currentCity == null ? "없음" : DynastyReflection.GetName(currentCity)));
            GUILayout.BeginHorizontal();
            GUI.enabled = DynastyReflection.IsAlive(_selectedImmigrationActor) &&
                          !DynastyReflection.IsKing(_selectedImmigrationActor) &&
                          (currentKingdom == null || !DynastyReflection.SameObject(currentKingdom, targetKingdom));
            if (GUILayout.Button("선택 주민을 대상 국가로 편입", GUILayout.Height(34f)))
            {
                string message;
                if (KingdomIntegrationService.TryIntegrate(_selectedImmigrationActor, targetKingdom, out message))
                {
                    _status = message;
                    _worldCacheDirty = true;
                }
                else _status = message;
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label("편입은 국가 소속만 변경하며, 주민의 가문과 거주 마을은 유지합니다. 현재 왕은 일반 주민 편입 대상에서 제외됩니다.");
        }

        private void DrawBranchClanEditor()
        {
            if (_branchParentClans.Count == 0)
            {
                GUILayout.Label("분가할 수 있는 일반 가문이 없습니다. 전체 목록을 새로고침해 주세요.");
                return;
            }

            _branchClanIndex = Mathf.Clamp(_branchClanIndex, 0, _branchParentClans.Count - 1);
            object parentClan = _branchParentClans[_branchClanIndex];
            GUILayout.Label("기준 가문 선택");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ 이전 가문", GUILayout.Width(110f)))
            {
                _branchClanIndex = (_branchClanIndex + _branchParentClans.Count - 1) % _branchParentClans.Count;
                _branchCacheDirty = true;
                _selectedBranchFounder = null;
            }
            GUILayout.Label(DynastyReflection.GetName(parentClan) + "  (" + (_branchClanIndex + 1) + "/" + _branchParentClans.Count + ")");
            if (GUILayout.Button("다음 가문 ▶", GUILayout.Width(110f)))
            {
                _branchClanIndex = (_branchClanIndex + 1) % _branchParentClans.Count;
                _branchCacheDirty = true;
                _selectedBranchFounder = null;
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(_branchLineageText);
            GUILayout.Label(_branchFounderText);
            GUILayout.Label(_branchChildrenText, GUILayout.MinHeight(28f));

            GUILayout.Space(4f);
            GUILayout.Label("방계 창설자 선택 (현재 왕은 제외됩니다)");
            string newSearch = GUILayout.TextField(_branchSearch);
            if (!string.Equals(newSearch, _branchSearch, StringComparison.Ordinal))
            {
                _branchSearch = newSearch;
                RebuildVisibleBranchFounderRows();
            }

            int pageCount = Math.Max(1, (_visibleBranchFounderRows.Count + RowsPerPage - 1) / RowsPerPage);
            _branchFounderPage = Mathf.Clamp(_branchFounderPage, 0, pageCount - 1);
            GUILayout.BeginHorizontal();
            GUI.enabled = _branchFounderPage > 0;
            if (GUILayout.Button("후보 이전", GUILayout.Width(100f))) _branchFounderPage--;
            GUI.enabled = true;
            GUILayout.Label((_branchFounderPage + 1) + " / " + pageCount + " 페이지 · 후보 " + _visibleBranchFounderRows.Count + "명");
            GUI.enabled = _branchFounderPage + 1 < pageCount;
            if (GUILayout.Button("후보 다음", GUILayout.Width(100f))) _branchFounderPage++;
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            int start = _branchFounderPage * RowsPerPage;
            int end = Math.Min(_visibleBranchFounderRows.Count, start + RowsPerPage);
            for (int i = start; i < end; i++)
            {
                ActorRow row = _visibleBranchFounderRows[i];
                bool selected = ReferenceEquals(_selectedBranchFounder, row.Actor);
                if (GUILayout.Button((selected ? "▶ " : "") + row.Label, GUILayout.Height(26f), GUILayout.ExpandWidth(true)))
                    _selectedBranchFounder = row.Actor;
            }
            if (_visibleBranchFounderRows.Count == 0) GUILayout.Label("창설 가능한 인물이 없습니다.");

            GUILayout.Space(5f);
            GUILayout.Label("새 방계 가문 이름");
            _branchNewName = GUILayout.TextField(_branchNewName);
            GUILayout.Label("창설자는 새 가문으로 이동합니다. 게임 기본 API가 창설자의 무소속 자녀를 함께 편입할 수 있으며, 다른 구성원은 이후 '가문 구성원 편집'에서 이동할 수 있습니다.");
            GUI.enabled = _selectedBranchFounder != null && !string.IsNullOrWhiteSpace(_branchNewName);
            if (GUILayout.Button("선택 인물로 방계 가문 창설", GUILayout.Height(34f)))
            {
                object created;
                string message;
                bool success = BranchClanService.TryCreateBranch(parentClan, _selectedBranchFounder,
                    _branchNewName, _clansCache, _actorsCache, out created, out message);
                _status = message;
                if (success)
                {
                    _selectedBranchFounder = null;
                    _branchNewName = "새 방계 가문";
                    _branchSearch = string.Empty;
                    _worldCacheDirty = true;
                    _branchCacheDirty = true;
                }
            }
            GUI.enabled = true;
            if (GUILayout.Button("방계·계보 정보 다시 읽기", GUILayout.Height(24f)))
            {
                _worldCacheDirty = true;
                _status = "다음 프레임에 가문 계보 정보를 갱신합니다.";
            }
        }

        private void DrawCityCandidatePageControls()
        {
            int pageCount = Math.Max(1, (_visibleCityCandidateRows.Count + RowsPerPage - 1) / RowsPerPage);
            _cityCandidatePage = Mathf.Clamp(_cityCandidatePage, 0, pageCount - 1);
            GUILayout.BeginHorizontal();
            GUI.enabled = _cityCandidatePage > 0;
            if (GUILayout.Button("후보 이전", GUILayout.Width(100f))) _cityCandidatePage--;
            GUI.enabled = true;
            GUILayout.Label((_cityCandidatePage + 1) + " / " + pageCount + " 페이지 · 후보 " + _visibleCityCandidateRows.Count + "명");
            GUI.enabled = _cityCandidatePage + 1 < pageCount;
            if (GUILayout.Button("후보 다음", GUILayout.Width(100f))) _cityCandidatePage++;
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private void DrawCityLeaderEditor()
        {
            if (_citiesCache.Count == 0)
            {
                GUILayout.Label("현재 월드에서 마을을 찾을 수 없습니다.");
                return;
            }

            _cityIndex = Mathf.Clamp(_cityIndex, 0, _citiesCache.Count - 1);
            object city = _citiesCache[_cityIndex];
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ 이전 마을", GUILayout.Width(110f)))
            {
                _cityIndex = (_cityIndex + _citiesCache.Count - 1) % _citiesCache.Count;
                _selectedCityCandidate = null;
                _cityCacheDirty = true;
            }
            GUILayout.Label("마을: " + DynastyReflection.GetName(city) + "  (" + (_cityIndex + 1) + "/" + _citiesCache.Count + ")");
            if (GUILayout.Button("다음 마을 ▶", GUILayout.Width(110f)))
            {
                _cityIndex = (_cityIndex + 1) % _citiesCache.Count;
                _selectedCityCandidate = null;
                _cityCacheDirty = true;
            }
            GUILayout.EndHorizontal();

            object kingdom = DynastyReflection.GetCityKingdom(city);
            GUILayout.Label("소속 왕국: " + (kingdom == null ? "없음" : DynastyReflection.GetName(kingdom)));
            GUILayout.Label("현재 지도자: " + (_cachedCityLeader == null ? "공석" : DynastyReflection.GetName(_cachedCityLeader)));
            object currentLeaderClan = GetCityCandidateClan(_cachedCityLeader);
            GUILayout.Label("지도자 가문: " + (currentLeaderClan == null ? "무소속" : DynastyReflection.GetName(currentLeaderClan)));
            GUILayout.Label("지정 후계자: " + (_cachedCitySuccessor == null ? "미지정" : DynastyReflection.GetName(_cachedCitySuccessor)));
            GUILayout.Label("조회 진단: " + _queryDiagnostics, GUILayout.MinHeight(28f));

            GUILayout.Space(4f);
            GUILayout.Label("후보 범위");
            string[] scopeLabels = { "마을 주민", "국가 전체 주민", "가문별 열람" };
            int newScope = GUILayout.Toolbar(_cityCandidateScope, scopeLabels, GUILayout.Height(28f));
            if (newScope != _cityCandidateScope)
            {
                _cityCandidateScope = newScope;
                _selectedCityCandidate = null;
                RebuildVisibleCityCandidateRows();
            }

            if (_cityCandidateScope == 2)
            {
                if (_cityKingdomClans.Count == 0)
                {
                    GUILayout.Label("해당 국가에 열람할 가문이 없습니다.");
                }
                else
                {
                    _cityCandidateClanIndex = Mathf.Clamp(_cityCandidateClanIndex, 0, _cityKingdomClans.Count - 1);
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("◀ 이전 가문", GUILayout.Width(105f)))
                    {
                        _cityCandidateClanIndex = (_cityCandidateClanIndex + _cityKingdomClans.Count - 1) % _cityKingdomClans.Count;
                        _selectedCityCandidate = null;
                        RebuildVisibleCityCandidateRows();
                    }
                    object clanGroupSelection = _cityKingdomClans[_cityCandidateClanIndex];
                    string clanGroupName = clanGroupSelection == null ? "무소속" : DynastyReflection.GetName(clanGroupSelection);
                    GUILayout.Label(clanGroupName +
                                    "  (" + (_cityCandidateClanIndex + 1) + "/" + _cityKingdomClans.Count + ")");
                    if (GUILayout.Button("다음 가문 ▶", GUILayout.Width(105f)))
                    {
                        _cityCandidateClanIndex = (_cityCandidateClanIndex + 1) % _cityKingdomClans.Count;
                        _selectedCityCandidate = null;
                        RebuildVisibleCityCandidateRows();
                    }
                    GUILayout.EndHorizontal();
                }
            }

            string scopeDescription = _cityCandidateScope == 0 ? "해당 마을 주민" :
                (_cityCandidateScope == 1 ? "해당 국가의 모든 주민" : "선택한 가문 구성원");
            GUILayout.Label("지도자 및 후계자 후보 (" + scopeDescription + " · 생존 · 지성체 · 미성년자 가능)");
            string newSearch = GUILayout.TextField(_citySearch);
            if (!string.Equals(newSearch, _citySearch, StringComparison.Ordinal))
            {
                _citySearch = newSearch;
                RebuildVisibleCityCandidateRows();
            }
            DrawCityCandidatePageControls();

            int start = _cityCandidatePage * RowsPerPage;
            int end = Math.Min(_visibleCityCandidateRows.Count, start + RowsPerPage);
            for (int i = start; i < end; i++)
            {
                ActorRow row = _visibleCityCandidateRows[i];
                bool selected = DynastyReflection.SameObject(_selectedCityCandidate, row.Actor);
                if (GUILayout.Button((selected ? "▶ " : "") + row.Label, GUILayout.Height(27f), GUILayout.ExpandWidth(true)))
                    _selectedCityCandidate = row.Actor;
            }
            if (_visibleCityCandidateRows.Count == 0) GUILayout.Label("선택한 범위에서 임명 가능한 후보가 없습니다. 해당 국가 소속의 생존 지성체를 확인하세요. 미성년자도 후보가 될 수 있습니다.");

            GUILayout.Space(5f);
            if (GUILayout.Button("현재 마을의 후계자 지정 해제", GUILayout.Height(28f)))
            {
                TownLeadershipService.ClearSuccessor(city);
                _status = "마을 지도자 후계자 지정을 해제했습니다.";
                _cityCacheDirty = true;
            }

            if (_selectedCityCandidate == null)
            {
                GUILayout.Label("위 목록에서 지도자 또는 후계자로 지정할 개체를 선택하세요.");
                return;
            }

            object candidateClan = GetCityCandidateClan(_selectedCityCandidate);
            GUILayout.Label("선택 개체: " + DynastyReflection.GetName(_selectedCityCandidate));
            GUILayout.Label("출신 가문: " + (candidateClan == null ? "무소속" : DynastyReflection.GetName(candidateClan)));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("선택 개체를 마을 지도자로 임명", GUILayout.Height(32f)))
            {
                string message;
                if (TownLeadershipService.AppointLeader(city, _selectedCityCandidate, out message))
                {
                    _status = message;
                    _cityCacheDirty = true;
                }
                else _status = message;
            }
            if (GUILayout.Button("선택 개체를 지도자 후계자로 지정", GUILayout.Height(32f)))
            {
                string message;
                if (TownLeadershipService.DesignateSuccessor(city, _selectedCityCandidate, out message))
                {
                    _status = message;
                    _cityCacheDirty = true;
                }
                else _status = message;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.Label("계승 규칙: 지정 후계자가 유효한 상태에서 현재 지도자가 사망하면 자동 승계합니다. 지정 후계자가 없거나 부적격이면 게임 기본 처리에 맡깁니다.");
        }

        private void DrawHeirPageControls()
        {
            int pageCount = Math.Max(1, (_heirRows.Count + RowsPerPage - 1) / RowsPerPage);
            _heirPage = Mathf.Clamp(_heirPage, 0, pageCount - 1);
            GUILayout.BeginHorizontal();
            GUI.enabled = _heirPage > 0;
            if (GUILayout.Button("후계자 이전", GUILayout.Width(100f))) _heirPage--;
            GUI.enabled = true;
            GUILayout.Label("" + (_heirPage + 1) + " / " + pageCount + " 페이지  ·  후보 " + _heirRows.Count + "명");
            GUI.enabled = _heirPage + 1 < pageCount;
            if (GUILayout.Button("후계자 다음", GUILayout.Width(100f))) _heirPage++;
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private void DrawHeirEditor()
        {
            if (_kingdomsCache.Count == 0)
            {
                GUILayout.Label("현재 월드에서 왕국을 찾을 수 없습니다.");
                return;
            }
            _kingdomIndex = Mathf.Clamp(_kingdomIndex, 0, _kingdomsCache.Count - 1);
            object kingdom = _kingdomsCache[_kingdomIndex];

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ 이전 왕국", GUILayout.Width(110f)))
            {
                _kingdomIndex = (_kingdomIndex + _kingdomsCache.Count - 1) % _kingdomsCache.Count;
                _selectedHeir = null;
                _heirCacheDirty = true;
            }
            GUILayout.Label("왕국: " + DynastyReflection.GetName(kingdom) + "  (" + (_kingdomIndex + 1) + "/" + _kingdomsCache.Count + ")");
            if (GUILayout.Button("다음 왕국 ▶", GUILayout.Width(110f)))
            {
                _kingdomIndex = (_kingdomIndex + 1) % _kingdomsCache.Count;
                _selectedHeir = null;
                _heirCacheDirty = true;
            }
            GUILayout.EndHorizontal();

            GUILayout.Label("현재 왕: " + (_cachedKing == null ? "공석" : DynastyReflection.GetName(_cachedKing)));
            GUILayout.Label("왕족 가문: " + (_cachedRoyalClan == null ? "확인 불가" : DynastyReflection.GetName(_cachedRoyalClan)));
            GUILayout.Label("지정 후계자: " + (_cachedDesignatedHeir == null ? "미지정" : DynastyReflection.GetName(_cachedDesignatedHeir)));

            GUILayout.Space(4f);
            GUILayout.Label("후계자 후보 (왕족 가문 소속 · 생존 · 지성체 · 미성년자 가능)");
            DrawHeirPageControls();
            int heirStart = _heirPage * RowsPerPage;
            int heirEnd = Math.Min(_heirRows.Count, heirStart + RowsPerPage);
            for (int i = heirStart; i < heirEnd; i++)
            {
                ActorRow row = _heirRows[i];
                bool isSelected = ReferenceEquals(_selectedHeir, row.Actor);
                if (GUILayout.Button((isSelected ? "▶ " : "") + row.Label, GUILayout.Height(28f), GUILayout.ExpandWidth(true)))
                    _selectedHeir = row.Actor;
            }
            if (_heirRows.Count == 0) GUILayout.Label("지정 가능한 후계자가 없습니다.");

            GUILayout.Label("선택한 후보: " + (_selectedHeir == null ? "없음" : DynastyReflection.GetName(_selectedHeir)));
            GUILayout.BeginHorizontal();
            GUI.enabled = _selectedHeir != null;
            if (GUILayout.Button("선택한 개체를 후계자로 지정", GUILayout.Height(32f)))
            {
                string message;
                if (ClanSuccessionService.DesignateHeir(kingdom, _selectedHeir, out message))
                {
                    _status = message;
                    _heirCacheDirty = true;
                    KingdomMainInfoHook.NotifyKingdomDataChanged(kingdom);
                }
                else _status = message;
            }
            GUI.enabled = true;
            if (GUILayout.Button("수동 후계자 지정 해제", GUILayout.Height(32f)))
            {
                ClanSuccessionService.ClearDesignatedHeir(kingdom);
                _status = "수동 후계자 지정을 해제했습니다. 왕이 사망하면 왕족 가문의 생존 지성체 중 최연장자가 나이에 관계없이 계승합니다.";
                _heirCacheDirty = true;
                KingdomMainInfoHook.NotifyKingdomDataChanged(kingdom);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(5f);
            GUILayout.Label("자동 계승 규칙: 수동 후계자가 없거나 유효하지 않으면 왕족 가문의 생존 지성체 중 최연장자가 나이에 관계없이 왕위를 계승합니다.");
        }
    }
}
