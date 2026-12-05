using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace SportInformationSystem.Models;

public sealed record SportDeletion(int Id, string Name, SportDeletionCounts Counts);

public sealed record SportDeletionCounts
{
    [BindRequired] public int Disciplines { get; set; }
    [BindRequired] public int Results { get; set; }
    [BindRequired] public int Records { get; set; }
    [BindRequired] public int TeamLinks { get; set; }
}
