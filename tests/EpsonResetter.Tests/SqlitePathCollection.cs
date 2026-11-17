namespace EpsonResetter.Tests;

// SqliteDatabase.CurrentDatabasePath is a process-wide static; tests that redirect it
// to a temp file must not run in parallel.
[CollectionDefinition("SqlitePath")]
public sealed class SqlitePathCollection
{
}
