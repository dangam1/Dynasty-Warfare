using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace DynastyWarfare.Modules.Dynasty
{
    /// <summary>
    /// Small reflection adapter for the game objects. The adapter deliberately
    /// resolves members at runtime so that a minor game patch does not turn a
    /// missing non-critical member into a compile-time failure.
    /// </summary>
    internal static class DynastyReflection
    {
        private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static Type FindGameType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(fullName, false);
                if (type != null) return type;
            }
            return null;
        }

        internal static object GetWorld()
        {
            Type worldType = FindGameType("World");
            if (worldType == null) return null;

            MethodInfo getter = worldType.GetMethod("get_world", StaticFlags, null, Type.EmptyTypes, null);
            if (getter == null) return null;
            return SafeInvoke(getter, null, null);
        }

        internal static object GetMember(object target, string name)
        {
            if (target == null || string.IsNullOrEmpty(name)) return null;
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(name, InstanceFlags | BindingFlags.DeclaredOnly);
                if (field != null) return SafeGet(field, target);

                PropertyInfo property = type.GetProperty(name, InstanceFlags | BindingFlags.DeclaredOnly);
                if (property != null && property.GetIndexParameters().Length == 0)
                {
                    MethodInfo getter = property.GetGetMethod(true);
                    if (getter != null) return SafeInvoke(getter, target, null);
                }
                type = type.BaseType;
            }
            return null;
        }

        internal static object InvokeNoArgs(object target, string methodName)
        {
            if (target == null) return null;
            MethodInfo method = FindMethod(target.GetType(), methodName, delegate(ParameterInfo[] p) { return p.Length == 0; });
            return method == null ? null : SafeInvoke(method, target, null);
        }

        internal static object Invoke(object target, string methodName, params object[] args)
        {
            if (target == null) return null;
            int count = args == null ? 0 : args.Length;
            MethodInfo method = FindMethod(target.GetType(), methodName, delegate(ParameterInfo[] p)
            {
                if (p.Length != count) return false;
                for (int i = 0; i < p.Length; i++)
                {
                    if (args[i] == null)
                    {
                        if (p[i].ParameterType.IsValueType && Nullable.GetUnderlyingType(p[i].ParameterType) == null) return false;
                    }
                    else if (!p[i].ParameterType.IsAssignableFrom(args[i].GetType()))
                    {
                        return false;
                    }
                }
                return true;
            });
            return method == null ? null : SafeInvoke(method, target, args);
        }

        internal static MethodInfo FindMethod(Type type, string name, Predicate<ParameterInfo[]> predicate)
        {
            while (type != null)
            {
                MethodInfo[] methods = type.GetMethods(InstanceFlags | StaticFlags | BindingFlags.DeclaredOnly);
                for (int i = 0; i < methods.Length; i++)
                {
                    if (methods[i].Name == name && predicate(methods[i].GetParameters())) return methods[i];
                }
                type = type.BaseType;
            }
            return null;
        }

        internal static IEnumerable GetManagerItems(object manager)
        {
            if (manager == null) yield break;

            // Depending on the game build, a World manager can expose its data
            // directly as an enumerable or wrap it in a `list`/`units` member.
            // The old implementation only accepted manager.list, which made the
            // actor query silently return zero items on builds where World.units
            // is already the actor collection.
            List<object> direct = ToObjectList(manager);
            if (direct.Count > 0)
            {
                for (int i = 0; i < direct.Count; i++) yield return direct[i];
                yield break;
            }

            string[] memberNames = { "list", "actors", "units", "members", "all", "items", "values", "_actors", "_units", "allActors", "allUnits", "units_list" };
            for (int n = 0; n < memberNames.Length; n++)
            {
                object candidate = GetMember(manager, memberNames[n]);
                List<object> values = ToObjectList(candidate);
                if (values.Count == 0) continue;
                for (int i = 0; i < values.Count; i++) yield return values[i];
                yield break;
            }

            string[] methodNames = { "getAll", "getActors", "getUnits", "getList", "getAllActors", "getAllUnits", "get_units", "get_actors", "get_units_list" };
            for (int n = 0; n < methodNames.Length; n++)
            {
                object candidate = InvokeNoArgs(manager, methodNames[n]);
                List<object> values = ToObjectList(candidate);
                if (values.Count == 0) continue;
                for (int i = 0; i < values.Count; i++) yield return values[i];
                yield break;
            }
        }

        private static List<object> ToObjectList(object source)
        {
            List<object> result = new List<object>();
            if (source == null || source is string) return result;

            IDictionary dictionary = source as IDictionary;
            if (dictionary != null)
            {
                foreach (DictionaryEntry entry in dictionary)
                    if (entry.Value != null) result.Add(entry.Value);
                return result;
            }

            IEnumerable enumerable = source as IEnumerable;
            if (enumerable == null) return result;
            foreach (object item in enumerable)
            {
                if (item == null) continue;
                // Generic Dictionary enumeration yields KeyValuePair objects.
                // Prefer their Value so callers receive Actor/Clan instances.
                object value = GetMember(item, "Value");
                result.Add(value ?? item);
            }
            return result;
        }

        internal static List<object> GetClans()
        {
            object world = GetWorld();
            object manager = GetMember(world, "clans");
            return CopyItems(GetManagerItems(manager));
        }

        internal static List<object> GetKingdoms()
        {
            object world = GetWorld();
            object manager = GetMember(world, "kingdoms");
            return CopyItems(GetManagerItems(manager));
        }

        internal static List<object> GetCities()
        {
            object world = GetWorld();
            object manager = GetMember(world, "cities");
            return CopyItems(GetManagerItems(manager));
        }

        internal static List<object> GetActors()
        {
            object world = GetWorld();
            if (world == null) return new List<object>();

            string[] managerNames = { "units", "actors", "unitManager", "actorManager" };
            for (int i = 0; i < managerNames.Length; i++)
            {
                object manager = GetMember(world, managerNames[i]);
                List<object> items = CopyItems(GetManagerItems(manager));
                if (items.Count > 0) return Deduplicate(items);
            }

            string[] methodNames = { "getUnits", "getActors", "getAllUnits", "getAllActors", "get_units", "get_actors" };
            for (int i = 0; i < methodNames.Length; i++)
            {
                List<object> items = ToObjectList(InvokeNoArgs(world, methodNames[i]));
                if (items.Count > 0) return Deduplicate(items);
            }
            return new List<object>();
        }

        private static List<object> Deduplicate(List<object> items)
        {
            List<object> result = new List<object>();
            HashSet<long> ids = new HashSet<long>();
            HashSet<object> references = new HashSet<object>();
            for (int i = 0; i < items.Count; i++)
            {
                object item = items[i];
                if (item == null) continue;
                long id = GetId(item);
                if (id != 0L)
                {
                    if (ids.Add(id)) result.Add(item);
                }
                else if (references.Add(item)) result.Add(item);
            }
            return result;
        }

        private static List<object> CopyItems(IEnumerable items)
        {
            List<object> result = new List<object>();
            if (items == null) return result;
            foreach (object item in items) result.Add(item);
            return result;
        }

        internal static long GetId(object target)
        {
            object value = InvokeNoArgs(target, "getID");
            if (value == null) value = InvokeNoArgs(target, "get_id");
            try { return value == null ? 0L : Convert.ToInt64(value); }
            catch { return 0L; }
        }

        internal static string GetName(object target)
        {
            object value = InvokeNoArgs(target, "get_name");
            if (value == null) value = InvokeNoArgs(target, "getName");
            if (value == null) value = GetMember(target, "name");
            if (value == null) return target == null ? "(없음)" : target.ToString();
            return Convert.ToString(value);
        }

        internal static bool IsAlive(object actor)
        {
            object value = InvokeNoArgs(actor, "isAlive");
            if (value == null) value = InvokeNoArgs(actor, "is_alive");
            if (value != null)
            {
                try { return Convert.ToBoolean(value); }
                catch { }
            }

            // Some Actor variants expose death state instead of isAlive().
            value = InvokeNoArgs(actor, "hasDied");
            if (value == null) value = GetMember(actor, "dead");
            if (value != null)
            {
                try { return !Convert.ToBoolean(value); }
                catch { }
            }
            return false;
        }

        internal static bool HasDied(object actor)
        {
            object value = InvokeNoArgs(actor, "hasDied");
            return value != null && Convert.ToBoolean(value);
        }

        internal static bool IsAdult(object actor)
        {
            object value = InvokeNoArgs(actor, "isAdult");
            return value != null && Convert.ToBoolean(value);
        }

        internal static bool IsSapient(object actor)
        {
            object value = InvokeNoArgs(actor, "isSapient");
            return value != null && Convert.ToBoolean(value);
        }

        internal static int GetAge(object actor)
        {
            object value = InvokeNoArgs(actor, "getAge");
            try { return value == null ? 0 : Convert.ToInt32(value); }
            catch { return 0; }
        }

        internal static object GetClan(object actor)
        {
            if (actor == null) return null;
            object clan = GetMember(actor, "clan");
            if (clan == null) clan = InvokeNoArgs(actor, "getClan");
            if (clan == null) clan = InvokeNoArgs(actor, "get_clan");
            if (clan == null)
            {
                object data = GetMember(actor, "data");
                clan = GetMember(data, "clan");
                if (clan == null) clan = GetMember(data, "_clan");
            }
            return clan;
        }

        internal static bool SameObject(object left, object right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null) return false;
            long leftId = GetId(left);
            long rightId = GetId(right);
            return leftId != 0L && rightId != 0L && leftId == rightId &&
                   left.GetType() == right.GetType();
        }

        internal static string GetActorQueryDiagnostics(object selectedClan)
        {
            object world = GetWorld();
            object units = GetMember(world, "units");
            List<object> actors = GetActors();
            int sameClan = 0;
            int alive = 0;
            int clanReadable = 0;
            for (int i = 0; i < actors.Count; i++)
            {
                object actor = actors[i];
                object clan = GetClan(actor);
                if (clan != null) clanReadable++;
                if (IsAlive(actor)) alive++;
                if (SameObject(clan, selectedClan)) sameClan++;
            }
            return "월드=" + (world == null ? "null" : world.GetType().Name) +
                   ", units=" + (units == null ? "null" : units.GetType().Name) +
                   ", 전체 개체=" + actors.Count +
                   ", 생존=" + alive +
                   ", 클랜 읽기 성공=" + clanReadable +
                   ", 선택 가문 일치=" + sameClan;
        }

        internal static object GetKingdom(object actor)
        {
            if (actor == null) return null;
            object kingdom = GetMember(actor, "kingdom");
            if (kingdom != null) return kingdom;
            object city = GetCity(actor);
            return GetCityKingdom(city);
        }

        internal static object GetCity(object actor)
        {
            if (actor == null) return null;
            object city = GetMember(actor, "city");
            if (city == null) city = InvokeNoArgs(actor, "getCity");
            return city;
        }

        internal static object GetCityKingdom(object city)
        {
            if (city == null) return null;
            object kingdom = GetMember(city, "kingdom");
            if (kingdom == null) kingdom = InvokeNoArgs(city, "getKingdom");
            return kingdom;
        }

        /// <summary>
        /// Transfers an actor's residence to a city using the game's own
        /// Actor.joinCity(City) method. Actor.setCity(City) is a guarded fallback
        /// for builds where joinCity is unavailable. The method never writes
        /// ActorData.cityID directly, so the vanilla city bookkeeping remains
        /// responsible for membership, counters, kingdom affiliation and save data.
        /// </summary>
        internal static bool TryMoveActorToCity(object actor, object city, out string error)
        {
            error = null;
            if (actor == null || city == null)
            {
                error = "개체 또는 대상 마을을 찾을 수 없습니다.";
                return false;
            }

            object currentCity = GetCity(actor);
            if (SameObject(currentCity, city)) return true;

            string[] methodNames = { "joinCity", "setCity" };
            for (int i = 0; i < methodNames.Length; i++)
            {
                MethodInfo method = FindMethod(actor.GetType(), methodNames[i], delegate(ParameterInfo[] p)
                {
                    return p.Length == 1 && p[0].ParameterType.Name == "City" &&
                           p[0].ParameterType.IsInstanceOfType(city);
                });
                if (method == null) continue;

                try
                {
                    SafeInvoke(method, actor, new object[] { city });
                    object resultingCity = GetCity(actor);
                    if (SameObject(resultingCity, city))
                    {
                        UnityEngine.Debug.Log("[DynastyWarfare] Actor residence transferred via " + methodNames[i] +
                                  ": actor=" + GetId(actor) + ", city=" + GetId(city));
                        return true;
                    }

                    error = methodNames[i] + " 호출 후 Actor.city가 대상 마을로 바뀌지 않았습니다.";
                    UnityEngine.Debug.LogWarning("[DynastyWarfare] " + error + " actor=" + GetId(actor) +
                                     ", expectedCity=" + GetId(city) +
                                     ", actualCity=" + GetId(resultingCity));
                }
                catch (Exception ex)
                {
                    error = methodNames[i] + " 호출 실패: " + ex.GetBaseException().Message;
                    UnityEngine.Debug.LogWarning("[DynastyWarfare] " + error);
                }
            }

            if (string.IsNullOrEmpty(error)) error = "Actor.joinCity(City)와 Actor.setCity(City)를 찾지 못했습니다.";
            return false;
        }

        internal static object GetCityLeader(object city)
        {
            return GetMember(city, "leader");
        }

        internal static object GetKing(object kingdom)
        {
            return GetMember(kingdom, "king");
        }

        internal static object GetData(object metaObject)
        {
            return GetMember(metaObject, "data");
        }

        internal static object GetRoyalClan(object kingdom)
        {
            return InvokeNoArgs(kingdom, "getKingClan");
        }

        internal static object FindById(IEnumerable items, long id)
        {
            if (items == null || id == 0L) return null;
            foreach (object item in items)
            {
                if (GetId(item) == id) return item;
            }
            return null;
        }

        internal static bool TrySetLong(object data, string key, long value)
        {
            if (data == null || string.IsNullOrEmpty(key)) return false;

            // BaseSystemData.set(string, long) is the preferred route because
            // the game can apply its own custom-data bookkeeping.
            MethodInfo method = FindMethod(data.GetType(), "set", delegate(ParameterInfo[] p)
            {
                return p.Length == 2 && p[0].ParameterType == typeof(string) && p[1].ParameterType == typeof(long);
            });
            if (method != null)
            {
                try { SafeInvoke(method, data, new object[] { key, value }); }
                catch (Exception ex) { UnityEngine.Debug.LogWarning("[DynastyWarfare] BaseSystemData.set failed: " + ex.GetBaseException().Message); }
            }

            // Some WorldBox builds expose custom_data_long directly. Verify the
            // write and use the backing dictionary as a compatibility fallback.
            long roundTrip = GetLongFromMethod(data, key, long.MinValue);
            if (roundTrip == value) return true;

            IDictionary dictionary = null;
            try { dictionary = GetMember(data, "custom_data_long") as IDictionary; } catch { }
            if (dictionary != null)
            {
                try
                {
                    dictionary[key] = value;
                    object stored = dictionary[key];
                    return stored != null && Convert.ToInt64(stored) == value;
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning("[DynastyWarfare] custom_data_long fallback write failed: " + ex.GetBaseException().Message);
                }
            }
            return false;
        }

        internal static long GetLong(object data, string key, long fallback)
        {
            if (data == null || string.IsNullOrEmpty(key)) return fallback;

            // Read the backing dictionary first. This avoids relying on a
            // by-ref reflection invocation whose signature changed between
            // game builds, while preserving the game's public getter fallback.
            IDictionary dictionary = null;
            try { dictionary = GetMember(data, "custom_data_long") as IDictionary; } catch { }
            if (dictionary != null)
            {
                try
                {
                    if (dictionary.Contains(key) && dictionary[key] != null)
                        return Convert.ToInt64(dictionary[key]);
                }
                catch { }
            }

            return GetLongFromMethod(data, key, fallback);
        }

        private static long GetLongFromMethod(object data, string key, long fallback)
        {
            if (data == null) return fallback;
            MethodInfo method = FindMethod(data.GetType(), "get", delegate(ParameterInfo[] p)
            {
                return p.Length == 3 && p[0].ParameterType == typeof(string) && p[1].ParameterType.IsByRef &&
                       p[1].ParameterType.GetElementType() == typeof(long) && p[2].ParameterType == typeof(long);
            });
            if (method == null) return fallback;
            object[] args = new object[] { key, fallback, fallback };
            try
            {
                SafeInvoke(method, data, args);
                return Convert.ToInt64(args[1]);
            }
            catch { return fallback; }
        }

        internal static bool RemoveLong(object data, string key)
        {
            if (data == null || string.IsNullOrEmpty(key)) return false;
            bool removed = false;
            MethodInfo method = FindMethod(data.GetType(), "removeLong", delegate(ParameterInfo[] p)
            {
                return p.Length == 1 && p[0].ParameterType == typeof(string);
            });
            if (method != null)
            {
                try { SafeInvoke(method, data, new object[] { key }); removed = true; }
                catch (Exception ex) { UnityEngine.Debug.LogWarning("[DynastyWarfare] removeLong failed: " + ex.GetBaseException().Message); }
            }

            IDictionary dictionary = null;
            try { dictionary = GetMember(data, "custom_data_long") as IDictionary; } catch { }
            if (dictionary != null)
            {
                try
                {
                    if (dictionary.Contains(key))
                    {
                        dictionary.Remove(key);
                        removed = true;
                    }
                }
                catch { }
            }
            return removed;
        }

        internal static bool TrySetClan(object actor, object newClan, out string error)
        {
            error = null;
            if (actor == null) { error = "개체를 찾을 수 없습니다."; return false; }
            object oldClan = GetClan(actor);
            if (SameObject(oldClan, newClan)) { error = "이미 해당 가문에 소속되어 있습니다."; return false; }

            try
            {
                // Keep the old clan's chief record consistent before moving the actor.
                if (oldClan != null)
                {
                    MethodInfo forgetChief = FindMethod(oldClan.GetType(), "tryForgetChief", delegate(ParameterInfo[] p)
                    {
                        return p.Length == 1 && p[0].ParameterType.IsAssignableFrom(actor.GetType());
                    });
                    if (forgetChief != null) SafeInvoke(forgetChief, oldClan, new object[] { actor });
                }

                MethodInfo setClan = FindMethod(actor.GetType(), "setClan", delegate(ParameterInfo[] p)
                {
                    return p.Length == 1 && p[0].ParameterType.Name == "Clan" &&
                           (newClan == null || p[0].ParameterType.IsAssignableFrom(newClan.GetType()));
                });
                if (setClan == null) { error = "Actor.setClan(Clan) 메서드를 찾지 못했습니다."; return false; }
                SafeInvoke(setClan, actor, new object[] { newClan });

                object kingdom = GetKingdom(actor);
                if (kingdom != null && IsKing(actor)) InvokeNoArgs(kingdom, "trySetRoyalClan");
                return true;
            }
            catch (Exception ex)
            {
                error = "가문 이동 실패: " + ex.GetBaseException().Message;
                return false;
            }
        }

        internal static bool IsKing(object actor)
        {
            object value = InvokeNoArgs(actor, "isKing");
            return value != null && Convert.ToBoolean(value);
        }

        internal static void SetKing(object kingdom, object actor)
        {
            if (kingdom == null || actor == null) throw new ArgumentNullException();
            MethodInfo method = FindMethod(kingdom.GetType(), "setKing", delegate(ParameterInfo[] p)
            {
                return p.Length == 2 && p[0].ParameterType.IsAssignableFrom(actor.GetType()) && p[1].ParameterType == typeof(bool);
            });
            if (method == null) throw new MissingMethodException("Kingdom.setKing(Actor, bool)");
            SafeInvoke(method, kingdom, new object[] { actor, false });
        }

        internal static object SafeInvoke(MethodInfo method, object target, object[] args)
        {
            try { return method.Invoke(target, args); }
            catch (TargetInvocationException ex)
            {
                throw ex.InnerException ?? ex;
            }
        }

        private static object SafeGet(FieldInfo field, object target)
        {
            try { return field.GetValue(target); }
            catch { return null; }
        }
    }
}
