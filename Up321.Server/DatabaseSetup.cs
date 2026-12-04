using System.Security.Cryptography;
using Npgsql;
using Up321.Contracts;

namespace Up321.Server;

internal static class DatabaseSetup
{
    private const int Iterations = 600_000;

    public static byte[] Hash(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);

    public static async Task SeedAsync(NpgsqlDataSource db, string password)
    {
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Задайте UP321_DEMO_PASSWORD для создания учебных учётных записей.");

        await using var connection = await db.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        foreach (var (login, role) in new[] { ("prep", Roles.Teacher), ("zav", Roles.Head), ("admin", Roles.Admin) })
        {
            var salt = RandomNumberGenerator.GetBytes(16);
            await using var insert = new NpgsqlCommand("""
                INSERT INTO up321_app.users (login, role, password_salt, password_hash)
                VALUES (@login, @role, @salt, @hash)
                ON CONFLICT (login) DO NOTHING
                """, connection, transaction);
            insert.Parameters.AddWithValue("login", login);
            insert.Parameters.AddWithValue("role", role);
            insert.Parameters.AddWithValue("salt", salt);
            insert.Parameters.AddWithValue("hash", Hash(password, salt));
            await insert.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
    }
}

