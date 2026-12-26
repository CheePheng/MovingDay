using System.Text;

namespace MovingDay.Checking;

/// <summary>
/// A formatted text as one line, so that two of them can be compared: <c>¶Cost: {s: RM 300} RM 450</c>. Both sides are written with this,
/// but each is read by its own code.
/// </summary>
sealed class Flat
{
    readonly StringBuilder line = new();
    string styles = "";

    /// <summary>The start of a paragraph, a row, a cell, or a line break.</summary>
    public void Mark(string mark)
    {
        Close();
        line.Append(mark);
    }

    public void Text(string text, IEnumerable<string> styles)
    {
        if (text.Length == 0) return;
        var now = string.Join(',', styles.Distinct().Order(StringComparer.Ordinal));
        if (now != this.styles)
        {
            Close();
            if (now.Length > 0) line.Append('{').Append(now).Append(": ");
            this.styles = now;
        }

        line.Append(text);
    }

    public override string ToString()
    {
        Close();
        return line.ToString();
    }

    void Close()
    {
        if (styles.Length > 0) line.Append('}');
        styles = "";
    }
}
