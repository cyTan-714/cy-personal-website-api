using Npgsql;

namespace CyPersonalWebsite.Api.Data;

// Neon shows connection strings as URLs:
//   postgresql://user:password@host/dbname?sslmode=require
// Npgsql (the Postgres driver for .NET) expects keyword style instead:
//   Host=host;Database=dbname;Username=user;Password=password;SSL Mode=VerifyFull
// This turns the first into the second, so you can paste Neon's URL exactly as it is.
public static class DatabaseUrl
{
    public static string ToNpgsql(string value)
    {
        // Already keyword style: nothing to convert
        if (!value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        var uri = new Uri(value);
        // "user:password", split at the first colon
        var userInfo = uri.UserInfo.Split(':', 2);

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432, // 5432 is the usual Postgres port
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : null,
            // Encrypt the connection and check the server's certificate
            SslMode = SslMode.VerifyFull,
        };

        return builder.ConnectionString;
    }
}
