namespace ManagementGrid.Content;

/// <summary>Ситуация симулятора: что случилось, три варианта действий и разбор.</summary>
public sealed class Situation
{
    public required string Text { get; init; }
    public required SituationOption[] Options { get; init; }
    public required string Comment { get; init; }
}
