using System.ComponentModel;
using Microsoft.Data.Sqlite;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DevBlog.McpServer;

[McpServerToolType]
public static class PostTools
{
    [McpServerTool(Name = "get_posts"), Description("Yayınlanma tarihine göre sıralanmış post listesini döndürür. Her post; id, title, slug ve published_at alanlarını içerir.")]
    public static List<Dictionary<string, object?>> GetPosts(
        [Description("Döndürülecek maksimum post sayısı. Varsayılan değer 10'dur.")] int limit = 10)
    {
        var results = new List<Dictionary<string, object?>>();

        using var connection = new SqliteConnection($"Data Source={Program.SqliteDbPath}");
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Title, Slug, PublishedAt
            FROM Posts
            ORDER BY PublishedAt DESC
            LIMIT $limit
            """;
        command.Parameters.AddWithValue("$limit", limit);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new Dictionary<string, object?>
            {
                ["id"] = reader.GetInt32(0),
                ["title"] = reader.GetString(1),
                ["slug"] = reader.GetString(2),
                ["published_at"] = reader.GetDateTime(3),
            });
        }

        return results;
    }

    // NOT: Bu tool, bir hata durumunda .NET exception'ı fırlatıp SDK'nın onu yakalamasına
    // güvenmek yerine CallToolResult'ı doğrudan kendisi oluşturup döndürüyor. SDK, bir tool
    // metodunun dönüş tipinin CallToolResult olduğunu görünce onu olduğu gibi (JSON-RPC
    // "tools/call" yanıtının "result" alanı olarak) MCP istemcisine iletir. IsError = true
    // set edildiğinde JSON-RPC seviyesinde HERHANGİ BİR HATA OLUŞMAZ (yanıt yine 200/başarılı
    // bir "result" nesnesidir); istemci tarafında sadece result.isError alanı true olur ve
    // result.content içindeki metin, çağıran modele "işlem başarısız, sebebi bu" bilgisini taşır.
    // Böylece istemci uygulaması (örn. Claude) hatayı bir protokol/transport hatası olarak değil,
    // aracın kendi ürettiği açıklayıcı bir sonuç olarak görür ve buna göre kullanıcıya/modele iletir.
    [McpServerTool(Name = "get_posts_by_slug"), Description("Belirtilen slug değerine sahip post'u döndürür. Post; id, title, slug, content, tags, published_at ve reading_time_minutes alanlarını içerir. Slug bulunamazsa exception fırlatmaz; IsError = true ve açıklayıcı bir hata mesajı içeren bir sonuç döndürür.")]
    public static CallToolResult GetPostBySlug(
        [Description("Aranacak post'un slug değeri.")] string slug)
    {
        using var connection = new SqliteConnection($"Data Source={Program.SqliteDbPath}");
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, Title, Slug, Content, Tags, PublishedAt, ReadingTimeMinutes
            FROM Posts
            WHERE Slug = $slug
            """;
        command.Parameters.AddWithValue("$slug", slug);

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = $"'{slug}' slug değerine sahip bir post bulunamadı." }],
            };
        }

        var post = new Dictionary<string, object?>
        {
            ["id"] = reader.GetInt32(0),
            ["title"] = reader.GetString(1),
            ["slug"] = reader.GetString(2),
            ["content"] = reader.GetString(3),
            ["tags"] = reader.GetString(4),
            ["published_at"] = reader.GetDateTime(5),
            ["reading_time_minutes"] = reader.GetInt32(6),
        };

        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = System.Text.Json.JsonSerializer.Serialize(post) }],
        };
    }
}
