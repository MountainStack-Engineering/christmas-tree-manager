using System.Globalization;

namespace ChristmasTreeManager.Controllers;

/// <summary>Listenoptionen nur für freigegebene skalare Felder, unabhängig von der späteren Feldauswahl.</summary>
internal sealed class IdentityListQuery<T>
{
    private readonly List<(Func<T, IComparable?> Key, bool Descending)> _order = [];
    private int _skip;
    private int? _top;

    public static bool IsListOption(string name) => name is "$orderby" or "$skip" or "$top";

    public static IdentityListQuery<T>? Parse(IQueryCollection query, IReadOnlyDictionary<string, Func<T, IComparable?>> fields)
    {
        var result = new IdentityListQuery<T>();
        foreach (var (name, values) in query)
        {
            if (!IsListOption(name)) continue;
            if (values.Count != 1) return null;
            if (name == "$orderby")
            {
                foreach (var term in values.ToString().Split(','))
                {
                    var parts = term.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length is < 1 or > 2 || !fields.TryGetValue(parts[0], out var key)) return null;
                    if (parts.Length == 2 && parts[1] is not ("asc" or "desc")) return null;
                    result._order.Add((key, parts.Length == 2 && parts[1] == "desc"));
                }
            }
            else
            {
                if (!int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var count)) return null;
                if (name == "$skip") result._skip = count;
                else result._top = count;
            }
        }

        // Stabile Seiten auch bei gleichen Sortierwerten.
        if (result._order.Count > 0 || result._skip > 0 || result._top.HasValue)
            result._order.Add((fields["Id"], false));
        return result;
    }

    public IEnumerable<T> Apply(IEnumerable<T> rows)
    {
        IOrderedEnumerable<T>? ordered = null;
        foreach (var (key, descending) in _order)
        {
            ordered = ordered is null
                ? descending ? rows.OrderByDescending(key) : rows.OrderBy(key)
                : descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key);
        }
        var page = (ordered ?? rows).Skip(_skip);
        return _top.HasValue ? page.Take(_top.Value) : page;
    }
}
