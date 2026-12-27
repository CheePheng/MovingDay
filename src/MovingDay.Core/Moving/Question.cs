namespace MovingDay.Moving;

/// <summary>Why a record has to wait for a person.</summary>
public enum Why
{
    UnclearDate,
    UnclearAmount,
    UnclearYesNo,
    MoreThanOneValue,
    TwoVersions,
    CutInTheOldDatabase,
    UnreadableFile,
    UnknownContent,
    UnknownForm,

    /// <summary>The new home doesn't take the record. Here it is the developer who has to do something.</summary>
    Refused,
}

/// <summary>Something in an old document that can't be moved without guessing.</summary>
/// <param name="Record">The record that the answer has to name.</param>
/// <param name="OldText">What the old document says.</param>
public sealed record Question(Guid Record, string Field, string OldText, Why Why);

/// <param name="OldText">The words in the old record that the answer is about. If other words stand there by now, it is no answer any more.</param>
/// <param name="Text">
/// The right value, or nothing to leave the field empty. For two versions: the ID of the one that counts. For an unknown form: the
/// name of a known one. For everything else, any text means “go on without it”.
/// </param>
public sealed record Answer(Guid Record, string Field, string OldText, string Text, string By, DateTimeOffset At);
