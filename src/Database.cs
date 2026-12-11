using System.Data;
using System.Configuration;
using System.Data.EntityClient;
using System.Security.Cryptography;
using System.Text;
using System.Data.SqlClient;

namespace Practice;

/// <summary>Доступ к SQL Server, параметризованные запросы и транзакции.</summary>
internal static class Database
{
    /// <summary>Открывает EntityConnection по EDMX-модели и строке StoreEntities в App.config.</summary>
    public static EntityConnection Open()
    {
        var settings = ConfigurationManager.ConnectionStrings["StoreEntities"]
            ?? throw new ConfigurationErrorsException("Не найдена строка подключения StoreEntities в App.config.");
        var connection = new EntityConnection(settings.ConnectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>Открывает транзакцию на SQL-соединении модели EDMX (EF 5).</summary>
    /// <param name="connection">Открытое соединение EntityClient.</param>
    /// <param name="isolationLevel">Уровень изоляции SQL-транзакции.</param>
    /// <returns>Транзакция, общая для всех команд операции.</returns>
    public static SqlTransaction BeginTransaction(EntityConnection connection,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
    {
        return ((SqlConnection)connection.StoreConnection).BeginTransaction(isolationLevel);
    }

    /// <summary>Создаёт параметризованную команду SQL Server на соединении EDMX.</summary>
    public static SqlCommand Command(EntityConnection connection, string sql, SqlTransaction? transaction = null, params object?[] values)
    {
        // T-SQL выполняется через реальное SQL-соединение EDMX-модели.
        var command = new SqlCommand(sql, (SqlConnection)connection.StoreConnection,
            transaction);
        for (int i = 0; i < values.Length; i++)
            command.Parameters.AddWithValue("@p" + i, values[i] ?? DBNull.Value);
        return command;
    }

    /// <summary>Загружает результат запроса в независимую таблицу.</summary>
    /// <param name="sql">Текст запроса с параметрами @p0, @p1 и т.д.</param>
    /// <param name="values">Значения параметров.</param>
    /// <returns>Таблица результата.</returns>
    public static DataTable Query(string sql, params object?[] values)
    {
        using var connection = Open();
        using var command = Command(connection, sql, null, values);
        using var reader = command.ExecuteReader();
        var result = new DataTable();
        result.Load(reader);
        return result;
    }

    public static int Execute(EntityConnection connection, SqlTransaction transaction, string sql, params object?[] values)
    {
        using var command = Command(connection, sql, transaction, values);
        return command.ExecuteNonQuery();
    }

    /// <summary>Вычисляет идентификатор MAX(id)+1 в транзакции с блокировкой диапазона.</summary>
    public static int NextId(EntityConnection connection, SqlTransaction transaction, string table)
    {
        if (table is not ("products" or "orders"))
            throw new ArgumentException("Неизвестная таблица.");
        using var command = Command(connection, $"SELECT COALESCE(MAX(id),0)+1 FROM {table} WITH (UPDLOCK,HOLDLOCK)", transaction);
        return Convert.ToInt32(command.ExecuteScalar());
    }

    /// <summary>Проверяет логин и хеш пароля из учебного набора данных.</summary>
    /// <remarks>SHA-256 без соли используется только для учебного примера; в промышленной системе необходим KDF с солью.</remarks>
    public static DataRow? Authenticate(string login, string password)
    {
        using var sha = SHA256.Create();
        string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(password))).Replace("-", "");
        var rows = Query("SELECT u.id,u.full_name,r.name AS role FROM users u JOIN roles r ON r.id=u.role_id WHERE u.login=@p0 AND u.password_hash=@p1", login.Trim(), hash);
        return rows.Rows.Count == 1 ? rows.Rows[0] : null;
    }
}
