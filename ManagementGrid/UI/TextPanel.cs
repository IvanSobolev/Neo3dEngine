using System.Text;
using Neo3dEngine;

namespace ManagementGrid.UI;

/// <summary>
/// Пишет текст в прямоугольник экрана через <see cref="UIManager"/>: строки, абзацы с переносом,
/// пункты списка и таблицы. Всё, что не помещается по высоте, просто отбрасывается.
/// </summary>
public sealed class TextPanel(UIManager ui, int left, int top, int width, int bottom)
{
    private const string Separator = " │ ";

    public int Left { get; } = left;
    public int Width { get; } = Math.Max(width, 8);
    /// <summary>Первая строка ниже панели.</summary>
    public int Bottom { get; } = bottom;
    public int Y { get; set; } = top;
    public bool Full => Y >= Bottom;

    public void Gap(int lines = 1) => Y += lines;

    public void Line(string text, Color color, int indent = 0)
    {
        if (Full) return;
        Put(text, Left + indent, Y, Width - indent, color);
        Y++;
    }

    public void Paragraph(string text, Color color, int indent = 0)
    {
        foreach (string line in Wrap(text, Width - indent)) Line(line, color, indent);
    }

    /// <summary>Пункт списка с висячим отступом.</summary>
    public void Bullet(string text, Color bulletColor, Color color, string bullet = "•")
    {
        bool first = true;
        foreach (string line in Wrap(text, Width - 2))
        {
            if (Full) return;
            if (first) Put(bullet, Left, Y, 1, bulletColor);
            Put(line, Left + 2, Y, Width - 2, color);
            Y++;
            first = false;
        }
    }

    /// <summary>Подпись «Название — текст»: название цветом акцента, текст обычным.</summary>
    public void Term(string term, string text, Color termColor, Color color)
    {
        string full = $"{term} — {text}";
        bool first = true;
        foreach (string line in Wrap(full, Width))
        {
            if (Full) return;
            if (first && line.StartsWith(term, StringComparison.Ordinal))
            {
                Put(term, Left, Y, Width, termColor);
                Put(line[term.Length..], Left + term.Length, Y, Width - term.Length, color);
            }
            else
            {
                Put(line, Left, Y, Width, color);
            }
            Y++;
            first = false;
        }
    }

    public void Rule(Color color) => Line(new string('─', Width), color);

    /// <summary>
    /// Таблица: ширины колонок пропорциональны <paramref name="weights"/>. Ячейка — набор абзацев;
    /// абзац, начинающийся с «• », переносится с висячим отступом.
    /// </summary>
    public void Table(string[] headers, Color[] headerColors, float[] weights,
        IReadOnlyList<string[][]> rows, IReadOnlyList<Color[]> rowColors, Color ruleColor)
    {
        int columns = headers.Length;
        int[] widths = ColumnWidths(weights, Width - Separator.Length * (columns - 1));

        DrawRow(headers.Select(h => new[] { h }).ToArray(), widths, headerColors, ruleColor);
        Line(RuleLine(widths, '┼'), ruleColor);

        for (int r = 0; r < rows.Count && !Full; r++)
        {
            if (r > 0) Line(RuleLine(widths, '┼').Replace('─', '╌'), ruleColor);
            DrawRow(rows[r], widths, rowColors[r], ruleColor);
        }
    }

    private void DrawRow(string[][] cells, int[] widths, Color[] colors, Color ruleColor)
    {
        var lines = new List<string>[cells.Length];
        int height = 0;
        for (int c = 0; c < cells.Length; c++)
        {
            lines[c] = cells[c].SelectMany(p => WrapParagraph(p, widths[c])).ToList();
            height = Math.Max(height, lines[c].Count);
        }

        for (int row = 0; row < height && !Full; row++)
        {
            int x = Left;
            for (int c = 0; c < cells.Length; c++)
            {
                if (row < lines[c].Count) Put(lines[c][row], x, Y, widths[c], colors[c]);
                x += widths[c];
                if (c < cells.Length - 1)
                {
                    Put(Separator, x, Y, Separator.Length, ruleColor);
                    x += Separator.Length;
                }
            }
            Y++;
        }
    }

    private static string RuleLine(int[] widths, char cross)
        => string.Join($"─{cross}─", widths.Select(w => new string('─', w)));

    private static int[] ColumnWidths(float[] weights, int available)
    {
        float sum = weights.Sum();
        int[] widths = weights.Select(w => Math.Max((int)(available * w / sum), 4)).ToArray();
        widths[^1] += Math.Max(available - widths.Sum(), 0); // остаток — последней колонке
        return widths;
    }

    private void Put(string text, int x, int y, int maxWidth, Color color)
    {
        if (maxWidth <= 0 || text.Length == 0) return;
        ui.AddText(text.Length > maxWidth ? text[..maxWidth] : text, new Vector2Int(x, y), color);
    }

    private static IEnumerable<string> WrapParagraph(string paragraph, int width)
    {
        if (paragraph.Length == 0)
        {
            yield return ""; // пустой абзац — пустая строка-разделитель
            yield break;
        }
        if (!paragraph.StartsWith("• ", StringComparison.Ordinal))
        {
            foreach (string line in Wrap(paragraph, width)) yield return line;
            yield break;
        }
        bool first = true;
        foreach (string line in Wrap(paragraph[2..], width - 2))
        {
            yield return (first ? "• " : "  ") + line;
            first = false;
        }
    }

    /// <summary>Перенос по словам; слишком длинное слово режется.</summary>
    public static IEnumerable<string> Wrap(string text, int width)
    {
        width = Math.Max(width, 4);
        var line = new StringBuilder();
        foreach (string raw in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string word = raw;
            if (line.Length > 0 && line.Length + 1 + word.Length > width)
            {
                yield return line.ToString();
                line.Clear();
            }
            while (word.Length > width)
            {
                if (line.Length > 0) { yield return line.ToString(); line.Clear(); }
                yield return word[..(width - 1)] + "-"; // перенос с дефисом
                word = word[(width - 1)..];
            }
            if (line.Length > 0) line.Append(' ');
            line.Append(word);
        }
        if (line.Length > 0) yield return line.ToString();
    }
}
