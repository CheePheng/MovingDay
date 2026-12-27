# Tasks

What works, what was decided and why, and what is next. Newest decisions first.

## Works

- The mover, the checker, 22 kinds of accidents, and the page that lets visitors try all of it.
- The new home in SQL Server and Blob Storage, and the program for the server with its metrics and logs.
- The lab: Terraform sets up the servers, scripts kill movers and the database, Prometheus rings, Elasticsearch keeps the story.
- The setup for Azure: tested, never applied.
- The history: a replay of every test and its code, and DORA's five numbers.
- The workflow: every push to `main` that passes goes online by itself. The first one did on 27 December 2026, on the seventh try. What the
  tries before it found is in the decisions below.

## Next

Nothing is planned. A real move would also need new homes for the old forms, for the mails that the old system sent by itself, and for the
rights of each group.

## Decisions

- **Two reviews found 16 things.** After the first release, one of them read the code with fresh eyes, and the other one compared every
  sentence on the page with what the code and the run really show. The next six entries come from that.
- **What is in the export but not on the list has to arrive, too.** A record that somebody wrote after the list was made could get lost on
  its way, and the checker said that all was well. Now everything has to arrive that is on the list or in the export.
- **Nothing is left out without a word.** A ticked box, a hidden paragraph, or a second field with the same name: nobody had read them, so
  nobody missed them. Now both sides keep them or ask about them. Only the fields that Notes keeps for itself (`$…`) stay behind.
- **An answer belongs to the words that it was given for.** If somebody in the office changes the old record afterwards, the question comes
  back. And the checker compares each decision with the answers themselves, not with what the mover has made of them.
- **One bad record doesn't stop the move.** If SQL Server refuses a record, it waits with the number of the error, and the others go on.
  Before, every mover that came to it stopped there.
- **The alarm doesn't give up.** When all movers were gone, it went out after 15 minutes, although everything still waited. And while a new
  list was on its way, nobody knew about the records on it. In Azure the alarm comes with a second `apply`, because Azure takes it only when
  there are logs.
- **A repair counts against the release before it.** At the end of the move in the browser, the first release counted 117 files. Only 116 had
  arrived, because nobody could open the last one any more. The visit after that release had noticed nothing. So a commit that starts with
  `Fix:` makes the release before it a failed one, and by that rule the first one is.
- **What has moved is passed over.** The alarm asked the right question by now (see "The alarm asks the list"), but one Saturday it rang again,
  and it was right. A mover that started again unpacked every finished box and read the whole packing list before each one. Near the end it
  was often killed before it got to the last records. [Four Saturdays][before] on GitHub, watched every second, took 150 to 380 seconds, and
  the move stood still for up to 16 of them. (GitHub shows that run as cancelled, because the rest of it wasn't needed.) Now a mover looks
  at the ID of a document before it unpacks it, and reads the list again only after a box in which it had work. [Four more][after] took 190
  to 290 seconds, and the move never stood still for longer than six.
- **The page is visited twice.** Once on GitHub's computer before it goes online, once on the live address afterwards. Only the second visit
  counts as a release, because only that one sees what visitors see. The first visit found a bug on its first day: the page left out the
  last drawing when changes came quickly.
- **Results are only ever added.** The branch `proof` holds one line for each replayed commit and one for each release. If the server
  doesn't answer, the script stops instead of starting a new, empty history.
- **A replay doesn't ask what is known about packages today.** A weakness found next year says nothing about whether a test was red on its
  day. A package that can't be downloaded isn't "red" either: it stops the replay.
- **The checker needs the list, too.** The accident "nobody chose between two versions" went unnoticed: neither of the two documents knows
  of the other, only the old server's list does. The tool that hides accidents found this, not a person.
- **Terraform is asked twice.** When the servers of the lab are up, it has to find nothing left to change. On the first day it sometimes did:
  Grafana got its two data sources at the same moment, made the first one its default, and now and then that was the wrong one.
- **The alarm asks the list, not the movers.** The first version looked at what the movers had counted themselves. On the first Saturday on
  GitHub they were killed every few seconds, their counts died with them, and the alarm rang while 40,000 records were moving. Now every
  mover passes on what the database says at that moment, so it doesn't matter which one Prometheus finds alive. On the next Sunday the
  database went off three seconds after a new list, before Prometheus had come by, and nobody heard an alarm. So a mover also tells what
  it has seen itself, and the one that knows of the most waiting records counts.
- **The alarm watches the result, not the servers.** It rings when records wait and none moves, whatever the reason is, and its text names
  the call that gets no answer. An alarm for every server would ring at night for things that nobody has to do anything about.
- **The movers go on by themselves.** After an outage nobody has to start anything. The pauses grow to 15 seconds at most.
- **Log lines name records and never quote them.** The log goes to another server, and more people can read it. Not even an error quotes one:
  if something goes wrong that nobody has thought of, the log gets the kind of error and its place, but not its words.
- **The old ID stays the key.** A Notes document has a universal ID of 32 hexadecimal digits, which is exactly a `uniqueidentifier`. So
  links between these records still work, and no table has to translate.
- **The packing list comes from the old server's own list, not from the export.** An export can leave a document out without a word.
  Then it is missing from both sides of a comparison that starts with the export, and nobody notices.
- **One record is one transaction, files first.** A file is stored under the hash of its content, so storing it again changes nothing.
  Then the record, everything that belongs to it and the tick on the packing list are saved together, or not at all.
- **What can't be read isn't guessed.** "31.02.2001" or a fee of "free of charge" waits for a person, and their answer is kept beside
  the old words.

[before]: https://github.com/CheePheng/MovingDay/actions/runs/52083461930
[after]: https://github.com/CheePheng/MovingDay/actions/runs/52084984244
