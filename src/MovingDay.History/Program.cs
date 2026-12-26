using MovingDay.History;

// Both commands read git's log: git log --reverse --format=%H%x09%cI%x09%s | history plan replay.txt 10
switch (args)
{
    case ["plan", var replay, var jobs]:
        Console.WriteLine(Diary.Plan(Replay.Todo(Diary.Commits(Console.In), Diary.Results(Open(replay))), int.Parse(jobs)));
        return 0;

    case ["report", var replay, var deployments]:
        Console.WriteLine(Diary.Report(Diary.Commits(Console.In), Diary.Results(Open(replay)), Diary.Deployments(Open(deployments))));
        return 0;

    default:
        Console.Error.WriteLine("git log --reverse --format=%H%x09%cI%x09%s | history plan <replay.txt> <jobs> | history report <replay.txt> <deployments.txt>");
        return 2;
}

// Before the first replay and the first deployment there is no file yet.
static TextReader Open(string path) => File.Exists(path) ? new StreamReader(path) : TextReader.Null;
