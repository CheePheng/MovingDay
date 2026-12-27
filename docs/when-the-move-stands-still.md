# When the move stands still

The alarm `MoveStandsStill` leads here. It rings when records still wait and none has moved for 20 seconds.

**Nothing is lost, and nothing is half done.** A record is saved with everything that belongs to it, or not at all. The movers keep asking
by themselves, with pauses of 15 seconds at most. Don't restart them, and don't delete anything.

1. **Read the cause in the alarm.**

   | It says | So look at |
   | --- | --- |
   | The new home doesn't answer to: `save`, `list`, `hold` or `packing list` | the database |
   | The new home doesn't answer to: `store` | the storage for the files |
   | No mover complains. Are they still running? | the movers |

2. **Read the reason in the log.** Every call without an answer is there with the words of the server: search for `LogLevel: Warning`. In the
   lab, `docker logs mover-1` shows the same.
3. **Get the server going again.** The movers notice it by themselves. If the movers are gone, start them again: they find out what is left.
4. **When everything has moved, let the checker look at all of it:** `movingday check <folder> <report>`. Only when it ends with 0 has
   nothing been lost.

## Other lines in the log

| It says | That means |
| --- | --- |
| `Refused: <record>, error 2628` | SQL Server doesn't take this record, here because a text is too long for its column. The record waits, and the others go on. Somebody has to look at it |
| `Damaged: <box>` | A part of the export can't be read to its end. What came before that has moved. Export this part again |
| `Missing: <record>` | The old server's list names this record, but it isn't in any part of the export |
| `Stopped by a …` | Something has gone wrong that nobody has thought of, and the program ends with 3. The log names the kind of error and its place, but not its words, because they might quote a record |

A `Login failed` that doesn't go away after a minute isn't an outage: somebody has changed the password or the rights.
