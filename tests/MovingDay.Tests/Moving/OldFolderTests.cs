using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Office;

namespace MovingDay.Tests.Moving;

public sealed class OldFolderTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("movingday-").FullName;

    static CancellationToken Stop => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public async Task What_the_old_server_hands_over_fits_into_a_folder()
    {
        var office = InventedOffice.Small();
        OldFolder.Write(folder, office.Export(recordsInABox: 100));
        OldFolder.WriteAnswers(folder, office.Answers);

        var old = OldFolder.Read(folder);
        var answers = OldFolder.ReadAnswers(folder);

        Assert.Equal(office.Export().List, old.List);
        Assert.Equal(["records-01.dxl", "records-02.dxl", "records-03.dxl", "records-04.dxl"], old.Boxes.Select(box => box.Name));
        Assert.Equal(office.Answers, answers);
        Assert.True((await new Mover(new MemoryHome(), new Patience(), answers).MoveAsync(old, workers: 2, Stop)).IsComplete);
    }

    [Fact]
    public void Before_anybody_has_answered_there_are_no_answers()
    {
        OldFolder.Write(folder, InventedOffice.Small().Export());

        Assert.Empty(OldFolder.ReadAnswers(folder));
    }

    [Fact]
    public void Without_the_list_of_the_old_server_nothing_moves()
    {
        OldFolder.Write(folder, InventedOffice.Small().Export());
        File.Delete(Path.Combine(folder, "list.csv"));

        // Nobody would notice what the export has left out.
        Assert.Throws<FileNotFoundException>(() => OldFolder.Read(folder));
    }
}
