using LogicMCP.Language;
namespace LogicMCP.Commands;

// Opaque handles contain no source or client-controlled offsets. Each cursor
// keeps the original network alive even if its validation ID becomes idle.
internal sealed class Handles<T>(bool sliding) where T : class
{
    sealed record Item(string Owner, T Value, DateTime Expires, long Weight);
    readonly Dictionary<string, Item> items = [];
    readonly Lock sync = new();

    void Expire()
    {
        foreach (var pair in items)
            if (pair.Value.Expires <= DateTime.UtcNow) items.Remove(pair.Key);
    }
    public string Add(string owner, T value, long weight)
    {
        lock (sync)
        {
            Expire();
            if (items.Count >= 512 || items.Values.Sum(x => x.Weight) + weight > 268435456)
                throw new LimitException("memory");
            string id = Guid.NewGuid().ToString("N");
            items[id] = new(owner, value, DateTime.UtcNow.AddMinutes(30), weight);
            return id;
        }
    }
    public T? Get(string owner, string id)
    {
        lock (sync)
        {
            Expire();
            if (!items.TryGetValue(id, out var item) || item.Owner != owner) return null;
            if (sliding) items[id] = item with { Expires = DateTime.UtcNow.AddMinutes(30) };
            return item.Value;
        }
    }
}
