using System.Text.Json;
using System.Text.Json.Serialization;
using MovingDay.Notes;

namespace MovingDay.Moving;

/// <summary>The old office as files: the old server's own list, the boxes of the export, and the answers that people have given so far.</summary>
public static partial class OldFolder
{
    const string List = "list.csv";
    const string BoxesEndWith = ".dxl";
    const string Answers = "answers.json";

    public static void Write(string folder, OldOffice office)
    {
        Directory.CreateDirectory(folder);
        using (var list = File.CreateText(Path.Combine(folder, List))) OldList.Write(office.List, list);
        foreach (var box in office.Boxes)
        {
            using var export = box.Open();
            using var file = File.Create(Path.Combine(folder, box.Name));
            export.CopyTo(file);
        }

        if (office.Answers.Count == 0) return;
        using var answers = File.Create(Path.Combine(folder, Answers));
        JsonSerializer.Serialize(answers, [.. office.Answers], AnswersJson.Default.AnswerArray);
    }

    public static OldOffice Read(string folder) => Read([.. Directory.GetFiles(folder).Select(file => Path.GetFileName(file))], name => File.OpenRead(Path.Combine(folder, name)));

    /// <summary>Reads the files from anywhere else.</summary>
    public static OldOffice Read(IReadOnlyList<string> names, Func<string, Stream> open)
    {
        using var list = new StreamReader(open(List));
        return new OldOffice(
            OldList.Read(list),
            [.. names.Where(name => name.EndsWith(BoxesEndWith, StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(name => new Box(name, () => open(name)))])
        {
            Answers = names.Contains(Answers) ? ReadAnswers(open) : [],
        };
    }

    static Answer[] ReadAnswers(Func<string, Stream> open)
    {
        using var file = open(Answers);
        return JsonSerializer.Deserialize(file, AnswersJson.Default.AnswerArray) ?? [];
    }

    [JsonSerializable(typeof(Answer[]))]
    [JsonSourceGenerationOptions(WriteIndented = true)]
    sealed partial class AnswersJson : JsonSerializerContext;
}
