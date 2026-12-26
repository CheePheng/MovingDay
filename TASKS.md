# Tasks

What works, what was decided and why, and what is next. Newest decisions first.

## Works

- Nothing yet.

## Next

1. The old side: read an export in Notes's own XML format (DXL), and make one up for the invented office.
2. Convert, move, stop in the middle, carry on. Then the checker, and accidents for it to find.
3. The page.
4. SQL Server and Blob Storage, 40,000 records on GitHub, with movers killed at random.
5. Terraform, monitoring, and an alarm that is tested by breaking things.
6. The project's own numbers: DORA, and tests that came before their code.

## Decisions

- **The old ID stays the key.** A Notes document has a universal ID of 32 hexadecimal digits, which is exactly a `uniqueidentifier`. So
  every old link still leads to the right record, and no table has to translate.
- **The packing list comes from the old server's own list, not from the export.** An export can leave a document out without a word.
  Then it is missing from both sides of a comparison that starts with the export, and nobody notices.
- **One record is one transaction, files first.** A file is stored under the hash of its content, so storing it again changes nothing.
  Then the record, everything that belongs to it and the tick on the packing list are saved together, or not at all.
- **What can't be read isn't guessed.** "31.02.2001" or a fee of "free of charge" waits for a person, and their answer is kept beside
  the old words.
