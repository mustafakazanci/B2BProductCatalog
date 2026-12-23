using System.Data;
using Microsoft.Data.SqlClient;

namespace Catalog.Api.Data;

/// <summary>
/// SQL Server uygulama kilidi. Uygulamanın bütün kopyaları için geçerlidir;
/// kopya çökerse oturumu kapanır ve kilit kendiliğinden bırakılır.
/// </summary>
public static class SqlLock
{
    /// <summary>Kilidi bağlantı kapanana kadar alır. Süre dolarsa false döner.</summary>
    public static async Task<bool> TryAcquireAsync(
        SqlConnection connection, string name, TimeSpan timeout, CancellationToken ct = default)
    {
        await using var command = new SqlCommand("sp_getapplock", connection)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = (int)timeout.TotalSeconds + 10
        };
        command.Parameters.AddWithValue("@Resource", name);
        command.Parameters.AddWithValue("@LockMode", "Exclusive");
        command.Parameters.AddWithValue("@LockOwner", "Session");
        command.Parameters.AddWithValue("@LockTimeout", (int)timeout.TotalMilliseconds);
        var result = command.Parameters.Add("@Result", SqlDbType.Int);
        result.Direction = ParameterDirection.ReturnValue;

        await command.ExecuteNonQueryAsync(ct);
        return (int)result.Value >= 0;
    }
}
