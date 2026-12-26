namespace MovingDay.Moving;

/// <summary>
/// The name of a person or a role. Notes writes the same person as <c>CN=Rosa Lindqvist/OU=Harbour/O=PortOtter</c> or, shorter, as
/// <c>Rosa Lindqvist/Harbour/PortOtter</c>, and doesn't care about capital letters.
/// </summary>
public sealed class PersonName : IEquatable<PersonName>
{
    /// <summary>The long form, the same for every way to write the name.</summary>
    public string Full { get; }

    /// <summary>What people read.</summary>
    public string Shown { get; }

    /// <summary>A name in square brackets stands for everybody who has that role.</summary>
    public bool IsRole { get; }

    PersonName(string full, string shown, bool isRole) => (Full, Shown, IsRole) = (full, shown, isRole);

    public static PersonName Of(string text)
    {
        var name = text.Trim();
        if (name.StartsWith('[')) return new PersonName(name, name.Trim('[', ']'), true);
        var parts = name.Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            var equals = parts[i].IndexOf('=', StringComparison.Ordinal);
            var label = i == 0 ? "CN" : i == parts.Length - 1 ? "O" : "OU";
            parts[i] = equals < 0 ? $"{label}={parts[i]}" : parts[i][..equals].ToUpperInvariant() + parts[i][equals..];
        }

        return new PersonName(string.Join('/', parts), parts[0][3..], false);
    }

    public bool Equals(PersonName? other) => other is not null && Full.Equals(other.Full, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as PersonName);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Full);

    public override string ToString() => Shown;
}
