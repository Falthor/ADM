using System.Text.Json.Serialization;

namespace Adm.Core.Models;

/// <summary>One connection made by the user.</summary>
public sealed class HistoryItem
{
    public Guid EntryId { get; set; }

    /// <summary>Entry name at the time, kept if the entry is deleted later.</summary>
    public string Name { get; set; } = string.Empty;

    public string Account { get; set; } = string.Empty;

    public DateTimeOffset Started { get; set; }

    /// <summary>Null while the session is open (or if ADM was closed abruptly).</summary>
    public DateTimeOffset? Ended { get; set; }

    [JsonIgnore]
    public TimeSpan? Duration => Ended is { } end ? end - Started : null;
}
