using System.Text.Json;
using System.Text.Json.Serialization;
using MovingDay.Notes;

namespace MovingDay.Moving;

/// <summary>The old office in a folder: the old server's own list, the boxes of the export, and the answers that people have given so far.</summary>
public static partial class OldFolder
{
    const string List = "list.csv";
    const string Boxes = "*.dxl";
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
    }

    public static OldOffice Read(string folder)
    {
        using var list = File.OpenText(Path.Combine(folder, List));
        return new OldOffice(
            OldList.Read(list),
            [.. Directory.GetFiles(folder, Boxes).Order(StringComparer.Ordinal).Select(file => new Box(Path.GetFileName(file), () => File.OpenRead(file)))]);
    }

    public static void WriteAnswers(string folder, IEnumerable<Answer> answers)
    {
        using var file = File.Create(Path.Combine(folder, Answers));
        JsonSerializer.Serialize(file, [.. answers], AnswersJson.Default.AnswerArray);
    }

    public static IReadOnlyList<Answer> ReadAnswers(string folder)
    {
        if (!File.Exists(Path.Combine(folder, Answers))) return [];
        using var file = File.OpenRead(Path.Combine(folder, Answers));
        return JsonSerializer.Deserialize(file, AnswersJson.Default.AnswerArray) ?? [];
    }

    [JsonSerializable(typeof(Answer[]))]
    [JsonSourceGenerationOptions(WriteIndented = true)]
    sealed partial class AnswersJson : JsonSerializerContext;
}
