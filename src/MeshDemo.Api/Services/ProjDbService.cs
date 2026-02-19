using MeshDemo.Core.Models;
using Microsoft.Data.Sqlite;

namespace MeshDemo.Api.Services;

public class ProjDbService
{
    private readonly string _connectionString;

    public ProjDbService(string dbPath)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString();
    }

    public List<ProjectionDto> SearchByName(string query, int limit = 50)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        const string sql = """
            SELECT p.auth_name, p.code, p.name,
                   e.south_lat, e.north_lat, e.west_lon, e.east_lon, e.name AS area_name
            FROM projected_crs p
            JOIN usage u ON u.object_table_name = 'projected_crs'
                        AND u.object_auth_name = p.auth_name AND u.object_code = p.code
            JOIN extent e ON e.auth_name = u.extent_auth_name AND e.code = u.extent_code
            WHERE p.deprecated = 0
              AND (p.name LIKE @query
                   OR EXISTS (
                       SELECT 1 FROM alias_name a
                       WHERE a.table_name = 'projected_crs'
                         AND a.auth_name = p.auth_name AND a.code = p.code
                         AND a.alt_name LIKE @query
                   ))
            ORDER BY p.name
            LIMIT @limit
            """;

        using var cmd = new SqliteCommand(sql, connection);
        cmd.Parameters.AddWithValue("@query", $"%{query}%");
        cmd.Parameters.AddWithValue("@limit", limit);

        return ReadResults(cmd);
    }

    public List<ProjectionDto> SearchByLocation(double lat, double lng, int limit = 50)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        const string sql = """
            SELECT p.auth_name, p.code, p.name,
                   e.south_lat, e.north_lat, e.west_lon, e.east_lon, e.name AS area_name
            FROM projected_crs p
            JOIN usage u ON u.object_table_name = 'projected_crs'
                        AND u.object_auth_name = p.auth_name AND u.object_code = p.code
            JOIN extent e ON e.auth_name = u.extent_auth_name AND e.code = u.extent_code
            WHERE p.deprecated = 0
              AND @lat BETWEEN e.south_lat AND e.north_lat
              AND @lng BETWEEN e.west_lon AND e.east_lon
            ORDER BY (e.north_lat - e.south_lat) * (e.east_lon - e.west_lon) ASC
            LIMIT @limit
            """;

        using var cmd = new SqliteCommand(sql, connection);
        cmd.Parameters.AddWithValue("@lat", lat);
        cmd.Parameters.AddWithValue("@lng", lng);
        cmd.Parameters.AddWithValue("@limit", limit);

        return ReadResults(cmd);
    }

    public ProjectionDto? GetByCode(string authName, int code)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        const string sql = """
            SELECT p.auth_name, p.code, p.name,
                   e.south_lat, e.north_lat, e.west_lon, e.east_lon, e.name AS area_name
            FROM projected_crs p
            JOIN usage u ON u.object_table_name = 'projected_crs'
                        AND u.object_auth_name = p.auth_name AND u.object_code = p.code
            JOIN extent e ON e.auth_name = u.extent_auth_name AND e.code = u.extent_code
            WHERE p.deprecated = 0
              AND p.auth_name = @authName AND p.code = @code
            LIMIT 1
            """;

        using var cmd = new SqliteCommand(sql, connection);
        cmd.Parameters.AddWithValue("@authName", authName);
        cmd.Parameters.AddWithValue("@code", code);

        var results = ReadResults(cmd);
        return results.Count > 0 ? results[0] : null;
    }

    private static List<ProjectionDto> ReadResults(SqliteCommand cmd)
    {
        var results = new List<ProjectionDto>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new ProjectionDto
            {
                AuthName = reader.GetString(0),
                Code = reader.GetInt32(1),
                Name = reader.GetString(2),
                SouthLat = reader.GetDouble(3),
                NorthLat = reader.GetDouble(4),
                WestLon = reader.GetDouble(5),
                EastLon = reader.GetDouble(6),
                AreaName = reader.GetString(7),
            });
        }
        return results;
    }
}
