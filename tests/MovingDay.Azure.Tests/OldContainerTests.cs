using MovingDay.Homes;
using MovingDay.Moving;
using MovingDay.Office;

namespace MovingDay.Azure.Tests;

public sealed class OldContainerTests
{
    static readonly string? Files = Environment.GetEnvironmentVariable("MOVINGDAY_FILES");

    static CancellationToken Stop => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_export_can_lie_in_a_container_instead_of_a_folder()
    {
        Assert.SkipWhen(Files is null, "Needs MOVINGDAY_FILES");
        var office = InventedOffice.Small();
        var folder = Directory.CreateTempSubdirectory("movingday-").FullName;
        OldFolder.Write(folder, office.Export(recordsInABox: 100));
        OldFolder.WriteAnswers(folder, office.Answers);
        var container = StorageAccount.Container(Files, $"test{Guid.NewGuid():N}");
        await OldContainer.UploadAsync(folder, container, Stop);
        Directory.Delete(folder, recursive: true);

        var (old, answers) = OldContainer.Read(container);

        Assert.Equal(office.Export().List, old.List);
        Assert.Equal(["records-01.dxl", "records-02.dxl", "records-03.dxl", "records-04.dxl"], old.Boxes.Select(box => box.Name));
        Assert.Equal(office.Answers, answers);
        Assert.True((await new Mover(new MemoryHome(), new Patience(), answers).MoveAsync(old, workers: 2, Stop)).IsComplete);
        await container.DeleteAsync(cancellationToken: Stop);
    }

    [Fact]
    public void Whoever_has_only_the_address_of_the_account_signs_in_without_a_password()
    {
        var container = StorageAccount.Container("https://portotter.blob.core.windows.net", "files");

        Assert.Equal("https://portotter.blob.core.windows.net/files", $"{container.Uri}");
        Assert.False(container.CanGenerateSasUri); // it could, if it had a key
    }
}
