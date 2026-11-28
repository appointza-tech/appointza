using Npgsql;

var sqlPath = args.ElementAtOrDefault(0)
    ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "ai_assistant.sql"));
var cs = args.ElementAtOrDefault(1)
    ?? Environment.GetEnvironmentVariable("APPOINTZA_PG")
    ?? throw new InvalidOperationException("Pass connection string as arg 2 or set APPOINTZA_PG.");

if (!File.Exists(sqlPath))
    throw new FileNotFoundException("SQL file not found", sqlPath);

var sql = await File.ReadAllTextAsync(sqlPath);
await using var conn = new NpgsqlConnection(cs);
await conn.OpenAsync();
await using var cmd = new NpgsqlCommand(sql, conn) { CommandTimeout = 180 };
await cmd.ExecuteNonQueryAsync();
Console.WriteLine("AI assistant migration applied successfully.");
