using MovingDay.Homes;

namespace MovingDay.Tests.Homes;

public class MemoryHomeTests : HomeContract
{
    protected override Task<INewHome> EmptyAsync() => Task.FromResult<INewHome>(new MemoryHome());
}
