using Neo3dEngine;

namespace ManagementGrid.Content;

/// <summary>
/// Одна позиция управленческой решётки и всё, что о ней показывается: текст для панели
/// и параметры 3D-метафоры (свет, место руководителя, «климат» команды).
/// </summary>
public sealed class ManagementStyle
{
    /// <summary>Код на решётке: «забота о производстве.забота о людях», например «9.1».</summary>
    public required string Code { get; init; }
    public required int Production { get; init; }
    public required int People { get; init; }
    public required string Name { get; init; }
    /// <summary>Стиль по К. Левину: авторитарный / демократический / либеральный.</summary>
    public required string LewinStyle { get; init; }
    public required string Essence { get; init; }
    public required string LeaderPosition { get; init; }
    public required string Methods { get; init; }
    /// <summary>Ведущие методы коротко — для сводной таблицы.</summary>
    public required string MethodsShort { get; init; }
    public required string InfluenceForm { get; init; }
    public required string Reality { get; init; }
    public required string LightMetaphor { get; init; }
    public required string Outcome { get; init; }
    public required Color Color { get; init; }

    // ---- 3D-метафора ----
    /// <summary>Прожектор над группой: единоличная власть (0..1).</summary>
    public required float SpotLight { get; init; }
    /// <summary>Мягкий свет со всех сторон: участие каждого (0..1).</summary>
    public required float SoftLight { get; init; }
    /// <summary>Слабый свет сбоку: руководитель в стороне (0..1).</summary>
    public required float SideLight { get; init; }
    /// <summary>Где стоит руководитель относительно центра группы.</summary>
    public required Vector3 LeaderOffset { get; init; }
    /// <summary>Радиус круга сотрудников: плотная команда или разбрелись кто куда.</summary>
    public required float TeamRadius { get; init; }
    /// <summary>Свечение сотрудников = социально-психологический климат (0..1).</summary>
    public required float Climate { get; init; }
    /// <summary>Разброс позиций: 0 = строй (порядок), 1 = кто где.</summary>
    public required float Disorder { get; init; }
    public required ColorF SoftColor { get; init; }
}
