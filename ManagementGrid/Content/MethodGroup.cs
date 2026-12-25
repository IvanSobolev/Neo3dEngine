using Neo3dEngine;

namespace ManagementGrid.Content;

/// <summary>Группа методов управления: что в неё входит и в каких позициях решётки она ведущая.</summary>
public sealed class MethodGroup
{
    public required string Name { get; init; }
    public required string ShortName { get; init; }
    public required Color Color { get; init; }
    public required string Essence { get; init; }
    public required string[] Items { get; init; }
    public required string ExtraTitle { get; init; }
    public required string[] Extra { get; init; }
    /// <summary>Насколько группа ведущая в каждой позиции (0..1), в порядке <see cref="StyleCatalog.All"/>.</summary>
    public required float[] Dominance { get; init; }
}
