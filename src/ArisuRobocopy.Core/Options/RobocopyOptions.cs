using System.Text.Json.Serialization;

namespace ArisuRobocopy.Core.Options;

/// <summary>
/// 已启用参数的集合。标量参数存于 <see cref="Values"/>（开关的值为空串），列表参数存于 <see cref="Lists"/>。
/// 设置互斥组内的参数会自动清除同组其他参数。
/// </summary>
public sealed class RobocopyOptions
{
    public event EventHandler? Changed;

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public SortedDictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public SortedDictionary<string, List<string>> Lists { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsSet(string key) =>
        Values.ContainsKey(key) || (Lists.TryGetValue(key, out var l) && l.Count > 0);

    public string? Get(string key) => Values.GetValueOrDefault(key);

    public IReadOnlyList<string> GetList(string key) =>
        Lists.TryGetValue(key, out var l) ? l : [];

    /// <summary>启用开关或设置值；对列表参数请用 <see cref="SetList"/>。</summary>
    public void Set(string key, string value = "")
    {
        var def = OptionCatalog.Get(key);
        if (def.Kind == OptionKind.List)
        {
            throw new InvalidOperationException($"{key} 是列表参数，请使用 SetList。");
        }

        ClearGroupPeers(def);
        Values[def.Key] = value;
        OnChanged();
    }

    public void SetList(string key, IEnumerable<string> items)
    {
        var def = OptionCatalog.Get(key);
        var list = items.Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0)
        {
            Lists.Remove(def.Key);
        }
        else
        {
            Lists[def.Key] = list;
        }

        OnChanged();
    }

    public void Unset(string key)
    {
        var removed = Values.Remove(key) | Lists.Remove(key);
        if (removed)
        {
            OnChanged();
        }
    }

    public void Clear()
    {
        Values.Clear();
        Lists.Clear();
        OnChanged();
    }

    public RobocopyOptions Clone()
    {
        var c = new RobocopyOptions();
        foreach (var (k, v) in Values)
        {
            c.Values[k] = v;
        }

        foreach (var (k, v) in Lists)
        {
            c.Lists[k] = [.. v];
        }

        return c;
    }

    /// <summary>用另一组参数整体替换当前内容（保留事件订阅者）。</summary>
    public void ReplaceWith(RobocopyOptions other)
    {
        Values.Clear();
        Lists.Clear();
        foreach (var (k, v) in other.Values)
        {
            Values[k] = v;
        }

        foreach (var (k, v) in other.Lists)
        {
            Lists[k] = [.. v];
        }

        OnChanged();
    }

    /// <summary>当前启用的参数键，按目录表顺序。</summary>
    public IEnumerable<string> EnabledKeys() =>
        Values.Keys.Concat(Lists.Where(p => p.Value.Count > 0).Select(p => p.Key))
            .OrderBy(OptionCatalog.IndexOf);

    private void ClearGroupPeers(OptionDef def)
    {
        if (def.ExclusiveGroup is null)
        {
            return;
        }

        foreach (var peer in OptionCatalog.GroupMembers(def.ExclusiveGroup))
        {
            if (!string.Equals(peer.Key, def.Key, StringComparison.OrdinalIgnoreCase))
            {
                Values.Remove(peer.Key);
            }
        }
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
