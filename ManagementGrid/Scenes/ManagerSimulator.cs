using ManagementGrid.Content;

namespace ManagementGrid.Scenes;

/// <summary>
/// Симулятор руководителя: ситуации по очереди, в каждой выбирается один из трёх вариантов.
/// Точка на решётке — среднее позиций выбранных вариантов.
/// </summary>
public sealed class ManagerSimulator
{
    private readonly Situation[] _situations = SituationCatalog.All;
    private readonly List<int> _answers = [];

    public int Count => _situations.Length;
    /// <summary>Номер текущей ситуации (0..Count); Count — все пройдены.</summary>
    public int Index { get; private set; }
    public bool Finished => Index >= Count;
    public Situation? Current => Finished ? null : _situations[Index];
    /// <summary>Выбранный в текущей ситуации вариант или -1.</summary>
    public int Choice => _answers.Count > Index ? _answers[Index] : -1;

    public IEnumerable<(Situation Situation, SituationOption Option)> Answers
        => _answers.Select((choice, i) => (_situations[i], _situations[i].Options[choice]));

    /// <summary>Текущая точка (забота о производстве, забота о людях); до первого ответа — 5.5.</summary>
    public (float Production, float People) Point
    {
        get
        {
            if (_answers.Count == 0) return (5f, 5f);
            float production = 0f, people = 0f;
            foreach (var (_, option) in Answers)
            {
                production += option.Production;
                people += option.People;
            }
            return (production / _answers.Count, people / _answers.Count);
        }
    }

    public void Choose(int option)
    {
        if (Finished || Choice >= 0 || option < 0 || option >= _situations[Index].Options.Length) return;
        _answers.Add(option);
    }

    public void Next()
    {
        if (!Finished && Choice >= 0) Index++;
    }

    public void Restart()
    {
        _answers.Clear();
        Index = 0;
    }
}
