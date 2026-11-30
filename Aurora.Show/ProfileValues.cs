using System.Collections;
using System.Reflection;

namespace Aurora.Show;

/// <summary>
/// Value comparison for profile records. C# records compare their collection and dictionary members by
/// reference, so two profiles with identical settings — one from the catalog, one rebuilt by a Studio
/// control — are "different", and the Studio pickers and the director's look-change checks reported
/// changes that were not there. This compares what the profile <i>says</i>.
/// </summary>
/// <remarks>
/// Properties are walked by reflection, so a field added to any profile later is compared without anyone
/// remembering to extend a comparer. Rules: floating-point values match within 0.001 (a slider
/// round-trip is not a change); a null collection equals an empty one; lists compare in order;
/// dictionaries compare by key; everything else by <c>Equals</c> or, for nested records, property by property.
/// </remarks>
public static class ProfileValues
{
    private const double Tolerance = 1e-3;

    /// <summary>Deep value equality of two profile-shaped objects, names included.</summary>
    public static bool Equal(object? a, object? b) => Compare(a, b, ignoreIdentity: false);

    /// <summary>
    /// True when two profiles configure the same behaviour — equal in every setting, ignoring only the top-level
    /// <c>Name</c>, <c>DisplayName</c> and <c>Description</c>. What "this is that catalog profile" means.
    /// </summary>
    public static bool SameSettings<T>(T? a, T? b) where T : class => Compare(a, b, ignoreIdentity: true);

    // ── Dictionaries keyed by scope ────────────────────────────────────────

    /// <summary>
    /// A copy of <paramref name="map"/> with one entry set — or removed when <paramref name="value"/> is null —
    /// every other entry carried over untouched. Null when nothing is left. How a control that edits one scope of a
    /// scoped profile field (Spider movement, lens animation) writes it back without erasing the scopes it does not show.
    /// </summary>
    public static IReadOnlyDictionary<string, T>? WithEntry<T>(IReadOnlyDictionary<string, T>? map, string key, T? value) where T : class
    {
        var copy = map is null ? new Dictionary<string, T>() : new Dictionary<string, T>(map);
        if (value is null) copy.Remove(key); else copy[key] = value;
        return copy.Count == 0 ? null : copy;
    }

    // ── Implementation ─────────────────────────────────────────────────────

    private static bool Compare(object? a, object? b, bool ignoreIdentity)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return IsEmptyCollection(a ?? b);

        // Collections compare by content whatever concrete list or dictionary type built them.
        if (a is IEnumerable ca and not string && b is IEnumerable cb and not string)
            return IsDictionary(a.GetType()) && IsDictionary(b.GetType()) ? SameEntries(ca, cb)
                 : IsDictionary(a.GetType()) || IsDictionary(b.GetType()) ? false
                 : SameSequence(ca, cb);

        var type = a.GetType();
        if (type != b.GetType()) return false;

        switch (a)
        {
            case float fa:  return Math.Abs(fa - (float)b) <= Tolerance;
            case double da: return Math.Abs(da - (double)b) <= Tolerance;
            case string:    return a.Equals(b);
        }

        if (type.IsPrimitive || type.IsEnum) return a.Equals(b);

        if (type.IsValueType) return a.Equals(b);

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0) continue;
            if (ignoreIdentity && property.Name is "Name" or "DisplayName" or "Description") continue;
            if (!Compare(property.GetValue(a), property.GetValue(b), ignoreIdentity: false)) return false;
        }
        return true;
    }

    private static bool IsEmptyCollection(object? value)
        => value is IEnumerable e and not string && !e.GetEnumerator().MoveNext();

    private static bool IsDictionary(Type type)
        => type.GetInterfaces().Append(type).Any(i =>
            i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>));

    private static bool SameSequence(IEnumerable a, IEnumerable b)
    {
        var x = a.Cast<object?>().ToList();
        var y = b.Cast<object?>().ToList();
        return x.Count == y.Count && x.Zip(y).All(p => Compare(p.First, p.Second, ignoreIdentity: false));
    }

    private static bool SameEntries(IEnumerable a, IEnumerable b)
    {
        var x = Entries(a);
        var y = Entries(b);
        return x.Count == y.Count && x.All(kv => y.TryGetValue(kv.Key, out var other) && Compare(kv.Value, other, ignoreIdentity: false));
    }

    private static Dictionary<object, object?> Entries(IEnumerable dictionary)
    {
        var result = new Dictionary<object, object?>();
        foreach (var entry in dictionary)
        {
            var t = entry!.GetType();
            result[t.GetProperty("Key")!.GetValue(entry)!] = t.GetProperty("Value")!.GetValue(entry);
        }
        return result;
    }
}
