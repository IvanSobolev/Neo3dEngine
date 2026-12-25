namespace ManagementGrid.Content;

/// <summary>Вариант действия в ситуации: какими методами и куда он сдвигает точку на решётке.</summary>
public sealed class SituationOption
{
    public required string Text { get; init; }
    /// <summary>Индексы групп в <see cref="MethodCatalog.All"/>; пусто — почти без воздействия.</summary>
    public required int[] Groups { get; init; }
    public required float Production { get; init; }
    public required float People { get; init; }
}
