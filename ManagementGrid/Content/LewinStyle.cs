using Neo3dEngine;

namespace ManagementGrid.Content;

/// <summary>Стиль управления по К. Левину и его место на решётке.</summary>
public sealed class LewinStyle
{
    public required string Name { get; init; }
    public required Color Color { get; init; }
    public required string[] Traits { get; init; }
    public required string LeaderPosition { get; init; }
    public required string Methods { get; init; }
    public required string GridPlace { get; init; }
    /// <summary>Позиция решётки (индекс в <see cref="StyleCatalog.All"/>), куда в 3D переходит команда.</summary>
    public required int GridStyleIndex { get; init; }
    /// <summary>Подсветка клеток решётки (0..1), в порядке <see cref="StyleCatalog.All"/>.</summary>
    public required float[] GridWeights { get; init; }
}
