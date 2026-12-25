using ManagementGrid.Content;
using ManagementGrid.UI;
using Neo3dEngine;

namespace ManagementGrid.Scenes;

/// <summary>Панель справа, подписи в 3D и нижняя строка подсказок.</summary>
public partial class GridScene
{
    private static readonly Color ProductionColor = new(255, 140, 50);
    private static readonly Color PeopleColor = new(60, 210, 255);
    private static readonly Color Dim = new(95, 95, 110);
    private static readonly Color RuleColor = new(60, 60, 75);
    private static readonly Color Accent = new(255, 225, 120);

    private int _screenWidth, _screenHeight, _panelLeft;

    private void ReadScreenSize()
    {
        try { (_screenWidth, _screenHeight) = (Console.WindowWidth, Console.WindowHeight); }
        catch (IOException) { (_screenWidth, _screenHeight) = (0, 0); }

        // Страницам с таблицами нужна широкая панель.
        (float share, int min, int max) = _page switch
        {
            ScenePage.Style => (0.4f, 34, 70),
            ScenePage.Simulator => (0.45f, 40, 90),
            _ => (0.66f, 60, 170),
        };
        int panelWidth = Math.Clamp((int)(_screenWidth * share), min, Math.Max(min, _screenWidth - 20));
        panelWidth = Math.Min(panelWidth, max);
        _panelLeft = _showPanel ? Math.Max(_screenWidth - panelWidth, 0) : _screenWidth;
    }

    private void DrawUi()
    {
        UI.Clear();
        if (_screenWidth < 20 || _screenHeight < 10) return;

        DrawWorldLabels();
        DrawBottomBar();
        if (!_showPanel) return;

        int width = _screenWidth - _panelLeft;
        string blank = new(' ', width);
        for (int row = 0; row < _screenHeight; row++)
        {
            UI.AddText(blank, new Vector2Int(_panelLeft, row), Color.Black);
            UI.AddText("│", new Vector2Int(_panelLeft, row), RuleColor);
        }

        var panel = new TextPanel(UI, _panelLeft + 2, 1, width - 4, _screenHeight - 1);
        switch (_page)
        {
            case ScenePage.Style: DrawStylePage(panel); break;
            case ScenePage.Overview: DrawOverviewPage(panel); break;
            case ScenePage.Methods: DrawMethodsPage(panel); break;
            case ScenePage.Lewin: DrawLewinPage(panel); break;
            case ScenePage.Simulator: DrawSimulatorPage(panel); break;
        }
    }

    // ================= Страницы =================

    private void DrawStylePage(TextPanel p)
    {
        var s = Current;
        p.Line("УПРАВЛЕНЧЕСКАЯ РЕШЁТКА", Color.White);
        p.Line("Р. Блейк и Дж. Моутон, 1964", Color.DarkGray);
        p.Gap();
        p.Line($"[{s.Code}] {s.Name.ToUpperInvariant()}", s.Color);
        p.Line($"Стиль по Левину: {s.LewinStyle}", Color.Gray);
        p.Gap();
        p.Line(Bar("Производство", s.Production), ProductionColor);
        p.Line(Bar("Люди        ", s.People), PeopleColor);

        Section(p, "Суть", s.Essence, s.Color);
        Section(p, "Позиция руководителя", s.LeaderPosition, s.Color);
        Section(p, "Методы управления", s.Methods, s.Color);
        Section(p, "Форма воздействия", s.InfluenceForm, s.Color);
        Section(p, "В жизни", s.Reality, s.Color);
        Section(p, "Свет в сцене", s.LightMetaphor, s.Color);
        Section(p, "Итог", s.Outcome, s.Color);
    }

    private void DrawOverviewPage(TextPanel p)
    {
        p.Line("СВОДНАЯ СХЕМА: МЕТОДЫ → СТИЛЬ → РЕШЁТКА", Color.White);
        p.Gap();
        p.Paragraph(Definitions.Grid, Color.Gray);
        p.Gap();
        p.Paragraph(Definitions.Chain, Accent);
        p.Gap();

        var rows = _styles.Select(s => new[]
        {
            new[] { $"{s.Code}", s.Name },
            new[] { s.LewinStyle },
            new[] { s.MethodsShort },
            new[] { s.InfluenceForm },
            new[] { s.Reality },
            new[] { s.Outcome },
        }).ToList();
        var colors = _styles.Select(s => new[] { s.Color, Color.White, Color.White, Color.Gray, Color.Gray, Color.White }).ToList();
        p.Table(["Позиция", "Стиль по Левину", "Ведущие методы", "Форма воздействия", "Где встречается", "Итог"],
            [Accent, Accent, Accent, Accent, Accent, Accent], [1.6f, 1.7f, 2.4f, 1.6f, 2.4f, 1.8f],
            rows, colors, RuleColor);

        p.Gap();
        p.Paragraph(Definitions.ExtraStyles, Color.Gray);
        p.Gap();
        p.Term("Вывод", Definitions.Conclusion, Accent, Color.White);
    }

    private void DrawMethodsPage(TextPanel p)
    {
        var selected = _methods[_methodIndex];
        p.Line("МЕТОДЫ УПРАВЛЕНИЯ", Color.White);
        p.Gap();
        p.Paragraph(Definitions.Method, Color.Gray);
        p.Gap();
        p.Line("Признаки методов:", Accent);
        foreach (var (name, meaning) in Definitions.MethodTraits) p.Term("• " + name, meaning, Color.White, Color.Gray);
        p.Gap();

        var headers = _methods.Select(m => m.Name).ToArray();
        var headerColors = _methods.Select(m => m == selected ? m.Color : Dim).ToArray();
        var cells = _methods.Select(m => m.Items.Select(i => "• " + i).ToArray()).ToArray();
        var cellColors = _methods.Select(m => m == selected ? Color.White : Dim).ToArray();
        p.Table(headers, headerColors, [1f, 1f, 1f], [cells], [cellColors], RuleColor);
        p.Gap();

        p.Line($"▶ {selected.Name.ToUpperInvariant()}", selected.Color);
        p.Paragraph(selected.Essence, Color.White);
        p.Gap();
        p.Line(selected.ExtraTitle + ":", selected.Color);
        foreach (string extra in selected.Extra) p.Bullet(extra, selected.Color, Color.White);
        p.Gap();
        p.Line("Где эти методы ведущие (подсветка на решётке):", selected.Color);
        for (int i = 0; i < _styles.Length; i++)
        {
            var s = _styles[i];
            p.Line($"{s.Code}  {WeightBar(selected.Dominance[i], 10)}  {s.Name}", selected.Dominance[i] >= 0.4f ? s.Color : Dim);
        }
        p.Gap();
        p.Line("[M] следующая группа методов", Color.DarkGray);
    }

    private void DrawLewinPage(TextPanel p)
    {
        var selected = _lewin[_lewinIndex];
        p.Line("СТИЛИ УПРАВЛЕНИЯ (К. Левин)", Color.White);
        p.Gap();
        p.Paragraph(Definitions.Style, Color.Gray);
        p.Gap();

        var headers = _lewin.Select(l => l.Name).ToArray();
        var headerColors = _lewin.Select(l => l == selected ? l.Color : Dim).ToArray();
        var cells = _lewin.Select(l => l.Traits.Select(t => "• " + t)
            .Append("")
            .Append($"Руководитель: {l.LeaderPosition.ToLowerInvariant()}")
            .Append($"Методы: {l.Methods}")
            .Append($"На решётке: {l.GridPlace}")
            .ToArray()).ToArray();
        var cellColors = _lewin.Select(l => l == selected ? Color.White : Dim).ToArray();
        p.Table(headers, headerColors, [1f, 1f, 1f], [cells], [cellColors], RuleColor);
        p.Gap();

        p.Line($"▶ НА СЦЕНЕ: {selected.Name.ToUpperInvariant()}", selected.Color);
        p.Paragraph($"Руководитель (золотой шар) — {selected.LeaderPosition.ToLowerInvariant()}. " +
                    $"Подсвечены клетки решётки, которые соответствуют стилю: {selected.GridPlace}.", Color.White);
        p.Gap();
        p.Term("На практике", Definitions.Practice, Accent, Color.White);
        p.Gap();
        p.Paragraph("Решётка уточняет стили Левина: вместо одной шкалы «власть ↔ свобода» — две независимые шкалы, " +
                    "забота о производстве и забота о людях.", Color.Gray);
        p.Gap();
        p.Line("[L] следующий стиль", Color.DarkGray);
    }

    private void DrawSimulatorPage(TextPanel p)
    {
        var sim = _simulator;
        p.Line("СИМУЛЯТОР РУКОВОДИТЕЛЯ", Color.White);
        p.Line(sim.Finished ? "Итог" : $"Ситуация {sim.Index + 1} из {sim.Count}", Color.DarkGray);
        p.Gap();

        var (production, people) = sim.Point;
        var nearest = NearestStyle(production, people);
        p.Line($"Производство {WeightBar(production / 9f, 9)} {production:0.0}", ProductionColor);
        p.Line($"Люди         {WeightBar(people / 9f, 9)} {people:0.0}", PeopleColor);
        p.Paragraph($"Ближе всего: [{nearest.Code}] {nearest.Name} — {nearest.LewinStyle.ToLowerInvariant()}", nearest.Color);
        p.Gap();

        if (sim.Current is { } situation)
        {
            p.Paragraph(situation.Text, Accent);
            p.Gap();
            int choice = sim.Choice;
            for (int i = 0; i < situation.Options.Length; i++)
            {
                var option = situation.Options[i];
                bool chosen = choice == i;
                Color text = choice < 0 || chosen ? Color.White : Dim;
                p.Bullet(option.Text + (chosen ? "  ◄ твой выбор" : ""), choice < 0 || chosen ? Accent : Dim, text, $"{(char)('A' + i)}");
                p.Line("  " + Tags(option), choice < 0 || chosen ? TagColor(option) : Dim);
            }
            p.Gap();
            if (choice < 0)
            {
                p.Line("[A] [B] [C] — выбери действие", Color.DarkGray);
            }
            else
            {
                p.Term("Разбор", situation.Comment, Accent, Color.White);
                p.Gap();
                p.Line(sim.Index + 1 < sim.Count ? "[Enter] следующая ситуация" : "[Enter] итог", Color.DarkGray);
            }
            return;
        }

        int[] counts = new int[_methods.Length];
        int none = 0;
        foreach (var (_, option) in sim.Answers)
        {
            if (option.Groups.Length == 0) none++;
            foreach (int g in option.Groups) counts[g]++;
        }
        p.Line("Какие методы ты выбирал:", Accent);
        for (int g = 0; g < _methods.Length; g++)
            p.Line($"{WeightBar(counts[g] / (float)sim.Count, sim.Count)}  {_methods[g].Name}", _methods[g].Color);
        p.Line($"{WeightBar(none / (float)sim.Count, sim.Count)}  почти без воздействия", Color.Gray);
        p.Gap();
        p.Line("Твои решения:", Accent);
        int n = 1;
        foreach (var (_, option) in sim.Answers) p.Bullet(option.Text, TagColor(option), Color.White, $"{n++}");
        p.Gap();
        p.Term("Вывод", "стиль руководителя — это методы, которые он выбирает. Хороший руководитель меняет стиль по ситуации: " +
                        "в аварии оправдан приказ, в творческой задаче — участие команды. " + Definitions.Practice, Accent, Color.White);
        p.Gap();
        p.Line("[R] пройти заново", Color.DarkGray);
    }

    private string Tags(SituationOption option) => option.Groups.Length == 0
        ? "почти без воздействия"
        : "методы: " + string.Join(" + ", option.Groups.Select(g => _methods[g].ShortName.ToLowerInvariant()));

    private Color TagColor(SituationOption option) => option.Groups.Length == 0 ? Color.Gray : _methods[option.Groups[0]].Color;

    private static void Section(TextPanel p, string title, string body, Color color)
    {
        if (p.Y >= p.Bottom - 1) return;
        p.Gap();
        p.Line(title, color);
        p.Paragraph(body, Color.White);
    }

    private static string Bar(string label, int value)
        => $"{label} {new string('■', value)}{new string('·', 9 - value)} {value}/9";

    private static string WeightBar(float weight, int length)
    {
        int filled = Math.Clamp((int)MathF.Round(weight * length), 0, length);
        return new string('■', filled) + new string('·', length - filled);
    }

    // ================= Подписи в 3D и нижняя строка =================

    private void Label(Vector3 world, string text, Color color)
    {
        if (!Project(world, out int x, out int y)) return;
        x -= text.Length / 2;
        if (x < 0 || x + text.Length > _panelLeft || y >= _screenHeight - 2) return;
        UI.AddText(text, new Vector2Int(x, y), color);
    }

    private void DrawWorldLabels()
    {
        for (int i = 1; i <= 9; i++)
        {
            Label(new Vector3(-0.85f, 0f, i - 0.5f), i.ToString(), ProductionColor);
            Label(new Vector3(i - 0.5f, 0f, -0.85f), i.ToString(), PeopleColor);
        }
        AxisTitle(new Vector3(-1.9f, 0f, 0.5f), new Vector3(-1.9f, 0f, 8.5f), "ЗАБОТА О ПРОИЗВОДСТВЕ", ProductionColor);
        AxisTitle(new Vector3(0.5f, 0f, -1.9f), new Vector3(8.5f, 0f, -1.9f), "ЗАБОТА О ЛЮДЯХ", PeopleColor);

        float[]? weights = CellWeights();
        var target = Target().Style;
        for (int i = 0; i < _styles.Length; i++)
        {
            var style = _styles[i];
            Vector3 cell = CellCenter(style);
            if (weights is not null)
            {
                Label(cell + new Vector3(0f, 0.05f, 0f), $"{style.Code} {WeightBar(weights[i], 5)}", weights[i] >= 0.4f ? style.Color : Dim);
            }
            else
            {
                bool active = style == target && _page != ScenePage.Simulator;
                Label(cell + new Vector3(0f, active ? 1.9f : 0.05f, 0f), active ? $"[{style.Code}]" : style.Code, active ? Color.White : style.Color);
            }
        }

        if (_page == ScenePage.Simulator)
        {
            var (production, people) = _simulator.Point;
            Label(_focus + new Vector3(0f, 1.6f, 0f), $"● ТЫ ({production:0.0}; {people:0.0})", Color.White);
        }
    }

    /// <summary>Подпись оси посередине, стрелка — в ту сторону, куда ось растёт на экране при текущем повороте камеры.</summary>
    private void AxisTitle(Vector3 from, Vector3 to, string text, Color color)
    {
        Vector3 middle = (from + to) * 0.5f;
        if (!ProjectUnclipped(from, out int x1, out int y1) | !ProjectUnclipped(to, out int x2, out int y2))
        {
            Label(middle, text, color);
            return;
        }
        float dx = x2 - x1;
        float dy = (y2 - y1) / ConsoleScreen.CharacterAspect; // клетка консоли выше, чем шире
        string title = MathF.Abs(dx) >= MathF.Abs(dy)
            ? (dx > 0 ? text + " →" : "← " + text)
            : (dy < 0 ? "↑ " + text : "↓ " + text);
        Label(middle, title, color);
    }

    private void DrawBottomBar()
    {
        int y = _screenHeight - 2;
        UI.AddText(new string(' ', _panelLeft), new Vector2Int(0, y), Color.Black);
        UI.AddText(new string(' ', _panelLeft), new Vector2Int(0, y + 1), Color.Black);

        int x = 1;
        for (int i = 0; i < _styles.Length; i++)
        {
            var s = _styles[i];
            bool active = _page == ScenePage.Style && i == _styleIndex;
            string item = active ? $"[{i + 1}] {s.Code} {s.Name}" : $" {i + 1}  {s.Code} ";
            Put(item, ref x, y, active ? s.Color : Color.DarkGray);
        }

        x = 1;
        (string Text, bool Active)[] keys =
        [
            ("[1-5] стиль", _page == ScenePage.Style),
            ("[0] схема", _page == ScenePage.Overview),
            ("[M] методы", _page == ScenePage.Methods),
            ("[L] стили Левина", _page == ScenePage.Lewin),
            ("[S] симулятор", _page == ScenePage.Simulator),
            (_tour ? "[Tab] ТУР ВКЛ" : "[Tab] тур", _tour),
            ("[V] общий вид", _cameraOverview),
            ("[←→↑↓] камера", false),
            ("[H] панель", false),
            ("[Esc] выход", false),
        ];
        foreach (var (text, active) in keys) Put(text, ref x, y + 1, active ? Color.White : Color.Gray);
    }

    private void Put(string text, ref int x, int y, Color color)
    {
        if (x + text.Length > _panelLeft) return;
        UI.AddText(text, new Vector2Int(x, y), color);
        x += text.Length + 2;
    }
}
