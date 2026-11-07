using System.Data.Common;
using Microsoft.Data.Sqlite;

namespace TracaoGui.Core.Results;

/// <summary>Abre o banco com o Microsoft.Data.Sqlite (o único arquivo do Core que depende do pacote).</summary>
public static class SqliteConnections
{
    public static DbConnection Open(string path)
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
        }.ToString();
        var c = new SqliteConnection(cs);
        c.Open();
        return c;
    }
}
