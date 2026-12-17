using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Data.Sqlite;

namespace TateActivationManager.Core.Data;

public sealed class SqliteConnectionFactory
{
    public string DatabasePath { get; }
    private readonly string _connectionString;

    public SqliteConnectionFactory(string? databasePath = null)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appDir = Path.Combine(localAppData, "TATE", "DeveloperActivationManager");
            Directory.CreateDirectory(appDir);
            DatabasePath = Path.Combine(appDir, "tate_activation.db");
        }
        else
        {
            var fullPath = Path.GetFullPath(databasePath);
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
            DatabasePath = fullPath;
        }

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            ForeignKeys = true
        };
        _connectionString = builder.ToString();
    }

    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var pragmaCmd = connection.CreateCommand();
        pragmaCmd.CommandText = """
            PRAGMA foreign_keys = ON;
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = FULL;
            PRAGMA busy_timeout = 5000;
            """;
        pragmaCmd.ExecuteNonQuery();

        return connection;
    }
}

public sealed class DatabaseMigrator
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public DatabaseMigrator(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public void Migrate()
    {
        using var connection = _connectionFactory.OpenConnection();
        using var ensureCmd = connection.CreateCommand();
        ensureCmd.CommandText = """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version INTEGER PRIMARY KEY,
                name TEXT NOT NULL,
                applied_at_utc TEXT NOT NULL
            );
            """;
        ensureCmd.ExecuteNonQuery();

        var appliedVersions = new HashSet<int>();
        using (var selectCmd = connection.CreateCommand())
        {
            selectCmd.CommandText = "SELECT version FROM schema_migrations;";
            using var reader = selectCmd.ExecuteReader();
            while (reader.Read())
            {
                appliedVersions.Add(reader.GetInt32(0));
            }
        }

        var migrations = LoadEmbeddedMigrations();
        foreach (var migration in migrations.OrderBy(m => m.Version))
        {
            if (appliedVersions.Contains(migration.Version))
            {
                continue;
            }

            using var tx = connection.BeginTransaction();
            using (var execCmd = connection.CreateCommand())
            {
                execCmd.Transaction = tx;
                execCmd.CommandText = migration.Sql;
                execCmd.ExecuteNonQuery();
            }

            using (var recordCmd = connection.CreateCommand())
            {
                recordCmd.Transaction = tx;
                recordCmd.CommandText = """
                    INSERT INTO schema_migrations (version, name, applied_at_utc)
                    VALUES ($version, $name, $appliedAt);
                    """;
                recordCmd.Parameters.AddWithValue("$version", migration.Version);
                recordCmd.Parameters.AddWithValue("$name", migration.Name);
                recordCmd.Parameters.AddWithValue("$appliedAt", DateTimeOffset.UtcNow.ToString("O"));
                recordCmd.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    private static List<(int Version, string Name, string Sql)> LoadEmbeddedMigrations()
    {
        var assembly = Assembly.GetExecutingAssembly();
        const string prefix = "TateActivationManager.Core.Data.Migrations.";
        var results = new List<(int Version, string Name, string Sql)>();

        foreach (var resourceName in assembly.GetManifestResourceNames()
                     .Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.Ordinal))
                     .OrderBy(n => n, StringComparer.Ordinal))
        {
            var shortName = resourceName[prefix.Length..];
            var underscoreIdx = shortName.IndexOf('_');
            if (underscoreIdx <= 0 || !int.TryParse(shortName[..underscoreIdx], out var version))
            {
                throw new InvalidOperationException($"Invalid migration filename: {shortName}");
            }

            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Unable to open migration resource: {resourceName}");
            using var reader = new StreamReader(stream);
            var sql = reader.ReadToEnd();
            results.Add((version, shortName, sql));
        }

        return results;
    }
}
