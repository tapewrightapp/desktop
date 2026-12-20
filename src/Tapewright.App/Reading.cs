using CommunityToolkit.Mvvm.ComponentModel;

namespace Tapewright.App;

/// <summary>One measurement in the Diagnostics view.</summary>
public sealed partial class Reading(string name, string help) : ObservableObject
{
    public string Name { get; } = name;

    /// <summary>Gets a plain explanation, shown when pointing at the row.</summary>
    public string Help { get; } = help;

    [ObservableProperty]
    public partial string Value { get; set; } = "";

    [ObservableProperty]
    public partial bool NeedsAttention { get; set; }

    /// <summary>Shows a new value.</summary>
    public void Set(string value, bool attention = false) => (Value, NeedsAttention) = (value, attention);
}

/// <summary>Measurements that belong together.</summary>
public sealed record ReadingGroup(string Name, IReadOnlyList<Reading> Readings);
