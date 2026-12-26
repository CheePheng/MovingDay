using MovingDay.Homes;

namespace MovingDay.Tests.Homes;

public class MemoryHomeTests : HomeContract
{
    protected override Task<INewHome> EmptyAsync() => Task.FromResult<INewHome>(new MemoryHome());

    protected override IVandal Vandal(INewHome home) => (MemoryHome)home;
}
