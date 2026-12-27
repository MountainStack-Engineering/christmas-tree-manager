using System.Globalization;
using ChristmasTreeManager.Data.Application;

namespace ChristmasTreeManager.Services;

// Display groups only. A shared free-text name must never change ownership or mail delivery.
internal sealed record TaskPersonFilter(string Key, string Label, HashSet<Guid> TaskIds)
{
    private static string Normalize(string name) => name.Trim().ToLowerInvariant()
        .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");

    private static string DisplayName(string email)
    {
        var parts = email.Split('@')[0].Split('.');
        if (parts.Length < 2 || parts.Any(part => part.Length == 0 || !part.All(c => char.IsLetter(c) || c == '-')))
            return email;
        return CultureInfo.GetCultureInfo("de-DE").TextInfo.ToTitleCase(string.Join(" ", parts).ToLowerInvariant());
    }

    internal static List<TaskPersonFilter> Create(TaskList list)
    {
        var groups = new Dictionary<string, TaskPersonFilter>();
        var aliases = new Dictionary<string, string?>();
        void Alias(string name, string key)
        {
            var alias = Normalize(name);
            if (!aliases.TryAdd(alias, key) && aliases[alias] != key) aliases[alias] = null;
        }

        var accounts = list.Items.Where(t => t.AssigneeId != null).GroupBy(t => t.AssigneeId!)
            .Select(g => (Id: g.Key, Address: list.Responsible(g.First()), Tasks: g.Select(t => t.Id).ToHashSet()))
            .GroupBy(a => DisplayName(a.Address), StringComparer.OrdinalIgnoreCase);
        foreach (var sameName in accounts)
        foreach (var account in sameName)
        {
            var key = "id:" + account.Id;
            var name = sameName.Key;
            var label = TaskRecipient.IsDirect(account.Id) || sameName.Count() > 1 ? account.Address : name;
            groups[key] = new(key, label, account.Tasks);
            if (!account.Address.Contains('@')) continue;
            Alias(account.Address, key);
            Alias(name, key);
            if (name != account.Address) Alias(name.Split(' ')[^1], key);
        }

        foreach (var item in list.Items.Where(t => t.AssigneeId == null))
        {
            var names = item.Owner.Split(['/', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var name in names.DefaultIfEmpty(""))
            {
                var normalized = Normalize(name);
                var key = aliases.GetValueOrDefault(normalized) ?? "text:" + normalized;
                var label = normalized switch { "" => "Nicht zugewiesen", "alle" => "Team „Alle“", _ => name };
                if (!groups.TryGetValue(key, out var group))
                    groups[key] = group = new(key, label, []);
                group.TaskIds.Add(item.Id);
            }
        }
        return groups.Values.OrderBy(g => g.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
