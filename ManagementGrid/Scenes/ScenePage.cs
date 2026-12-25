namespace ManagementGrid.Scenes;

/// <summary>Что показывает панель справа.</summary>
public enum ScenePage
{
    /// <summary>Одна позиция решётки (клавиши 1–5).</summary>
    Style,
    /// <summary>Сводная схема-таблица: методы → стиль → решётка (0).</summary>
    Overview,
    /// <summary>Три группы методов управления (M).</summary>
    Methods,
    /// <summary>Три стиля по Левину (L).</summary>
    Lewin,
    /// <summary>Симулятор руководителя (S).</summary>
    Simulator,
}
