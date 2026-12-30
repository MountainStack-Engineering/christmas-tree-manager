using ChristmasTreeManager.Data.Application;

namespace ChristmasTreeManager.Services;

// Only the open list is folded. Each occurrence keeps its own ID, notes and reminder.
internal sealed record TaskSchedule(List<CampaignTask> Rows, Dictionary<Guid, int> Following)
{
    internal static TaskSchedule Create(List<CampaignTask> items, bool compact)
    {
        if (!compact) return new(items, []);
        var following = new Dictionary<Guid, int>();
        var hidden = new HashSet<Guid>();
        var groups = items.Where(t => t.CompletedUtc == null)
            .Select(t => (Task: t, Local: CampaignBoard.Local(t.DueUtc)))
            .GroupBy(x => (x.Task.Year, x.Task.Title, x.Task.AssigneeId, x.Task.Owner, x.Local.TimeOfDay));
        foreach (var group in groups)
        {
            // Two tasks at the same time are ambiguous. Leave both visible.
            Guid? first = null;
            DateTime? previous = null;
            foreach (var day in group.GroupBy(x => x.Local.Date).OrderBy(g => g.Key))
            {
                if (day.Count() != 1)
                {
                    first = null;
                    continue;
                }
                var id = day.Single().Task.Id;
                if (first is Guid start && previous == day.Key.AddDays(-1))
                {
                    following[start] = following.GetValueOrDefault(start) + 1;
                    hidden.Add(id);
                }
                else first = id;
                previous = day.Key;
            }
        }
        return new(items.Where(t => !hidden.Contains(t.Id)).ToList(), following);
    }
}
